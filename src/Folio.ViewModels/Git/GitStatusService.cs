using System.ComponentModel;
using Folio.Core.Git;
using Folio.Core.Watching;
using Folio.ViewModels.Shell;
using Folio.ViewModels.Workspace;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.ViewModels.Git;

/// <summary>
/// Keeps the Git status of each window's shown tab and folder tree current (ADR 0873). A busy agent does not cause a stream of reads:
/// requests are joined, the next read of the same thing waits in proportion to how long the last one took, and there is one read at a
/// time in all of Folio, on the thread pool. UI thread only.
/// </summary>
internal sealed class GitStatusService : IDisposable
{
    /// <summary>How long requests are joined.</summary>
    internal static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(250);

    /// <summary>The shortest time between two reads of the same thing.</summary>
    internal static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(1);

    /// <summary>Reading takes at most about one part in this many of the time.</summary>
    internal const int DutyFactor = 5;

    private readonly IGitSource _source;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly Func<string, IDisposable?> _watchChildren;
    private readonly Func<string, Task> _whenListed;
    private readonly ILogger _log;
    private readonly Dictionary<WindowViewModel, WindowTargets> _windows = [];
    private readonly Dictionary<string, IDisposable?> _watches = new(PathPolicy.Comparer);
    private readonly ITimer _timer;
    private readonly CancellationTokenSource _stop = new();
    private TaskCompletionSource? _idle;
    private bool _isEnabled = true;
    private bool _isReading;
    private bool _disposed;

    public GitStatusService(
        IGitSource source, IUiDispatcher dispatcher, TimeProvider time, Func<string, IDisposable?> watchChildren, Func<string, Task> whenListed, ILogger? log = null)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _watchChildren = watchChildren ?? throw new ArgumentNullException(nameof(watchChildren));
        _whenListed = whenListed ?? throw new ArgumentNullException(nameof(whenListed));
        _log = log ?? NullLogger.Instance;
        _timer = time.CreateTimer(_ => _dispatcher.Post(Run), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>The setting <c>git.status</c>. Off reads nothing and shows nothing.</summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled == value || _disposed)
            {
                return;
            }

            _isEnabled = value;
            foreach (Target target in Targets().ToArray())
            {
                if (value)
                {
                    Request(target, TimeSpan.Zero);
                }
                else
                {
                    target.Due = null;
                    target.Clear();
                }
            }

