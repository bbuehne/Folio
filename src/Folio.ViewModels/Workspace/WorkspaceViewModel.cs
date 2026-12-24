using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core;
using Folio.Core.Git;
using Folio.Core.Paths;
using Folio.Core.Watching;
using Folio.Core.Workspace;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Workspace;

/// <summary>What the workspace needs from its window and the app (tests pass a fake).</summary>
internal interface IWorkspaceHost
{
    IDialogService Dialogs { get; }

    /// <summary>Folder picker, text prompt, Explorer; null until the shell attached it.</summary>
    IWorkspaceShell? Shell { get; }

    /// <summary>Null until the shell attached it; delete is then unavailable.</summary>
    IRecycleBin? RecycleBin { get; }

    IClipboard Clipboard { get; }

    /// <summary>Opens a file in the workspace's window (as File > Open does).</summary>
    Task OpenFileAsync(string path);

    /// <summary>Open tabs, in any window, whose file is <paramref name="path"/> or inside it.</summary>
    IReadOnlyList<DocumentTabViewModel> TabsUnder(string path);

    /// <summary>Retargets every open tab under <paramref name="oldPath"/> to the same place under <paramref name="newPath"/>.</summary>
    void FollowMove(string oldPath, string newPath);

    /// <summary>Starts watching the folder tree; null when no change monitor is attached.</summary>
    IDisposable? WatchFolder(string root, Func<string, bool> exclude);

    /// <summary>Completes when that watch reports every later change; what changed before it did is not reported.</summary>
    Task WhenFolderListed(string root) => Task.CompletedTask;

    /// <summary>Starts watching one folder's direct children (an expanded skipped folder); null when no change monitor is attached.</summary>
    IDisposable? WatchFolderChildren(string folder);

    /// <summary>Completes when that watch reports every later change; what changed before it did is not reported.</summary>
    Task WhenFolderChildrenListed(string folder) => Task.CompletedTask;

    /// <summary>Holds autosave off while a rename runs; null when autosave is not attached.</summary>
    IDisposable? PauseAutosave();

    /// <summary>Folder names Quick Open's file list skips (<c>search.excludedFolders</c>); the default four when no settings are attached.</summary>
    IReadOnlyList<string> ExcludedFolders => WorkspaceDefaults.ExcludedDirectoryNames;

    /// <summary>Raised (on any thread) when <see cref="ExcludedFolders"/> changed.</summary>
    event EventHandler? ExcludedFoldersChanged
    {
        add { }
        remove { }
    }
}

/// <summary>
/// The workspace of one window (SPEC 5.7, folio-y2u.1, ADR 0520 to 0524): the folder opened with Open Folder, its tree (listed
/// lazily per folder by <see cref="WorkspaceTreeLister"/>), the tree's filters, and the file operations (new file, new folder,
/// rename, delete to the Recycle Bin, reveal in Explorer). <see cref="Root"/> is the window's current workspace root that Quick
/// Open and Find in Files use (<see cref="WindowViewModel.WorkspaceRoot"/>).
/// </summary>
/// <remarks>
/// UI thread only, like the other view models; listings run on the thread pool and are applied when they return. Changes under
/// the root reported by the app's change monitor (<see cref="OnFolderChange"/>) re-list the folders they touch.
/// </remarks>
public sealed class WorkspaceViewModel : ObservableObject, IDisposable
{
    private readonly IWorkspaceHost _host;
    private readonly ObservableCollection<WorkspaceItemViewModel> _items = [];
    private readonly HashSet<string> _pendingFolders = new(PathIdentity.Comparer);
    private readonly Dictionary<string, IDisposable> _childWatches = new(PathPolicy.Comparer);
    private TaskCompletionSource _idle = CompletedIdle();
    private IDisposable? _watch;
    private WorkspaceFileIndex? _fileIndex;
    private EventHandler? _excludedFoldersHandler;
    private WorkspaceItemViewModel? _selected;
    private GitTreeSnapshot? _gitSnapshot;
    private bool _showHidden;
    private bool _showSupportedOnly;
    private bool _showIgnored = true;
    private bool _rootLoaded;
    private int _rootVersion;
    private string? _error;
    private int _busy;
    private bool _drainingChanges;
    private int _rootRetries;
    private bool _rootRetryPending;
    private bool _disposed;

    internal WorkspaceViewModel(string root, IWorkspaceHost host, IWorkspaceFileSystem? fileSystem = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        _host = host ?? throw new ArgumentNullException(nameof(host));
        Lister = new WorkspaceTreeLister(root, fileSystem);
        Items = new ReadOnlyObservableCollection<WorkspaceItemViewModel>(_items);
    }

