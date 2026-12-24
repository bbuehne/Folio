using Folio.Core.Watching;
using Folio.Core.Workspace;
using Folio.ViewModels.Documents;
using Folio.ViewModels.ExternalChanges;
using Folio.ViewModels.Shell;
using Folio.ViewModels.Workspace;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>Like <see cref="ListingOnlyHost"/>, but records the children-only watches the tree asks for (folio-y2u.10).</summary>
internal sealed class ChildWatchHost : IWorkspaceHost
{
    public List<(string Folder, FakeChangeSource.FakeWatch Handle)> ChildWatches { get; } = [];

    public IEnumerable<string> LiveChildWatches => ChildWatches.Where(w => !w.Handle.Disposed).Select(w => w.Folder);

    public IDialogService Dialogs => throw new NotSupportedException();

    public IWorkspaceShell? Shell => null;

    public IRecycleBin? RecycleBin => null;

    public IClipboard Clipboard => throw new NotSupportedException();

    public Task OpenFileAsync(string path) => Task.CompletedTask;

    public IReadOnlyList<DocumentTabViewModel> TabsUnder(string path) => [];

    public void FollowMove(string oldPath, string newPath)
    {
    }

    public IDisposable? WatchFolder(string root, Func<string, bool> exclude) => null;

    public IDisposable? WatchFolderChildren(string folder)
    {
        var handle = new FakeChangeSource.FakeWatch(folder, null);
        ChildWatches.Add((folder, handle));
        return handle;
    }

    /// <summary>The first listing of every children-only watch; done from the start unless a test replaces it.</summary>
    public Task ChildrenListed { get; set; } = Task.CompletedTask;

    public Task WhenFolderChildrenListed(string folder) => ChildrenListed;

    public IDisposable? PauseAutosave() => null;
}

/// <summary>Listings wait while <see cref="Hold"/> is set, so a test can deliver events while a re-list is under way without racing it.</summary>
internal sealed class GatedWorkspaceFileSystem(IWorkspaceFileSystem inner) : IWorkspaceFileSystem, IDisposable
{
    private readonly ManualResetEventSlim _open = new(initialState: true);

    public bool Hold
    {
        set
        {
            if (value)
            {
                _open.Reset();
            }
            else
            {
                _open.Set();
            }
        }
    }

    public IEnumerable<WorkspaceEntry> EnumerateDirectory(string directoryPath)
    {
        Assert.True(_open.Wait(TimeSpan.FromSeconds(30)), "The listing gate was never opened.");
        return inner.EnumerateDirectory(directoryPath);
    }

    public byte[] ReadFile(string filePath, long maxBytes) => inner.ReadFile(filePath, maxBytes);

    public bool DirectoryExists(string path) => inner.DirectoryExists(path);

    public bool FileExists(string path) => inner.FileExists(path);

    public void Dispose() => _open.Dispose();
}

