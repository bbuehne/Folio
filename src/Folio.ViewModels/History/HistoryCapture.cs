using Folio.Core.Documents;
using Folio.Core.History;
using Folio.Core.Logging;
using Folio.Core.Settings;
using Folio.Core.Watching;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.ViewModels.History;

/// <summary>
/// Where open tabs feed local history (ADR 0833, capture addendum): the version read at open, every external change the monitor
/// reports for an open tab, and every Folio save, each from bytes Folio already has, never by another read of the user's file.
/// Every method only queues on the <see cref="HistoryRecorder"/> (thread-safe, no I/O) and never throws: history is never a
/// reason an open, a save or a reload fails. Also keeps the recorder's options in step with the <c>history.*</c> settings.
/// Files that usually hold secrets (<see cref="HistoryExclusions"/>) are never captured: the recorder refuses them before
/// queueing, and the store refuses them again.
/// </summary>
public sealed class HistoryCapture : IDisposable
{
    private readonly SettingsStore? _settings;
    private readonly IUiDispatcher? _dispatcher;
    private readonly ILogger _log;
    private readonly Lock _notKeptLock = new();
    private readonly Dictionary<string, HistoryChangedEventArgs> _lastNotKept = new(StringComparer.Ordinal);
    private readonly Lock _appendLock = new();
    private readonly Dictionary<string, AppendState> _appends = new(StringComparer.Ordinal);
    private long _withoutBytes;
    private bool _disposed;

    /// <summary>Files whose last change too large to keep is remembered for the History panel, at most.</summary>
    internal const int MaxNotKeptRemembered = 256;

    /// <summary>
    /// A file that only grows (an open log, ADR 0846) is recorded at most once per this interval: every append in between is a
    /// prefix of the next version, so skipping it loses no text. The newest skipped version is kept in memory and recorded when the
    /// interval has passed at the next append, before any other version of the file (a rewrite, truncation, deletion or save),
    /// and when the tab stops watching the file (<see cref="FlushAppends"/>).
    /// </summary>
    public static readonly TimeSpan AppendRecordInterval = TimeSpan.FromMinutes(5);

    /// <summary>Starts following <paramref name="settings"/> (null: the recorder keeps its options).</summary>
    /// <param name="recorder">The queue the captures go to.</param>
    /// <param name="settings">The settings to follow, or null.</param>
    /// <param name="log">Diagnostics, or null.</param>
    /// <param name="dispatcher">Where <see cref="Changed"/> is raised (the UI thread); null raises it on the thread that saw the change.</param>
    public HistoryCapture(HistoryRecorder recorder, SettingsStore? settings = null, ILogger? log = null, IUiDispatcher? dispatcher = null)
    {
        Recorder = recorder ?? throw new ArgumentNullException(nameof(recorder));
        _settings = settings;
        _dispatcher = dispatcher;
        _log = log ?? NullLogger.Instance;
        if (settings is not null)
        {
            Apply(settings.Current.History);
            settings.Changed += OnSettingsChanged;
        }

        Recorder.Recorded += OnRecorded;
    }

    /// <summary>The queue the captures go to.</summary>
    public HistoryRecorder Recorder { get; }

    /// <summary>The store behind the recorder: the History panel lists, reads and clears through it.</summary>
    public IHistoryStore Store => Recorder.Store;

    /// <summary>True while history records new versions (<c>history.enabled</c>).</summary>
    public bool IsEnabled => Recorder.IsEnabled;

    /// <summary>The user's exclusion patterns now in effect (<c>history.exclude</c>), besides the built-in list.</summary>
    public IReadOnlyList<string> ExcludedPatterns => Recorder.Options.ExcludedPatterns;

    /// <summary>
    /// Something about a file's history changed: a version reached the store, a change was too large to keep, or history was
    /// cleared (<see cref="HistoryChangedEventArgs.Path"/> null: all files) or turned on or off. Raised on the UI thread when a
    /// dispatcher was given (the History panels and Settings listen), never while a lock is held.
    /// </summary>
    public event EventHandler<HistoryChangedEventArgs>? Changed;

