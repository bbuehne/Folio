using Folio.Core.Paths;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Core.Watching;

/// <summary>
/// Watches files and folders for changes made by other programs (SPEC 5.4, ARCHITECTURE 4.4, ADR 0340 to 0342).
/// </summary>
/// <remarks>
/// <para>
/// <b>Mechanisms.</b> One <see cref="FileSystemWatcher"/> per watched directory, whose callbacks only enqueue; a per-path
/// coalescer (trailing debounce with a cap); a probe that reads the whole file with
/// <c>FileShare.ReadWrite | FileShare.Delete</c> (no handle kept), retries sharing violations with backoff and hashes the
/// bytes (SHA-256); an event only when the hash differs from the last known hash; a full re-check of a watcher's paths on
/// error or buffer overflow; a stat poll of every watched file plus a periodic hash sweep; network and WSL paths are poll-only.
/// </para>
/// <para>
/// <b>Self-saves.</b> Folio's save path calls <see cref="Register"/> before writing (<c>DocumentFile.WriteAsync</c> with
/// a registry does it). Content equal to a registered hash is not reported and becomes the known content (ADR 0341).
/// </para>
/// <para>
/// <b>Threading.</b> All public members are thread-safe and never block on I/O: commands are queued to a single processing
/// loop on the thread pool, which owns all state, reads files and writes events. <see cref="Events"/> delivers events in the
/// order they were confirmed, from that loop; read them on any thread (one reader). Commands take effect in order, shortly
/// after the call returns.
/// </para>
/// <para>
/// <b>Failures</b> (folio-yzu.4, ADR 0340 amendment). An unexpected exception stays with its path or folder
/// (<see cref="ChangeMonitorEngine"/>). One that ends a pass anyway is logged; the monitor then rebuilds its engine with every watch
/// and looks at everything again, after a pause that doubles per failure in a row
/// (<see cref="FileChangeMonitorOptions.InitialRestartDelay"/>). After
/// <see cref="FileChangeMonitorOptions.RestartsBeforeReporting"/> failures in a row a <see cref="WatchingStateChanged"/> says that
/// nothing is watched; the restarts go on, and another one says when they worked.
/// </para>
/// <para>
/// <b>Disposal.</b> <see cref="DisposeAsync"/> stops the loop, disposes every watcher and timer, completes
/// <see cref="Events"/> and discards events not yet read: nothing is delivered after it returns.
/// </para>
/// </remarks>
public sealed class FileChangeMonitor : IFileChangeSource, IFolderChangeSource, IDirectoryWatcherSink, IAsyncDisposable, IDisposable
{
    private readonly Channel<Input> _inputs = Channel.CreateUnbounded<Input>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Channel<ChangeEvent> _events = Channel.CreateUnbounded<ChangeEvent>(new UnboundedChannelOptions { SingleWriter = true });
    private readonly TimeProvider _time;
    private readonly SelfSaveSuppressor _selfSaves;
    private readonly FileChangeMonitorOptions _options;
    private readonly IFileSystemAccess _fileSystem;
    private readonly IDirectoryWatcherFactory _watchers;
    private readonly ILogger _log;
    private readonly ITimer _timer;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;
    private readonly Dictionary<string, TaskCompletionSource> _childrenListed = new(PathIdentity.Comparer);
    private readonly Lock _listedGate = new();
    private ChangeMonitorEngine _engine; // replaced on the loop after a failure
    private int _failures; // in a row; loop only
    private long _restartedAt; // loop only
    private bool _reportedStopped; // loop only
    private int _disposed;

    /// <summary>Creates a monitor of the real file system.</summary>
    /// <param name="options">Timing and limits; null for the defaults.</param>
    /// <param name="timeProvider">Clock and timers; null for <see cref="TimeProvider.System"/>.</param>
    /// <param name="log">Unexpected failures and restarts; null for none.</param>
    public FileChangeMonitor(FileChangeMonitorOptions? options = null, TimeProvider? timeProvider = null, ILogger? log = null)
        : this(options, timeProvider, PhysicalFileSystemAccess.Instance, FileSystemWatcherFactory.Instance, log)
    {
    }

