using Folio.Core.Logging;
using Folio.Core.Paths;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Core.Latex;

/// <summary>Why a build was asked for.</summary>
public enum LatexBuildTrigger
{
    /// <summary>The document was opened: build now.</summary>
    Opened = 0,

    /// <summary>The user ran Build: build now.</summary>
    Manual,

    /// <summary>The document was saved: build after the debounce.</summary>
    Saved,

    /// <summary>A file the document reads changed on disk (an agent's edit, an included file, a .bib): build after the debounce.</summary>
    DependencyChanged,
}

/// <summary>Timing for <see cref="LatexBuildService"/> (ADR 0202).</summary>
public sealed record LatexBuildOptions
{
    /// <summary>A save or change starts a build after this quiet time; each further change restarts it.</summary>
    public TimeSpan Debounce { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>Changes that never stop (an agent writing continuously) still build at least this often.</summary>
    public TimeSpan MaxDelay { get; init; } = TimeSpan.FromSeconds(3);
}

/// <summary>The LaTeX builds of open documents (SPEC 5.5): one per root document, shared by every document that compiles it.</summary>
public interface ILatexBuildService : IAsyncDisposable
{
    /// <summary>
    /// Starts tracking the build of <paramref name="texPath"/>'s root document (found with <see cref="LatexSources.ResolveRoot"/>)
    /// and watching the files it reads. Nothing is compiled until <see cref="ILatexBuild.RequestBuild"/> is called or a
    /// dependency changes. Dispose the handle when the document closes. Reads and hashes the document's files (up to hundreds), so
    /// call it off the UI thread; the members of the returned handle never read a file on the caller's thread.
    /// </summary>
    ILatexBuild Open(string texPath);
}

/// <summary>One open document's view of its root document's builds. Events are raised on thread-pool threads.</summary>
public interface ILatexBuild : IDisposable
{
    /// <summary>The .tex file this handle was opened for.</summary>
    string SourcePath { get; }

    /// <summary>The root document compiled for it.</summary>
    LatexRoot Root { get; }

    /// <summary>The latest finished (not cancelled) compile of the root, or null before the first.</summary>
    LatexCompileResult? LastResult { get; }

    /// <summary>True while a compile of the root runs.</summary>
    bool IsBuilding { get; }

    /// <summary>Progress of the running compile.</summary>
    event EventHandler<LatexCompileProgress>? Progress;

    /// <summary>A compile finished (succeeded, failed, timed out or could not run). Cancelled compiles are not reported: a newer one follows.</summary>
    event EventHandler<LatexCompileResult>? Completed;

    /// <summary>
    /// Asks for a build. <see cref="LatexBuildTrigger.Opened"/> and <see cref="LatexBuildTrigger.Manual"/> start one now; the others
    /// after <see cref="LatexBuildOptions.Debounce"/>. Either way a compile already running is stale and is cancelled (its process
    /// tree killed). <see cref="LatexBuildTrigger.Saved"/> also re-detects the root when that build starts, on a pool thread, so an
    /// edited <c>% !TEX root</c> comment applies.
    /// </summary>
    void RequestBuild(LatexBuildTrigger trigger);
}

/// <summary>
/// Compile on demand and on change (SPEC 5.5, ADR 0202): debounced, latest wins (a new request cancels the running compile
/// and kills its process tree), one compile per root at a time, and the root plus every <c>\input</c>, <c>\include</c> and
/// <c>.bib</c> it reads watched for changes.
/// </summary>
public sealed class LatexBuildService : ILatexBuildService
{
    private readonly ILatexCompiler _compiler;
    private readonly ILatexDependencyWatcher _watcher;
    private readonly LatexBuildOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger _log;
    private readonly Dictionary<string, RootBuild> _roots = new(PathIdentity.Comparer);
    private readonly object _gate = new();
    private readonly bool _ownsWatcher;
    private bool _disposed;