            SyncWatches();
            Arm();
        }
    }

    /// <summary>The Git folders watched now (for tests).</summary>
    internal IReadOnlyCollection<string> WatchedFolders => _watches.Keys;

    /// <summary>A read has begun and its answer has not been applied yet (for tests).</summary>
    internal bool IsReading => _isReading;

    /// <summary>Follows a window's shown tab and folder.</summary>
    public void Follow(WindowViewModel window)
    {
        if (_disposed || _windows.ContainsKey(window))
        {
            return;
        }

        _windows.Add(window, new WindowTargets());
        window.PropertyChanged += OnWindowPropertyChanged;
        ShowTab(window);
        ShowFolder(window);
    }

    /// <summary>The window closed.</summary>
    public void Unfollow(WindowViewModel window)
    {
        if (_windows.Remove(window, out WindowTargets? targets))
        {
            window.PropertyChanged -= OnWindowPropertyChanged;
            Drop(targets.File);
            Drop(targets.Folder);
            SyncWatches();
            Arm();
        }
    }

    /// <summary>A change the monitor reported: below a workspace, or directly in a watched folder of a repository.</summary>
    public void OnFolderChange(FolderEntryChange change)
    {
        if (!_isEnabled || _disposed)
        {
            return;
        }

        if (change.ChildrenOnly)
        {
            // Git makes and removes a lock for each write; the rename onto the real name is the news.
            if (_watches.ContainsKey(change.Root) && !change.Path.EndsWith(".lock", StringComparison.OrdinalIgnoreCase))
            {
                RequestRepository(change.Root);
            }

            return;
        }

        bool isRules = Path.GetFileName(change.Path) is ".gitignore" or ".gitattributes";
        foreach (WindowTargets targets in _windows.Values)
        {
            if (targets.Folder is { } folder && PathPolicy.Comparer.Equals(PathPolicy.Normalize(folder.Path), change.Root))
            {
                Request(folder, Quiet);
            }

            if (targets.File is { } file && (isRules || PathPolicy.Comparer.Equals(file.Path, change.Path) || PathPolicy.Comparer.Equals(file.Path, change.OldPath)))
            {
                Request(file, Quiet);
            }
        }
    }

    /// <summary>An open file changed on disk.</summary>
    public void OnFileChange(string path)
    {
        foreach (WindowTargets targets in _windows.Values)
        {
            if (targets.File is { } file && PathPolicy.Comparer.Equals(PathPolicy.Normalize(file.Path), PathPolicy.Normalize(path)))
            {
                Request(file, Quiet);
            }
        }
    }

    /// <summary>The file in the last commit; no value without a repository. Not limited: the user asked for it.</summary>
    public Task<GitAnswer<GitHeadVersion>> ReadHeadAsync(string path, int maxBytes) =>
        Task.Run(() => _source.ReadHead(path, maxBytes, _stop.Token));

    /// <summary>Completes when nothing is being read or waiting to be (automation waits for it before a capture).</summary>
    public Task WhenIdleAsync(CancellationToken cancellationToken = default) =>
        IsIdle ? Task.CompletedTask : (_idle ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task.WaitAsync(cancellationToken);

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        foreach (WindowViewModel window in _windows.Keys.ToArray())
        {
            Unfollow(window);
        }

        _disposed = true;
        _stop.Cancel(); // not disposed: a read may still look at its token
        _timer.Dispose();
        _idle?.TrySetResult();
    }

    private bool IsIdle => _disposed || (!_isReading && !Targets().Any(t => t.Due is not null));

    private IEnumerable<Target> Targets() => _windows.Values.SelectMany(w => new Target?[] { w.File, w.Folder }).OfType<Target>();

    private void OnWindowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not WindowViewModel window)
        {
            return;
        }

        if (e.PropertyName == nameof(WindowViewModel.ActiveTab))
        {
            ShowTab(window);
        }
        else if (e.PropertyName == nameof(WindowViewModel.Workspace))
        {
            ShowFolder(window);
        }
    }

    private void ShowTab(WindowViewModel window)
    {
        WindowTargets targets = _windows[window];
        Drop(targets.File, keepsAnswer: true);
        targets.File = window.ActiveTab is { } tab ? new FileTarget(tab, this) : null;
        if (!_isEnabled)
        {
            targets.File?.Clear(); // what it said when it was last shown
        }

        Request(targets.File, TimeSpan.Zero);
        SyncWatches();
        Arm();
    }

    private void ShowFolder(WindowViewModel window)
    {
        WindowTargets targets = _windows[window];
        Drop(targets.Folder);
        targets.Folder = window.Workspace is { } workspace ? new FolderTarget(workspace, this) : null;
        Request(targets.Folder, TimeSpan.Zero);
        SyncWatches();
        Arm();
    }

    private static void Drop(Target? target, bool keepsAnswer = false)
    {
        if (target is not null)
        {
            target.Due = null;
            target.IsDropped = true;
            target.Detach();
            if (!keepsAnswer)
            {
                target.Clear();
            }
        }
    }

    private void RequestRepository(string folder)
    {
        foreach (Target target in Targets().ToArray())
        {
            if (target.StateFolders.Contains(folder, PathPolicy.Comparer))
            {
                Request(target, Quiet);
            }
        }
    }

    private void Request(Target? target, TimeSpan delay)
    {
        if (target is null || target.IsDropped || !_isEnabled || _disposed || target.Path.Length == 0)
        {
            return;
        }

        if (target.Due is not null)
        {
            return; // joined; not put off again, or a file written all the time would never be read
        }

        DateTimeOffset due = _time.GetUtcNow() + delay;
        target.Due = target.NotBefore > due ? target.NotBefore : due;
        Arm();
    }

    private void Arm()
    {
        if (_disposed || _isReading)
        {
            return;
        }

        if (Next() is { Due: { } due })
        {
            TimeSpan wait = due - _time.GetUtcNow();
            _timer.Change(wait > TimeSpan.Zero ? wait : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        }
        else if (_idle is { } idle)
        {
            _idle = null;
            idle.TrySetResult();
        }
    }

    // The file in front before the trees, which take longer.
    private Target? Next()
    {
        DateTimeOffset now = _time.GetUtcNow();
        return Targets().Where(t => t.Due is not null).OrderBy(t => t.Due <= now ? 0 : 1).ThenBy(t => t is FileTarget ? 0 : 1).ThenBy(t => t.Due).FirstOrDefault();
    }

    private void Run()
    {
        if (_disposed || _isReading)
        {
            return;
        }

        if (Next() is not { Due: { } due } target || due > _time.GetUtcNow())
        {
            Arm();
            return;
        }

        _ = ReadAsync(target);
    }

    private async Task ReadAsync(Target target)
    {
        _isReading = true;
        target.Due = null;
        string path = target.Path;
        long started = _time.GetTimestamp();
        (IReadOnlyList<string>? StateFolders, Action Apply) answer = (null, target.Clear);
        try
        {
            answer = await Task.Run(() => target.Read(_source, path, _stop.Token)).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "The Git status could not be read."); // a bug; the window then shows nothing extra
        }

        TimeSpan took = _time.GetElapsedTime(started);
        _dispatcher.Post(() => Finish(target, path, answer, took));
    }

    private void Finish(Target target, string path, (IReadOnlyList<string>? StateFolders, Action Apply) answer, TimeSpan took)
    {
        _isReading = false;
        if (_disposed)
        {
            return;
        }

        TimeSpan rest = took * DutyFactor;
        target.NotBefore = _time.GetUtcNow() + (rest > MinInterval ? rest : MinInterval);
        if (!target.IsDropped && _isEnabled && string.Equals(path, target.Path, StringComparison.Ordinal))
        {
            target.StateFolders = [.. (answer.StateFolders ?? []).Select(PathPolicy.Normalize)];
            answer.Apply();
            SyncWatches();
        }

        Arm();
    }

    // The index and HEAD are replaced by a rename in the Git folder, a branch in the folder it is in. A commit moves the branch last, after
    // a hook that can take long, so what it wrote in the Git folder before does not tell when it is done.
    private void SyncWatches()
    {
        var wanted = new HashSet<string>(_isEnabled ? Targets().SelectMany(t => t.StateFolders) : [], PathPolicy.Comparer);
        foreach (string folder in _watches.Keys.Where(f => !wanted.Contains(f)).ToArray())
        {
            _watches.Remove(folder, out IDisposable? watch);
            watch?.Dispose();
        }

        foreach (string folder in wanted.Where(f => !_watches.ContainsKey(f)).ToArray())
        {
            IDisposable? watch = _watchChildren(folder);
            _watches.Add(folder, watch);
            if (watch is not null && _whenListed(folder) is { IsCompleted: false } listed)
            {
                _ = ReadAgainAsync(folder, listed);
            }
        }
    }

    // What changed between the read and the watch's first listing is in that listing and never reported.
    private async Task ReadAgainAsync(string folder, Task listed)
    {
        try
        {
            await listed.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return; // the watch or the monitor is gone
        }

        _dispatcher.Post(() =>
        {
            if (_watches.ContainsKey(folder))
            {
                RequestRepository(folder);
            }
        });
    }

    private sealed class WindowTargets
    {
        public FileTarget? File { get; set; }

        public FolderTarget? Folder { get; set; }
    }

    /// <summary>One thing whose status is shown.</summary>
    private abstract class Target
    {
        /// <summary>When it is to be read, or null.</summary>
        public DateTimeOffset? Due { get; set; }

        public DateTimeOffset NotBefore { get; set; }

        public bool IsDropped { get; set; }

        /// <summary>The folders that tell of a change in its repository, normalized.</summary>
        public IReadOnlyList<string> StateFolders { get; set; } = [];

        /// <summary>What is read; empty for a tab without a file.</summary>
        public abstract string Path { get; }

        /// <summary>Reads on the thread pool; the action shows the answer on the UI thread.</summary>
        public abstract (IReadOnlyList<string>? StateFolders, Action Apply) Read(IGitSource source, string path, CancellationToken cancellationToken);

        /// <summary>Shows nothing.</summary>
        public virtual void Clear() => StateFolders = [];

        public abstract void Detach();
    }

    private sealed class FileTarget : Target
    {
        private readonly DocumentTabViewModel _tab;
        private readonly GitStatusService _owner;
        private string _path;

        public FileTarget(DocumentTabViewModel tab, GitStatusService owner)
        {
            _tab = tab;
            _owner = owner;
            _path = tab.FilePath ?? string.Empty;
            tab.DocumentChanged += OnDocumentChanged;
            tab.PropertyChanged += OnPropertyChanged;
        }

        public override string Path => _path;

        public override (IReadOnlyList<string>? StateFolders, Action Apply) Read(IGitSource source, string path, CancellationToken cancellationToken)
        {
            GitAnswer<GitFileStatus> answer = source.ReadFile(path, cancellationToken);
            return (answer.StateFolders, () => _tab.GitStatus = answer.Value);
        }

        public override void Clear()
        {
            base.Clear();
            _tab.GitStatus = null;
        }

        public override void Detach()
        {
            _tab.DocumentChanged -= OnDocumentChanged;
            _tab.PropertyChanged -= OnPropertyChanged;
        }

        private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
        {
            if (e.Cause != DocumentChangeCause.Edited)
            {
                _owner.Request(this, Quiet);
            }
        }

        private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(DocumentTabViewModel.FilePath) && !string.Equals(_path, _tab.FilePath ?? string.Empty, StringComparison.Ordinal))
            {
                _path = _tab.FilePath ?? string.Empty;
                Clear(); // it was another file's
                Due = null;
                NotBefore = default;
                _owner.Request(this, TimeSpan.Zero);
            }
        }
    }

    private sealed class FolderTarget : Target
    {
        private readonly WorkspaceViewModel _workspace;
        private readonly GitStatusService _owner;

        public FolderTarget(WorkspaceViewModel workspace, GitStatusService owner)
        {
            _workspace = workspace;
            _owner = owner;
            workspace.Changed += OnChanged;
        }

        public override string Path => _workspace.Root;

        public override (IReadOnlyList<string>? StateFolders, Action Apply) Read(IGitSource source, string path, CancellationToken cancellationToken)
        {
            GitAnswer<GitTreeSnapshot> answer = source.ReadFolder(path, cancellationToken);
            return (answer.StateFolders, () => _workspace.GitSnapshot = answer.Value);
        }

        public override void Clear()
        {
            base.Clear();
            _workspace.GitSnapshot = null;
        }

        public override void Detach() => _workspace.Changed -= OnChanged;

        private void OnChanged(object? sender, EventArgs e) => _owner.Request(this, Quiet);
    }
}
