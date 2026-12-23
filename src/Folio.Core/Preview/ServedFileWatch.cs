using Folio.Core.Logging;
using Folio.Core.Paths;
using Folio.Core.Watching;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Core.Preview;

/// <summary>
/// Tells a caller when an entry directly inside a folder changes on disk, by its stamps only (size, last write time, existence;
/// no file is opened or read). A seam: the HTML view's served-file watch (folio-7kw.9, ADR 0402 addendum) uses it, tests use a fake.
/// </summary>
public interface IFolderEntryWatcher
{
    /// <summary>
    /// Calls <paramref name="onChanged"/> (on any thread) with the full path of every direct child of <paramref name="folder"/>
    /// that is created, changed (size or last write time), deleted, or renamed (old and new path), until the handle is disposed.
    /// </summary>
    IDisposable WatchChildren(string folder, Action<string> onChanged);

    /// <summary>
    /// Completes when the watch of <paramref name="folder"/> has taken its first listing (its baseline): a change made before that
    /// is not reported, one made after it is (folio-r78). The default is "already listed", for a watcher with no listing step.
    /// Cancelled when the watch is released before the listing or the watcher is disposed.
    /// </summary>
    Task WhenListedAsync(string folder) => Task.CompletedTask;
}

/// <summary>
/// The real <see cref="IFolderEntryWatcher"/>: its own <see cref="FileChangeMonitor"/> (SPEC 5.4, ADR 0340) with children-only
/// folder watches (<see cref="FileChangeMonitor.WatchFolderChildren"/>): one non-recursive watcher per folder, coalesced
/// (quiet period, cap), a storm becomes one listing, a stat poll as a safety net, and no file content is read. Separate from the
/// document monitor, as the LaTeX dependency watcher is, so a page's assets never touch the documents' change state machine.
/// </summary>
public sealed class FolderEntryWatcher : IFolderEntryWatcher, IAsyncDisposable
{
    private readonly FileChangeMonitor _monitor;
    private readonly Dictionary<string, List<Action<string>>> _callbacks = new(PathIdentity.Comparer);
    private readonly Lock _gate = new();
    private readonly ILogger _log;
    private readonly Task _loop;

    public FolderEntryWatcher(FileChangeMonitorOptions? options = null, TimeProvider? timeProvider = null, ILogger? log = null)
    {
        _log = log ?? NullLogger.Instance;
        _monitor = new FileChangeMonitor(options, timeProvider, log);
        _loop = Task.Run(ReadEventsAsync);
    }

    /// <inheritdoc/>
    public IDisposable WatchChildren(string folder, Action<string> onChanged)
    {
        ArgumentNullException.ThrowIfNull(onChanged);
        string key = PathPolicy.Normalize(folder);
        lock (_gate)
        {
            if (!_callbacks.TryGetValue(key, out List<Action<string>>? list))
            {
                _callbacks[key] = list = [];
            }

            list.Add(onChanged);
        }

        IDisposable monitorHandle = _monitor.WatchFolderChildren(key); // reference-counted by the monitor
        return new Subscription(() =>
        {
            monitorHandle.Dispose();
            lock (_gate)
            {
                if (_callbacks.TryGetValue(key, out List<Action<string>>? list) && list.Remove(onChanged) && list.Count == 0)
                {
                    _callbacks.Remove(key);
                }
            }
        });
    }

    /// <inheritdoc/>
    public Task WhenListedAsync(string folder) => _monitor.WhenFolderChildrenListed(folder);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _monitor.DisposeAsync().ConfigureAwait(false);
        try
        {
            await _loop.ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The monitor failed; nothing to report on dispose.
        }
    }

    private async Task ReadEventsAsync()
    {
        await foreach (ChangeEvent e in _monitor.Events.ReadAllAsync().ConfigureAwait(false))
        {
            if (e is not FolderEntryChange { IsDirectory: false } change)
            {
                continue;
            }

            Deliver(change.Root, change.Path);
            if (change.OldPath is { } old)
            {
                Deliver(change.Root, old);
            }
        }
    }

    private void Deliver(string root, string path)
    {
        Action<string>[] targets;
        lock (_gate)
        {
            targets = _callbacks.TryGetValue(PathPolicy.Normalize(root), out List<Action<string>>? list) ? [.. list] : [];
        }

        foreach (Action<string> target in targets)
        {
            try
            {
                target(path);
            }
            catch (Exception ex)
            {
                // A subscriber's failure must not stop delivery to the others.
                _log.LogError(ex, "Handling a change of the served file {Path} failed", LogPrivacy.HashPath(path));
            }
        }
    }

    private sealed class Subscription(Action dispose) : IDisposable
    {
        private Action? _dispose = dispose;

        public void Dispose() => Interlocked.Exchange(ref _dispose, null)?.Invoke();
    }
}