/// <summary>
/// Live updates inside the always-skipped folders (folio-y2u.10, ADR 0523 addendum): the workspace watch skips node_modules,
/// .git, bin and obj, so the tree asks for a watch of an expanded skipped folder's direct children while it is shown, re-lists it
/// on its events (coalesced), stops the watch when it is collapsed, follows the listing-failure rules (folio-fk3), and the
/// activity feed never sees these events (ADR 0835).
/// </summary>
public sealed class WorkspaceSkippedFolderWatchTests : IDisposable
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(30);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-y2u10-" + Guid.NewGuid().ToString("N"));
    private readonly FlakyWorkspaceFileSystem _fs = new();
    private readonly GatedWorkspaceFileSystem _gate;
    private readonly ChildWatchHost _host = new();
    private readonly List<TaskCompletionSource> _delays = [];

    public WorkspaceSkippedFolderWatchTests()
    {
        Directory.CreateDirectory(_root);
        NodeModules = Path.Combine(_root, "node_modules");
        _gate = new GatedWorkspaceFileSystem(_fs);
    }

    private string NodeModules { get; }

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose()
    {
        _gate.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string Write(string relative, string text = "x\n")
    {
        string path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private async Task<WorkspaceViewModel> OpenAsync()
    {
        var workspace = new WorkspaceViewModel(_root, _host, _gate)
        {
            RetryDelay = _ =>
            {
                var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                lock (_delays)
                {
                    _delays.Add(gate);
                }

                return gate.Task;
            },
        };
        await workspace.StartAsync().WaitAsync(WaitLimit, Ct);
        await IdleAsync(workspace);
        return workspace;
    }

    private static async Task IdleAsync(WorkspaceViewModel workspace) => await workspace.WhenIdleAsync(Ct).WaitAsync(WaitLimit, Ct);

    private static List<string> Names(IEnumerable<WorkspaceItemViewModel> items) => [.. items.Select(i => i.Name)];

    private static WorkspaceItemViewModel Row(IEnumerable<WorkspaceItemViewModel> items, string name) => items.Single(i => i.Name == name);

    private async Task<WorkspaceItemViewModel> ExpandAsync(WorkspaceViewModel workspace, IEnumerable<WorkspaceItemViewModel> level, string name)
    {
        WorkspaceItemViewModel row = Row(level, name);
        row.IsExpanded = true;
        await IdleAsync(workspace);
        return row;
    }

    private FolderEntryChange Child(string path, FolderEntryChangeKind kind, bool isDirectory = false, string? oldPath = null) =>
        new(DateTimeOffset.UtcNow, PathPolicy.Normalize(NodeModules), path, kind, isDirectory, oldPath, ChildrenOnly: true);

    [Fact]
    public async Task Expanding_a_skipped_folder_watches_its_direct_children_and_collapsing_stops_the_watch()
    {
        Write("node_modules/left-pad/index.js");
        Write("docs/a.md");
        using WorkspaceViewModel workspace = await OpenAsync();
        Assert.Empty(_host.ChildWatches); // collapsed: nothing beyond the workspace watch

        await ExpandAsync(workspace, workspace.Items, "docs");
        Assert.Empty(_host.ChildWatches); // the workspace watch covers docs

        await ExpandAsync(workspace, workspace.Items, "node_modules");
        Assert.Equal([NodeModules], _host.LiveChildWatches);
        Assert.True(workspace.WatchesChildrenOf(NodeModules));

        Row(workspace.Items, "node_modules").IsExpanded = false;
        Assert.Empty(_host.LiveChildWatches);
        Assert.False(workspace.WatchesChildrenOf(NodeModules));
        Assert.Empty(workspace.ChildWatchFolders);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_changed_before_the_watch_of_a_skipped_folder_was_ready_shows_once_it_is(bool collapsed)
    {
        using var ui = new Editor.TestUiThread(); // the tree belongs to one thread, as in the app
        Write("node_modules/left-pad/index.js");
        var listed = new TaskCompletionSource();
        _host.ChildrenListed = listed.Task;
        await ui.RunAsync(async () =>
        {
            using WorkspaceViewModel workspace = await OpenAsync();
            WorkspaceItemViewModel nm = await ExpandAsync(workspace, workspace.Items, "node_modules");
            Write("node_modules/zod/index.js");
            nm.IsExpanded = !collapsed;

            listed.SetResult(); // the watch takes zod as known, so no change is ever reported for it
            if (!collapsed)
            {
                await Editor.TestUiThread.UntilAsync(() => nm.Children.Count == 2, "the new folder");
            }

            await IdleAsync(workspace);
            Assert.Equal(collapsed ? ["left-pad"] : ["left-pad", "zod"], Names(nm.Children)); // collapsed: listed again when it is expanded
        });
    }

    [Fact]
    public async Task Creating_deleting_and_renaming_children_of_an_expanded_skipped_folder_updates_its_rows()
    {
        string lockFile = Write("node_modules/.package-lock.json", "{}");
        Write("node_modules/left-pad/index.js");
        using WorkspaceViewModel workspace = await OpenAsync();
        workspace.ShowHidden = true;
        await IdleAsync(workspace);
        WorkspaceItemViewModel nm = await ExpandAsync(workspace, workspace.Items, "node_modules");
        WorkspaceItemViewModel leftPad = Row(nm.Children, "left-pad");
        Assert.Equal(["left-pad", ".package-lock.json"], Names(nm.Children));

        string created = Write("node_modules/zod/index.js");
        workspace.OnFolderChange(Child(Path.GetDirectoryName(created)!, FolderEntryChangeKind.Created, isDirectory: true));
        await IdleAsync(workspace);
        Assert.Equal(["left-pad", "zod", ".package-lock.json"], Names(nm.Children));

        File.Delete(lockFile);
        workspace.OnFolderChange(Child(lockFile, FolderEntryChangeKind.Deleted));
        await IdleAsync(workspace);
        Assert.Equal(["left-pad", "zod"], Names(nm.Children));

        string renamed = Path.Combine(NodeModules, "right-pad");
        Directory.Move(leftPad.FullPath, renamed);
        workspace.OnFolderChange(Child(renamed, FolderEntryChangeKind.Renamed, isDirectory: true, oldPath: leftPad.FullPath));
        await IdleAsync(workspace);
        Assert.Equal(["right-pad", "zod"], Names(nm.Children));
        Assert.True(nm.IsExpanded);
    }

    [Fact]
    public async Task Only_visible_expanded_skipped_folders_are_watched_and_a_rewatched_folder_is_listed_again()
    {
        Write("node_modules/left-pad/lib/x.js");
        using WorkspaceViewModel workspace = await OpenAsync();
        WorkspaceItemViewModel nm = await ExpandAsync(workspace, workspace.Items, "node_modules");
        WorkspaceItemViewModel leftPad = await ExpandAsync(workspace, nm.Children, "left-pad");
        string leftPadPath = leftPad.FullPath;
        Assert.Equal([NodeModules, leftPadPath], _host.LiveChildWatches.Order(StringComparer.Ordinal));

        // Collapsing node_modules hides left-pad too: both watches stop, though left-pad itself stays expanded.
        nm.IsExpanded = false;
        Assert.Empty(_host.LiveChildWatches);
        Assert.True(leftPad.IsExpanded);

        // Changes while nothing watched them are picked up when the folders are shown again.
        Write("node_modules/left-pad/README.md");
        int before = _fs.ListCount(leftPadPath);
        nm.IsExpanded = true;
        await IdleAsync(workspace);

        Assert.Equal([NodeModules, leftPadPath], _host.LiveChildWatches.Order(StringComparer.Ordinal));
        Assert.Equal(before + 1, _fs.ListCount(leftPadPath));
        Assert.Equal(["lib", "README.md"], Names(leftPad.Children));
    }

    [Fact]
    public async Task A_removed_skipped_folder_row_loses_its_watch_and_closing_the_workspace_stops_them_all()
    {
        Write("node_modules/left-pad/index.js");
        Write("bin/tool.exe");
        WorkspaceViewModel workspace = await OpenAsync();
        await ExpandAsync(workspace, workspace.Items, "node_modules");
        await ExpandAsync(workspace, workspace.Items, "bin");
        Assert.Equal(2, _host.LiveChildWatches.Count());

        Directory.Delete(Path.Combine(_root, "bin"), recursive: true);
        await workspace.RefreshAsync().WaitAsync(WaitLimit, Ct);
        Assert.Equal([NodeModules], _host.LiveChildWatches);

        workspace.Dispose();
        Assert.Empty(_host.LiveChildWatches);
    }

    [Fact]
    public async Task A_storm_of_child_events_is_coalesced_into_a_few_listings()
    {
        for (int i = 0; i < 5; i++)
        {
            Write($"node_modules/pkg{i}/index.js");
        }

        using WorkspaceViewModel workspace = await OpenAsync();
        WorkspaceItemViewModel nm = await ExpandAsync(workspace, workspace.Items, "node_modules");
        int before = _fs.ListCount(NodeModules);

        // What an npm install looks like after the monitor's own coalescing: many events for one folder, back to back. The first
        // starts a re-list; the gate holds it, so the rest arrive while it runs (as on the UI thread) and wait for one more pass.
        _gate.Hold = true;
        for (int i = 0; i < 400; i++)
        {
            workspace.OnFolderChange(Child(Path.Combine(NodeModules, $"pkg{i % 5}"), FolderEntryChangeKind.Created, isDirectory: true));
        }

        _gate.Hold = false;
        await IdleAsync(workspace);

        Assert.Equal(2, _fs.ListCount(NodeModules) - before);
        Assert.Equal(["pkg0", "pkg1", "pkg2", "pkg3", "pkg4"], Names(nm.Children));
    }

    [Fact]
    public async Task A_failed_listing_inside_the_skipped_folder_keeps_its_rows_and_retries_like_any_folder()
    {
        Write("node_modules/left-pad/index.js");
        using WorkspaceViewModel workspace = await OpenAsync();
        WorkspaceItemViewModel nm = await ExpandAsync(workspace, workspace.Items, "node_modules");
        WorkspaceItemViewModel leftPad = Row(nm.Children, "left-pad");
        leftPad.IsSelected = true;

        _fs.Fail(NodeModules, new IOException("sharing violation"));
        string created = Write("node_modules/zod/index.js");
        workspace.OnFolderChange(Child(Path.GetDirectoryName(created)!, FolderEntryChangeKind.Created, isDirectory: true));
        await IdleAsync(workspace);

        Assert.Same(leftPad, Assert.Single(nm.Children)); // unknown, not empty (folio-fk3)
        Assert.Same(leftPad, workspace.SelectedItem);
        Assert.Contains("sharing violation", nm.Warning, StringComparison.Ordinal);
        Assert.True(workspace.WatchesChildrenOf(NodeModules));
        TaskCompletionSource retry;
        lock (_delays)
        {
            retry = Assert.Single(_delays);
        }

        _fs.Heal(NodeModules);
        retry.SetResult();
        await Task.Delay(50, Ct);
        await IdleAsync(workspace);

        Assert.Null(nm.Warning);
        Assert.Equal(["left-pad", "zod"], Names(nm.Children));
        Assert.Same(leftPad, workspace.SelectedItem);
    }
}

/// <summary>
/// The app's side of folio-y2u.10: children-only events reach only the tree holding that watch, never the activity feed (ADR 0835),
/// and nothing is processed for a folder after it was collapsed.
/// </summary>
public sealed class SkippedFolderEventRoutingTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeFolderChangeSource _source = new();
    private readonly ExternalChangeService _service;
    private readonly string _root;

    public SkippedFolderEventRoutingTests()
    {
        _t.App.ActivityTime = _time;
        _service = new ExternalChangeService(
            _source, _t.Dispatcher, _t.Dialogs, _t.App.CloseTabFromNoticeAsync, null, NullLogger.Instance, _time, null, startReader: false);
        _t.App.AttachChangeMonitor(_service);
        _root = _t.Temp.File("ws");
        Directory.CreateDirectory(_root);
    }

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose()
    {
        _t.Dispose();
        _source.Dispose();
    }

    private string Write(string relative, string text = "x\n")
    {
        string path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private Task DeliverChildAsync(string folder, string path) =>
        _service.DeliverAsync(new FolderEntryChange(
            _time.GetUtcNow(), PathPolicy.Normalize(folder), path, FolderEntryChangeKind.Created, false, Length: 2, ChildrenOnly: true));

    [Fact]
    public async Task Child_events_update_the_tree_that_watches_the_folder_but_never_the_activity_feed_and_stop_after_collapse()
    {
        Write("node_modules/left-pad/index.js");
        WindowViewModel window = _t.App.NewWindow();
        WindowViewModel other = _t.App.NewWindow();
        await window.OpenFolderAsync(_root);
        WorkspaceViewModel workspace = window.Workspace!;
        await workspace.WhenIdleAsync(Ct);
        string nodeModules = Path.Combine(_root, "node_modules");

        WorkspaceItemViewModel nm = workspace.Items.Single(i => i.Name == "node_modules");
        nm.IsExpanded = true;
        await workspace.WhenIdleAsync(Ct);
        (string watched, FakeChangeSource.FakeWatch handle) = Assert.Single(_source.ChildWatches);
        Assert.Equal(nodeModules, watched);

        // A file the workspace watch reports does reach the feed, so the feed is listening.
        string report = Write("report.md");
        await _service.DeliverAsync(new FolderEntryChange(_time.GetUtcNow(), PathPolicy.Normalize(_root), report, FolderEntryChangeKind.Created, false, Length: 2));
        await workspace.WhenIdleAsync(Ct);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(["report.md"], window.ActivityFeed.Rows.Select(r => r.Name));

        await DeliverChildAsync(nodeModules, Write("node_modules/agent-notes.md"));
        await workspace.WhenIdleAsync(Ct);
        _time.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(["left-pad", "agent-notes.md"], nm.Children.Select(c => c.Name));
        Assert.Equal(["report.md"], window.ActivityFeed.Rows.Select(r => r.Name)); // no node_modules row in the feed
        Assert.Empty(other.ActivityFeed.Rows);

        nm.IsExpanded = false;
        Assert.True(handle.Disposed);
        await DeliverChildAsync(nodeModules, Write("node_modules/late.md")); // a late event from the stopped watch
        await workspace.WhenIdleAsync(Ct);

        _time.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(["left-pad", "agent-notes.md"], nm.Children.Select(c => c.Name)); // not re-listed
        Assert.Equal(["report.md"], window.ActivityFeed.Rows.Select(r => r.Name));
    }
}

/// <summary>
/// folio-844: the workspace watch reports a skipped folder itself appearing, going or being renamed (never what is inside it). The
/// tree's row follows at once, an expanded one that goes loses its children-only watch, and the activity feed lists none of it
/// (ADR 0835: it lists files only, and never files inside node_modules, .git, bin or obj).
/// </summary>
public sealed class SkippedFolderItselfTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeFolderChangeSource _source = new();
    private readonly ExternalChangeService _service;
    private readonly string _root;

    public SkippedFolderItselfTests()
    {
        _t.App.ActivityTime = _time;
        _service = new ExternalChangeService(
            _source, _t.Dispatcher, _t.Dialogs, _t.App.CloseTabFromNoticeAsync, null, NullLogger.Instance, _time, null, startReader: false);
        _t.App.AttachChangeMonitor(_service);
        _root = _t.Temp.File("ws");
        Directory.CreateDirectory(_root);
    }

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose()
    {
        _t.Dispose();
        _source.Dispose();
    }

    private string Write(string relative, string text = "x\n")
    {
        string path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    // An event of the workspace's own (recursive) watch, as the monitor reports it.
    private async Task DeliverAsync(WorkspaceViewModel workspace, string path, FolderEntryChangeKind kind, string? oldPath = null)
    {
        await _service.DeliverAsync(new FolderEntryChange(_time.GetUtcNow(), PathPolicy.Normalize(_root), path, kind, IsDirectory: true, oldPath));
        await workspace.WhenIdleAsync(Ct);
        _time.Advance(TimeSpan.FromSeconds(1));
    }

    private async Task<(WindowViewModel Window, WorkspaceViewModel Workspace)> OpenAsync()
    {
        WindowViewModel window = _t.App.NewWindow();
        await window.OpenFolderAsync(_root);
        WorkspaceViewModel workspace = window.Workspace!;
        await workspace.WhenIdleAsync(Ct);
        return (window, workspace);
    }

    [Theory]
    [InlineData("")]
    [InlineData("docs")]
    public async Task A_skipped_folder_appearing_and_going_updates_the_tree_at_once_and_never_the_feed(string parent)
    {
        Write("docs/a.md");
        (WindowViewModel window, WorkspaceViewModel workspace) = await OpenAsync();
        IReadOnlyList<WorkspaceItemViewModel> level = workspace.Items;
        if (parent.Length > 0)
        {
            WorkspaceItemViewModel folder = workspace.Items.Single(i => i.Name == parent);
            folder.IsExpanded = true;
            await workspace.WhenIdleAsync(Ct);
            level = folder.Children;
        }

        string nm = Path.Combine(_root, parent, "node_modules");
        Write(Path.Combine(parent, "node_modules", "left-pad", "index.js"));
        await DeliverAsync(workspace, nm, FolderEntryChangeKind.Created);

        WorkspaceItemViewModel row = Assert.Single(level, i => i.Name == "node_modules");
        Assert.True(row.IsFolder);
        Assert.True(row.IsIgnored); // shown dimmed, as after a Refresh
        Assert.Empty(window.ActivityFeed.Rows);

        Directory.Delete(nm, recursive: true);
        await DeliverAsync(workspace, nm, FolderEntryChangeKind.Deleted);

        Assert.DoesNotContain(level, i => i.Name == "node_modules");
        Assert.Empty(window.ActivityFeed.Rows);
    }

    [Fact]
    public async Task An_expanded_skipped_folder_that_is_deleted_loses_its_row_and_its_children_watch()
    {
        Write("node_modules/left-pad/index.js");
        (WindowViewModel window, WorkspaceViewModel workspace) = await OpenAsync();
        string nm = Path.Combine(_root, "node_modules");
        workspace.Items.Single(i => i.Name == "node_modules").IsExpanded = true;
        await workspace.WhenIdleAsync(Ct);
        (_, FakeChangeSource.FakeWatch handle) = Assert.Single(_source.ChildWatches);
        Assert.True(workspace.WatchesChildrenOf(nm));

        Directory.Delete(nm, recursive: true); // rm -rf node_modules
        await DeliverAsync(workspace, nm, FolderEntryChangeKind.Deleted);

        Assert.DoesNotContain(workspace.Items, i => i.Name == "node_modules");
        Assert.True(handle.Disposed);
        Assert.False(workspace.WatchesChildrenOf(nm));
        Assert.Empty(window.ActivityFeed.Rows);
    }

    [Fact]
    public async Task A_folder_renamed_to_a_skipped_name_moves_its_row_and_its_files_leave_the_feed()
    {
        string a = Write("staging/a.md");
        (WindowViewModel window, WorkspaceViewModel workspace) = await OpenAsync();
        await _service.DeliverAsync(new FolderEntryChange(_time.GetUtcNow(), PathPolicy.Normalize(_root), a, FolderEntryChangeKind.Changed, false, Length: 2));
        await workspace.WhenIdleAsync(Ct);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(["a.md"], window.ActivityFeed.Rows.Select(r => r.Name)); // the feed is listening

        string staging = Path.Combine(_root, "staging");
        string nm = Path.Combine(_root, "node_modules");
        Directory.Move(staging, nm);
        await DeliverAsync(workspace, nm, FolderEntryChangeKind.Renamed, staging);

        Assert.Equal(["node_modules"], workspace.Items.Select(i => i.Name));
        Assert.True(workspace.Items[0].IsIgnored);
        Assert.Empty(window.ActivityFeed.Rows); // its files are inside a skipped folder now, which the feed never lists
    }
}
