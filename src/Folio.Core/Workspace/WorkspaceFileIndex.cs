using System.Runtime.ExceptionServices;
using Folio.Core.Paths;

namespace Folio.Core.Workspace;

/// <summary>A file in the Quick Open index.</summary>
/// <param name="RelativePath">Path from the workspace root, '/'-separated (what is matched and shown).</param>
/// <param name="FullPath">Absolute path.</param>
public sealed record IndexedFile(string RelativePath, string FullPath);

/// <summary>
/// The list of files Quick Open searches (SPEC 5.7, ADR 0540): every file <see cref="WorkspaceFileEnumerator"/> returns for the
/// workspace root, so .gitignore, the skipped folders and folder links are handled in one place (ADR 0500). The list is built on
/// a thread-pool thread, can be cancelled, and is published as an immutable snapshot (<see cref="Files"/>); readers never see a
/// half-written list. While the first build runs, partial snapshots are published every <see cref="PartialBatch"/> files so the
/// first results appear early. <see cref="Invalidate"/> schedules a rebuild after changes: calls are coalesced (a quiet period
/// of <c>refreshDelay</c>, at most <c>maxRefreshWait</c> after the first call) and the old snapshot stays in use until the new
/// one is complete.
/// </summary>
/// <remarks>
/// <see cref="Changed"/> is raised on a thread-pool thread; view models marshal it. All members are thread-safe.
/// </remarks>
public sealed class WorkspaceFileIndex : IDisposable
{
    /// <summary>The first build publishes a partial snapshot after this many files, then after every further batch.</summary>
    public const int PartialBatch = 5000;

    private static readonly TimeSpan DefaultRefreshDelay = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan DefaultMaxRefreshWait = TimeSpan.FromSeconds(3);

    private readonly object _gate = new();
    private readonly WorkspaceFileEnumerator _enumerator;
    private WorkspaceEnumerationOptions _options;
    private readonly TimeSpan _refreshDelay;
    private readonly TimeSpan _maxRefreshWait;
    private readonly Timer _timer;
    private IReadOnlyList<IndexedFile> _files = [];
    private HashSet<string> _known = new(PathIdentity.Comparer);
    private CancellationTokenSource? _buildCts;
    private DateTime _firstInvalidationUtc;
    private bool _refreshPending;
    private bool _started;
    private bool _disposed;
    private int _generation;
    private bool _building;
    private bool _complete;
    private string? _error;
    private TaskCompletionSource _idle = Completed();

