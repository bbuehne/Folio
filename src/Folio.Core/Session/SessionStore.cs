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
/// <b>Crash safety</b> (ADR 0080, amended by ADR 0800 for folio-8gx.12). A write:
/// <list type="number">
/// <item>puts every new buffer on disk under its <i>pending</i> name (<c>&lt;sha&gt;.pending</c>, written atomically and
/// flushed with <see cref="AtomicFile"/>; an existing file is never rewritten in place);</item>
/// <item>atomically replaces session.json, which references each buffer by its final name, SHA-256 and length;</item>
/// <item>renames each pending file to its final name <c>&lt;sha&gt;.fhx</c>;</item>
/// <item>deletes buffer and pending files no longer referenced.</item>
/// </list>
/// A crash before step 2 leaves the previous session and every buffer it references intact. A crash after it leaves
/// the new session, each of whose buffers exists under its final or its pending name; restore reads (and renames) the
/// pending one, checked against the hash in the reference. So a final <c>.fhx</c> file is never newer than the session
/// on disk, and restore needs no clock to decide which text is the newest.
/// </para>
/// <para>
/// <b>Failed writes</b> (ADR 0855). A write that could not put a dirty tab's buffer or session.json on disk does not count as
/// written: it is tried again after <see cref="SessionStoreOptions.RetryDelay"/>, doubling up to
/// <see cref="SessionStoreOptions.MaxRetryDelay"/>, until it works. <see cref="SessionFlushResult.AtRiskTabIds"/> and
/// <see cref="SessionFlushResult.ConsecutiveFailures"/> let the shell tell the user.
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
    private int _failures;
    private ITimer? _timer;
    private bool _exited;
    private bool _disposed;

    // Buffer files that existed at restore: never deleted before CompleteRestore. Guarded by _gate.
    private HashSet<string>? _protectedBuffers;

    // 1 while a crash flush runs (FlushForCrash is never re-entrant).
    private int _crashFlushing;

    // Buffers a restore could not load. Only touched under _writeGate.
    private readonly UnreadableBufferStore _unreadable;

    // Time this restore may still spend waiting for blocked files. Only touched under _writeGate.
    private TimeSpan _restoreWaitLeft;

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
        _unreadable = new UnreadableBufferStore(paths.UnreadableBuffersDirectory, _time);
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
    /// Until <see cref="CompleteRestore"/> is called no buffer file that exists now is deleted. A file another program holds for a
    /// moment is waited for (<see cref="RestoreWaits"/>); a buffer that still cannot be loaded is moved to
    /// <see cref="AppPaths.UnreadableBuffersDirectory"/>, never deleted (ADR 0855).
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
    /// written session does not reference may then be deleted: each was restored as a tab, or belongs to no session. Those that
    /// could not be loaded were moved away by <see cref="RestoreAsync"/>, or are held where they are until they can be.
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

    /// <summary>Writes the latest snapshot now if it has not been written completely. Runs the work on the thread pool.</summary>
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
                            if (IsComplete(result) && version > _writtenVersion)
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

        SetTimerLocked(delay);
    }

    private void SetTimerLocked(TimeSpan delay)
    {
        _timer ??= _time.CreateTimer(static state => ((SessionStore)state!).OnTimer(), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _timer.Change(delay, Timeout.InfiniteTimeSpan);
    }

    /// <summary>True when everything that belongs on disk is there. Tabs hot exit does not cover do not count: trying again cannot help them.</summary>
    private static bool IsComplete(SessionFlushResult result) => result.Succeeded && result.AtRiskTabIds.Count == 0;

    /// <summary>
    /// Records what a normal write of <paramref name="version"/> achieved; an incomplete one is scheduled again (unless a newer
    /// update already scheduled the next write, or the store has exited). Returns the result with the number of failures in a row.
    /// </summary>
    private SessionFlushResult NoteWriteLocked(SessionFlushResult result, long version)
    {
        if (IsComplete(result))
        {
            _failures = 0;
            _writtenVersion = Math.Max(_writtenVersion, version);
            return result;
        }

        _failures++;
        if (!_exited && !_disposed && _pendingVersion == version)
        {
            double factor = Math.Pow(2, Math.Min(_failures - 1, 16));
            TimeSpan delay = _options.RetryDelay * factor;
            SetTimerLocked(delay < _options.MaxRetryDelay ? delay : _options.MaxRetryDelay);
        }

        return result with { ConsecutiveFailures = _failures };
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
                result = NoteWriteLocked(result, version);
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

        // Buffers this write left under their pending name; each is moved to its final name after the session commit.
        var pending = new List<string>();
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
                SessionTab? persisted = PersistTab(tab, hotExit, exiting, references, unprotected, diagnostics, counters, pending);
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
                SessionJson.ClampIndex(active, tabs.Count))
            {
                // ADR 0525 addendum: stored as the shell gave it; a relative or empty value is not stored (restore could not use it).
                WorkspaceRoot = window.WorkspaceRoot is { Length: > 0 } root && Path.IsPathFullyQualified(root) ? root : null,
            });
        }

        Step(SessionWriteStep.BeforeSessionCommit);

        var model = new SessionModel(
            SessionModel.CurrentSchemaVersion,
            _time.GetUtcNow(),
            hotExit,
            windows,
            SessionJson.ClampIndex(snapshot.ActiveWindowIndex, windows.Count))
        {
            BuffersCommittedAfterSession = true,
        };
        try
        {
            Directory.CreateDirectory(_stateDirectory);
            byte[] json = SessionJson.Write(model);
            AtomicFile.WriteAllBytes(_sessionFile, json); // retries a replace another process briefly blocks (AtomicFile.RetryTransient)
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.SessionWriteFailed, $"The session could not be saved: {ex.Message}"));
            return new SessionFlushResult(false, false, unprotected, counters.Written, counters.Reused, 0, diagnostics)
            {
                // A buffer without a session that names it is not offered at the next start.
                AtRiskTabIds = hotExit ? [.. snapshot.Windows.SelectMany(w => w.Tabs).Where(t => t.IsDirty).Select(t => t.TabId)] : [],
            };
        }

        _lastReferences = references;
        Step(SessionWriteStep.SessionCommitted);

        // The session that references them is on disk: give the new buffers their final names. A crash before or during
        // this loop leaves pending files that restore reads (and promotes) in place of the missing final names.
        foreach (string name in pending)
        {
            Promote(name, diagnostics);
            Step(SessionWriteStep.BufferPromoted);
        }

        Step(SessionWriteStep.BeforeCleanup);

        // A referenced buffer whose promotion failed lives on as its pending file: keep both names.
        var keep = new HashSet<string>(
            references.Values.SelectMany(r => new[] { r.FileName, HotExitBufferFormat.PendingName(r.FileName) }),
            PathIdentity.Comparer);
        if (protectedBuffers is not null)
        {
            keep.UnionWith(protectedBuffers);
        }

        int deleted = cleanup ? DeleteUnreferenced(keep, diagnostics) : 0; // the crash path never deletes (ADR 0800)
        return new SessionFlushResult(true, true, unprotected, counters.Written, counters.Reused, deleted, diagnostics)
        {
            AtRiskTabIds = [.. diagnostics.Where(d => d is { Code: SessionDiagnosticCode.BufferWriteFailed, TabId: not null }).Select(d => d.TabId!)],
        };
    }

    private SessionTab? PersistTab(
        TabSnapshot tab,
        bool hotExit,
        bool exiting,
        Dictionary<string, HotExitReference> references,
        List<string> unprotected,
        List<SessionDiagnostic> diagnostics,
        WriteCounters counters,
        List<string> pending)
    {
        string? path = tab.Path is { } p && Path.IsPathFullyQualified(p) ? p : null;
        HotExitReference? buffer = null;
        if (tab.IsDirty)
        {
            if (hotExit)
            {
                buffer = WriteBuffer(tab, references, diagnostics, counters, pending);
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
            Color = BoundColor(tab.Color),
            WatchMode = tab.WatchMode is { } watch && Enum.IsDefined(watch) ? watch : null,
            HtmlScriptsOverride = tab.HtmlScriptsOverride,
            UndidOutsideChange = tab.UndidOutsideChange,
            Disk = tab.Document.Disk,
            Buffer = buffer,
        };
    }

    private HotExitReference? WriteBuffer(
        TabSnapshot tab,
        Dictionary<string, HotExitReference> references,
        List<SessionDiagnostic> diagnostics,
        WriteCounters counters,
        List<string> pending)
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
                && string.Equals(cached.TabId, tab.TabId, StringComparison.Ordinal))
            {
                bool final = File.Exists(BufferPath(cached.Reference.FileName));
                bool stillPending = !final && File.Exists(BufferPath(HotExitBufferFormat.PendingName(cached.Reference.FileName)));
                if (final || stillPending)
                {
                    if (!WithinTotal(cached.Reference, tab.TabId, references, diagnostics))
                    {
                        return null;
                    }

                    if (stillPending)
                    {
                        pending.Add(cached.Reference.FileName); // an earlier promotion failed: retry it after this commit
                    }

                    counters.Reused++;
                    Step(SessionWriteStep.BufferWritten);
                    return cached.Reference;
                }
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

            // A new buffer is written under its pending name only: it gets its final name after the session that
            // references it is on disk (ADR 0800 amendment), so a final .fhx file is never newer than the session.
            string target = BufferPath(reference.FileName);
            string pendingPath = BufferPath(HotExitBufferFormat.PendingName(reference.FileName));
            if (ExistingFileMatches(target, reference))
            {
                counters.Reused++;
            }
            else if (ExistingFileMatches(pendingPath, reference))
            {
                counters.Reused++;
                pending.Add(reference.FileName);
            }
            else
            {
                Directory.CreateDirectory(_bufferDirectory);
                AtomicFile.WriteAllBytes(pendingPath, bytes);
                counters.Written++;
                pending.Add(reference.FileName);
            }

            _bufferCache.AddOrUpdate(document, new CachedBuffer(tab.TabId, reference));
            Step(SessionWriteStep.BufferWritten);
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
            .DistinctBy(r => r.FileName, PathIdentity.Comparer)
            .Where(r => !string.Equals(r.FileName, candidate.FileName, PathIdentity.Comparison))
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

    /// <summary>One step of a write: the test pause and hook (both off in normal use).</summary>
    private void Step(SessionWriteStep step)
    {
        if (_options.TestStepPause is { } pause && pause > TimeSpan.Zero)
        {
            Thread.Sleep(pause);
        }

        _options.StepHook?.Invoke(step);
    }

    /// <summary>
    /// Moves the pending file of <paramref name="fileName"/> to its final name (an atomic rename in the same folder). A
    /// failure leaves the pending file, which the session still covers: restore reads it, the next write retries.
    /// </summary>
    private void Promote(string fileName, List<SessionDiagnostic> diagnostics)
    {
        string pendingPath = BufferPath(HotExitBufferFormat.PendingName(fileName));
        try
        {
            if (File.Exists(pendingPath))
            {
                // Overwrite only replaces a file with the same content-addressed name (identical or damaged); the
                // pending file was hash-checked or just written from the hashed bytes.
                AtomicFile.RetryTransient(() => File.Move(pendingPath, BufferPath(fileName), overwrite: true));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.BufferWriteFailed,
                $"A hot-exit buffer could not be moved to its final name; it is kept as a pending file, which restore reads: {ex.Message}"));
        }
    }

    /// <summary>A tab color id is a short word (ADR 0823); anything else is not written.</summary>
    private static string? BoundColor(string? color) => color is { Length: > 0 and <= 32 } ? color : null;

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

            // Only our own files: buffers, pending buffers, and temp files left by an interrupted AtomicFile write (only
            // this store writes here, and it holds the write gate, so no temp file is in use). An unreferenced pending
            // file holds text that no committed session describes (a crash before the commit): it was never part of a
            // session, exactly like text typed after the last write, and is removed like any leftover.
            if (!IsOwnFile(name) || keep.Contains(name))
            {
                continue;
            }

            if (_unreadable.IsHeld(name))
            {
                _unreadable.Keep(file); // could not be read or moved at the restore (ADR 0855): never deleted, moved when possible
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

    private static bool IsOwnFile(string name)
    {
        if (HotExitBufferFormat.IsBufferFileName(name) || HotExitBufferFormat.IsPendingFileName(name))
        {
            return true;
        }

        if (!name.EndsWith(TempSuffix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // AtomicFile temp names: "<target>.<32 hex>.tmp".
        const int GuidSuffix = 1 + 32 + 4;
        string? stem = name.Length > GuidSuffix && name[^GuidSuffix] == '.' ? name[..^GuidSuffix] : null;
        return HotExitBufferFormat.IsBufferFileName(stem)
            || HotExitBufferFormat.IsPendingFileName(stem)
            || HotExitBufferFormat.IsBufferFileName(name[..Math.Min(name.Length, 64 + HotExitBufferFormat.Extension.Length)]);
    }

    private string BufferPath(string fileName) => Path.Combine(_bufferDirectory, fileName);

    // ---- restoring ----

    /// <summary>The pauses between attempts to read a file another program holds (about 0.75 s for one file).</summary>
    private static readonly TimeSpan[] RestoreWaits =
        [TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(400)];

    /// <summary>The longest one restore waits for blocked files in all: many blocked buffers must not hold up the start.</summary>
    private static readonly TimeSpan MaxRestoreWait = TimeSpan.FromSeconds(3);

    /// <summary>Reads a whole file, waiting a little when another program (antivirus, backup, indexer) holds it.</summary>
    private byte[] ReadPatiently(string path, CancellationToken cancellationToken)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return SharedFile.ReadAllBytes(path);
            }
            catch (Exception ex) when (AtomicFile.IsTransientHold(ex) && attempt < RestoreWaits.Length && _restoreWaitLeft >= RestoreWaits[attempt])
            {
                _restoreWaitLeft -= RestoreWaits[attempt];
                _options.RestoreWaitHook?.Invoke(RestoreWaits[attempt]);
                cancellationToken.WaitHandle.WaitOne(RestoreWaits[attempt]);
                cancellationToken.ThrowIfCancellationRequested();
            }
        }
    }

    /// <summary>
    /// Moves the files of a buffer that could not be loaded out of the reach of the cleanup. Returns where the buffer is now, or null
    /// when there is no file.
    /// </summary>
    private string? KeepUnread(string? fileName)
    {
        if (!HotExitBufferFormat.IsBufferFileName(fileName))
        {
            return null; // a malformed reference may name anything: never touch it
        }

        string? kept = null;
        foreach (string name in new[] { HotExitBufferFormat.PendingName(fileName!), fileName! })
        {
            if (File.Exists(BufferPath(name)))
            {
                kept = _unreadable.Keep(BufferPath(name));
            }
        }

        return kept;
    }

    private SessionRestoreResult Restore(CancellationToken cancellationToken)
    {
        _restoreWaitLeft = MaxRestoreWait;
        var diagnostics = new List<SessionDiagnostic>();
        SessionModel? model = ReadSessionFile(diagnostics, out DateTime? sessionWrittenAt, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var referenced = new HashSet<string>(PathIdentity.Comparer);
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

                windows.Add(new WindowRestore(window.Placement, tabs, window.ActiveTabIndex)
                {
                    WorkspaceRoot = window.WorkspaceRoot,
                    WorkspaceMissing = window.WorkspaceRoot is { } root && !Directory.Exists(root),
                });
            }
        }

        var lostBuffers = new List<string>();
        List<RecoveredBuffer> recovered = FindRecoverableBuffers(
            model is null ? null : sessionWrittenAt,
            model?.BuffersCommittedAfterSession ?? false,
            referenced,
            out HashSet<string> existing,
            lostBuffers,
            diagnostics,
            cancellationToken);

        lock (_gate)
        {
            _protectedBuffers = existing;
        }

        _lastReferences = lastReferences;
        return new SessionRestoreResult(model, windows, model?.ActiveWindowIndex ?? 0, recovered, diagnostics) { UnreadableBuffers = lostBuffers };
    }

    private SessionModel? ReadSessionFile(List<SessionDiagnostic> diagnostics, out DateTime? sessionWrittenAt, CancellationToken cancellationToken)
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

            bytes = ReadPatiently(_sessionFile, cancellationToken);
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
            if (!TryLoadBuffer(reference, allowPending: true, cancellationToken, out string tabId, out TextDocument? document, out SessionDiagnosticCode code, out string reason))
            {
                string? keptAt = KeepUnread(reference.FileName);
                diagnostics.Add(new SessionDiagnostic(
                    code, $"The unsaved changes of a tab could not be restored: {reason}" + (keptAt is null ? "" : $"; the buffer is kept at {keptAt}"), tab.TabId));
                return new TabRestoreOutcome.BufferUnavailable(tab.Path, reason) { KeptAt = keptAt };
            }

            if (!string.Equals(tabId, tab.TabId, StringComparison.Ordinal))
            {
                // Content-addressed files cannot be swapped by accident; this is a hand-edited or damaged session.
                const string mismatch = "the buffer file belongs to a different tab";
                diagnostics.Add(new SessionDiagnostic(SessionDiagnosticCode.BufferCorrupt, $"The unsaved changes of a tab could not be restored: {mismatch}", tab.TabId));
                return new TabRestoreOutcome.BufferUnavailable(tab.Path, mismatch) { KeptAt = KeepUnread(reference.FileName) };
            }

            DiskState? original = document!.Disk;
            DiskChange change = original is null ? DiskChange.NotApplicable : ProbeDisk(original, cancellationToken);

            // The file already holds exactly this text (typically: the user saved, then Folio died before the session
            // that marks the tab clean was written). Nothing is unsaved; restoring it as unsaved would only bring back
            // a stale baseline and a false "changed on disk" notice (ADR 0800 amendment, folio-8gx.12).
            if (change is DiskChange.Changed && FileHoldsExactly(original!.Path, document, cancellationToken))
            {
                return new TabRestoreOutcome.Clean(original.Path);
            }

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

    /// <param name="allowPending">
    /// When the final file is missing, read the buffer's pending file instead and move it to its final name: the session
    /// was committed but Folio died before the pending file was renamed (ADR 0800 amendment). Only for buffers a session
    /// references; the hash in the reference proves the pending file is the very buffer the session meant.
    /// </param>
    private bool TryLoadBuffer(
        HotExitReference reference,
        bool allowPending,
        CancellationToken cancellationToken,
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
        bool fromPending = false;
        try
        {
            string path = BufferPath(reference.FileName);
            var info = new FileInfo(path);
            if (!info.Exists && allowPending)
            {
                var pendingInfo = new FileInfo(BufferPath(HotExitBufferFormat.PendingName(reference.FileName)));
                if (pendingInfo.Exists)
                {
                    info = pendingInfo;
                    path = pendingInfo.FullName;
                    fromPending = true;
                }
            }

            // An earlier restore could not load it and Folio ended before the next session was written: it may load now (ADR 0855).
            if (!info.Exists && allowPending && _unreadable.Find(reference.Sha256) is { } kept)
            {
                info = new FileInfo(kept);
                path = kept;
                fromPending = false;
            }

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

            bytes = ReadPatiently(path, cancellationToken);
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
            reason = error.StartsWith(HotExitBufferFormat.NewerVersionError, StringComparison.Ordinal) ? error : "the buffer file is damaged: " + error;
            return false;
        }

        if (fromPending)
        {
            // Finish the interrupted commit. A failure is harmless: the pending file stays protected until
            // CompleteRestore, and the next write writes or promotes the buffer again.
            try
            {
                File.Move(BufferPath(HotExitBufferFormat.PendingName(reference.FileName)), BufferPath(reference.FileName), overwrite: false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        reason = string.Empty;
        return true;
    }

    /// <summary>
    /// True when the file at <paramref name="path"/> has exactly the bytes <paramref name="document"/> would be saved as.
    /// False when it cannot tell (read-only document, unencodable text, unreadable file).
    /// </summary>
    private static bool FileHoldsExactly(string path, TextDocument document, CancellationToken cancellationToken)
    {
        if (document.IsReadOnly)
        {
            return false;
        }

        try
        {
            EncodedDocument encoded = DocumentCodec.Encode(document);
            var info = new FileInfo(path);
            if (!info.Exists || info.Length != encoded.Bytes.Length)
            {
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();
            return string.Equals(ContentHash.Compute(SharedFile.ReadAllBytes(path)), encoded.Sha256, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DocumentEncodingException or InvalidOperationException)
        {
            return false;
        }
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
    /// <param name="buffersCommittedAfterSession">
    /// The usable session was written by a build that gives buffers their final name only after the session commit: no
    /// unreferenced buffer can be newer than it, so none is offered (no clock comparison, no tie to guess about).
    /// </param>
    /// <param name="existing">Every buffer and pending buffer file found: none is deleted before CompleteRestore.</param>
    private List<RecoveredBuffer> FindRecoverableBuffers(
        DateTime? sessionWrittenAt,
        bool buffersCommittedAfterSession,
        HashSet<string> referenced,
        out HashSet<string> existing,
        List<string> lostBuffers,
        List<SessionDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        existing = new HashSet<string>(PathIdentity.Comparer);
        var recovered = new List<RecoveredBuffer>();
        string[] files;
        try
        {
            files = Directory.Exists(_bufferDirectory) ? Directory.GetFiles(_bufferDirectory) : [];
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
            if (HotExitBufferFormat.IsPendingFileName(name))
            {
                // Never offered: an unreferenced pending file is text no committed session describes. Protected all the
                // same until CompleteRestore, like every buffer found at startup.
                existing.Add(name);
                continue;
            }

            if (!HotExitBufferFormat.IsBufferFileName(name))
            {
                continue;
            }

            existing.Add(name);
            if (referenced.Contains(name) || (sessionWrittenAt is not null && buffersCommittedAfterSession))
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

            // Older builds only (buffers committed before the session): with a usable session, older unreferenced
            // buffers are leftovers of an interrupted cleanup, and only buffers written after it can hold work it
            // missed. Both times come from the file system, so they share a clock and a granularity; a tie is offered
            // (ADR 0080).
            if (sessionWrittenAt is { } sessionTime && writtenAt < sessionTime)
            {
                continue;
            }

            var reference = new HotExitReference(name, name[..64], length);
            if (TryLoadBuffer(reference, allowPending: false, cancellationToken, out string tabId, out TextDocument? document, out SessionDiagnosticCode code, out string reason))
            {
                recovered.Add(new RecoveredBuffer(name, tabId, document!, writtenAt));
            }
            else
            {
                string? keptAt = KeepUnread(name); // it may be the only copy of unsaved text (no usable session names it)
                diagnostics.Add(new SessionDiagnostic(code, $"An unreferenced hot-exit buffer could not be read: {reason}; it is kept at {keptAt}"));
                lostBuffers.Add(keptAt ?? file);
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
