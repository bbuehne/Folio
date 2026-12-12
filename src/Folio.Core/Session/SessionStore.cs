using System.Diagnostics;
using System.Runtime.CompilerServices;
using Folio.Core.Documents;
using Folio.Core.IO;
using Folio.Core.Paths;
using Folio.Core.Text;

namespace Folio.Core.Session;

/// <summary>
/// Session restore and hot exit (SPEC 5.2, ADR 0080 to 0082). Persists windows, tabs and view state to
/// <see cref="AppPaths.SessionFile"/> and the exact unsaved text of dirty tabs to <see cref="AppPaths.HotExitDirectory"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Lifecycle.</b> Construct (no I/O), call <see cref="RestoreAsync"/> once at startup, recreate the tabs, then call
/// <see cref="CompleteRestore"/>. While running, call <see cref="Update"/> with a fresh <see cref="SessionSnapshot"/>
/// whenever windows, tabs, view state or a document change; it only records the snapshot and schedules a debounced
/// background write. On exit call <see cref="ExitAsync"/> with the final snapshot.
/// </para>
/// <para>
/// <b>Crash safety.</b> A write first puts every needed buffer file on disk (content-addressed names, each written
/// atomically with <see cref="AtomicFile"/>; an existing file is never rewritten in place), then atomically replaces
/// session.json, and only then deletes buffer files no longer referenced. A crash at any point leaves the previous
/// session and every buffer it references intact.
/// </para>
/// <para>
/// <b>Threading.</b> All members are thread safe. <see cref="Update"/> and <see cref="HotExitEnabled"/> never block on
/// disk. Writes are serialized and run on the thread pool. <see cref="WriteCompleted"/> is raised on a thread-pool thread.
/// </para>
/// <para>Never writes a user's file: every path it writes is under the two app-data folders above.</para>
/// </remarks>
public sealed class SessionStore : IDisposable
{
    private const string TempSuffix = ".tmp";

    private readonly string _sessionFile;
    private readonly string _stateDirectory;
    private readonly string _bufferDirectory;
    private readonly SessionStoreOptions _options;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    // Remembers which buffer file holds a given document snapshot, so unchanged documents are not re-encoded.
    private readonly ConditionalWeakTable<TextDocument, CachedBuffer> _bufferCache = [];

    // Guarded by _gate.
    private SessionSnapshot? _pending;
    private long _pendingVersion;
    private long _writtenVersion;
    private bool _hotExitEnabled;
    private DateTimeOffset? _firstPendingAt;
    private ITimer? _timer;
    private bool _exited;
    private bool _disposed;

    // Buffer files that existed at restore: never deleted before CompleteRestore. Guarded by _gate.
    private HashSet<string>? _protectedBuffers;

    // 1 while a crash flush runs (FlushForCrash is never re-entrant).
    private int _crashFlushing;

    // Tab id -> buffer referenced by the last session written or restored. Only touched under _writeGate.
    private Dictionary<string, HotExitReference> _lastReferences = new(StringComparer.Ordinal);

    /// <summary>Creates the store. Does no I/O.</summary>
    public SessionStore(AppPaths paths, SessionStoreOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _options = options ?? new SessionStoreOptions();
        _time = _options.TimeProvider ?? TimeProvider.System;
        _hotExitEnabled = _options.HotExitEnabled;
        _sessionFile = paths.SessionFile;
        _stateDirectory = Path.GetDirectoryName(_sessionFile)!;
        _bufferDirectory = paths.HotExitDirectory;
    }

    /// <summary>Path of session.json.</summary>
    public string SessionFilePath => _sessionFile;

    /// <summary>Folder holding the hot-exit buffer files.</summary>
    public string BufferDirectory => _bufferDirectory;

    /// <summary>Raised after every write attempt that had something to write (background, flush and exit).</summary>
    public event EventHandler<SessionFlushResult>? WriteCompleted;