    /// <summary>
    /// The newest change of <paramref name="path"/> that was too large to keep while Folio ran (for the History panel's note),
    /// or null. Forgotten once a later version of the file is stored or its history is cleared.
    /// </summary>
    public HistoryChangedEventArgs? LastNotKept(string? path)
    {
        if (HistoryStore.FileKey(path) is not { } key)
        {
            return null;
        }

        lock (_notKeptLock)
        {
            return _lastNotKept.GetValueOrDefault(key);
        }
    }

    /// <summary>Removes one file's history (the panel's "Clear this file's history"); <see cref="Changed"/> follows.</summary>
    public async Task<HistoryMaintenanceResult> ClearFileAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        HistoryMaintenanceResult result = await Store.ClearFileAsync(path, cancellationToken).ConfigureAwait(false);
        _log.LogInformation("History of {File} cleared: {Status}, {Lines} versions removed", LogPrivacy.HashPath(path), result.Status, result.LinesRemoved);
        Raise(new HistoryChangedEventArgs(path, HistoryChange.Cleared));
        return result;
    }

    /// <summary>Removes all history (Settings, "Clear history"); <see cref="Changed"/> follows for all files.</summary>
    public async Task<HistoryMaintenanceResult> ClearAllAsync(CancellationToken cancellationToken = default)
    {
        HistoryMaintenanceResult result = await Store.ClearAllAsync(cancellationToken).ConfigureAwait(false);
        _log.LogInformation("All history cleared: {Status}, {Blobs} blobs ({Bytes} bytes) removed", result.Status, result.BlobsRemoved, result.BytesFreed);
        Raise(new HistoryChangedEventArgs(null, HistoryChange.Cleared));
        return result;
    }

    /// <summary>External changes not kept because the monitor sent no bytes (file above its content limit); the file was not read.</summary>
    public long SkippedWithoutBytes => Interlocked.Read(ref _withoutBytes);

    /// <summary>The version a tab was opened (or reverted, reopened, restored) from: the bytes the load read.</summary>
    public bool Opened(DocumentLoadResult load)
    {
        try
        {
            if (load is not { Status: DocumentLoadStatus.Loaded, Document.IsText: true, Disk: { } disk, Bytes: { } bytes })
            {
                return false;
            }

            return Recorder.Capture(HistoryRecordRequest.WithBytes(disk.Path, HistoryVersionKind.Opened, bytes, disk.Sha256));
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "History: the opened version could not be queued");
            return false;
        }
    }

    /// <summary>
    /// A successful save: the exact bytes written (<see cref="SaveResult.Bytes"/>). <paramref name="kind"/> is
    /// <see cref="HistoryVersionKind.Restored"/> when what was saved is a version the user restored from history (ADR 0833 panel
    /// addendum), else <see cref="HistoryVersionKind.Saved"/>.
    /// </summary>
    public bool Saved(SaveResult result, HistoryVersionKind kind = HistoryVersionKind.Saved)
    {
        try
        {
            if (result?.Bytes is not { } bytes)
            {
                return false;
            }

            FlushAppends(result.Disk.Path); // an append held back by its interval comes before the save (ADR 0846)

            if (kind is not (HistoryVersionKind.Saved or HistoryVersionKind.Restored))
            {
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "A save is recorded as saved or restored.");
            }

            return Recorder.Capture(HistoryRecordRequest.WithBytes(result.Disk.Path, kind, bytes, result.Disk.Sha256));
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "History: the saved version could not be queued");
            return false;
        }
    }

    /// <summary>How long <see cref="KeepReplacedAsync"/> waits for the store before it answers "not kept".</summary>
    internal static readonly TimeSpan KeepReplacedTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// A version of another program that a save replaced before the monitor reported it (ADR 0853), recorded as <c>external</c>. The
    /// queueing happens before this returns, so a <see cref="Saved"/> called next comes after it. The task is true only when the
    /// store holds the version; false when history is off, never records this file, refused it or did not answer in
    /// <see cref="KeepReplacedTimeout"/>. Never throws.
    /// </summary>
    public Task<bool> KeepReplacedAsync(string path, ReadOnlyMemory<byte> bytes, string sha256, string? previousSha256)
    {
        try
        {
            FlushAppends(path);
            HistoryRecordRequest request = HistoryRecordRequest.WithBytes(path, HistoryVersionKind.External, bytes, sha256) with
            {
                PreviousHash = previousSha256,
                Time = Recorder.Clock.GetUtcNow(), // set here so the recorder reports back this very instance
            };
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnStored(object? sender, HistoryRecordedEventArgs e)
            {
                if (ReferenceEquals(e.Request, request))
                {
                    done.TrySetResult(e.Status is HistoryRecordStatus.Stored or HistoryRecordStatus.AlreadyCurrent);
                }
            }

            Recorder.Recorded += OnStored;
            if (!Recorder.Capture(request))
            {
                Recorder.Recorded -= OnStored;
                return Task.FromResult(false);
            }

            return WaitAsync();

            async Task<bool> WaitAsync()
            {
                try
                {
                    return await done.Task.WaitAsync(KeepReplacedTimeout).ConfigureAwait(false);
                }
                catch (TimeoutException)
                {
                    return false; // dropped from a full queue, or the store is busy: the caller keeps its own copy
                }
                finally
                {
                    Recorder.Recorded -= OnStored;
                }
            }
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "History: a replaced version could not be queued");
            return Task.FromResult(false);
        }
    }

    /// <summary>
    /// A confirmed change of an open tab's file. Changed and Reappeared are kept as <c>external</c> from the monitor's bytes (hash
    /// checked, previous hash recorded); a file above the monitor's content limit arrives without bytes and is not kept (and not
    /// read). Deleted is kept without content. A rename away is recorded as deleted at the tab's path (the index has no "renamed
    /// from" field and the new path is not an open tab). Unreadable records nothing.
    /// </summary>
    public bool External(FileChange change) => External(change, appendOnly: false);

    /// <summary>
    /// Like <see cref="External(FileChange)"/>; <paramref name="appendOnly"/> says the new content is the previous content plus
    /// bytes at the end, as the append check proved (ADR 0846). Such versions are coalesced: at most one per
    /// <see cref="AppendRecordInterval"/>, measured on the changes' own times.
    /// </summary>
    public bool External(FileChange change, bool appendOnly)
    {
        if (change is { Path: { } file } && RasterImage.IsRasterPath(file))
        {
            return false; // a picture has no versions to read or compare, and would fill the store (ADR 0875)
        }

        if (change is null || (!appendOnly && !HasAppendState()))
        {
            return RecordExternal(change!); // the usual case; RecordExternal never throws, also not for null
        }

        if (HistoryStore.FileKey(change.Path) is not { } key) // never throws: an unusable path has no key
        {
            return RecordExternal(change);
        }

        FileChange? flush = null;
        bool record = true;
        lock (_appendLock)
        {
            _appends.TryGetValue(key, out AppendState? state);
            if (appendOnly && change.Kind == FileChangeKind.Changed && change.Content?.Bytes is not null)
            {
                state ??= _appends[key] = new AppendState();
                if (state.LastRecordedAt is { } last && change.ObservedAtUtc - last < AppendRecordInterval)
                {
                    // The newest one wins when it holds the older one. Both were proved against the text the tab shows, not against each
                    // other: a file written, cut back and written again before the tab reloaded is two versions (folio-flg).
                    flush = state.Pending is { } older && !Holds(change, older) ? older : null;
                    state.Pending = change;
                    record = false;
                }
                else
                {
                    state.Pending = null;
                    state.LastRecordedAt = change.ObservedAtUtc;
                }
            }
            else if (state is not null)
            {
                flush = state.Pending; // what the file held before this change, which may not be a prefix of it
                _appends.Remove(key);
            }
        }

        if (flush is not null)
        {
            RecordExternal(flush);
        }

        return !record || RecordExternal(change);
    }

    /// <summary>
    /// Records the newest append of <paramref name="path"/> that its interval held back (ADR 0846), if any; the tab stopped watching
    /// the file. Never throws.
    /// </summary>
    public void FlushAppends(string path)
    {
        if (HistoryStore.FileKey(path) is not { } key)
        {
            return;
        }

        FileChange? flush;
        lock (_appendLock)
        {
            if (!_appends.Remove(key, out AppendState? state))
            {
                return;
            }

            flush = state.Pending;
        }

        if (flush is not null)
        {
            RecordExternal(flush);
        }
    }

    /// <summary>True when the newer content starts with all of the older one: by the monitor's hash of that part when it has it, else by the bytes.</summary>
    private static bool Holds(FileChange newer, FileChange older)
    {
        if (newer.Content is not { Bytes: { } now } content || older.Content is not { Bytes: { } before } old)
        {
            return false;
        }

        return content.Prefix is { } prefix && prefix.Length == before.Length
            ? string.Equals(prefix.Sha256, old.Sha256, StringComparison.OrdinalIgnoreCase)
            : now.Span.StartsWith(before.Span);
    }

    private bool HasAppendState()
    {
        lock (_appendLock)
        {
            return _appends.Count > 0;
        }
    }

    private bool RecordExternal(FileChange change)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(change);
            if (HistoryExclusions.IsExcluded(change.Path, Recorder.Options.ExcludedPatterns))
            {
                return false; // usually holds secrets: never recorded, and no "too large to keep" note either
            }

            switch (change.Kind)
            {
                case FileChangeKind.Changed or FileChangeKind.Reappeared:
                    if (change.Content is not { } content)
                    {
                        return false;
                    }

                    if (content.Bytes is not { } bytes)
                    {
                        Interlocked.Increment(ref _withoutBytes);
                        _log.LogInformation(
                            "History: an external change of {File} ({Bytes} bytes) is above the monitor's content limit; not kept",
                            LogPrivacy.HashPath(change.Path), content.Length);
                        Raise(new HistoryChangedEventArgs(change.Path, HistoryChange.TooLarge) { Length = content.Length, Time = change.ObservedAtUtc });
                        return false;
                    }

                    return Recorder.Capture(HistoryRecordRequest.WithBytes(change.Path, HistoryVersionKind.External, bytes, content.Sha256) with
                    {
                        PreviousHash = change.PreviousSha256,
                        Time = change.ObservedAtUtc,
                    });

                case FileChangeKind.Deleted:
                    return Recorder.Capture(HistoryRecordRequest.DeletedWithoutContent(change.Path) with
                    {
                        PreviousHash = change.PreviousSha256,
                        Time = change.ObservedAtUtc,
                    });

                default:
                    return false;
            }
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "History: an external change could not be queued");
            return false;
        }
    }

    /// <summary>
    /// Folio moved an open tab's file (the tree's Rename, ADR 0524): a <c>renamed</c> version at the new path naming the content
    /// already stored under <paramref name="sha256"/> (no bytes are read; when that content was never stored the store says so and
    /// it is logged).
    /// </summary>
    public bool Moved(string newPath, string? sha256)
    {
        try
        {
            return sha256 is not null && Recorder.Capture(HistoryRecordRequest.WithStoredHash(newPath, HistoryVersionKind.Renamed, sha256));
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "History: a renamed version could not be queued");
            return false;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        string[] pending;
        lock (_appendLock)
        {
            pending = [.. _appends.Values.Where(a => a.Pending is not null).Select(a => a.Pending!.Path)];
        }

        foreach (string path in pending)
        {
            FlushAppends(path); // record what intervals held back while the recorder still takes requests
        }

        _disposed = true;
        Recorder.Recorded -= OnRecorded;
        if (_settings is not null)
        {
            _settings.Changed -= OnSettingsChanged;
        }
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.OldSettings.History != e.NewSettings.History)
        {
            Apply(e.NewSettings.History);
            if (e.OldSettings.History.Enabled != e.NewSettings.History.Enabled || e.OldSettings.History.Exclude != e.NewSettings.History.Exclude)
            {
                Raise(new HistoryChangedEventArgs(null, HistoryChange.Switched));
            }
        }
    }

    /// <summary>The recorder's worker finished a record: panels showing that file refresh.</summary>
    private void OnRecorded(object? sender, HistoryRecordedEventArgs e)
    {
        HistoryChange change = e.Status == HistoryRecordStatus.TooLarge ? HistoryChange.TooLarge : HistoryChange.Recorded;
        Raise(new HistoryChangedEventArgs(e.Request.Path, change)
        {
            Length = e.Request.Bytes?.Length,
            Time = e.Request.Time,
            Status = e.Status,
        });
    }

    private void Remember(HistoryChangedEventArgs args)
    {
        lock (_notKeptLock)
        {
            if (args.Path is null)
            {
                if (args.Change == HistoryChange.Cleared)
                {
                    _lastNotKept.Clear();
                }

                return;
            }

            if (HistoryStore.FileKey(args.Path) is not { } key)
            {
                return;
            }

            if (args.Change == HistoryChange.TooLarge)
            {
                if (_lastNotKept.Count >= MaxNotKeptRemembered && !_lastNotKept.ContainsKey(key))
                {
                    _lastNotKept.Remove(_lastNotKept.MinBy(p => p.Value.Time ?? DateTimeOffset.MinValue).Key);
                }

                _lastNotKept[key] = args;
            }
            else if (args.Change == HistoryChange.Cleared)
            {
                _lastNotKept.Remove(key);
            }
            else if (args.Status == HistoryRecordStatus.Stored
                && _lastNotKept.TryGetValue(key, out HistoryChangedEventArgs? note)
                && (note.Time is null || args.Time is null || args.Time >= note.Time))
            {
                _lastNotKept.Remove(key); // a newer version was kept (an older queued one finishing late does not count)
            }
        }
    }

    private void Raise(HistoryChangedEventArgs args)
    {
        Remember(args);
        if (_disposed || Changed is null)
        {
            return;
        }

        if (_dispatcher is null || _dispatcher.CheckAccess())
        {
            Changed?.Invoke(this, args);
            return;
        }

        _dispatcher.Post(() =>
        {
            if (!_disposed)
            {
                Changed?.Invoke(this, args);
            }
        });
    }

    /// <summary>One growing file's coalescing state (ADR 0846).</summary>
    private sealed class AppendState
    {
        public DateTimeOffset? LastRecordedAt { get; set; }

        public FileChange? Pending { get; set; }
    }

    private void Apply(HistorySettings settings)
    {
        Recorder.Options = HistoryOptions.FromSettings(settings, Recorder.Options);
        _log.LogInformation(
            "History {State}: {Days} days, {Versions} versions per file, {Bytes} bytes in all",
            settings.Enabled ? "on" : "off", settings.MaxAgeDays, settings.MaxVersionsPerFile, settings.MaxTotalBytes);
    }
}