    /// <param name="root">The workspace folder.</param>
    /// <param name="enumerator">Null for the real file system (tests pass one over a counting file system).</param>
    /// <param name="options">Null for the defaults (ignore files honoured, node_modules/.git/bin/obj skipped).</param>
    /// <param name="refreshDelay">Quiet period before a rebuild after <see cref="Invalidate"/>; default 400 ms.</param>
    /// <param name="maxRefreshWait">A rebuild starts at the latest this long after the first of a burst of invalidations; default 3 s.</param>
    public WorkspaceFileIndex(
        string root,
        WorkspaceFileEnumerator? enumerator = null,
        WorkspaceEnumerationOptions? options = null,
        TimeSpan? refreshDelay = null,
        TimeSpan? maxRefreshWait = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        _enumerator = enumerator ?? new WorkspaceFileEnumerator();
        _options = options ?? new WorkspaceEnumerationOptions();
        _refreshDelay = refreshDelay ?? DefaultRefreshDelay;
        _maxRefreshWait = maxRefreshWait ?? DefaultMaxRefreshWait;
        _timer = new Timer(_ => OnTimer(), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>
    /// Replaces the folder names the index skips (the <c>search.excludedFolders</c> setting changed) and schedules a rebuild as
    /// <see cref="Invalidate"/> does, so the list follows after the refresh delay. Does nothing but remember the names before
    /// <see cref="Start"/>.
    /// </summary>
    public void SetExcludedDirectoryNames(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        lock (_gate)
        {
            _options = _options with { ExcludedDirectoryNames = names };
        }

        Invalidate();
    }

    /// <summary>Raised (on a thread-pool thread) when <see cref="Files"/>, <see cref="IsBuilding"/> or <see cref="Error"/> changed.</summary>
    public event EventHandler? Changed;

    /// <summary>The workspace folder (absolute, no trailing separator).</summary>
    public string Root { get; }

    /// <summary>The current snapshot, in enumeration order (folder by folder, names ordinal case-insensitive). Never mutated.</summary>
    public IReadOnlyList<IndexedFile> Files
    {
        get
        {
            lock (_gate)
            {
                return _files;
            }
        }
    }

    /// <summary>True while a build runs.</summary>
    public bool IsBuilding
    {
        get
        {
            lock (_gate)
            {
                return _building;
            }
        }
    }

    /// <summary>True once a build has finished at least once (the snapshot is then complete, not partial).</summary>
    public bool IsComplete
    {
        get
        {
            lock (_gate)
            {
                return _complete;
            }
        }
    }

    /// <summary>Why the last build failed (the root cannot be listed, or an unexpected error), or null.</summary>
    public string? Error
    {
        get
        {
            lock (_gate)
            {
                return _error;
            }
        }
    }

    /// <summary>Starts the first build, if none was started. Returns at once.</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _started)
            {
                return;
            }

            _started = true;
            StartBuildLocked();
        }
    }

    /// <summary>
    /// Tells the index that something changed under the root. A change that cannot affect the list is ignored (a content change
    /// to a file, or the deletion of a path that is not in the snapshot and is not a folder); anything else schedules a rebuild.
    /// Does nothing before <see cref="Start"/>: the first build reads the folder as it is then.
    /// </summary>
    /// <param name="path">Full path of the entry that changed, when known.</param>
    /// <param name="affectsList">False for a file content change that cannot add or remove a file; a change to an ignore file always affects the list, so pass true.</param>
    /// <param name="isDirectory">Whether the entry is a folder (folder changes always rebuild).</param>
    /// <param name="deleted">True for a deletion (skipped when the path is a file that was never indexed).</param>
    public void Invalidate(string? path = null, bool affectsList = true, bool isDirectory = false, bool deleted = false)
    {
        lock (_gate)
        {
            if (_disposed || !_started || !affectsList)
            {
                return;
            }

            if (deleted && !isDirectory && path is not null && !_known.Contains(path))
            {
                return; // an ignored or never-listed file went away: the list does not change
            }

            DateTime now = DateTime.UtcNow;
            if (!_refreshPending)
            {
                _refreshPending = true;
                _firstInvalidationUtc = now;
                SetBusyLocked();
            }

            TimeSpan wait = _firstInvalidationUtc + _maxRefreshWait - now;
            if (wait > _refreshDelay)
            {
                wait = _refreshDelay;
            }

            _timer.Change(wait < TimeSpan.Zero ? TimeSpan.Zero : wait, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Completes when no build runs, no rebuild is scheduled and <see cref="Changed"/> was delivered (tests and automation wait on it).</summary>
    public Task WhenIdleAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return _idle.Task.WaitAsync(cancellationToken);
        }
    }

    /// <summary>Cancels a running build and stops scheduling rebuilds.</summary>
    public void Dispose()
    {
        CancellationTokenSource? cts;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            cts = _buildCts;
            _buildCts = null;
            _refreshPending = false;
            _building = false;
            _idle.TrySetResult();
        }

        _timer.Dispose();
        cts?.Cancel();
    }

    private void OnTimer()
    {
        lock (_gate)
        {
            if (_disposed || !_refreshPending)
            {
                return;
            }

            _refreshPending = false;
            StartBuildLocked();
        }
    }