    /// <summary>
    /// The <c>hotExit</c> setting. When false, no new buffer files are written; buffers already on disk stay as long
    /// as their tab is still open and dirty, and are removed by the next <see cref="ExitAsync"/> (ADR 0082).
    /// Changing it schedules a write.
    /// </summary>
    public bool HotExitEnabled
    {
        get
        {
            lock (_gate)
            {
                return _hotExitEnabled;
            }
        }

        set
        {
            lock (_gate)
            {
                if (_hotExitEnabled == value)
                {
                    return;
                }

                _hotExitEnabled = value;
                if (_pending is not null && !_exited && !_disposed)
                {
                    _pendingVersion++;
                    ScheduleLocked();
                }
            }
        }
    }

    /// <summary>
    /// Reads session.json and every buffer it references, verifies them, and checks the referenced files on disk.
    /// Never throws for file problems (they become diagnostics and per-tab outcomes); only cancellation throws.
    /// Until <see cref="CompleteRestore"/> is called no buffer file that exists now is deleted.
    /// </summary>
    public async Task<SessionRestoreResult> RestoreAsync(CancellationToken cancellationToken = default)
    {
        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(() => Restore(cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>
    /// Tells the store the restored tabs now exist in memory. Buffer files from the previous session that the next
    /// written session does not reference may then be deleted.
    /// </summary>
    public void CompleteRestore()
    {
        lock (_gate)
        {
            _protectedBuffers = null;
        }
    }

    /// <summary>
    /// Records <paramref name="snapshot"/> as the current state and schedules a write after
    /// <see cref="SessionStoreOptions.Debounce"/> of quiet (at most <see cref="SessionStoreOptions.MaxDelay"/> after the
    /// first unsaved update). Returns at once; never touches the disk. Ignored after <see cref="ExitAsync"/> or Dispose.
    /// </summary>
    /// <exception cref="ArgumentException">A window or tab is null, or a tab has no id or no document.</exception>
    public void Update(SessionSnapshot snapshot)
    {
        Validate(snapshot);
        lock (_gate)
        {
            if (_exited || _disposed)
            {
                return;
            }

            _pending = snapshot;
            _pendingVersion++;
            ScheduleLocked();
        }
    }

    /// <summary>Writes the latest snapshot now if it has not been written. Runs the work on the thread pool.</summary>
    public Task<SessionFlushResult> FlushAsync(CancellationToken cancellationToken = default) =>
        WriteLatestAsync(exiting: false, cancellationToken);

    /// <summary>
    /// The crash path (ADR 0800): writes the latest snapshot now, blocking for at most <paramref name="timeout"/>, from
    /// any thread, while the process may be about to die. Differences from <see cref="FlushAsync"/>:
    /// <list type="bullet">
    /// <item>never re-entrant: a call while another crash flush of this store runs returns
    /// <see cref="CrashFlushOutcome.AlreadyRunning"/> at once (a crash inside the crash handler cannot loop);</item>
    /// <item>time-boxed: waits for a running background write and for its own write only until the deadline; a write
    /// still running then goes on (every file is replaced atomically, so nothing is torn if the process dies);</item>
    /// <item>never makes the session on disk worse: a snapshot with no tab at all is not written
    /// (<see cref="CrashFlushOutcome.SkippedEmpty"/>), an older snapshot is never written over a newer one (versions),
    /// and no buffer file is deleted (unreferenced buffers are cleaned by the next normal write after restore);</item>
    /// <item>raises no <see cref="WriteCompleted"/> and never throws.</item>
    /// </list>
    /// Follows the <c>hotExit</c> setting like every other write: with it off no buffer is written (ADR 0082).
    /// Writes only under the app-data folders; never a user's file.
    /// </summary>
    public CrashFlushResult FlushForCrash(TimeSpan timeout)
    {
        long started = Stopwatch.GetTimestamp();
        if (Interlocked.Exchange(ref _crashFlushing, 1) != 0)
        {
            return new CrashFlushResult(CrashFlushOutcome.AlreadyRunning, null, Stopwatch.GetElapsedTime(started));
        }

        bool releaseFlag = true;
        try
        {
            if (!_writeGate.Wait(Remaining(started, timeout)))
            {
                return new CrashFlushResult(CrashFlushOutcome.TimedOut, null, Stopwatch.GetElapsedTime(started));
            }

            bool releaseGate = true;
            try
            {
                SessionSnapshot snapshot;
                long version;
                bool hotExit;
                lock (_gate)
                {
                    if (_pending is null || _pendingVersion == _writtenVersion)
                    {
                        return new CrashFlushResult(CrashFlushOutcome.NothingToWrite, null, Stopwatch.GetElapsedTime(started));
                    }

                    snapshot = _pending;
                    version = _pendingVersion;
                    hotExit = _hotExitEnabled;
                }

                if (!snapshot.Windows.Any(w => w.Tabs.Count > 0))
                {
                    return new CrashFlushResult(CrashFlushOutcome.SkippedEmpty, null, Stopwatch.GetElapsedTime(started));
                }

                // The write owns the gate and the flag from here; it releases both when it ends, even after the time box.
                releaseGate = false;
                releaseFlag = false;
                Task<SessionFlushResult> work = Task.Run(() =>
                {
                    try
                    {
                        SessionFlushResult result = Write(snapshot, hotExit, exiting: false, protectedBuffers: null, cleanup: false);
                        lock (_gate)
                        {
                            if (result.Succeeded && version > _writtenVersion)
                            {
                                _writtenVersion = version;
                                _firstPendingAt = null;
                            }
                        }

                        return result;
                    }
                    finally
                    {
                        _writeGate.Release();
                        Volatile.Write(ref _crashFlushing, 0);
                    }
                });

                try
                {
                    if (!work.Wait(Remaining(started, timeout)))
                    {
                        return new CrashFlushResult(CrashFlushOutcome.TimedOut, null, Stopwatch.GetElapsedTime(started));
                    }
                }
                catch (AggregateException ex)
                {
                    Exception inner = ex.InnerException ?? ex;
                    return new CrashFlushResult(CrashFlushOutcome.Failed, null, Stopwatch.GetElapsedTime(started), $"{inner.GetType().Name}: {inner.Message}");
                }

                SessionFlushResult written = work.Result;
                return new CrashFlushResult(
                    written.Succeeded ? CrashFlushOutcome.Written : CrashFlushOutcome.Failed, written, Stopwatch.GetElapsedTime(started));
            }
            finally
            {
                if (releaseGate)
                {
                    _writeGate.Release();
                }
            }
        }
        catch (Exception ex)
        {
            return new CrashFlushResult(CrashFlushOutcome.Failed, null, Stopwatch.GetElapsedTime(started), $"{ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            if (releaseFlag)
            {
                Volatile.Write(ref _crashFlushing, 0);
            }
        }
    }

    private static TimeSpan Remaining(long started, TimeSpan timeout)
    {
        TimeSpan left = timeout - Stopwatch.GetElapsedTime(started);
        return left < TimeSpan.Zero ? TimeSpan.Zero : left;
    }

    /// <summary>
    /// Writes <paramref name="finalSnapshot"/> as the session to restore next time and stops accepting updates.
    /// With hot exit on, dirty tabs are saved as buffers and the shell need not prompt, except for the tabs in
    /// <see cref="SessionFlushResult.UnprotectedTabIds"/>. With hot exit off, no buffers are written or kept: every
    /// buffer file is deleted, so the shell must have resolved dirty tabs (save / don't save) before calling this.
    /// </summary>
    public Task<SessionFlushResult> ExitAsync(SessionSnapshot finalSnapshot, CancellationToken cancellationToken = default)
    {
        Validate(finalSnapshot);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _pending = finalSnapshot;
            _pendingVersion++;
            _exited = true;
            _timer?.Dispose();
            _timer = null;
        }

        return WriteLatestAsync(exiting: true, cancellationToken);
    }

    /// <summary>Stops the timer and, unless <see cref="ExitAsync"/> already ran, writes the latest snapshot (blocking).</summary>
    public void Dispose()
    {
        bool flush;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            flush = !_exited;
            _timer?.Dispose();
            _timer = null;
        }

        if (flush)
        {
            try
            {
                FlushAsync().GetAwaiter().GetResult();
            }
            catch (Exception ex) when (_options.BackgroundFailure is not null)
            {
                _options.BackgroundFailure(ex);
            }
        }

        lock (_gate)
        {
            _disposed = true;
        }

        // _writeGate is deliberately not disposed: a timer callback that already fired may still be waiting on it.
    }

    private static void Validate(SessionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        foreach (WindowSnapshot? window in snapshot.Windows)
        {
            if (window?.Tabs is null)
            {
                throw new ArgumentException("A window snapshot is null or has no tab list.", nameof(snapshot));
            }

            foreach (TabSnapshot? tab in window.Tabs)
            {
                if (tab is null || string.IsNullOrEmpty(tab.TabId) || tab.Document is null)
                {
                    throw new ArgumentException("Every tab snapshot needs a non-empty TabId and a Document.", nameof(snapshot));
                }
            }
        }
    }

    // ---- scheduling ----

    private void ScheduleLocked()
    {
        DateTimeOffset now = _time.GetUtcNow();
        _firstPendingAt ??= now;
        DateTimeOffset due = now + _options.Debounce;
        DateTimeOffset cap = _firstPendingAt.Value + _options.MaxDelay;
        if (cap < due)
        {
            due = cap;
        }

        TimeSpan delay = due - now;
        if (delay < TimeSpan.Zero)
        {
            delay = TimeSpan.Zero;
        }

        _timer ??= _time.CreateTimer(static state => ((SessionStore)state!).OnTimer(), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _timer.Change(delay, Timeout.InfiniteTimeSpan);
    }

    private void OnTimer()
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await FlushAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (_options.BackgroundFailure is not null)
            {
                _options.BackgroundFailure(ex);
            }
        });
    }

