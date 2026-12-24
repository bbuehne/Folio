using System.Collections.Specialized;
using System.Threading.Channels;
using Folio.Core.Watching;
using Folio.Core.Workspace;
using Folio.ViewModels.Commands;
using Folio.ViewModels.ExternalChanges;
using Folio.ViewModels.Shell;
using Folio.ViewModels.Tests.Editor;
using Folio.ViewModels.Workspace;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>Answers prompts from queues and records Explorer requests.</summary>
internal sealed class FakeWorkspaceShell : IWorkspaceShell
{
    public Queue<string?> FolderAnswers { get; } = new();

    public Queue<string?> TextAnswers { get; } = new();

    public List<TextPromptRequest> Prompts { get; } = [];

    public List<string> Revealed { get; } = [];

    public Task<string?> PickFolderAsync(string? initialDirectory) =>
        Task.FromResult(FolderAnswers.Count > 0 ? FolderAnswers.Dequeue() : null);

    public Task<string?> PromptTextAsync(TextPromptRequest request)
    {
        Prompts.Add(request);
        return Task.FromResult(TextAnswers.Count > 0 ? TextAnswers.Dequeue() : null);
    }

    public bool RevealInExplorer(string path)
    {
        Revealed.Add(path);
        return true;
    }
}

/// <summary>A Recycle Bin that moves items into a private folder (so the test can check them) or refuses.</summary>
internal sealed class FakeRecycleBin(string binFolder) : IRecycleBin
{
    public List<string> Recycled { get; } = [];

    public string? RefuseWith { get; set; }

    public Task<string?> RecycleAsync(string path, CancellationToken cancellationToken = default)
    {
        if (RefuseWith is { } reason)
        {
            throw new RecycleBinException(reason);
        }

        Directory.CreateDirectory(binFolder);
        string target = Path.Combine(binFolder, Guid.NewGuid().ToString("N") + "-" + Path.GetFileName(path));
        if (Directory.Exists(path))
        {
            Directory.Move(path, target);
        }
        else
        {
            File.Move(path, target);
        }

        Recycled.Add(path);
        return Task.FromResult<string?>(target);
    }
}

/// <summary>A change source that also records folder watches (the workspace tree, ADR 0523); events are delivered by the test.</summary>
internal sealed class FakeFolderChangeSource : IFileChangeSource, IFolderChangeSource, IDisposable
{
    private readonly Channel<ChangeEvent> _events = Channel.CreateUnbounded<ChangeEvent>();
    private readonly FileChangeMonitor _registrations = new();

    public List<(string Root, Func<string, bool>? Exclude, FakeChangeSource.FakeWatch Handle)> FolderWatches { get; } = [];

    public ChannelReader<ChangeEvent> Events => _events.Reader;

    public IDisposable WatchFile(string path, string? knownSha256 = null) => new FakeChangeSource.FakeWatch(path, knownSha256);

    public IDisposable WatchFolder(string root, Func<string, bool>? exclude = null)
    {
        var handle = new FakeChangeSource.FakeWatch(root, null);
        FolderWatches.Add((root, exclude, handle));
        return handle;
    }

    /// <summary>Children-only watches of expanded skipped folders (folio-y2u.10), in the order they were started.</summary>
    public List<(string Folder, FakeChangeSource.FakeWatch Handle)> ChildWatches { get; } = [];

    public IDisposable WatchFolderChildren(string folder)
    {
        var handle = new FakeChangeSource.FakeWatch(folder, null);
        ChildWatches.Add((folder, handle));
        return handle;
    }

    /// <summary>The first listing of every children-only watch; done from the start unless a test replaces it.</summary>
    public Task ChildrenListed { get; set; } = Task.CompletedTask;

    public Task WhenFolderChildrenListed(string folder) => ChildrenListed;

    /// <summary>The first listing of every tree watch; done from the start unless a test replaces it.</summary>
    public Task TreeListed { get; set; } = Task.CompletedTask;