    internal FileChangeMonitor(
        FileChangeMonitorOptions? options,
        TimeProvider? timeProvider,
        IFileSystemAccess fileSystem,
        IDirectoryWatcherFactory watchers,
        ILogger? log = null)
    {
        _fileSystem = fileSystem;
        _watchers = watchers;
        _log = log ?? NullLogger.Instance;
        options ??= new FileChangeMonitorOptions();
        options.Validate();
        _options = options;
        _time = timeProvider ?? TimeProvider.System;
        _selfSaves = new SelfSaveSuppressor(_time, completion => Post(new CompletionInput(completion)));
        _engine = CreateEngine();
        _timer = _time.CreateTimer(static state => ((FileChangeMonitor)state!).Post(TickInput.Instance), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _loop = Task.Run(RunAsync);
    }

    private ChangeMonitorEngine CreateEngine() =>
        new(_options, _time, _fileSystem, _watchers, this, _selfSaves, e => _events.Writer.TryWrite(e), _stop.Token, _log)
        {
            FolderBaselined = OnFolderBaselined,
            FolderReleased = OnFolderReleased,
        };

    /// <summary>Runs at the start of every pass of the processing loop; what it throws ends the pass like a bug would (tests).</summary>
    internal Action? PassStarting { get; set; }

    /// <summary>Confirmed changes, in order. Single reader. Completes on dispose (with an exception if the monitor could not go on at all).</summary>
    public ChannelReader<ChangeEvent> Events => _events.Reader;

    /// <summary>
    /// Watches a file until the returned handle is disposed. Watching the same path twice is reference-counted.
    /// </summary>
    /// <param name="path">The file. It need not exist; its appearance is then reported as <see cref="FileChangeKind.Reappeared"/>.</param>
    /// <param name="knownSha256">
    /// The hash of the content the caller already has (for a document: <c>DiskState.Sha256</c> from the load). Pass it, so a
    /// change between the load and this call is reported; without it the first probe silently takes the current content as known.
    /// </param>
    public IDisposable WatchFile(string path, string? knownSha256 = null)
    {
        string key = PathPolicy.Normalize(path);
        Post(new AddFileInput(key, knownSha256));
        return new Subscription(this, new RemoveFileInput(key));
    }

    /// <summary>
    /// Watches a folder tree until the returned handle is disposed (workspace, M5). Reports created, changed (size or time),
    /// deleted and renamed entries; see <see cref="FolderEntryChange"/>. Content is not hashed.
    /// </summary>
    /// <param name="root">The folder.</param>
    /// <param name="exclude">Optional filter on full paths; an excluded folder is not descended into. Runs on the processing loop.</param>
    public IDisposable WatchFolder(string root, Func<string, bool>? exclude = null)
    {
        string key = PathPolicy.Normalize(root);
        Post(new AddFolderInput(key, exclude, Recursive: true));
        return new Subscription(this, new RemoveFolderInput(key, Recursive: true));
    }

    /// <summary>
    /// Watches only the folder's direct children until the returned handle is disposed (folio-y2u.10, ADR 0523 addendum): one
    /// non-recursive watcher and a listing of that one folder, however big the tree below it is. For a folder the workspace
    /// watch skips (node_modules, .git) while the tree shows it expanded. Events carry <see cref="FolderEntryChange.ChildrenOnly"/>;
    /// a burst of more than <see cref="FileChangeMonitorOptions.MaxPendingChildChanges"/> names becomes one listing.
    /// </summary>
    /// <param name="folder">The folder.</param>
    public IDisposable WatchFolderChildren(string folder)
    {
        string key = PathPolicy.Normalize(folder);
        Post(new AddFolderInput(key, null, Recursive: false));
        return new Subscription(this, new RemoveFolderInput(key, Recursive: false));
    }

    /// <summary>
    /// A task that completes when the children-only watch of <paramref name="folder"/> (<see cref="WatchFolderChildren"/>) has taken
    /// its first listing, its baseline (folio-r78): a file changed after that is reported, one changed before it is part of the
    /// baseline. Completes at once when the watch is already baselined; before the watch exists it stays pending until the watch
    /// has been added and listed. It is cancelled when the last handle of the watch is disposed before the listing, and when the
    /// monitor is disposed. Observation only: it adds no listing and no I/O.
    /// </summary>
    /// <param name="folder">The folder.</param>
    public Task WhenFolderChildrenListed(string folder)
    {
        string key = PathPolicy.Normalize(folder);
        lock (_listedGate)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return Task.FromCanceled(new CancellationToken(canceled: true));
            }

            if (!_childrenListed.TryGetValue(key, out TaskCompletionSource? source))
            {
                _childrenListed[key] = source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            return source.Task;
        }
    }