    private async Task<SessionFlushResult> WriteLatestAsync(bool exiting, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            SessionSnapshot snapshot;
            long version;
            bool hotExit;
            HashSet<string>? protectedBuffers;
            lock (_gate)
            {
                if (_pending is null || _pendingVersion == _writtenVersion)
                {
                    return SessionFlushResult.NothingToWrite;
                }

                snapshot = _pending;
                version = _pendingVersion;
                hotExit = _hotExitEnabled;
                protectedBuffers = _protectedBuffers is null ? null : [.. _protectedBuffers];
                _firstPendingAt = null;
            }

            SessionFlushResult result = await Task.Run(
                () => Write(snapshot, hotExit, exiting, protectedBuffers),
                CancellationToken.None).ConfigureAwait(false);

            lock (_gate)
            {
                if (result.Succeeded && version > _writtenVersion)
                {
                    _writtenVersion = version;
                }
            }

            WriteCompleted?.Invoke(this, result);
            return result;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    // ---- writing ----

    private SessionFlushResult Write(SessionSnapshot snapshot, bool hotExit, bool exiting, HashSet<string>? protectedBuffers, bool cleanup = true)
    {
        var diagnostics = new List<SessionDiagnostic>();
        var unprotected = new List<string>();
        var references = new Dictionary<string, HotExitReference>(StringComparer.Ordinal);
        var counters = new WriteCounters();

        var windows = new List<SessionWindow>(snapshot.Windows.Count);
        foreach (WindowSnapshot window in snapshot.Windows)
        {
            var tabs = new List<SessionTab>(window.Tabs.Count);
            int active = 0;
            for (int i = 0; i < window.Tabs.Count; i++)
            {
                TabSnapshot tab = window.Tabs[i];
                SessionTab? persisted = PersistTab(tab, hotExit, exiting, references, unprotected, diagnostics, counters);
                if (persisted is null)
                {
                    continue;
                }

                if (i <= window.ActiveTabIndex)
                {
                    active = tabs.Count;
                }

                tabs.Add(persisted);
            }

            windows.Add(new SessionWindow(
                window.Placement is { Bounds.IsValid: true } placement ? placement : null,
                tabs,
                SessionJson.ClampIndex(active, tabs.Count)));
        }

        _options.StepHook?.Invoke(SessionWriteStep.BeforeSessionCommit);

        var model = new SessionModel(
            SessionModel.CurrentSchemaVersion,
            _time.GetUtcNow(),
            hotExit,
            windows,
            SessionJson.ClampIndex(snapshot.ActiveWindowIndex, windows.Count));
        try
        {
            Directory.CreateDirectory(_stateDirectory);
            AtomicFile.WriteAllBytes(_sessionFile, SessionJson.Write(model));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.SessionWriteFailed, $"The session could not be saved: {ex.Message}"));
            return new SessionFlushResult(false, false, unprotected, counters.Written, counters.Reused, 0, diagnostics);
        }