    private void StartBuildLocked()
    {
        _buildCts?.Cancel();
        var cts = new CancellationTokenSource();
        _buildCts = cts;
        int generation = ++_generation;
        _building = true;
        SetBusyLocked();
        _ = Task.Run(() => Build(generation, cts));
        RaiseChanged();
    }

    private WorkspaceEnumerationOptions OptionsNow()
    {
        lock (_gate)
        {
            return _options;
        }
    }

    private void Build(int generation, CancellationTokenSource cts)
    {
        CancellationToken ct = cts.Token;
        var list = new List<IndexedFile>();
        string? error = null;
        ExceptionDispatchInfo? subscriber = null;
        try
        {
            foreach (WorkspaceFile file in _enumerator.Enumerate(Root, OptionsNow(), null, ct))
            {
                list.Add(new IndexedFile(file.RelativePath, file.FullPath));
                if (list.Count % PartialBatch == 0 && !IsCompleteNow())
                {
                    Raise(Publish(generation, list, final: false, error: null));
                }
            }
        }
        catch (OperationCanceledException)
        {
            Raise(Finish(generation, cts));
            EndIfIdle(generation);
            return;
        }
        catch (Exception ex)
        {
            // An I/O or access error, or anything else: a build that ends without saying so would show as building for ever.
            error = ex.Message;
        }

        Raise(Publish(generation, list, final: true, error));
        Raise(Finish(generation, cts));
        EndIfIdle(generation);
        subscriber?.Throw();

        // A subscriber that fails must not end the build half way: its exception is thrown when the build is done.
        void Raise(bool changed)
        {
            try
            {
                if (changed)
                {
                    RaiseChanged();
                }
            }
            catch (Exception ex)
            {
                subscriber ??= ExceptionDispatchInfo.Capture(ex);
            }
        }
    }

    private bool IsCompleteNow()
    {
        lock (_gate)
        {
            return _complete;
        }
    }

    /// <summary>Makes <paramref name="list"/> the snapshot. False when a newer build or <see cref="Dispose"/> made this one obsolete.</summary>
    private bool Publish(int generation, List<IndexedFile> list, bool final, string? error)
    {
        IndexedFile[] snapshot = [.. list];
        HashSet<string>? known = null;
        if (final)
        {
            known = new HashSet<string>(snapshot.Length, PathIdentity.Comparer);
            foreach (IndexedFile file in snapshot)
            {
                known.Add(file.FullPath);
            }
        }

        lock (_gate)
        {
            if (_disposed || generation != _generation)
            {
                return false;
            }

            _files = snapshot;
            _error = error;
            if (final)
            {
                _known = known!;
                _complete = true;
            }
        }

        return true;
    }

    /// <summary>Ends the build. False when a newer build or <see cref="Dispose"/> made this one obsolete.</summary>
    private bool Finish(int generation, CancellationTokenSource cts)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_buildCts, cts))
            {
                _buildCts = null;
            }

            cts.Dispose();
            if (_disposed || generation != _generation)
            {
                return false;
            }

            _building = false;
        }

        return true;
    }

    /// <summary>
    /// The build has ended and its last <see cref="Changed"/> was delivered: idle, unless a rebuild is scheduled or runs. Not before the
    /// notice (folio-zdrz): a subscriber still working on it would overtake who waited for the index and then reads that subscriber.
    /// </summary>
    private void EndIfIdle(int generation)
    {
        lock (_gate)
        {
            if (generation == _generation && !_building && !_refreshPending)
            {
                _idle.TrySetResult();
            }
        }
    }

    private void SetBusyLocked()
    {
        if (_idle.Task.IsCompleted)
        {
            _idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    private void RaiseChanged()
    {
        try
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (ObjectDisposedException)
        {
            // A subscriber that went away between the event and the handler: nothing to tell it.
        }
    }

    private static TaskCompletionSource Completed()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        done.SetResult();
        return done;
    }
}