    /// <summary>Raised when a file operation (new, rename, delete) finished, after the tree was updated.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised when an ignore file changed under the folder and the rules were dropped (the activity feed re-checks its rows).</summary>
    internal event EventHandler? IgnoreRulesChanged;

    /// <summary>The workspace folder: absolute, no trailing separator.</summary>
    public string Root => Lister.Root;

    /// <summary>The folder's name, for the sidebar header.</summary>
    public string Name => Path.GetFileName(Root) is { Length: > 0 } name ? name : Root;

    /// <summary>The rows of the root folder.</summary>
    public ReadOnlyObservableCollection<WorkspaceItemViewModel> Items { get; }

    /// <summary>The selected row, or null.</summary>
    public WorkspaceItemViewModel? SelectedItem => _selected;

    /// <summary>Why the root folder could not be listed, or null.</summary>
    public string? Error
    {
        get => _error;
        private set => SetProperty(ref _error, value);
    }

    /// <summary>Show hidden entries (attribute or leading dot). Default off. Changing it re-lists every listed folder.</summary>
    public bool ShowHidden
    {
        get => _showHidden;
        set
        {
            if (SetProperty(ref _showHidden, value))
            {
                _ = RefreshAsync();
            }
        }
    }

    /// <summary>Show only files Folio knows the format of (<see cref="FormatInfo.IsKnownExtension"/>). Default off (ADR 0520).</summary>
    public bool ShowSupportedOnly
    {
        get => _showSupportedOnly;
        set
        {
            if (SetProperty(ref _showSupportedOnly, value))
            {
                _ = RefreshAsync();
            }
        }
    }

    /// <summary>Show entries ignored by .gitignore and skipped folders, dimmed. Default on (ADR 0520).</summary>
    public bool ShowIgnored
    {
        get => _showIgnored;
        set
        {
            if (SetProperty(ref _showIgnored, value))
            {
                _ = RefreshAsync();
            }
        }
    }

    /// <summary>How the files below the folder stand against Git (ADR 0873), set by the app's Git status; null when there is nothing to say.</summary>
    internal GitTreeSnapshot? GitSnapshot
    {
        get => _gitSnapshot;
        set
        {
            if (_disposed || (_gitSnapshot is null && value is null))
            {
                return;
            }

            _gitSnapshot = value;
            Mark(_items);
        }
    }

    internal GitFileStatus? GitStatusOf(string fullPath, bool isFolder) => _gitSnapshot?.StatusOf(fullPath, isFolder);

    private void Mark(IEnumerable<WorkspaceItemViewModel> rows)
    {
        foreach (WorkspaceItemViewModel row in rows.Where(r => r.IsEntry))
        {
            row.GitStatus = GitStatusOf(row.FullPath, row.IsFolder);
            Mark(row.Children);
        }
    }

    /// <summary>True while a listing or file operation is running.</summary>
    public bool IsBusy => _busy > 0;

    /// <summary>True when the folder is watched for changes by other programs.</summary>
    public bool IsWatching => _watch is not null;

    /// <summary>Expanded skipped folders whose direct children are watched now (folio-y2u.10; for tests).</summary>
    internal IReadOnlyCollection<string> ChildWatchFolders => _childWatches.Keys;

    internal WorkspaceTreeLister Lister { get; }

    /// <summary>Automatic re-lists of a folder whose listing failed, per failure; then only a change or an explicit refresh tries again.</summary>
    internal const int MaxListingRetries = 4;

    /// <summary>First wait before re-listing a failed folder; doubles per attempt up to <see cref="MaxRetryDelay"/>. Tests shorten it.</summary>
    internal TimeSpan RetryInitialDelay { get; set; } = TimeSpan.FromSeconds(2);

    internal TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>The wait between retries (tests replace it to step the backoff by hand).</summary>
    internal Func<TimeSpan, Task> RetryDelay { get; set; } = static delay => Task.Delay(delay);

    /// <summary>
    /// The file list Quick Open searches (folio-y2u.3, ADR 0541): created and started on first use, then kept current by the
    /// folder changes this workspace receives and by its own file operations, and disposed with the workspace.
    /// </summary>
    public WorkspaceFileIndex FileIndex
    {
        get
        {
            if (_fileIndex is null)
            {
                var index = new WorkspaceFileIndex(Root, options: new WorkspaceEnumerationOptions { ExcludedDirectoryNames = _host.ExcludedFolders }, refreshDelay: IndexRefreshDelay);
                Changed += (_, _) => index.Invalidate();
                _excludedFoldersHandler = (_, _) => index.SetExcludedDirectoryNames(_host.ExcludedFolders);
                _host.ExcludedFoldersChanged += _excludedFoldersHandler;
                _fileIndex = index;
                if (_disposed)
                {
                    index.Dispose();
                }
            }

            return _fileIndex;
        }
    }