        _lastReferences = references;
        _options.StepHook?.Invoke(SessionWriteStep.BeforeCleanup);

        var keep = new HashSet<string>(references.Values.Select(r => r.FileName), StringComparer.OrdinalIgnoreCase);
        if (protectedBuffers is not null)
        {
            keep.UnionWith(protectedBuffers);
        }

        int deleted = cleanup ? DeleteUnreferenced(keep, diagnostics) : 0; // the crash path never deletes (ADR 0800)
        return new SessionFlushResult(true, true, unprotected, counters.Written, counters.Reused, deleted, diagnostics);
    }

    private SessionTab? PersistTab(
        TabSnapshot tab,
        bool hotExit,
        bool exiting,
        Dictionary<string, HotExitReference> references,
        List<string> unprotected,
        List<SessionDiagnostic> diagnostics,
        WriteCounters counters)
    {
        string? path = tab.Path is { } p && Path.IsPathFullyQualified(p) ? p : null;
        HotExitReference? buffer = null;
        if (tab.IsDirty)
        {
            if (hotExit)
            {
                buffer = WriteBuffer(tab, references, diagnostics, counters);
            }

            if (buffer is null)
            {
                unprotected.Add(tab.TabId);

                // An older buffer of a still-dirty tab is better than none after a crash; on exit it is dropped (ADR 0082).
                if (!exiting && _lastReferences.TryGetValue(tab.TabId, out HotExitReference? previous))
                {
                    buffer = previous;
                }
            }
        }

        if (buffer is not null)
        {
            references[tab.TabId] = buffer;
        }

        if (path is null && buffer is null)
        {
            // An empty untitled tab, or unsaved text that could not be protected: nothing to restore.
            return null;
        }

        return new SessionTab(tab.TabId)
        {
            Path = path,
            UntitledNumber = path is null ? tab.UntitledNumber : null,
            ViewMode = tab.ViewMode,
            ViewState = BoundViewState(tab, diagnostics),
            Disk = tab.Document.Disk,
            Buffer = buffer,
        };
    }

    private HotExitReference? WriteBuffer(
        TabSnapshot tab,
        Dictionary<string, HotExitReference> references,
        List<SessionDiagnostic> diagnostics,
        WriteCounters counters)
    {
        TextDocument document = tab.Document;
        if (HotExitBufferFormat.EstimateMinimumBytes(document) > _options.MaxBufferBytes)
        {
            diagnostics.Add(TooLarge(tab.TabId));
            return null;
        }

        try
        {
            if (_bufferCache.TryGetValue(document, out CachedBuffer? cached)
                && string.Equals(cached.TabId, tab.TabId, StringComparison.Ordinal)
                && File.Exists(BufferPath(cached.Reference.FileName)))
            {
                if (!WithinTotal(cached.Reference, tab.TabId, references, diagnostics))
                {
                    return null;
                }

                counters.Reused++;
                _options.StepHook?.Invoke(SessionWriteStep.BufferWritten);
                return cached.Reference;
            }

            byte[] bytes = HotExitBufferFormat.Serialize(document, tab.TabId);
            if (bytes.Length > _options.MaxBufferBytes)
            {
                diagnostics.Add(TooLarge(tab.TabId));
                return null;
            }

            string sha = ContentHash.Compute(bytes);
            var reference = new HotExitReference(sha + HotExitBufferFormat.Extension, sha, bytes.Length);
            if (!WithinTotal(reference, tab.TabId, references, diagnostics))
            {
                return null;
            }

            string target = BufferPath(reference.FileName);
            if (ExistingFileMatches(target, reference))
            {
                counters.Reused++;
            }
            else
            {
                Directory.CreateDirectory(_bufferDirectory);
                AtomicFile.WriteAllBytes(target, bytes);
                counters.Written++;
            }

            _bufferCache.AddOrUpdate(document, new CachedBuffer(tab.TabId, reference));
            _options.StepHook?.Invoke(SessionWriteStep.BufferWritten);
            return reference;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.BufferWriteFailed, $"Unsaved changes could not be kept for hot exit: {ex.Message}", tab.TabId));
            return null;
        }
    }

    private bool WithinTotal(HotExitReference candidate, string tabId, Dictionary<string, HotExitReference> references, List<SessionDiagnostic> diagnostics)
    {
        long total = references.Values
            .DistinctBy(r => r.FileName, StringComparer.OrdinalIgnoreCase)
            .Where(r => !string.Equals(r.FileName, candidate.FileName, StringComparison.OrdinalIgnoreCase))
            .Sum(r => r.Length);
        if (total + candidate.Length <= _options.MaxTotalBufferBytes)
        {
            return true;
        }

        diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.TotalBufferLimit,
            $"Hot exit already holds {total} bytes of unsaved text; this tab's changes are not protected.", tabId));
        return false;
    }

    private static SessionDiagnostic TooLarge(string tabId) => new(
        SessionDiagnosticCode.BufferTooLarge, "The unsaved text is larger than the hot-exit limit; it is not protected.", tabId);

    private static bool ExistingFileMatches(string path, HotExitReference reference)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length != reference.Length)
            {
                return false;
            }

            // Content-addressed, but a damaged file with the right name must not be trusted: hash it.
            return string.Equals(ContentHash.Compute(SharedFile.ReadAllBytes(path)), reference.Sha256, StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private TabViewState BoundViewState(TabSnapshot tab, List<SessionDiagnostic> diagnostics)
    {
        TabViewState state = tab.ViewState ?? TabViewState.Empty;
        var blobs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> pair in state.Blobs.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (pair.Value is null || pair.Value.Length > _options.MaxViewStateBlobChars || blobs.Count >= _options.MaxViewStateBlobs)
            {
                diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.ViewStateDropped,
                    $"View state '{pair.Key}' was over the size or count limit and was not saved.", tab.TabId));
                continue;
            }

            blobs[pair.Key] = pair.Value;
        }

        return state with
        {
            CaretLine = state.CaretLine is > 0 ? state.CaretLine : null,
            CaretColumn = state.CaretColumn is > 0 ? state.CaretColumn : null,
            FirstVisibleLine = state.FirstVisibleLine is > 0 ? state.FirstVisibleLine : null,
            Blobs = blobs,
        };
    }

    private int DeleteUnreferenced(HashSet<string> keep, List<SessionDiagnostic> diagnostics)
    {
        string[] files;
        try
        {
            if (!Directory.Exists(_bufferDirectory))
            {
                return 0;
            }

            files = Directory.GetFiles(_bufferDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.CleanupFailed, $"The hot-exit folder could not be listed: {ex.Message}"));
            return 0;
        }

        int deleted = 0;
        foreach (string file in files)
        {
            string name = Path.GetFileName(file);

            // Only our own files: buffers, and temp files left by an interrupted AtomicFile write (only this store
            // writes here, and it holds the write gate, so no temp file is in use).
            bool ours = HotExitBufferFormat.IsBufferFileName(name)
                || (name.EndsWith(TempSuffix, StringComparison.OrdinalIgnoreCase)
                    && HotExitBufferFormat.IsBufferFileName(name[..Math.Min(name.Length, 64 + HotExitBufferFormat.Extension.Length)]));
            if (!ours || keep.Contains(name))
            {
                continue;
            }

            if (AtomicFile.TryDelete(file))
            {
                deleted++;
            }
            else
            {
                diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.CleanupFailed, $"An unused hot-exit file could not be deleted: {name}"));
            }
        }

        return deleted;
    }

    private string BufferPath(string fileName) => Path.Combine(_bufferDirectory, fileName);

    // ---- restoring ----

    private SessionRestoreResult Restore(CancellationToken cancellationToken)
    {
        var diagnostics = new List<SessionDiagnostic>();
        SessionModel? model = ReadSessionFile(diagnostics, out DateTime? sessionWrittenAt);
        cancellationToken.ThrowIfCancellationRequested();

        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lastReferences = new Dictionary<string, HotExitReference>(StringComparer.Ordinal);
        var windows = new List<WindowRestore>();
        if (model is not null)
        {
            foreach (SessionWindow window in model.Windows)
            {
                var tabs = new List<TabRestore>(window.Tabs.Count);
                foreach (SessionTab tab in window.Tabs)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (tab.Buffer is { } buffer)
                    {
                        referenced.Add(buffer.FileName);
                    }

                    TabRestoreOutcome outcome = RestoreTab(tab, diagnostics, cancellationToken);
                    if (outcome is TabRestoreOutcome.DirtyRestored && tab.Buffer is not null)
                    {
                        lastReferences[tab.TabId] = tab.Buffer;
                    }

                    tabs.Add(new TabRestore(tab, outcome));
                }

                windows.Add(new WindowRestore(window.Placement, tabs, window.ActiveTabIndex));
            }
        }

        List<RecoveredBuffer> recovered = FindRecoverableBuffers(
            model is null ? null : sessionWrittenAt, referenced, out HashSet<string> existing, diagnostics, cancellationToken);

        lock (_gate)
        {
            _protectedBuffers = existing;
        }

        _lastReferences = lastReferences;
        return new SessionRestoreResult(model, windows, model?.ActiveWindowIndex ?? 0, recovered, diagnostics);
    }

    private SessionModel? ReadSessionFile(List<SessionDiagnostic> diagnostics, out DateTime? sessionWrittenAt)
    {
        sessionWrittenAt = null;
        byte[] bytes;
        try
        {
            var info = new FileInfo(_sessionFile);
            if (!info.Exists)
            {
                return null;
            }

            sessionWrittenAt = info.LastWriteTimeUtc;
            if (info.Length > _options.MaxSessionFileBytes)
            {
                diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.CorruptSessionFile,
                    $"The session file is {info.Length} bytes, over the {_options.MaxSessionFileBytes} byte limit; it was ignored."));
                return null;
            }

            bytes = SharedFile.ReadAllBytes(_sessionFile);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.UnreadableSessionFile, $"The session file could not be read: {ex.Message}"));
            return null;
        }

        return SessionJson.Read(bytes, diagnostics);
    }

    private TabRestoreOutcome RestoreTab(SessionTab tab, List<SessionDiagnostic> diagnostics, CancellationToken cancellationToken)
    {
        if (tab.Buffer is { } reference)
        {
            if (!TryLoadBuffer(reference, out string tabId, out TextDocument? document, out SessionDiagnosticCode code, out string reason))
            {
                diagnostics.Add(new SessionDiagnostic(code, $"The unsaved changes of a tab could not be restored: {reason}", tab.TabId));
                return new TabRestoreOutcome.BufferUnavailable(tab.Path, reason);
            }

            if (!string.Equals(tabId, tab.TabId, StringComparison.Ordinal))
            {
                // Content-addressed files cannot be swapped by accident; this is a hand-edited or damaged session.
                const string mismatch = "the buffer file belongs to a different tab";
                diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.BufferCorrupt, $"The unsaved changes of a tab could not be restored: {mismatch}", tab.TabId));
                return new TabRestoreOutcome.BufferUnavailable(tab.Path, mismatch);
            }

            DiskState? original = document!.Disk;
            DiskChange change = original is null ? DiskChange.NotApplicable : ProbeDisk(original, cancellationToken);
            return new TabRestoreOutcome.DirtyRestored(document, original, change);
        }

        string path = tab.Path!;
        bool exists;
        try
        {
            exists = File.Exists(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            exists = true; // Unknown: let the normal open report the real error.
        }

        return exists ? new TabRestoreOutcome.Clean(path) : new TabRestoreOutcome.Missing(path);
    }

    private bool TryLoadBuffer(
        HotExitReference reference,
        out string tabId,
        out TextDocument? document,
        out SessionDiagnosticCode code,
        out string reason)
    {
        tabId = string.Empty;
        document = null;
        code = SessionDiagnosticCode.BufferCorrupt;
        if (!HotExitBufferFormat.IsBufferFileName(reference.FileName)
            || !string.Equals(reference.FileName[..64], reference.Sha256, StringComparison.Ordinal))
        {
            reason = "the buffer reference is malformed";
            return false;
        }

        byte[] bytes;
        try
        {
            string path = BufferPath(reference.FileName);
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                code = SessionDiagnosticCode.BufferMissing;
                reason = "the buffer file is missing";
                return false;
            }

            if (info.Length != reference.Length || info.Length > Math.Max(_options.MaxBufferBytes, reference.Length) || info.Length > Array.MaxLength)
            {
                reason = "the buffer file has the wrong size";
                return false;
            }

            bytes = SharedFile.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            code = SessionDiagnosticCode.BufferMissing;
            reason = "the buffer file is missing";
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            reason = "the buffer file could not be read: " + ex.Message;
            return false;
        }

        if (!string.Equals(ContentHash.Compute(bytes), reference.Sha256, StringComparison.Ordinal))
        {
            reason = "the buffer file failed its hash check";
            return false;
        }

        if (!HotExitBufferFormat.TryDeserialize(bytes, out tabId, out document, out string error))
        {
            reason = "the buffer file is damaged: " + error;
            return false;
        }

        reason = string.Empty;
        return true;
    }

    private static DiskChange ProbeDisk(DiskState original, CancellationToken cancellationToken)
    {
        try
        {
            var info = new FileInfo(original.Path);
            if (!info.Exists)
            {
                return DiskChange.Missing;
            }

            if (info.Length != original.Length)
            {
                return DiskChange.Changed;
            }

            // Read whole and closed before hashing: the file is open only for the read (ADR 0375). Its size equals a document
            // that was open, so holding it in memory for the hash is fine.
            cancellationToken.ThrowIfCancellationRequested();
            string hash = ContentHash.Compute(SharedFile.ReadAllBytes(original.Path));
            return string.Equals(hash, original.Sha256, StringComparison.Ordinal) ? DiskChange.Unchanged : DiskChange.Changed;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return DiskChange.Missing;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return DiskChange.Unknown;
        }
    }

    /// <param name="sessionWrittenAt">Last write time of a usable session file, or null when there is none (then every valid buffer is offered).</param>
    private List<RecoveredBuffer> FindRecoverableBuffers(
        DateTime? sessionWrittenAt,
        HashSet<string> referenced,
        out HashSet<string> existing,
        List<SessionDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var recovered = new List<RecoveredBuffer>();
        string[] files;
        try
        {
            files = Directory.Exists(_bufferDirectory) ? Directory.GetFiles(_bufferDirectory, "*" + HotExitBufferFormat.Extension) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.CleanupFailed, $"The hot-exit folder could not be listed: {ex.Message}"));
            return recovered;
        }

        foreach (string file in files.Order(StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string name = Path.GetFileName(file);
            if (!HotExitBufferFormat.IsBufferFileName(name))
            {
                continue;
            }

            existing.Add(name);
            if (referenced.Contains(name))
            {
                continue;
            }

            DateTime writtenAt;
            long length;
            try
            {
                var info = new FileInfo(file);
                writtenAt = info.LastWriteTimeUtc;
                length = info.Length;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            // With a usable session, older unreferenced buffers are leftovers of an interrupted cleanup: the session
            // already holds newer text for those tabs. Only buffers written after it can hold work it missed. Both
            // times come from the file system, so they share a clock and a granularity; a tie is offered (ADR 0080).
            if (sessionWrittenAt is { } sessionTime && writtenAt < sessionTime)
            {
                continue;
            }

            var reference = new HotExitReference(name, name[..64], length);
            if (TryLoadBuffer(reference, out string tabId, out TextDocument? document, out SessionDiagnosticCode code, out string reason))
            {
                recovered.Add(new RecoveredBuffer(name, tabId, document!, writtenAt));
            }
            else
            {
                diagnostics.Add(new SessionDiagnostic(code, $"An unreferenced hot-exit buffer could not be read: {reason}"));
            }
        }

        return recovered;
    }

    private sealed record CachedBuffer(string TabId, HotExitReference Reference);

    private sealed class WriteCounters
    {
        public int Written { get; set; }

        public int Reused { get; set; }
    }
}
