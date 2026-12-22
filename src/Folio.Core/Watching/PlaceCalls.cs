using Folio.Core.Logging;
using Folio.Core.Paths;
using Microsoft.Extensions.Logging;

namespace Folio.Core.Watching;

/// <summary>
/// The file system calls of one place (<see cref="WatchLane"/>, ADR 0858), and whether the place answers them. A call that takes
/// longer than <see cref="FileChangeMonitorOptions.PlaceSilentAfter"/> makes the place silent: its watched files are reported with
/// <see cref="FilesWatchingChanged"/>. The first call after that with a definite result ends it. A call that fails is no answer:
/// it is how the network's own timeout ends.
/// </summary>
/// <remarks>
/// Calls run on the lane's thread, one at a time. The clock's callback and <see cref="Watch"/> run on other threads, so the state
/// has a lock, and events are written under it: "not watched" can never come after the "watched again" that ends it.
/// </remarks>
internal sealed class PlaceCalls : IFileSystemAccess, IDirectoryWatcherFactory, IDisposable
{
    private readonly string _place;
    private readonly IFileSystemAccess _fs;
    private readonly IDirectoryWatcherFactory _watchers;
    private readonly TimeProvider _time;
    private readonly TimeSpan _silentAfter;
    private readonly Action<ChangeEvent> _emit;
    private readonly ILogger _log;
    private readonly ITimer _timer;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, int> _files; // watched file -> watches of it
    private long? _callStarted;
    private bool _timerArmed;
    private bool _silent;

    public PlaceCalls(
        string place,
        IFileSystemAccess fs,
        IDirectoryWatcherFactory watchers,
        FileChangeMonitorOptions options,
        TimeProvider time,
        Action<ChangeEvent> emit,
        ILogger log)
    {
        _place = place;
        _fs = fs;
        _watchers = watchers;
        _time = time;
        _silentAfter = options.PlaceSilentAfter;
        _emit = emit;
        _log = log;
        _files = new(PathIdentity.ComparerFor(options.PathCase));
        _timer = time.CreateTimer(static state => ((PlaceCalls)state!).OnTimer(), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>A file on this place is watched from now on; any thread. Told at once when the place is silent.</summary>
    public void Watch(string file)
    {
        lock (_gate)
        {
            _files[file] = _files.GetValueOrDefault(file) + 1;
            if (_silent)
            {
                _emit(new FilesWatchingChanged(_time.GetUtcNow(), [file], IsWatching: false));
            }
        }
    }

    /// <summary>One watch of the file ended.</summary>
    /// <param name="file">The file.</param>
    /// <param name="movedOn">It goes on at another place, which speaks for the file from now on.</param>
    public void Unwatch(string file, bool movedOn = false)
    {
        lock (_gate)
        {
            if (_files.TryGetValue(file, out int watches))
            {
                if (watches > 1)
                {
                    _files[file] = watches - 1;
                }
                else
                {
                    _files.Remove(file);
                }
            }

            if (movedOn && _silent)
            {
                _emit(new FilesWatchingChanged(_time.GetUtcNow(), [file], IsWatching: true));
            }
        }
    }

    public FileStat Stat(string path) => Call(() => _fs.Stat(path), static stat => !stat.Indeterminate);

    public FileStat StatEntry(string path) => Call(() => _fs.StatEntry(path), static stat => !stat.Indeterminate);

    public FileReadResult Read(string path, long maxContentBytes, long sizeHint, CancellationToken cancellationToken) =>
        Call(() => _fs.Read(path, maxContentBytes, sizeHint, cancellationToken), static read => read.Status != ReadStatus.Failed);

    public TreeListing EnumerateTree(string root, Func<string, bool> exclude, Func<string, bool> doNotDescend, bool recursive, CancellationToken cancellationToken) =>
        Call(
            () => _fs.EnumerateTree(
                root,
                path =>
                {
                    StillMoving();
                    return exclude(path);
                },
                doNotDescend,
                recursive,
                cancellationToken),
            static listing => listing.Unlisted.Count == 0 || listing.Entries.Count > 0);

    // These say nothing about whether the place answers when they return: some do not ask it, some hide the failure.
    public bool IsPollOnly(string path) => Call(() => _fs.IsPollOnly(path), static _ => false);

    public string? LinkTargetDirectory(string path) => Call(() => _fs.LinkTargetDirectory(path), static _ => false);

    public string? LeavesPlace(string path) => Call(() => _fs.LeavesPlace(path), static _ => false);

    public IDisposable Start(long watcherId, string directory, bool includeSubdirectories, int bufferBytes, IDirectoryWatcherSink sink) =>
        Call(() => _watchers.Start(watcherId, directory, includeSubdirectories, bufferBytes, sink), static _ => false);

    public void Dispose() => _timer.Dispose();

    private T Call<T>(Func<T> call, Func<T, bool> isAnswer)
    {
        lock (_gate)
        {
            _callStarted = _time.GetTimestamp();
            if (!_timerArmed)
            {
                // Not once per call: the callback looks at the call that runs then, and arms the timer again for the rest of its time.
                _timerArmed = true;
                _timer.Change(_silentAfter, Timeout.InfiniteTimeSpan);
            }
        }

        bool answered = false;
        try
        {
            T result = call();
            answered = isAnswer(result);
            return result;
        }
        finally
        {
            lock (_gate)
            {
                _callStarted = null;
                if (answered)
                {
                    SetSilent(false);
                }
            }
        }
    }

    // A long listing that keeps finding entries is slow, not silent.
    private void StillMoving()
    {
        lock (_gate)
        {
            _callStarted = _time.GetTimestamp();
        }
    }

    private void OnTimer()
    {
        lock (_gate)
        {
            _timerArmed = false;
            if (_callStarted is not { } started)
            {
                return;
            }

            TimeSpan left = _silentAfter - _time.GetElapsedTime(started);
            if (left > TimeSpan.Zero)
            {
                _timerArmed = true;
                _timer.Change(left, Timeout.InfiniteTimeSpan);
                return;
            }

            SetSilent(true);
        }
    }

    private void SetSilent(bool silent)
    {
        if (_silent == silent)
        {
            return;
        }

        _silent = silent;
        if (silent)
        {
            _log.LogWarning("{Place} does not answer; {Count} watched files on it are not looked at until it does", LogPrivacy.HashPath(_place), _files.Count);
        }
        else
        {
            _log.LogInformation("{Place} answers again", LogPrivacy.HashPath(_place));
        }

        if (_files.Count > 0)
        {
            _emit(new FilesWatchingChanged(_time.GetUtcNow(), [.. _files.Keys], IsWatching: !silent));
        }
    }
}