    /// <summary>Quiet period before the index rebuilds after a change; null for the default. Tests shorten it before first use of <see cref="FileIndex"/>.</summary>
    internal TimeSpan? IndexRefreshDelay { get; set; }

    /// <summary>Completes when no listing or operation is running (automation waits on it before a capture).</summary>
    public Task WhenIdleAsync(CancellationToken cancellationToken = default) =>
        _idle.Task.WaitAsync(cancellationToken);

    /// <summary>Lists the root and starts watching it. Called once by the window.</summary>
    internal async Task StartAsync()
    {
        _watch ??= _host.WatchFolder(Root, IsWatchExcluded);
        OnPropertyChanged(nameof(IsWatching));
        Task listed = _watch is null ? Task.CompletedTask : _host.WhenFolderListed(Root);
        bool reportsAll = listed.IsCompleted;
        await RefreshAsync().ConfigureAwait(true);
        if (!reportsAll)
        {
            _ = RefreshOnceListedAsync(listed);
        }
    }

    // What changed between the tree's listing and the watch's first one is reported by nobody (folio-o942), so the tree is listed once
    // more. Only the root and the folders the tree has listed, however big the watched tree is. Not part of the start: the first listing
    // of a big folder takes a while, and never ends when the folder cannot be read.
    private async Task RefreshOnceListedAsync(Task listed)
    {
        try
        {
            await listed.ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return; // the watch or the monitor is gone
        }

        await RefreshAsync().ConfigureAwait(true);
    }

    /// <summary>Re-lists the root and every listed folder (filters changed, or the user asked).</summary>
    public async Task RefreshAsync()
    {
        if (_disposed)
        {
            return;
        }

        Lister.InvalidateIgnoreRules();
        using IDisposable busy = Busy();
        await RefreshRootAsync().ConfigureAwait(true);
        foreach (WorkspaceItemViewModel folder in LoadedFolders(_items).ToList())
        {
            await RefreshFolderAsync(folder).ConfigureAwait(true);
        }
    }

    /// <summary>
    /// Expands the folders down to <paramref name="path"/> (listing them as needed) and selects its row. Returns the row, or null
    /// when the path is not under the root or is not shown (hidden, filtered, gone).
    /// </summary>
    public async Task<WorkspaceItemViewModel?> RevealAsync(string path, bool select = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (_disposed || Lister.RelativeOf(path) is not { Length: > 0 } relative)
        {
            return null;
        }

        using IDisposable busy = Busy();
        if (!_rootLoaded)
        {
            await RefreshRootAsync().ConfigureAwait(true);
        }

        IList<WorkspaceItemViewModel> level = _items;
        WorkspaceItemViewModel? found = null;
        string[] segments = relative.Split('/');
        for (int i = 0; i < segments.Length; i++)
        {
            found = level.FirstOrDefault(item => item.IsEntry && PathIdentity.Equals(item.Name, segments[i]));
            if (found is null)
            {
                return null;
            }

            if (i < segments.Length - 1)
            {
                if (!found.IsFolder)
                {
                    return null;
                }

                if (!found.IsLoaded)
                {
                    await RefreshFolderAsync(found).ConfigureAwait(true);
                }

                found.IsExpanded = true;
                level = found.MutableChildren;
            }
        }

        if (found is not null && select)
        {
            found.IsSelected = true;
        }

        return found;
    }

    /// <summary>
    /// True when the tree, with its current filters, does not show the entry (a hidden name, the supported-types filter, an ignored
    /// entry while ignored entries are left out): the activity feed lists only what the tree shows (ADR 0835). Uses the tree's own
    /// lister and rules; may read the <c>.gitignore</c> files of folders the tree has not listed yet (cached as for a listing).
    /// </summary>
    internal bool TreeHides(string fullPath, bool isDirectory) => !Lister.IsShown(fullPath, isDirectory, Options());

    /// <summary>Opens a file row in a tab; a folder row is expanded or collapsed instead.</summary>
    public async Task OpenAsync(WorkspaceItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Kind == WorkspaceItemKind.Folder)
        {
            item.IsExpanded = !item.IsExpanded;
            return;
        }

