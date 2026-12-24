using Folio.Core.Paths;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using static Folio.Core.Watching.WatchLane;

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
/// <b>Threading.</b> All public members are thread-safe and never block on I/O: a command goes to the queue of the place its path is
/// on (<see cref="PathPolicy.PlaceOf"/>), whose <see cref="WatchLane"/> owns the state of the files there and makes every file
/// system call on one thread of its own (ADR 0858). <see cref="Events"/> delivers the events of a file, and of all files of one
/// place, in the order they were confirmed; events of different places may come in any order. Read them on any thread (one
/// reader). Commands take effect in order, shortly after the call returns.
/// </para>
/// <para>
/// <b>A place that does not answer</b> (an unreachable share) holds up only its own files. After
/// <see cref="FileChangeMonitorOptions.PlaceSilentAfter"/> a <see cref="FilesWatchingChanged"/> says that they are not watched, and
/// another one when they are again.
/// </para>
/// <para>
/// <b>Failures</b> (folio-yzu.4, ADR 0340 amendment). An unexpected exception stays with its path or folder
/// (<see cref="ChangeMonitorEngine"/>). One that ends a pass anyway is logged; the monitor then rebuilds its engine with every watch
/// and looks at everything again, after a pause that doubles per failure in a row
/// (<see cref="FileChangeMonitorOptions.InitialRestartDelay"/>). After
/// <see cref="FileChangeMonitorOptions.RestartsBeforeReporting"/> failures in a row a <see cref="WatchingStateChanged"/> says that
/// nothing is watched; the restarts go on, and another one says when they worked. Each place fails and restarts by itself.
/// </para>
/// <para>
/// <b>Disposal.</b> <see cref="DisposeAsync"/> stops the lanes, disposes every watcher and timer, completes
/// <see cref="Events"/> and discards events not yet read: nothing is delivered after it returns. A file system call that does not
/// return cannot be cancelled: after <see cref="FileChangeMonitorOptions.StopTimeout"/> it is left behind, its result is dropped,
/// and its lane cleans up after itself when it does return.
/// </para>
/// </remarks>
public sealed class FileChangeMonitor : IFileChangeSource, IFolderChangeSource, IWatchLaneOwner, IAsyncDisposable, IDisposable
{
    private readonly Channel<ChangeEvent> _events = Channel.CreateUnbounded<ChangeEvent>();
    private readonly TimeProvider _time;
    private readonly SelfSaveSuppressor _selfSaves;
    private readonly FileChangeMonitorOptions _options;
    private readonly IFileSystemAccess _fileSystem;
    private readonly IDirectoryWatcherFactory _watchers;
    private readonly ILogger _log;
    private readonly CancellationTokenSource _stop = new();
    private readonly CancellationToken _stopped; // readable after _stop is disposed
    private readonly Dictionary<string, WatchLane> _lanes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _lanesGate = new();
    private readonly Dictionary<string, TaskCompletionSource> _childrenListed = new(PathIdentity.Comparer);
    private readonly Dictionary<string, TaskCompletionSource> _treesListed = new(PathIdentity.Comparer);
    private readonly Lock _listedGate = new();
    private int _failingLanes; // under _lanesGate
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
        _stopped = _stop.Token;
        _selfSaves = new SelfSaveSuppressor(_time, Complete);
    }

    FileChangeMonitorOptions IWatchLaneOwner.Options => _options;

    TimeProvider IWatchLaneOwner.Time => _time;

    IFileSystemAccess IWatchLaneOwner.FileSystem => _fileSystem;

    IDirectoryWatcherFactory IWatchLaneOwner.Watchers => _watchers;

    SelfSaveSuppressor IWatchLaneOwner.SelfSaves => _selfSaves;

    ILogger IWatchLaneOwner.Log => _log;

    CancellationToken IWatchLaneOwner.Stopped => _stopped;

    Action? IWatchLaneOwner.PassStarting => PassStarting;

    /// <summary>Runs at the start of every pass of every lane; what it throws ends the pass like a bug would (tests).</summary>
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
        return Watch(new AddInput(WatchKind.File, key, key, [], KnownSha256: knownSha256));
    }

    /// <summary>
    /// Watches a folder tree until the returned handle is disposed (workspace, M5). Reports created, changed (size or time),
    /// deleted and renamed entries; see <see cref="FolderEntryChange"/>. Content is not hashed.
    /// </summary>
    /// <param name="root">The folder.</param>
    /// <param name="exclude">Optional filter on full paths; an excluded folder is not descended into. Runs on the thread of the folder's lane.</param>
    public IDisposable WatchFolder(string root, Func<string, bool>? exclude = null)
    {
        string key = PathPolicy.Normalize(root);
        return Watch(new AddInput(WatchKind.Tree, key, key, [], Exclude: exclude));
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
        return Watch(new AddInput(WatchKind.Children, key, key, []));
    }

    /// <summary>
    /// A task that completes when the children-only watch of <paramref name="folder"/> (<see cref="WatchFolderChildren"/>) has taken
    /// its first listing, its baseline (folio-r78): a file changed after that is reported, one changed before it is part of the
    /// baseline. Completes at once when the watch is already baselined; before the watch exists it stays pending until the watch
    /// has been added and listed, and while the folder is there but cannot be listed. It is cancelled when the last handle of the watch is disposed before the listing, and when the
    /// monitor is disposed. Observation only: it adds no listing and no I/O.
    /// </summary>
    /// <param name="folder">The folder.</param>
    public Task WhenFolderChildrenListed(string folder) => WhenListed(_childrenListed, folder);

    /// <summary>
    /// <see cref="WhenFolderChildrenListed"/> for the tree watch of <paramref name="root"/> (<see cref="WatchFolder"/>): completes when it
    /// has listed the folder and what is below it for the first time (folio-o942).
    /// </summary>
    /// <param name="root">The folder.</param>
    public Task WhenFolderListed(string root) => WhenListed(_treesListed, root);

    private Task WhenListed(Dictionary<string, TaskCompletionSource> listed, string folder)
    {
        string key = PathPolicy.Normalize(folder);
        lock (_listedGate)
        {
            return Volatile.Read(ref _disposed) != 0 ? Task.FromCanceled(new CancellationToken(canceled: true)) : SourceOf(listed, key).Task;
        }
    }

    // Under _listedGate.
    private static TaskCompletionSource SourceOf(Dictionary<string, TaskCompletionSource> listed, string key)
    {
        if (!listed.TryGetValue(key, out TaskCompletionSource? source))
        {
            listed[key] = source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        return source;
    }

    void IWatchLaneOwner.OnFolderBaselined(string key, bool recursive)
    {
        TaskCompletionSource source;
        lock (_listedGate)
        {
            source = SourceOf(recursive ? _treesListed : _childrenListed, key);
        }

        source.TrySetResult();
    }

    void IWatchLaneOwner.OnFolderReleased(string key, bool recursive)
    {
        TaskCompletionSource? source;
        lock (_listedGate)
        {
            if (!(recursive ? _treesListed : _childrenListed).Remove(key, out source))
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
            pending = [.. _childrenListed.Values, .. _treesListed.Values];
            _childrenListed.Clear();
            _treesListed.Clear();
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
        string key = PathPolicy.Normalize(path);
        ExistingLane(key)?.Post(new SetKnownInput(key, sha256));
    }

    /// <summary>Re-checks every watched file and rescans every watched folder (for example after the machine resumes).</summary>
    public void RescanAll()
    {
        foreach (WatchLane lane in Lanes())
        {
            lane.Post(RescanInput.Instance);
        }
    }

    /// <inheritdoc/>
    public SelfSaveRegistration Register(string path, string sha256) => _selfSaves.Register(path, sha256);

    /// <summary>
    /// Completes when every command posted before the call has been processed, by every lane or only by the one of
    /// <paramref name="path"/>'s place (tests).
    /// </summary>
    internal async Task FlushAsync(string? path = null)
    {
        if (path is not null)
        {
            await (ExistingLane(path)?.FlushAsync() ?? Task.CompletedTask).ConfigureAwait(false);
            return;
        }

        await Task.WhenAll(Lanes().Select(lane => lane.FlushAsync())).ConfigureAwait(false);
        await Task.WhenAll(Lanes().Select(lane => lane.FlushAsync())).ConfigureAwait(false); // what one lane passed on to another
    }

    /// <summary>Number of live directory watchers (tests).</summary>
    internal async Task<int> CountWatchersAsync() =>
        (await Task.WhenAll(Lanes().Select(lane => lane.CountWatchersAsync())).ConfigureAwait(false)).Sum();

    /// <summary>Completes when every lane's thread has ended, those left behind by <see cref="DisposeAsync"/> included (tests).</summary>
    internal Task WhenLeftBehindEnded() => Task.WhenAll(Lanes().Select(lane => lane.Completion));

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        WatchLane[] lanes = Lanes(); // none is added from here on
        Task ended = Task.WhenAll(lanes.Select(lane => lane.Completion));
        Task enough = Task.Delay(_options.StopTimeout, _time, CancellationToken.None);
        foreach (WatchLane lane in lanes)
        {
            lane.Close();
        }

        await _stop.CancelAsync().ConfigureAwait(false);
        _events.Writer.TryComplete(); // nothing a lane still finds is delivered
        await Task.WhenAny(ended, enough).ConfigureAwait(false);
        if (ended.IsCompleted)
        {
            _stop.Dispose();
        }
        else
        {
            _log.LogWarning("Stopped watching without waiting for {Count} drives or shares that do not answer", lanes.Count(lane => !lane.Completion.IsCompleted));
        }

        CancelListedWaiters();
        while (_events.Reader.TryRead(out _))
        {
        }
    }

    /// <summary>
    /// Prefer <see cref="DisposeAsync"/>; this waits for the lanes to stop (normally a few milliseconds, at most about
    /// <see cref="FileChangeMonitorOptions.StopTimeout"/>).
    /// </summary>
    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    private Subscription Watch(AddInput add)
    {
        WatchLane? lane = LaneFor(PathPolicy.PlaceOf(add.Path));
        lane?.Post(add);
        return new Subscription(lane, new RemoveInput(add.Kind, add.Path));
    }

    private WatchLane[] Lanes()
    {
        lock (_lanesGate)
        {
            return [.. _lanes.Values];
        }
    }

    private WatchLane? ExistingLane(string path)
    {
        lock (_lanesGate)
        {
            return _lanes.GetValueOrDefault(PathPolicy.PlaceOf(path));
        }
    }

    WatchLane? IWatchLaneOwner.LaneFor(string place) => LaneFor(place);

    // A lane stays until the monitor is disposed, also when nothing is watched there any more: a share that is given up and opened
    // again while a call on it still waits must not get a second thread.
    private WatchLane? LaneFor(string place)
    {
        lock (_lanesGate)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return null;
            }

            if (!_lanes.TryGetValue(place, out WatchLane? lane))
            {
                _lanes[place] = lane = new WatchLane(this, place);
            }

            return lane;
        }
    }

    void IWatchLaneOwner.Emit(ChangeEvent change) => _events.Writer.TryWrite(change);

    void IWatchLaneOwner.Complete(SelfSaveCompletion completion) => Complete(completion);

    private void Complete(SelfSaveCompletion completion)
    {
        if (ExistingLane(completion.Key) is { } lane)
        {
            lane.Post(new CompletionInput(completion));
        }
        else
        {
            _selfSaves.Acknowledge(completion.Key, completion.Id); // nothing is watched there
        }
    }

    void IWatchLaneOwner.OnLaneFailing(bool failing, string? error)
    {
        lock (_lanesGate)
        {
            _failingLanes += failing ? 1 : -1;
            if (_failingLanes == (failing ? 1 : 0)) // the first one to fail, or the last one to work again
            {
                _events.Writer.TryWrite(new WatchingStateChanged(_time.GetUtcNow(), IsWatching: !failing, error));
            }
        }
    }

    void IWatchLaneOwner.OnLaneEnded(Exception failure)
    {
        // The reader learns that the monitor cannot go on. The other lanes have nobody left to tell anything.
        _events.Writer.TryComplete(failure);
        foreach (WatchLane lane in Lanes())
        {
            lane.Close();
        }
    }

    private sealed class Subscription(WatchLane? lane, RemoveInput remove) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                lane?.Post(remove);
            }
        }
    }
}