    private void OnFolderBaselined(string key, bool recursive)
    {
        if (recursive)
        {
            return;
        }

        TaskCompletionSource? source;
        lock (_listedGate)
        {
            if (!_childrenListed.TryGetValue(key, out source))
            {
                _childrenListed[key] = source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        source.TrySetResult();
    }

    private void OnFolderReleased(string key, bool recursive)
    {
        if (recursive)
        {
            return;
        }

        TaskCompletionSource? source;
        lock (_listedGate)
        {
            if (!_childrenListed.Remove(key, out source))
            {
                return;
            }
        }

        source.TrySetCanceled(); // No-op when it already completed; a waiter of a watch that went away unlisted is released.
    }

    private void CancelListedWaiters()
    {
        TaskCompletionSource[] pending;
        lock (_listedGate)
        {
            pending = [.. _childrenListed.Values];
            _childrenListed.Clear();
        }

        foreach (TaskCompletionSource source in pending)
        {
            source.TrySetCanceled();
        }
    }

    /// <summary>
    /// Tells the monitor the caller now holds <paramref name="sha256"/> as the file's content (for example after reloading
    /// from bytes it read itself). The file is re-checked against it, and a difference is reported.
    /// </summary>
    public void SetKnownContent(string path, string sha256)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sha256);
        Post(new SetKnownInput(PathPolicy.Normalize(path), sha256));
    }

    /// <summary>Re-checks every watched file and rescans every watched folder (for example after the machine resumes).</summary>
    public void RescanAll() => Post(RescanInput.Instance);

    /// <inheritdoc/>
    public SelfSaveRegistration Register(string path, string sha256) => _selfSaves.Register(path, sha256);