        if (item.Kind == WorkspaceItemKind.File)
        {
            await _host.OpenFileAsync(item.FullPath).ConfigureAwait(true);
        }
    }

    /// <summary>
    /// Asks for a name and creates an empty file in the folder of <paramref name="target"/> (the row itself when it is a folder,
    /// the root when null), then opens it. Never overwrites. Returns the new path, or null when cancelled or refused.
    /// </summary>
    public Task<string?> NewFileAsync(WorkspaceItemViewModel? target) =>
        CreateAsync(target, isFolder: false);

    /// <summary>Asks for a name and creates a folder in the folder of <paramref name="target"/>. Returns its path, or null.</summary>
    public Task<string?> NewFolderAsync(WorkspaceItemViewModel? target) =>
        CreateAsync(target, isFolder: true);

    /// <summary>
    /// Asks for a new name and renames the row's file or folder. Never overwrites an existing entry. Open tabs of the file (or of
    /// files inside the folder) follow to the new path with their unsaved text (ADR 0524). Returns true when renamed.
    /// </summary>
    public async Task<bool> RenameAsync(WorkspaceItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!item.IsEntry || _disposed || _host.Shell is not { } shell)
        {
            return false;
        }

        string oldPath = item.FullPath;
        string oldName = item.Name;
        int stem = item.IsFolder ? -1 : Path.GetFileNameWithoutExtension(oldName).Length;
        string? newName = await shell.PromptTextAsync(new TextPromptRequest(
            item.IsFolder ? "Rename folder" : "Rename file",
            $"New name for \"{oldName}\":",
            oldName,
            "Rename",
            WorkspaceFileOperations.ValidateName,
            stem is > 0 ? stem : -1)).ConfigureAwait(true);
        if (newName is null || string.Equals(newName, oldName, StringComparison.Ordinal) || _disposed)
        {
            return false;
        }

        IReadOnlyList<DocumentTabViewModel> tabs = _host.TabsUnder(oldPath);
        if (tabs.FirstOrDefault(t => t.IsBusy) is { } busyTab)
        {
            await _host.Dialogs.ShowErrorAsync(
                $"Cannot rename \"{oldName}\"",
                $"\"{busyTab.Title}\" is being saved. Try again when the save has finished. Nothing was renamed.").ConfigureAwait(true);
            return false;
        }

        string newPath;
        using (IDisposable busy = Busy())
        using (_host.PauseAutosave())
        {
            try
            {
                // On the UI thread on purpose: no save of an affected tab can start between the move and the tabs following it.
                newPath = WorkspaceFileOperations.Rename(oldPath, newName);
            }
            catch (WorkspaceOperationException ex)
            {
                await _host.Dialogs.ShowErrorAsync($"Cannot rename \"{oldName}\"", ex.Message).ConfigureAwait(true);
                return false;
            }

            _host.FollowMove(oldPath, newPath);
        }

        await RefreshParentOfAsync(oldPath).ConfigureAwait(true);
        await RevealAsync(newPath).ConfigureAwait(true);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// After confirmation moves the row's file or folder to the Recycle Bin (never deletes permanently, ADR 0522). Open tabs of
    /// it stay open with their text; the change monitor marks them deleted (SPEC 5.4). Returns true when it was recycled.
    /// </summary>
    public async Task<bool> DeleteAsync(WorkspaceItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!item.IsEntry || _disposed)
        {
            return false;
        }

        if (_host.RecycleBin is not { } bin)
        {
            await _host.Dialogs.ShowErrorAsync("Cannot delete", $"The {SystemWords.RecycleBin} is not available, so nothing was deleted.").ConfigureAwait(true);
            return false;
        }

        string path = item.FullPath;
        IReadOnlyList<DocumentTabViewModel> tabs = _host.TabsUnder(path);
        string what = item.IsFolder ? $"the folder \"{item.Name}\" and everything in it" : $"\"{item.Name}\"";
        string message = $"Move {what} to the {SystemWords.RecycleBin}? You can restore it from there.";
        if (tabs.Count > 0)
        {
            int dirty = tabs.Count(t => t.IsDirty);
            message += Environment.NewLine + Environment.NewLine + (tabs.Count == 1
                ? "It is open in a tab. The tab stays open with its text and is marked as deleted."
                : $"{tabs.Count} open tabs show files from it. They stay open with their text and are marked as deleted.");
            if (dirty > 0)
            {
                message += " Unsaved changes are kept.";
            }
        }

        if (!await _host.Dialogs.ConfirmAsync(new ConfirmRequest($"Move to {SystemWords.RecycleBin}", message, $"Move to {SystemWords.RecycleBin}")).ConfigureAwait(true))
        {
            return false;
        }

        using (IDisposable busy = Busy())
        {
            try
            {
                await bin.RecycleAsync(path).ConfigureAwait(true);
            }
            catch (RecycleBinException ex)
            {
                await _host.Dialogs.ShowErrorAsync($"Could not delete \"{item.Name}\"", ex.Message).ConfigureAwait(true);
                return false;
            }
        }

        await RefreshParentOfAsync(path).ConfigureAwait(true);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Shows the row's file or folder (the root when null) in File Explorer.</summary>
    public bool RevealInExplorer(WorkspaceItemViewModel? item) =>
        _host.Shell?.RevealInExplorer(item is { IsEntry: true } ? item.FullPath : Root) ?? false;

    /// <summary>Copies the row's full path (the root when null).</summary>
    public Task CopyPathAsync(WorkspaceItemViewModel? item) =>
        _host.Clipboard.SetTextAsync(item is { IsEntry: true } ? item.FullPath : Root);

    /// <summary>Collapses every folder.</summary>
    public void CollapseAll()
    {
        foreach (WorkspaceItemViewModel folder in AllFolders(_items))
        {
            folder.IsExpanded = false;
        }
    }

    /// <summary>
    /// A change under a watched folder (the app's change monitor, ADR 0523). The folders it touches are re-listed if they were
    /// listed already; a change to an ignore file re-reads the rules and re-lists every listed folder. Changes that arrive while
    /// a re-list runs are coalesced into the next pass.
    /// </summary>
    public void OnFolderChange(FolderEntryChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (_disposed)
        {
            return;
        }

        bool rules = IgnoreRules.IsIgnoreFile(change.Path) || (change.OldPath is { } old && IgnoreRules.IsIgnoreFile(old));
        // Quick Open's index leaves the skipped folders out, so a children-only event (folio-y2u.10) does not touch it.
        if (!change.ChildrenOnly)
        {
            _fileIndex?.Invalidate(
                change.Path,
                affectsList: change.Kind != FolderEntryChangeKind.Changed || rules,
                isDirectory: change.IsDirectory,
                deleted: change.Kind == FolderEntryChangeKind.Deleted);
        }
        if (rules)
        {
            _pendingFolders.Add(Root);
            _pendingFolders.Add("*");
            Lister.InvalidateIgnoreRules(); // now, not when the re-list gets to it: the activity feed asks the rules at once
            IgnoreRulesChanged?.Invoke(this, EventArgs.Empty);
        }

        foreach (string? path in new[] { change.Path, change.OldPath })
        {
            if (path is not null && Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path)) is { } parent)
            {
                _pendingFolders.Add(parent);
            }
        }

        if (!_drainingChanges)
        {
            _ = DrainChangesAsync();
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_excludedFoldersHandler is not null)
        {
            _host.ExcludedFoldersChanged -= _excludedFoldersHandler;
        }

        _fileIndex?.Dispose();
        _watch?.Dispose();
        _watch = null;
        foreach (IDisposable childWatch in _childWatches.Values)
        {
            childWatch.Dispose();
        }

        _childWatches.Clear();
        _idle.TrySetResult();
    }

    internal void LoadFolderInBackground(WorkspaceItemViewModel folder) => _ = LoadFolderAsync(folder);

    /// <summary>A folder row was expanded or collapsed: start or stop the children-only watches of skipped folders.</summary>
    internal void OnExpansionChanged() => SyncChildWatches();

    /// <summary>True while this tree watches the direct children of <paramref name="folder"/> (routing, folio-y2u.10).</summary>
    internal bool WatchesChildrenOf(string folder) => _childWatches.ContainsKey(PathPolicy.Normalize(folder));

    internal void OnItemSelectionChanged(WorkspaceItemViewModel item, bool selected)
    {
        if (selected)
        {
            if (_selected is { } previous && !ReferenceEquals(previous, item))
            {
                previous.IsSelected = false;
            }

            _selected = item;
            OnPropertyChanged(nameof(SelectedItem));
        }
        else if (ReferenceEquals(_selected, item))
        {
            _selected = null;
            OnPropertyChanged(nameof(SelectedItem));
        }
    }

    private static TaskCompletionSource CompletedIdle()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        done.SetResult();
        return done;
    }

    // The workspace watch does not descend into the default skipped folders (node_modules, .git, bin, obj), which can be huge and
    // busy (ADR 0523); an expanded one gets a children-only watch instead (SyncChildWatches, folio-y2u.10). The folder itself is
    // still reported (folio-844), so its row appears or goes as npm install or rm -rf node_modules runs.
    private static bool IsWatchExcluded(string fullPath) =>
        WorkspaceDefaults.ExcludedDirectoryNames.Contains(Path.GetFileName(fullPath), StringComparer.OrdinalIgnoreCase);

    // The workspace watch skips node_modules, .git, bin and obj (ADR 0523), so a skipped folder the user has expanded gets a watch
    // of its own direct children (folio-y2u.10, ADR 0523 addendum): only while it, and every folder above it, is expanded, so the
    // number of watches follows what the tree shows, never the size of the folder. A watch that starts for a folder listed earlier
    // re-lists it, since nothing watched it in between. Runs on every expand/collapse and after rows are added or removed.
    private void SyncChildWatches()
    {
        if (_disposed)
        {
            return;
        }

        var wanted = new Dictionary<string, WorkspaceItemViewModel>(PathPolicy.Comparer);
        CollectExpandedSkipped(_items, insideSkipped: false, wanted);
        foreach (string key in _childWatches.Keys.Where(k => !wanted.ContainsKey(k)).ToList())
        {
            _childWatches.Remove(key, out IDisposable? handle);
            handle?.Dispose();
        }

        bool relist = false;
        foreach ((string key, WorkspaceItemViewModel folder) in wanted)
        {
            if (_childWatches.ContainsKey(key) || _host.WatchFolderChildren(folder.FullPath) is not { } handle)
            {
                continue;
            }

            _childWatches[key] = handle;
            if (folder.IsLoaded && folder.HasListing)
            {
                _pendingFolders.Add(folder.FullPath);
                relist = true;
            }

            if (_host.WhenFolderChildrenListed(folder.FullPath) is { IsCompleted: false } listed)
            {
                _ = RelistOnceListedAsync(key, handle, folder.FullPath, listed);
            }
        }

        if (relist && !_drainingChanges)
        {
            _ = DrainChangesAsync();
        }
    }

    // As RefreshOnceListedAsync, for the watch of one skipped folder (folio-xrtg).
    private async Task RelistOnceListedAsync(string key, IDisposable watch, string folder, Task listed)
    {
        try
        {
            await listed.ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (_disposed || !_childWatches.TryGetValue(key, out IDisposable? current) || !ReferenceEquals(current, watch))
        {
            return; // collapsed meanwhile, or watched anew
        }

        _pendingFolders.Add(folder);
        if (!_drainingChanges)
        {
            _ = DrainChangesAsync();
        }
    }

    private static void CollectExpandedSkipped(IEnumerable<WorkspaceItemViewModel> items, bool insideSkipped, Dictionary<string, WorkspaceItemViewModel> wanted)
    {
        foreach (WorkspaceItemViewModel item in items)
        {
            if (!item.IsFolder || !item.IsExpanded)
            {
                continue;
            }

            bool skipped = insideSkipped || IsWatchExcluded(item.FullPath);
            if (skipped)
            {
                wanted[PathPolicy.Normalize(item.FullPath)] = item;
            }

            CollectExpandedSkipped(item.MutableChildren, skipped, wanted);
        }
    }

    private static IEnumerable<WorkspaceItemViewModel> AllFolders(IEnumerable<WorkspaceItemViewModel> items)    {
        foreach (WorkspaceItemViewModel item in items.Where(i => i.IsFolder).ToList())
        {
            yield return item;
            foreach (WorkspaceItemViewModel inner in AllFolders(item.MutableChildren))
            {
                yield return inner;
            }
        }
    }

    private static IEnumerable<WorkspaceItemViewModel> LoadedFolders(IEnumerable<WorkspaceItemViewModel> items) =>
        AllFolders(items).Where(f => f.IsLoaded);

    private WorkspaceTreeOptions Options() => new()
    {
        ShowHidden = _showHidden,
        ShowIgnored = _showIgnored,
        FileFilter = _showSupportedOnly ? FormatInfo.IsKnownExtension : null,
    };

    private async Task<string?> CreateAsync(WorkspaceItemViewModel? target, bool isFolder)
    {
        if (_disposed || _host.Shell is not { } shell)
        {
            return null;
        }

        string folder = target switch
        {
            { Kind: WorkspaceItemKind.Folder } f => f.FullPath,
            { Kind: WorkspaceItemKind.File, Parent: { } p } => p.FullPath,
            _ => Root,
        };
        string? name = await shell.PromptTextAsync(new TextPromptRequest(
            isFolder ? "New folder" : "New file",
            $"Name of the new {(isFolder ? "folder" : "file")} in \"{(Lister.RelativeOf(folder) is { Length: > 0 } rel ? rel : Name)}\":",
            string.Empty,
            "Create",
            WorkspaceFileOperations.ValidateName)).ConfigureAwait(true);
        if (name is null || _disposed)
        {
            return null;
        }

        string created;
        using (IDisposable busy = Busy())
        {
            try
            {
                created = isFolder ? WorkspaceFileOperations.CreateFolder(folder, name) : WorkspaceFileOperations.CreateFile(folder, name);
            }
            catch (WorkspaceOperationException ex)
            {
                await _host.Dialogs.ShowErrorAsync($"Cannot create \"{name}\"", ex.Message).ConfigureAwait(true);
                return null;
            }
        }

        await RefreshParentOfAsync(created).ConfigureAwait(true);
        await RevealAsync(created).ConfigureAwait(true);
        Changed?.Invoke(this, EventArgs.Empty);
        if (!isFolder)
        {
            await _host.OpenFileAsync(created).ConfigureAwait(true);
        }

        return created;
    }

    private async Task DrainChangesAsync()
    {
        _drainingChanges = true;
        try
        {
            using IDisposable busy = Busy();
            while (_pendingFolders.Count > 0 && !_disposed)
            {
                bool all = _pendingFolders.Remove("*");
                string[] folders = [.. _pendingFolders];
                _pendingFolders.Clear();
                if (all)
                {
                    Lister.InvalidateIgnoreRules();
                    await RefreshRootAsync().ConfigureAwait(true);
                    foreach (WorkspaceItemViewModel folder in LoadedFolders(_items).ToList())
                    {
                        await RefreshFolderAsync(folder).ConfigureAwait(true);
                    }

                    continue;
                }

                foreach (string folder in folders)
                {
                    await RefreshPathAsync(folder).ConfigureAwait(true);
                }
            }
        }
        finally
        {
            _drainingChanges = false;
        }
    }

    private Task RefreshParentOfAsync(string path) =>
        Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path)) is { } parent ? RefreshPathAsync(parent) : Task.CompletedTask;

    // Re-lists the folder at a path if its rows are listed: the root, or a listed folder row.
    private async Task RefreshPathAsync(string folder)
    {
        if (Lister.RelativeOf(folder) is not { } relative)
        {
            return;
        }

        if (relative.Length == 0)
        {
            await RefreshRootAsync().ConfigureAwait(true);
            return;
        }

        IList<WorkspaceItemViewModel> level = _items;
        WorkspaceItemViewModel? node = null;
        foreach (string segment in relative.Split('/'))
        {
            node = level.FirstOrDefault(i => i.IsFolder && PathIdentity.Equals(i.Name, segment));
            if (node is not { IsLoaded: true })
            {
                return; // Not listed yet: it is listed fresh when expanded.
            }

            level = node.MutableChildren;
        }

        if (node is not null)
        {
            await RefreshFolderAsync(node).ConfigureAwait(true);
        }
    }

    private async Task LoadFolderAsync(WorkspaceItemViewModel folder)
    {
        using IDisposable busy = Busy();
        await RefreshFolderAsync(folder).ConfigureAwait(true);
    }

    private async Task RefreshRootAsync(bool isRetry = false)
    {
        int version = ++_rootVersion;
        WorkspaceTreeOptions options = Options();
        Listing listing = await ListAsync(Root, options).ConfigureAwait(true);
        if (_disposed || version != _rootVersion)
        {
            return;
        }

        _rootLoaded = true;
        if (listing.Entries is { } entries)
        {
            _rootRetries = 0;
            Error = null;
            Reconcile(_items, null, entries);
            return;
        }

        if (listing.Gone)
        {
            // Confirmed missing (re-checked): the only failure that removes rows.
            _rootRetries = 0;
            Error = listing.Message;
            Reconcile(_items, null, []);
            return;
        }

        // A listing that failed says nothing about what is in the folder: keep the rows, expansion and selection, show the
        // problem, and try again later (folio-fk3, same rule as the change monitor, ADR 0340 folio-pfn).
        Error = _items.Count > 0 ? listing.Message + " Showing the last listing." : listing.Message;
        int done = isRetry ? _rootRetries : 0;
        if (done < MaxListingRetries && !_rootRetryPending)
        {
            _rootRetries = done + 1;
            _rootRetryPending = true;
            _ = RetryAfterAsync(done, async () =>
            {
                _rootRetryPending = false;
                await RefreshRootAsync(isRetry: true).ConfigureAwait(true);
            }, () => _rootRetryPending = false);
        }
    }

    private async Task RefreshFolderAsync(WorkspaceItemViewModel folder, bool isRetry = false)
    {
        int version = ++folder.LoadVersion;
        WorkspaceTreeOptions options = Options();
        Listing listing = await ListAsync(folder.FullPath, options).ConfigureAwait(true);
        if (_disposed || version != folder.LoadVersion)
        {
            return;
        }

        folder.MarkLoaded();
        if (listing.Entries is { } entries)
        {
            folder.RetryAttempts = 0;
            folder.MarkListed();
            folder.Warning = null;
            Reconcile(folder.MutableChildren, folder, entries);
            return;
        }

        if (listing.Gone || !folder.HasListing)
        {
            // Gone (re-checked), or never listed so there is nothing to keep: the error row stands in for the contents.
            ObservableCollection<WorkspaceItemViewModel> children = folder.MutableChildren;
            foreach (WorkspaceItemViewModel removed in children.ToList())
            {
                Deselect(removed);
            }

            children.Clear();
            children.Add(WorkspaceItemViewModel.Placeholder(folder, WorkspaceItemKind.Error, listing.Message));
            SyncChildWatches();
            folder.Warning = null;
            if (listing.Gone)
            {
                folder.RetryAttempts = 0;
                return;
            }
        }
        else
        {
            folder.Warning = listing.Message + " Showing the last listing.";
        }

        int done = isRetry ? folder.RetryAttempts : 0;
        if (done < MaxListingRetries && !folder.RetryPending)
        {
            folder.RetryAttempts = done + 1;
            folder.RetryPending = true;
            _ = RetryAfterAsync(done, async () =>
            {
                folder.RetryPending = false;
                await RefreshFolderAsync(folder, isRetry: true).ConfigureAwait(true);
            }, () => folder.RetryPending = false);
        }
    }

    // Waits the backoff for attempt `done` (doubling, capped), then runs the re-list under Busy. Never loops: the caller counts attempts.
    private async Task RetryAfterAsync(int done, Func<Task> refresh, Action cancelled)
    {
        TimeSpan delay = TimeSpan.FromTicks(Math.Min(RetryInitialDelay.Ticks << Math.Min(done, 16), MaxRetryDelay.Ticks));
        await RetryDelay(delay).ConfigureAwait(true);
        if (_disposed)
        {
            cancelled();
            return;
        }

        using IDisposable busy = Busy();
        await refresh().ConfigureAwait(true);
    }

    private readonly record struct Listing(IReadOnlyList<WorkspaceTreeEntry>? Entries, string Message, bool Gone);

    private async Task<Listing> ListAsync(string folder, WorkspaceTreeOptions options)
    {
        try
        {
            return new Listing(await Task.Run(() => Lister.List(folder, options)).ConfigureAwait(true), string.Empty, false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Only a folder that is confirmed absent by a second look is gone; anything else (sharing violation, access denied, a
            // not-found that the re-check contradicts) is a failed listing, not an empty folder.
            bool gone = ex is DirectoryNotFoundException && !await Task.Run(() => Lister.FolderExists(folder)).ConfigureAwait(true);
            return new Listing(null, gone ? "This folder no longer exists." : $"Cannot list this folder: {ex.Message}", gone);
        }
    }

    // How a listed entry finds its row: folder or file, and the name; as written first, for a folder that holds two names that
    // differ only in letter case. Rows that are no entry ("Loading...", an error) match nothing.
    private static readonly ListSyncKey<WorkspaceItemViewModel, WorkspaceTreeEntry>[] RowKeys =
    [
        new(row => row.IsEntry ? (row.IsFolder, row.Name) : row, entry => (entry.IsDirectory, entry.Name)),
        new(row => row.IsEntry ? (row.IsFolder, PathIdentity.CaseKey(row.Name)) : row, entry => (entry.IsDirectory, PathIdentity.CaseKey(entry.Name))),
    ];

    // Makes `target` show `entries` in order, keeping the rows (and their expansion and selection) of entries that are still
    // there. One collection change per row that came or went: a temp file that appears and goes in a big folder moves no other row.
    private void Reconcile(ObservableCollection<WorkspaceItemViewModel> target, WorkspaceItemViewModel? parent, IReadOnlyList<WorkspaceTreeEntry> entries)
    {
        ListSync.Update(
            target,
            entries,
            RowKeys,
            samePlace: (_, _) => true,
            create: entry => new WorkspaceItemViewModel(this, parent, entry),
            update: (row, entry) => row.Update(entry),
            removed: Deselect);
        SyncChildWatches(); // a removed or renamed skipped folder's watch stops; a renamed one's starts under the new path
    }

    private void Deselect(WorkspaceItemViewModel removed)
    {
        if (_selected is { } selected
            && (ReferenceEquals(selected, removed) || (removed.IsFolder && WorkspaceFileOperations.IsSameOrUnder(selected.FullPath, removed.FullPath))))
        {
            selected.IsSelected = false;
        }
    }

    private IDisposable Busy()
    {
        if (_busy++ == 0)
        {
            if (_idle.Task.IsCompleted)
            {
                _idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            OnPropertyChanged(nameof(IsBusy));
        }

        return new BusyScope(this);
    }

    private void EndBusy()
    {
        if (--_busy == 0)
        {
            _idle.TrySetResult();
            OnPropertyChanged(nameof(IsBusy));
        }
    }

    private sealed class BusyScope(WorkspaceViewModel owner) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (!_done)
            {
                _done = true;
                owner.EndBusy();
            }
        }
    }
}