    /// <param name="compiler">Runs one compile.</param>
    /// <param name="watcher">Watches dependencies; null creates a <see cref="FileChangeMonitorDependencyWatcher"/> that this service owns.</param>
    /// <param name="options">Timing; null for the defaults.</param>
    /// <param name="timeProvider">Clock and timers; null for the system clock.</param>
    /// <param name="loggerFactory">Logging; null for none.</param>
    public LatexBuildService(
        ILatexCompiler compiler,
        ILatexDependencyWatcher? watcher = null,
        LatexBuildOptions? options = null,
        TimeProvider? timeProvider = null,
        ILoggerFactory? loggerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(compiler);
        _compiler = compiler;
        _options = options ?? new LatexBuildOptions();
        _time = timeProvider ?? TimeProvider.System;
        _log = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<LatexBuildService>();
        _ownsWatcher = watcher is null;
        _watcher = watcher ?? new FileChangeMonitorDependencyWatcher(timeProvider: _time, log: _log);
    }

    /// <inheritdoc/>
    public ILatexBuild Open(string texPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(texPath);
        string source = Path.GetFullPath(texPath);
        var handle = new Handle(this, source);
        handle.Attach(LatexSources.ResolveRoot(source));
        return handle;
    }

    /// <summary>
    /// The root documents with at least one open handle now (a snapshot). The build-folder pruner keeps their folders however
    /// old they are (ADR 0829). Empty after disposal.
    /// </summary>
    public IReadOnlyList<string> OpenRootPaths()
    {
        lock (_gate)
        {
            return [.. _roots.Keys];
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        RootBuild[] roots;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            roots = [.. _roots.Values];
            _roots.Clear();
        }

        foreach (RootBuild root in roots)
        {
            await root.ShutdownAsync().ConfigureAwait(false);
        }

        if (_ownsWatcher)
        {
            await _watcher.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>The build of <paramref name="root"/>. The first handle also starts watching its files, outside the lock: that reads them all.</summary>
    private RootBuild Acquire(LatexRoot root, Handle handle)
    {
        RootBuild? build;
        bool created;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            created = !_roots.TryGetValue(root.RootPath, out build);
            if (created)
            {
                _roots[root.RootPath] = build = new RootBuild(this, root.RootPath);
            }

            build!.Handles.Add(handle);
        }

        if (created)
        {
            build.WatchDependencies(LatexSources.FindDependencies(root.RootPath), beforeAnyCompile: true);
        }

        return build;
    }

    private void Release(RootBuild build, Handle handle)
    {
        bool last;
        lock (_gate)
        {
            build.Handles.Remove(handle);
            last = build.Handles.Count == 0;
            if (last)
            {
                _roots.Remove(build.RootPath);
            }
        }

        if (last)
        {
            _ = build.ShutdownAsync();
        }
    }

    /// <summary>The build state of one root document, shared by the handles opened for it.</summary>
    private sealed class RootBuild
    {
        private readonly LatexBuildService _owner;
        private readonly object _gate = new();
        private readonly object _watchGate = new(); // held while files are hashed; never taken on a caller's (UI) thread
        private bool _watchedOnce;                  // guarded by _watchGate
        private readonly ITimer _timer;
        private readonly Dictionary<string, IDisposable> _watches = new(PathIdentity.Comparer);
        private DateTimeOffset? _firstPendingRequest;
        private CancellationTokenSource? _current;
        private Task _chain = Task.CompletedTask;
        private bool _shutdown;

        public RootBuild(LatexBuildService owner, string rootPath)
        {
            _owner = owner;
            RootPath = rootPath;
            _timer = owner._time.CreateTimer(static s => ((RootBuild)s!).OnDue(), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }

        public string RootPath { get; }

        /// <summary>Guarded by the service's gate.</summary>
        public List<Handle> Handles { get; } = [];

        public LatexCompileResult? LastResult { get; private set; }

        public bool IsBuilding { get; private set; }

        public void Request(LatexBuildTrigger trigger)
        {
            lock (_gate)
            {
                if (_shutdown)
                {
                    return;
                }

                // Whatever is running now compiles content that is already stale.
                _current?.Cancel();
                DateTimeOffset now = _owner._time.GetUtcNow();
                TimeSpan delay;
                if (trigger is LatexBuildTrigger.Opened or LatexBuildTrigger.Manual)
                {
                    delay = TimeSpan.Zero;
                }
                else
                {
                    _firstPendingRequest ??= now;
                    DateTimeOffset due = now + _owner._options.Debounce;
                    DateTimeOffset cap = _firstPendingRequest.Value + _owner._options.MaxDelay;
                    delay = (due < cap ? due : cap) - now;
                }

                if (delay <= TimeSpan.Zero)
                {
                    _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                    StartLocked();
                }
                else
                {
                    _timer.Change(delay, Timeout.InfiniteTimeSpan);
                }
            }
        }

        /// <summary>
        /// Watches exactly <paramref name="paths"/> and the root. Starting a watch hashes the file, so that happens outside
        /// <see cref="_gate"/>, which <see cref="Request"/> takes on the UI thread. Pool threads only.
        /// </summary>
        /// <param name="paths">The files the document reads.</param>
        /// <param name="beforeAnyCompile">The scan made when the root was opened: ignored once a compile reported its files.</param>
        public void WatchDependencies(IEnumerable<string> paths, bool beforeAnyCompile = false)
        {
            var wanted = new HashSet<string>(paths, PathIdentity.Comparer) { RootPath };
            lock (_watchGate)
            {
                if (beforeAnyCompile && _watchedOnce)
                {
                    return;
                }

                _watchedOnce = true;
                List<string> missing;
                lock (_gate)
                {
                    if (_shutdown)
                    {
                        return;
                    }

                    foreach (string gone in _watches.Keys.Where(k => !wanted.Contains(k)).ToList())
                    {
                        _watches[gone].Dispose();
                        _watches.Remove(gone);
                    }

                    missing = [.. wanted.Where(p => !_watches.ContainsKey(p))];
                }

                foreach (string path in missing)
                {
                    IDisposable watch = _owner._watcher.Watch(path, () => Request(LatexBuildTrigger.DependencyChanged));
                    lock (_gate)
                    {
                        if (!_shutdown)
                        {
                            _watches[path] = watch;
                            continue;
                        }
                    }

                    watch.Dispose(); // closed meanwhile
                    return;
                }
            }
        }

        public async Task ShutdownAsync()
        {
            Task chain;
            lock (_gate)
            {
                if (_shutdown)
                {
                    return;
                }

                _shutdown = true;
                _current?.Cancel();
                _timer.Dispose();
                foreach (IDisposable watch in _watches.Values)
                {
                    watch.Dispose();
                }

                _watches.Clear();
                chain = _chain;
            }

            try
            {
                await chain.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _owner._log.LogDebug(ex, "LaTeX build shut down with an error");
            }
        }

        private void OnDue()
        {
            lock (_gate)
            {
                if (_shutdown)
                {
                    return;
                }

                StartLocked();
            }
        }

        /// <summary>Starts a compile after the current one (already cancelled) has finished. Caller holds <see cref="_gate"/>.</summary>
        private void StartLocked()
        {
            _firstPendingRequest = null;
            _current?.Cancel();
            var cts = new CancellationTokenSource();
            _current = cts;
            Task previous = _chain;
            _chain = Task.Run(() => RunAfterAsync(previous, cts));
        }

        private async Task RunAfterAsync(Task previous, CancellationTokenSource cts)
        {
            try
            {
                await previous.ConfigureAwait(false); // the stale compile was cancelled; wait until its process is gone
            }
            catch (Exception)
            {
                // Reported by its own run.
            }

            try
            {
                if (cts.IsCancellationRequested)
                {
                    return;
                }

                // A saved document may name another root now. Its handle then moves to that root's build and starts it.
                foreach (Handle handle in SnapshotHandles())
                {
                    handle.RecheckRoot();
                }

                if (cts.IsCancellationRequested)
                {
                    return;
                }

                IsBuilding = true;
                var progress = new HandlerProgress(this);
                LatexCompileResult result;
                try
                {
                    result = await _owner._compiler.CompileAsync(RootPath, progress, cts.Token).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _owner._log.LogError(ex, "LaTeX compile threw for {Root}", LogPrivacy.HashPath(RootPath));
                    result = new LatexCompileResult(LatexCompileStatus.Failed, RootPath, _owner._compiler.BuildDirectoryFor(RootPath), null, null,
                        $"The LaTeX build failed unexpectedly: {ex.Message}", [], null, [], [RootPath], null, 0,
                        new LatexCompileTimings(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero));
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                if (result.Status == LatexCompileStatus.Cancelled || cts.IsCancellationRequested)
                {
                    return;
                }

                WatchDependencies(result.Dependencies);
                LastResult = result;
                foreach (Handle handle in SnapshotHandles())
                {
                    handle.RaiseCompleted(result);
                }
            }
            finally
            {
                lock (_gate)
                {
                    if (ReferenceEquals(_current, cts))
                    {
                        _current = null;
                        IsBuilding = false;
                    }
                }

                cts.Dispose();
            }
        }

        public void RaiseProgress(LatexCompileProgress value)
        {
            foreach (Handle handle in SnapshotHandles())
            {
                handle.RaiseProgress(value);
            }
        }

        private Handle[] SnapshotHandles()
        {
            lock (_owner._gate)
            {
                return [.. Handles];
            }
        }

        private sealed class HandlerProgress(RootBuild build) : IProgress<LatexCompileProgress>
        {
            public void Report(LatexCompileProgress value) => build.RaiseProgress(value);
        }
    }

    private sealed class Handle(LatexBuildService owner, string sourcePath) : ILatexBuild
    {
        private readonly object _gate = new();
        private RootBuild? _build;
        private bool _disposed;
        private int _recheckRoot;

        public string SourcePath { get; } = sourcePath;

        public LatexRoot Root { get; private set; } = new(sourcePath, LatexRootSource.Fallback);

        public LatexCompileResult? LastResult => _build?.LastResult;

        public bool IsBuilding => _build?.IsBuilding ?? false;

        public event EventHandler<LatexCompileProgress>? Progress;

        public event EventHandler<LatexCompileResult>? Completed;

        /// <summary>Joins the build of <paramref name="root"/> and leaves the one before; null when the handle was disposed meanwhile. Reads files.</summary>
        public RootBuild? Attach(LatexRoot root)
        {
            RootBuild build = owner.Acquire(root, this);
            RootBuild? leave;
            bool joined;
            lock (_gate)
            {
                joined = !_disposed;
                leave = joined ? _build : build;
                if (joined)
                {
                    Root = root;
                    _build = build;
                }
            }

            if (leave is not null)
            {
                owner.Release(leave, this);
            }

            return joined ? build : null;
        }

        /// <summary>
        /// After a save: finds the root again and, when it is another one, moves there and builds it. Called by the build that is about
        /// to start, on a pool thread, one at a time per build.
        /// </summary>
        public void RecheckRoot()
        {
            if (Interlocked.Exchange(ref _recheckRoot, 0) == 0)
            {
                return;
            }

            try
            {
                LatexRoot root = LatexSources.ResolveRoot(SourcePath);
                lock (_gate)
                {
                    if (_disposed)
                    {
                        return;
                    }

                    if (string.Equals(root.RootPath, Root.RootPath, PathIdentity.Comparison))
                    {
                        Root = root;
                        return;
                    }
                }

                Attach(root)?.Request(LatexBuildTrigger.Opened);
            }
            catch (ObjectDisposedException)
            {
                // The service is closing.
            }
        }

        public void RequestBuild(LatexBuildTrigger trigger)
        {
            RootBuild? build;
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                if (trigger == LatexBuildTrigger.Saved)
                {
                    Volatile.Write(ref _recheckRoot, 1);
                }

                build = _build;
            }

            build?.Request(trigger);
        }

        public void RaiseProgress(LatexCompileProgress value) => Progress?.Invoke(this, value);

        public void RaiseCompleted(LatexCompileResult value) => Completed?.Invoke(this, value);

        public void Dispose()
        {
            RootBuild? build;
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                build = _build;
                _build = null;
            }

            if (build is not null)
            {
                owner.Release(build, this);
            }
        }
    }
}