    /// <summary>Completes when every command posted before the call has been processed (tests).</summary>
    internal Task FlushAsync()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_inputs.Writer.TryWrite(new FlushInput(done)))
        {
            done.TrySetCanceled();
        }

        return done.Task;
    }

    /// <summary>Number of live directory watchers, read on the processing loop (tests).</summary>
    internal async Task<int> CountWatchersAsync()
    {
        var done = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_inputs.Writer.TryWrite(new QueryInput(() => done.TrySetResult(_engine.ActiveWatcherCount))))
        {
            return 0;
        }

        return await done.Task.ConfigureAwait(false);
    }

    void IDirectoryWatcherSink.OnEvent(long watcherId, RawEvent rawEvent) => Post(new RawInput(watcherId, rawEvent));

    void IDirectoryWatcherSink.OnError(long watcherId, bool overflow, Exception error) => Post(new ErrorInput(watcherId, overflow));

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _inputs.Writer.TryComplete();
        await _stop.CancelAsync().ConfigureAwait(false);
        try
        {
            await _loop.ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Already delivered to the reader of Events; disposal itself must not throw.
        }

        CancelListedWaiters();
        _timer.Dispose();
        while (_events.Reader.TryRead(out _))
        {
        }

        _stop.Dispose();
    }

    /// <summary>Prefer <see cref="DisposeAsync"/>; this waits for the processing loop to stop (normally a few milliseconds).</summary>
    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    private void Post(Input input) => _inputs.Writer.TryWrite(input);

    private async Task RunAsync()
    {
        Exception? failure = null;
        bool rebuild = false;
        try
        {
            while (true)
            {
                TimeSpan pause;
                try
                {
                    if (rebuild)
                    {
                        Rebuild();
                        rebuild = false;
                    }

                    await ProcessAsync().ConfigureAwait(false);
                    return;
                }
                catch (Exception ex) when (!_stop.IsCancellationRequested)
                {
                    rebuild = true;
                    pause = OnFailed(ex);
                }

                await Task.Delay(pause, _time, _stop.Token).ConfigureAwait(false);
            }
        }
        catch (Exception) when (_stop.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            failure = ex; // Handling the failure failed: nothing left to try.
            _log.LogCritical(ex, "The change monitor stopped");
        }
        finally
        {
            _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _engine.Dispose();
            _events.Writer.TryComplete(failure);
            while (_inputs.Reader.TryRead(out Input? left))
            {
                if (left is FlushInput flush)
                {
                    flush.Done.TrySetCanceled();
                }
            }
        }
    }

    /// <summary>The loop failed: logs it, stops the watchers, says so when restarting does not help, and gives the pause before the next try.</summary>
    private TimeSpan OnFailed(Exception ex)
    {
        _failures++;
        double factor = Math.Pow(2, Math.Min(_failures - 1, 30));
        var pause = TimeSpan.FromTicks((long)Math.Min(_options.InitialRestartDelay.Ticks * factor, _options.MaxRestartDelay.Ticks));
        _log.LogError(ex, "Watching files for changes failed ({Failures} in a row); restarting in {Pause}", _failures, pause);
        _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _engine.StopWatchers(); // their notifications would only pile up; the restart looks at everything again
        if (_failures >= _options.RestartsBeforeReporting && !_reportedStopped)
        {
            _reportedStopped = true;
            _events.Writer.TryWrite(new WatchingStateChanged(_time.GetUtcNow(), IsWatching: false, ex.Message));
        }

        return pause;
    }

    private void Rebuild()
    {
        ChangeMonitorEngine fresh = CreateEngine();
        try
        {
            fresh.TakeOver(_engine);
        }
        catch
        {
            fresh.Dispose();
            throw;
        }

        _engine.Dispose();
        _engine = fresh;
        _restartedAt = _time.GetTimestamp();
        Post(TickInput.Instance); // look at everything now
    }

    /// <summary>After a pass that worked: the failures are over once the monitor has run long enough since the restart.</summary>
    private void NoteHealthy()
    {
        if (_failures == 0 || _time.GetElapsedTime(_restartedAt) < _options.RestartStableAfter)
        {
            return;
        }

        _failures = 0;
        _log.LogInformation("Watching files for changes works again");
        if (_reportedStopped)
        {
            _reportedStopped = false;
            _events.Writer.TryWrite(new WatchingStateChanged(_time.GetUtcNow(), IsWatching: true, null));
        }
    }

    private async Task ProcessAsync()
    {
        ChannelReader<Input> reader = _inputs.Reader;
        var flushes = new List<Action>();
        try
        {
            while (await reader.WaitToReadAsync(_stop.Token).ConfigureAwait(false))
            {
                PassStarting?.Invoke();
                while (reader.TryRead(out Input? input))
                {
                    switch (input)
                    {
                        case FlushInput flush:
                            flushes.Add(() => flush.Done.TrySetResult());
                            break;
                        case QueryInput query:
                            flushes.Add(query.Answer);
                            break;
                        default:
                            Handle(input);
                            break;
                    }
                }

                _engine.ProcessDue();
                NoteHealthy();
                Reschedule();
                foreach (Action flush in flushes)
                {
                    flush();
                }

                flushes.Clear();
            }
        }
        finally
        {
            foreach (Action flush in flushes)
            {
                flush();
            }
        }
    }

    private void Handle(Input input)
    {
        switch (input)
        {
            case RawInput raw:
                _engine.OnRawEvent(raw.WatcherId, raw.Event);
                break;
            case ErrorInput error:
                _engine.OnWatcherError(error.WatcherId, error.Overflow);
                break;
            case CompletionInput completion:
                _engine.OnSelfSaveCompleted(completion.Completion);
                break;
            case AddFileInput add:
                _engine.AddFile(add.Path, add.KnownSha256);
                break;
            case RemoveFileInput remove:
                _engine.RemoveFile(remove.Path);
                break;
            case AddFolderInput add:
                _engine.AddFolder(add.Root, add.Exclude, add.Recursive);
                break;
            case RemoveFolderInput remove:
                _engine.RemoveFolder(remove.Root, remove.Recursive);
                break;
            case SetKnownInput known:
                _engine.SetKnown(known.Path, known.Sha256);
                break;
            case RescanInput:
                _engine.RescanAll();
                break;
            case TickInput:
                break;
        }
    }

    private void Reschedule()
    {
        DateTimeOffset? next = _engine.NextDue;
        if (_failures > 0)
        {
            // Look in time to say that the failures are over, also when nothing else is due.
            DateTimeOffset stable = _time.GetUtcNow() + _options.RestartStableAfter - _time.GetElapsedTime(_restartedAt);
            next = next is null || stable < next ? stable : next;
        }

        if (next is null)
        {
            _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            return;
        }

        TimeSpan delay = next.Value - _time.GetUtcNow();
        if (delay <= TimeSpan.Zero)
        {
            _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            Post(TickInput.Instance);
            return;
        }

        _timer.Change(delay, Timeout.InfiniteTimeSpan);
    }

    private abstract record Input;

    private sealed record RawInput(long WatcherId, RawEvent Event) : Input;

    private sealed record ErrorInput(long WatcherId, bool Overflow) : Input;

    private sealed record CompletionInput(SelfSaveCompletion Completion) : Input;

    private sealed record AddFileInput(string Path, string? KnownSha256) : Input;

    private sealed record RemoveFileInput(string Path) : Input;

    private sealed record AddFolderInput(string Root, Func<string, bool>? Exclude, bool Recursive) : Input;

    private sealed record RemoveFolderInput(string Root, bool Recursive) : Input;

    private sealed record SetKnownInput(string Path, string Sha256) : Input;

    private sealed record FlushInput(TaskCompletionSource Done) : Input;

    private sealed record QueryInput(Action Answer) : Input;

    private sealed record RescanInput : Input
    {
        public static RescanInput Instance { get; } = new();
    }

    private sealed record TickInput : Input
    {
        public static TickInput Instance { get; } = new();
    }

    private sealed class Subscription(FileChangeMonitor owner, Input remove) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.Post(remove);
            }
        }
    }
}