/// <summary>What <see cref="ServedFileWatch.Add"/> did with a path.</summary>
public enum ServedFileAddResult
{
    /// <summary>The path is now in the set (and watched while the watch is enabled).</summary>
    Added,

    /// <summary>The path was already in the set.</summary>
    AlreadyPresent,

    /// <summary>The set holds <see cref="ServedFileWatch.MaxFiles"/> paths, or the path's folder would exceed <see cref="ServedFileWatch.MaxFolders"/>: not watched.</summary>
    OverCap,
}

/// <summary>
/// The local files the isolated HTML view served for the page it shows now, and the watch on them (folio-7kw.9, ADR 0402 addendum);
/// also the data files served to the charts of a Markdown preview (folio-dw5, ADR 0310 addendum).
/// The view adds each file the request filter answered from disk (CSS, scripts, images, fonts, frame documents, fetched data);
/// a new load starts an empty set (<see cref="Reset"/>). Each distinct folder of the set has one children-only watch; a change
/// to an entry of such a folder is passed on only when that entry is in the set. Stamps only: nothing is read to decide.
/// </summary>
/// <remarks>
/// <para>Bounded: at most <see cref="MaxFiles"/> files and <see cref="MaxFolders"/> folders per page load; past either cap a file
/// is not watched (<see cref="ServedFileAddResult.OverCap"/>). A page that pulls in more is rare and still reloads on the
/// document's own changes and on Reload.</para>
/// <para>While <see cref="Enabled"/> is false (the tab is Static, ADR 0838) the set is kept but no folder is watched, so nothing
/// is reported; enabling it again watches the set's folders with a fresh baseline (a change made while disabled is not seen).</para>
/// <para>Thread-safe. <paramref name="onChanged"/> of the constructor is called on the watcher's thread.</para>
/// </remarks>
public sealed class ServedFileWatch : IDisposable
{
    /// <summary>Default for <see cref="MaxFiles"/>.</summary>
    public const int DefaultMaxFiles = 256;

    /// <summary>Default for <see cref="MaxFolders"/>.</summary>
    public const int DefaultMaxFolders = 16;

    private readonly IFolderEntryWatcher _watcher;
    private readonly Action<string> _onChanged;
    private readonly HashSet<string> _files = new(PathIdentity.Comparer);
    private readonly Dictionary<string, IDisposable?> _folders = new(PathIdentity.Comparer);
    private readonly Lock _gate = new();
    private bool _enabled = true;
    private bool _disposed;

    /// <param name="watcher">Watches the folders.</param>
    /// <param name="onChanged">Called with the file's normalized path when a file of the set changed on disk (any thread).</param>
    /// <param name="maxFiles">Files watched per page load.</param>
    /// <param name="maxFolders">Distinct folders watched per page load.</param>
    public ServedFileWatch(IFolderEntryWatcher watcher, Action<string> onChanged, int maxFiles = DefaultMaxFiles, int maxFolders = DefaultMaxFolders)
    {
        _watcher = watcher ?? throw new ArgumentNullException(nameof(watcher));
        _onChanged = onChanged ?? throw new ArgumentNullException(nameof(onChanged));
        ArgumentOutOfRangeException.ThrowIfLessThan(maxFiles, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxFolders, 1);
        MaxFiles = maxFiles;
        MaxFolders = maxFolders;
    }

    /// <summary>The most files one page load watches.</summary>
    public int MaxFiles { get; }

    /// <summary>The most distinct folders one page load watches.</summary>
    public int MaxFolders { get; }