/// <summary>What changed about a file's history (<see cref="HistoryCapture.Changed"/>).</summary>
public enum HistoryChange
{
    /// <summary>A queued version reached the store (see <see cref="HistoryChangedEventArgs.Status"/>).</summary>
    Recorded,

    /// <summary>A version was not kept because it is too large (the monitor sent no bytes, or the store refused it).</summary>
    TooLarge,

    /// <summary>The file's history, or all history, was cleared.</summary>
    Cleared,

    /// <summary>History was turned on or off, or the user's exclusion patterns changed (a panel updates its note).</summary>
    Switched,
}

/// <summary>A change of local history (<see cref="HistoryCapture.Changed"/>).</summary>
/// <param name="Path">The file, as the capture or the clear named it; null for all files.</param>
/// <param name="Change">What happened.</param>
public sealed record HistoryChangedEventArgs(string? Path, HistoryChange Change)
{
    /// <summary>For <see cref="HistoryChange.Recorded"/> and <see cref="HistoryChange.TooLarge"/>: the content length, when known.</summary>
    public long? Length { get; init; }

    /// <summary>When the version happened, when known.</summary>
    public DateTimeOffset? Time { get; init; }

    /// <summary>For <see cref="HistoryChange.Recorded"/>: how the store answered; null when the record threw.</summary>
    public HistoryRecordStatus? Status { get; init; }
}