    public Task WhenFolderListed(string root) => TreeListed;

    public SelfSaveRegistration Register(string path, string sha256) => _registrations.Register(path, sha256);

    public void Dispose() => _registrations.Dispose();
}

/// <summary>
/// The workspace tree's view models (SPEC 5.7, folio-y2u.1): opening a folder, lazy listing, filters, live updates routed from
/// the change monitor, and the file operations with their data-safety rules (never overwrite, Recycle Bin only, open tabs follow
/// a rename with their unsaved text).
/// </summary>
public sealed class WorkspaceViewModelTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly FakeWorkspaceShell _shell = new();
    private readonly FakeRecycleBin _bin;
    private readonly string _root;

    public WorkspaceViewModelTests()
    {
        _bin = new FakeRecycleBin(_t.Temp.File("bin"));
        _t.App.AttachWorkspaceServices(_shell, _bin);
        _root = _t.Temp.File("ws");
        Directory.CreateDirectory(_root);
    }

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose() => _t.Dispose();

    private string Write(string relative, string text = "x\n")
    {
        string path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private async Task<WorkspaceViewModel> OpenAsync(WindowViewModel? window = null)
    {
        window ??= _t.App.MostRecentWindow ?? _t.App.NewWindow();
        await window.OpenFolderAsync(_root);
        WorkspaceViewModel workspace = window.Workspace!;
        await workspace.WhenIdleAsync(Ct);
        return workspace;
    }

    private static List<string> Names(IEnumerable<WorkspaceItemViewModel> items) => [.. items.Select(i => i.Name)];

    [Fact]
    public async Task Opening_lists_the_root_folders_first_and_lists_a_folder_only_when_it_is_expanded()
    {
        Write("b.md");
        Write("docs/guide.md");
        Write("a.txt");

        WorkspaceViewModel workspace = await OpenAsync();
        WorkspaceItemViewModel docs = workspace.Items[0];

        Assert.Equal(["docs", "a.txt", "b.md"], Names(workspace.Items));
        Assert.False(docs.IsLoaded);
        Assert.Equal(WorkspaceItemKind.Loading, Assert.Single(docs.Children).Kind); // gives the tree an expander

        docs.IsExpanded = true;
        await workspace.WhenIdleAsync(Ct);

        Assert.True(docs.IsLoaded);
        Assert.Equal(["guide.md"], Names(docs.Children));
        Assert.Equal(Path.Combine(_root, "docs", "guide.md"), docs.Children[0].FullPath);
    }

    [Fact]
    public async Task What_changed_before_the_watch_had_its_first_listing_shows_once_the_listing_is_done()
    {
        using var ui = new Editor.TestUiThread(); // the tree belongs to one thread, as in the app
        Write("a.md");
        var listed = new TaskCompletionSource();
        using var source = new FakeFolderChangeSource { TreeListed = listed.Task };
        _t.App.AttachChangeMonitor(source);
        await ui.RunAsync(async () =>
        {
            WorkspaceViewModel workspace = await OpenAsync();
            Write("b.md");
            Assert.Equal(["a.md"], Names(workspace.Items)); // the watch takes it as known, so no change is ever reported for it

            listed.SetResult();
            await Editor.TestUiThread.UntilAsync(() => workspace.Items.Count == 2, "the new file");
            await workspace.WhenIdleAsync(Ct);
            Assert.Equal(["a.md", "b.md"], Names(workspace.Items));
        });
    }

    [Fact]
    public async Task A_watch_that_goes_away_before_its_first_listing_leaves_the_tree_alone()
    {
        using var ui = new Editor.TestUiThread();
        Write("a.md");
        var listed = new TaskCompletionSource();
        using var source = new FakeFolderChangeSource { TreeListed = listed.Task };
        _t.App.AttachChangeMonitor(source);
        await ui.RunAsync(async () =>
        {
            WorkspaceViewModel workspace = await OpenAsync();
            listed.SetCanceled(Ct);
            await workspace.WhenIdleAsync(Ct);
            Assert.Equal(["a.md"], Names(workspace.Items));
        });
    }

    [Fact]
    public async Task Opening_a_second_folder_in_a_window_that_has_one_opens_a_new_window()
    {
        WindowViewModel first = _t.App.NewWindow();
        await OpenAsync(first);
        string other = _t.Temp.File("other");
        Directory.CreateDirectory(other);

        OpenDocumentResult result = await first.OpenDocumentAsync(other, Ct);

        Assert.Equal(OpenStatus.Folder, result.Status);
        Assert.Equal(_root, first.WorkspaceRoot);
        Assert.Equal(2, _t.App.Windows.Count);
        Assert.Equal(other, _t.App.Windows[1].WorkspaceRoot);
    }

    [Fact]
    public async Task The_filters_hide_hidden_files_by_default_and_can_show_them_or_only_supported_files()
    {
        Write("notes.md");
        Write(".env");
        Write("photo.png"); // supported since ADR 0875
        Write("setup.exe");

        WorkspaceViewModel workspace = await OpenAsync();
        Assert.Equal(["notes.md", "photo.png", "setup.exe"], Names(workspace.Items));

        workspace.ShowHidden = true;
        await workspace.WhenIdleAsync(Ct);
        Assert.Equal([".env", "notes.md", "photo.png", "setup.exe"], Names(workspace.Items));
        Assert.True(workspace.Items[0].IsHidden);

        workspace.ShowSupportedOnly = true;
        await workspace.WhenIdleAsync(Ct);
        Assert.Equal(["notes.md", "photo.png"], Names(workspace.Items));
    }

    [Fact]
    public async Task Gitignored_entries_are_shown_dimmed_by_default_and_can_be_left_out()
    {
        Write(".gitignore", "*.log\n");
        Write("build.log");
        Write("keep.md");

        WorkspaceViewModel workspace = await OpenAsync();
        Assert.True(workspace.Items.Single(i => i.Name == "build.log").IsIgnored);

        workspace.ShowIgnored = false;
        await workspace.WhenIdleAsync(Ct);
        Assert.Equal(["keep.md"], Names(workspace.Items));
    }

    [Fact]
    public async Task Folder_changes_from_the_change_monitor_update_the_tree_live_and_keep_expansion()
    {
        // On one thread, as in the app: two events arrive one after the other, and the second can come while the first one's re-list ends.
        // On pool threads it was then lost (CI run 51171908643), which one thread rules out.
        using var ui = new TestUiThread();
        await ui.RunAsync(async () =>
        {
            using var source = new FakeFolderChangeSource();
            var service = new ExternalChangeService(
                source, _t.Dispatcher, _t.Dialogs, _t.App.CloseTabFromNoticeAsync, null, NullLogger.Instance, null, null, startReader: false);
            _t.App.AttachChangeMonitor(service);
            Write("docs/a.md");
            WorkspaceViewModel workspace = await OpenAsync();
            WorkspaceItemViewModel docs = workspace.Items[0];
            docs.IsExpanded = true;
            await workspace.WhenIdleAsync(Ct);

            (string watchedRoot, Func<string, bool>? exclude, _) = Assert.Single(source.FolderWatches);
            Assert.Equal(_root, watchedRoot);
            Assert.True(exclude!(Path.Combine(_root, "node_modules")));
            Assert.False(exclude(Path.Combine(_root, "docs")));

            // An agent writes a new file into docs/ and another at the root.
            string created = Write("docs/agent-report.md");
            string atRoot = Write("summary.md");
            await service.DeliverAsync(new FolderEntryChange(DateTimeOffset.UtcNow, PathPolicy.Normalize(_root), created, FolderEntryChangeKind.Created, false));
            await service.DeliverAsync(new FolderEntryChange(DateTimeOffset.UtcNow, PathPolicy.Normalize(_root), atRoot, FolderEntryChangeKind.Created, false));
            await workspace.WhenIdleAsync(Ct);

            Assert.Same(docs, workspace.Items[0]);
            Assert.True(docs.IsExpanded);
            Assert.Equal(["a.md", "agent-report.md"], Names(docs.Children));
            Assert.Equal(["docs", "summary.md"], Names(workspace.Items));

            // ... and deletes one.
            File.Delete(created);
            await service.DeliverAsync(new FolderEntryChange(DateTimeOffset.UtcNow, PathPolicy.Normalize(_root), created, FolderEntryChangeKind.Deleted, false));
            await workspace.WhenIdleAsync(Ct);
            Assert.Equal(["a.md"], Names(docs.Children));
        });
    }

    /// <summary>Applies the disk's state to the tree as the folder watch would, and returns the collection changes it took.</summary>
    private async Task<List<NotifyCollectionChangedEventArgs>> ChangesOfRelistAsync(WorkspaceViewModel workspace, string changed)
    {
        var changes = new List<NotifyCollectionChangedEventArgs>();
        void Count(object? sender, NotifyCollectionChangedEventArgs e) => changes.Add(e);
        var rows = (INotifyCollectionChanged)workspace.Items;
        rows.CollectionChanged += Count;
        workspace.OnFolderChange(new FolderEntryChange(DateTimeOffset.UtcNow, _root, changed, FolderEntryChangeKind.Created, false));
        await workspace.WhenIdleAsync(Ct);
        rows.CollectionChanged -= Count;
        return changes;
    }

    [Fact]
    public async Task A_save_through_a_temp_file_in_a_big_folder_changes_one_row_when_it_appears_and_one_when_it_goes()
    {
        for (int i = 0; i < 3000; i++)
        {
            Write($"file{i:D4}.md");
        }

        WorkspaceViewModel workspace = await OpenAsync();
        WorkspaceItemViewModel[] before = [.. workspace.Items];
        Assert.Equal(3000, before.Length);
        before[1500].IsSelected = true;
        string temp = Path.Combine(_root, "file0001.md.tmp"); // sorts near the top: nearly every row is after it

        File.WriteAllText(temp, "new text\n");
        NotifyCollectionChangedEventArgs added = Assert.Single(await ChangesOfRelistAsync(workspace, temp));
        Assert.Equal((NotifyCollectionChangedAction.Add, 2), (added.Action, added.NewStartingIndex));

        File.Move(temp, before[1].FullPath, overwrite: true);
        NotifyCollectionChangedEventArgs removed = Assert.Single(await ChangesOfRelistAsync(workspace, temp));
        Assert.Equal((NotifyCollectionChangedAction.Remove, 2), (removed.Action, removed.OldStartingIndex));

        Assert.Equal(before, workspace.Items); // the same row objects in the same order
        Assert.Same(before[1500], workspace.SelectedItem);
    }

    [Fact]
    public async Task A_mixed_batch_of_adds_removes_and_renames_gives_the_tree_a_fresh_listing_gives()
    {
        foreach (string folder in new[] { "alpha", "docs", "old", "zeta" })
        {
            Write(folder + "/inside.md");
        }

        for (int i = 0; i < 200; i++)
        {
            Write($"f{i:D3}.md");
        }

        WorkspaceViewModel workspace = await OpenAsync();
        Dictionary<string, WorkspaceItemViewModel> before = workspace.Items.ToDictionary(i => i.Name);
        before["docs"].IsExpanded = true;
        await workspace.WhenIdleAsync(Ct);
        before["f100.md"].IsSelected = true;

        for (int i = 0; i < 200; i += 20)
        {
            File.Delete(Path.Combine(_root, $"f{i + 1:D3}.md"));
            Write($"f{i + 2:D3}b.md");
            File.Move(Path.Combine(_root, $"f{i + 3:D3}.md"), Path.Combine(_root, $"renamed{i:D3}.md"));
        }

        File.Move(Path.Combine(_root, "f190.md"), Path.Combine(_root, "F190.md")); // letter case only
        Directory.Move(Path.Combine(_root, "old"), Path.Combine(_root, "new"));
        List<NotifyCollectionChangedEventArgs> changes = await ChangesOfRelistAsync(workspace, Path.Combine(_root, "f002b.md"));

        IReadOnlyList<WorkspaceTreeEntry> fresh = new WorkspaceTreeLister(_root).List(_root, cancellationToken: Ct);
        Assert.Equal(fresh.Select(e => (e.IsDirectory, e.Name, e.FullPath)), workspace.Items.Select(i => (i.IsFolder, i.Name, i.FullPath)));
        Assert.Equal(10 + 10 + (2 * 10) + 2, changes.Count); // a delete or an add is one change, a rename two, the letter case none
        Assert.DoesNotContain(changes, c => c.Action is NotifyCollectionChangedAction.Move or NotifyCollectionChangedAction.Reset);
        foreach (WorkspaceItemViewModel row in workspace.Items.Where(i => before.ContainsKey(i.Name)))
        {
            Assert.Same(before[row.Name], row);
        }

        Assert.Same(before["f190.md"], workspace.Items.Single(i => i.Name == "F190.md"));
        Assert.True(before["docs"].IsExpanded);
        Assert.Equal(["inside.md"], Names(before["docs"].Children));
        Assert.Same(before["f100.md"], workspace.SelectedItem);
        Assert.True(before["f100.md"].IsSelected);
    }

    [Fact]
    public async Task A_gitignore_change_rereads_the_rules()
    {
        string ignore = Write(".gitignore", "a.md\n");
        Write("a.md");
        Write("b.md");
        WorkspaceViewModel workspace = await OpenAsync();
        Assert.True(workspace.Items.Single(i => i.Name == "a.md").IsIgnored);

        File.WriteAllText(ignore, "b.md\n");
        workspace.OnFolderChange(new FolderEntryChange(DateTimeOffset.UtcNow, _root, ignore, FolderEntryChangeKind.Changed, false));
        await workspace.WhenIdleAsync(Ct);

        Assert.False(workspace.Items.Single(i => i.Name == "a.md").IsIgnored);
        Assert.True(workspace.Items.Single(i => i.Name == "b.md").IsIgnored);
    }

    [Fact]
    public async Task Changes_under_another_root_are_not_routed_to_this_workspace()
    {
        using var source = new FakeFolderChangeSource();
        var service = new ExternalChangeService(
            source, _t.Dispatcher, _t.Dialogs, _t.App.CloseTabFromNoticeAsync, null, NullLogger.Instance, null, null, startReader: false);
        _t.App.AttachChangeMonitor(service);
        WorkspaceViewModel workspace = await OpenAsync();
        string created = Write("late.md");

        await service.DeliverAsync(new FolderEntryChange(DateTimeOffset.UtcNow, _t.Temp.File("elsewhere"), created, FolderEntryChangeKind.Created, false));
        await workspace.WhenIdleAsync(Ct);

        Assert.Empty(workspace.Items); // not re-listed: the event named another watched folder
    }

    [Fact]
    public async Task New_file_creates_an_empty_file_in_the_selected_folder_selects_it_and_opens_it()
    {
        Write("docs/a.md");
        WorkspaceViewModel workspace = await OpenAsync();
        workspace.Items[0].IsSelected = true;
        _shell.TextAnswers.Enqueue("new.md");

        string? created = await workspace.NewFileAsync(workspace.SelectedItem);
        await workspace.WhenIdleAsync(Ct);

        Assert.Equal(Path.Combine(_root, "docs", "new.md"), created);
        Assert.Empty(File.ReadAllBytes(created!));
        Assert.Equal("new.md", workspace.SelectedItem?.Name);
        Assert.True(workspace.Items[0].IsExpanded);
        DocumentTabViewModel tab = Assert.Single(_t.App.MostRecentWindow!.Tabs);
        Assert.Equal(created, tab.FilePath);
        Assert.Null(_shell.Prompts[0].Validate!("ok.md"));
        Assert.NotNull(_shell.Prompts[0].Validate!("bad|name"));
    }

    [Fact]
    public async Task New_file_never_overwrites_an_existing_file()
    {
        string existing = Write("a.md", "agent output\n");
        WorkspaceViewModel workspace = await OpenAsync();
        _shell.TextAnswers.Enqueue("A.MD");

        string? created = await workspace.NewFileAsync(null);

        Assert.Null(created);
        Assert.Equal("agent output\n", File.ReadAllText(existing));
        (string title, string message) = Assert.Single(_t.Dialogs.Errors);
        Assert.Contains("A.MD", title);
        Assert.Contains("already exists", message);
    }

    [Fact]
    public async Task New_folder_creates_and_selects_it_and_cancel_creates_nothing()
    {
        WorkspaceViewModel workspace = await OpenAsync();
        _shell.TextAnswers.Enqueue(null);
        Assert.Null(await workspace.NewFolderAsync(null));

        _shell.TextAnswers.Enqueue("drafts");
        string? created = await workspace.NewFolderAsync(null);
        await workspace.WhenIdleAsync(Ct);

        Assert.True(Directory.Exists(created));
        Assert.Equal(["drafts"], Names(workspace.Items));
        Assert.Same(workspace.Items[0], workspace.SelectedItem);
        Assert.Empty(_t.App.MostRecentWindow!.Tabs); // folders are not opened
    }

    [Fact]
    public async Task Rename_of_a_file_open_with_unsaved_edits_moves_the_file_and_the_tab_follows_with_its_text()
    {
        string path = Write("draft.md", "on disk\n");
        WorkspaceViewModel workspace = await OpenAsync();
        OpenDocumentResult opened = await _t.App.MostRecentWindow!.OpenDocumentAsync(path, Ct);
        DocumentTabViewModel tab = opened.Tab!;
        tab.ApplyEdits([new Folio.Core.Documents.TextEdit(1, 1, 1, 1, "typed ")]);
        Assert.True(tab.IsDirty);
        var causes = new List<DocumentChangeCause>();
        tab.DocumentChanged += (_, e) => causes.Add(e.Cause);
        _shell.TextAnswers.Enqueue("final.md");

        bool renamed = await workspace.RenameAsync(workspace.Items.Single(i => i.Name == "draft.md"));
        await workspace.WhenIdleAsync(Ct);

        string newPath = Path.Combine(_root, "final.md");
        Assert.True(renamed);
        Assert.False(File.Exists(path));
        Assert.Equal("on disk\n", File.ReadAllText(newPath)); // a rename never writes the buffer
        Assert.Equal(newPath, tab.FilePath);
        Assert.Equal("final.md", tab.Title);
        Assert.True(tab.IsDirty);
        Assert.Equal("typed on disk\n", tab.Document.Text);
        Assert.Equal(newPath, tab.Document.Disk!.Path);
        Assert.Equal([DocumentChangeCause.Moved], causes);
        Assert.Equal("final.md", workspace.SelectedItem?.Name);
        Assert.Equal("draft.md", _shell.Prompts[0].InitialText);
        Assert.Equal("draft".Length, _shell.Prompts[0].SelectionLength);

        Assert.True(await tab.SaveAsync(Ct)); // saving afterwards writes the new path, never the old one
        Assert.Equal("typed on disk\n", File.ReadAllText(newPath));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task Rename_never_overwrites_an_existing_file_and_changes_nothing()
    {
        string source = Write("a.md", "a\n");
        string existing = Write("b.md", "precious\n");
        WorkspaceViewModel workspace = await OpenAsync();
        DocumentTabViewModel tab = (await _t.App.MostRecentWindow!.OpenDocumentAsync(source, Ct)).Tab!;
        _shell.TextAnswers.Enqueue("b.md");

        bool renamed = await workspace.RenameAsync(workspace.Items.Single(i => i.Name == "a.md"));

        Assert.False(renamed);
        Assert.Equal("a\n", File.ReadAllText(source));
        Assert.Equal("precious\n", File.ReadAllText(existing));
        Assert.Equal(source, tab.FilePath);
        Assert.Contains("already exists", Assert.Single(_t.Dialogs.Errors).Message);
    }

    [Fact]
    public async Task Rename_of_a_folder_moves_the_tabs_of_files_inside_it()
    {
        string inner = Write("old/deep/a.md", "a\n");
        string outside = Write("oldish.md", "o\n");
        WorkspaceViewModel workspace = await OpenAsync();
        WindowViewModel window = _t.App.MostRecentWindow!;
        DocumentTabViewModel innerTab = (await window.OpenDocumentAsync(inner, Ct)).Tab!;
        DocumentTabViewModel outsideTab = (await window.OpenDocumentAsync(outside, Ct)).Tab!;
        _shell.TextAnswers.Enqueue("new");

        bool renamed = await workspace.RenameAsync(workspace.Items.Single(i => i.Name == "old"));

        Assert.True(renamed);
        Assert.Equal(Path.Combine(_root, "new", "deep", "a.md"), innerTab.FilePath);
        Assert.Equal(outside, outsideTab.FilePath); // same prefix, different folder: untouched
        Assert.Equal("a\n", File.ReadAllText(innerTab.FilePath!));
    }

    [Fact]
    public async Task Delete_asks_first_and_cancel_deletes_nothing()
    {
        string path = Write("a.md");
        WorkspaceViewModel workspace = await OpenAsync();
        _t.Dialogs.ConfirmAnswers.Enqueue(false);

        bool deleted = await workspace.DeleteAsync(workspace.Items[0]);

        Assert.False(deleted);
        Assert.True(File.Exists(path));
        Assert.Empty(_bin.Recycled);
        Assert.Contains(OperatingSystem.IsMacOS() ? "the Trash" : "the Recycle Bin", Assert.Single(_t.Dialogs.Confirms).Message);
    }

    [Fact]
    public async Task Delete_moves_to_the_recycle_bin_and_an_open_dirty_tab_keeps_its_text()
    {
        string path = Write("a.md", "a\n");
        WorkspaceViewModel workspace = await OpenAsync();
        DocumentTabViewModel tab = (await _t.App.MostRecentWindow!.OpenDocumentAsync(path, Ct)).Tab!;
        tab.ApplyEdits([new Folio.Core.Documents.TextEdit(1, 1, 1, 1, "unsaved ")]);
        _t.Dialogs.ConfirmAnswers.Enqueue(true);

        bool deleted = await workspace.DeleteAsync(workspace.Items[0]);
        await workspace.WhenIdleAsync(Ct);

        Assert.True(deleted);
        Assert.Equal([path], _bin.Recycled);
        Assert.Empty(workspace.Items);
        Assert.Contains(tab, _t.App.MostRecentWindow!.Tabs); // the tab stays, with its unsaved text
        Assert.Equal("unsaved a\n", tab.Document.Text);
        Assert.True(tab.IsDirty);
        ConfirmRequest confirm = Assert.Single(_t.Dialogs.Confirms);
        Assert.Contains("open in a tab", confirm.Message);
        Assert.Contains("Unsaved changes are kept", confirm.Message);
    }

    [Fact]
    public async Task Delete_that_the_recycle_bin_refuses_shows_why_and_keeps_the_file()
    {
        string path = Write("a.md");
        WorkspaceViewModel workspace = await OpenAsync();
        _bin.RefuseWith = "No Recycle Bin on this drive; nothing was deleted.";
        _t.Dialogs.ConfirmAnswers.Enqueue(true);

        bool deleted = await workspace.DeleteAsync(workspace.Items[0]);

        Assert.False(deleted);
        Assert.True(File.Exists(path));
        Assert.Contains("nothing was deleted", Assert.Single(_t.Dialogs.Errors).Message);
        Assert.Single(workspace.Items);
    }

    [Fact]
    public async Task The_tree_follows_the_active_tab()
    {
        string deep = Write("docs/sub/deep.md");
        Write("top.md");
        WorkspaceViewModel workspace = await OpenAsync();
        WindowViewModel window = _t.App.MostRecentWindow!;

        await window.OpenDocumentAsync(deep, Ct);
        await workspace.WhenIdleAsync(Ct);

        WorkspaceItemViewModel docs = workspace.Items[0];
        Assert.True(docs.IsExpanded);
        Assert.True(docs.Children[0].IsExpanded);
        Assert.Equal(deep, workspace.SelectedItem?.FullPath);
    }

    [Fact]
    public async Task Close_folder_stops_watching_and_leaves_the_tabs_open()
    {
        using var source = new FakeFolderChangeSource();
        var service = new ExternalChangeService(
            source, _t.Dispatcher, _t.Dialogs, _t.App.CloseTabFromNoticeAsync, null, NullLogger.Instance, null, null, startReader: false);
        _t.App.AttachChangeMonitor(service);
        string path = Write("a.md");
        await OpenAsync();
        WindowViewModel window = _t.App.MostRecentWindow!;
        await window.OpenDocumentAsync(path, Ct);

        window.CloseFolder();

        Assert.Null(window.Workspace);
        Assert.Null(window.WorkspaceRoot);
        Assert.False(window.IsSidebarVisible);
        Assert.True(Assert.Single(source.FolderWatches).Handle.Disposed);
        Assert.Single(window.Tabs);
    }

    [Fact]
    public async Task Workspace_commands_are_enabled_only_with_a_folder_and_item_commands_only_with_a_selection()
    {
        Write("a.md");
        WindowViewModel window = _t.App.NewWindow();
        bool Enabled(string id) => _t.App.Commands.Commands.Single(c => c.Id == id).IsEnabled;

        Assert.False(Enabled(CommandIds.WorkspaceCloseFolder));
        Assert.False(Enabled(CommandIds.WorkspaceNewFile));
        _shell.FolderAnswers.Enqueue(_root);
        Assert.Equal(CommandExecutionResult.Executed, await _t.App.Commands.ExecuteAsync(CommandIds.WorkspaceOpenFolder, null, Ct));
        WorkspaceViewModel workspace = window.Workspace!;
        await workspace.WhenIdleAsync(Ct);

        Assert.True(Enabled(CommandIds.WorkspaceCloseFolder));
        Assert.True(Enabled(CommandIds.WorkspaceNewFile));
        Assert.False(Enabled(CommandIds.WorkspaceRename));
        Assert.False(Enabled(CommandIds.WorkspaceDelete));

        workspace.Items[0].IsSelected = true;
        Assert.True(Enabled(CommandIds.WorkspaceRename));
        Assert.True(Enabled(CommandIds.WorkspaceDelete));

        Assert.Equal(CommandExecutionResult.Executed, await _t.App.Commands.ExecuteAsync(CommandIds.WorkspaceRevealInExplorer, null, Ct));
        Assert.Equal([Path.Combine(_root, "a.md")], _shell.Revealed);
        Assert.Equal(CommandExecutionResult.Executed, await _t.App.Commands.ExecuteAsync(CommandIds.WorkspaceCopyPath, null, Ct));
        Assert.Equal(Path.Combine(_root, "a.md"), _t.Clipboard.Text);

        Assert.Equal(CommandExecutionResult.Executed, await _t.App.Commands.ExecuteAsync(CommandIds.WorkspaceToggleSidebar, null, Ct));
        Assert.False(window.IsSidebarVisible);
        Assert.Equal(CommandExecutionResult.Executed, await _t.App.Commands.ExecuteAsync(CommandIds.WorkspaceCloseFolder, null, Ct));
        Assert.Null(window.Workspace);
    }
}