    /// <summary>Files in the set.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _files.Count;
            }
        }
    }

    /// <summary>Folders the set's files are in (watched while <see cref="Enabled"/>).</summary>
    public int FolderCount
    {
        get
        {
            lock (_gate)
            {
                return _folders.Count;
            }
        }
    }

    /// <summary>False while nothing must be watched (a Static tab). Setting it starts or stops the folder watches.</summary>
    public bool Enabled
    {
        get
        {
            lock (_gate)
            {
                return _enabled;
            }
        }
        set
        {
            List<IDisposable> stop = [];
            lock (_gate)
            {
                if (_disposed || value == _enabled)
                {
                    return;
                }

                _enabled = value;
                foreach (string folder in _folders.Keys.ToList())
                {
                    if (value)
                    {
                        _folders[folder] = Start(folder);
                    }
                    else if (_folders[folder] is { } handle)
                    {
                        stop.Add(handle);
                        _folders[folder] = null;
                    }
                }
            }

            stop.ForEach(h => h.Dispose());
        }
    }

    /// <summary>
    /// Completes when every folder watch the set has right now has taken its first listing (folio-r78); a file changed before that is
    /// part of the baseline and not reported. Completed when nothing is watched (empty set or <see cref="Enabled"/> false).
    /// Cancelled when a watch goes away before its listing. Observation only: it starts no watch and lists nothing.
    /// </summary>
    public Task WhenBaselinedAsync()
    {
        string[] folders;
        lock (_gate)
        {
            folders = [.. _folders.Where(f => f.Value is not null).Select(f => f.Key)];
        }

        return folders.Length == 0 ? Task.CompletedTask : Task.WhenAll(folders.Select(_watcher.WhenListedAsync));
    }

    /// <summary>True when <paramref name="path"/> is in the set.</summary>
    public bool Contains(string path)
    {
        string key = PathPolicy.Normalize(path);
        lock (_gate)
        {
            return _files.Contains(key);
        }
    }

    /// <summary>Adds a file the view served for the current page and watches its folder (while <see cref="Enabled"/>).</summary>
    public ServedFileAddResult Add(string path)
    {
        string key = PathPolicy.Normalize(path);
        string? folder = Path.GetDirectoryName(key);
        if (folder is null)
        {
            return ServedFileAddResult.OverCap; // a root has no folder to watch; never served in practice
        }

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_files.Contains(key))
            {
                return ServedFileAddResult.AlreadyPresent;
            }

            bool newFolder = !_folders.ContainsKey(folder);
            if (_files.Count >= MaxFiles || (newFolder && _folders.Count >= MaxFolders))
            {
                return ServedFileAddResult.OverCap;
            }

            _files.Add(key);
            if (newFolder)
            {
                _folders[folder] = _enabled ? Start(folder) : null;
            }

            return ServedFileAddResult.Added;
        }
    }

    /// <summary>Takes a file out of the set; its folder is no longer watched when no other file of the set is in it. False when it was not in the set.</summary>
    public bool Remove(string path)
    {
        string key = PathPolicy.Normalize(path);
        IDisposable? stop = null;
        lock (_gate)
        {
            if (!_files.Remove(key))
            {
                return false;
            }

            string folder = Path.GetDirectoryName(key)!;
            if (!_files.Any(f => PathIdentity.Comparer.Equals(Path.GetDirectoryName(f), folder)) && _folders.Remove(folder, out IDisposable? handle))
            {
                stop = handle;
            }
        }

        stop?.Dispose();
        return true;
    }

    /// <summary>A new page load: forgets every file and stops every folder watch.</summary>
    public void Reset()
    {
        List<IDisposable> stop;
        lock (_gate)
        {
            _files.Clear();
            stop = [.. _folders.Values.OfType<IDisposable>()];
            _folders.Clear();
        }

        stop.ForEach(h => h.Dispose());
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        Reset();
    }

    // Under _gate. The watcher may call back on another thread at any time; the callback takes the lock itself.
    private IDisposable Start(string folder) => _watcher.WatchChildren(folder, OnEntryChanged);

    private void OnEntryChanged(string path)
    {
        string key;
        try
        {
            key = PathPolicy.Normalize(path);
        }
        catch (ArgumentException)
        {
            return;
        }

        lock (_gate)
        {
            if (_disposed || !_enabled || !_files.Contains(key))
            {
                return;
            }
        }

        _onChanged(key);
    }
}
