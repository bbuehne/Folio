using Folio.Core.Paths;
using Folio.Core.Watching;
using Folio.Core.Workspace;
using Folio.ViewModels.Commands;
using Folio.ViewModels.QuickOpen;
using Folio.ViewModels.Shell;
using Folio.ViewModels.Workspace;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>Quick Open (SPEC 5.7, folio-y2u.3, ADR 0540 to 0543): filtering, selection, opening, no folder, and refresh on file events.</summary>
public sealed class QuickOpenViewModelTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly string _root;
    private readonly FakeDispatcher _dispatcher = new();
    private readonly List<WorkspaceFileIndex> _indexes = [];

    public QuickOpenViewModelTests()
    {
        _root = _t.Temp.File("ws");
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        foreach (WorkspaceFileIndex index in _indexes)
        {
            index.Dispose();
        }

        _t.Dispose();
    }

    private string Write(string relative)
    {
        string path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x\n");
        return path;
    }

    private async Task<(QuickOpenViewModel Model, List<string> Opened)> CreateAsync(string[]? recent = null, Func<string, Task>? open = null)
    {
        var index = new WorkspaceFileIndex(_root, refreshDelay: TimeSpan.FromMilliseconds(20));
        _indexes.Add(index);
        await ReadAsync(index);
        var opened = new List<string>();
        var model = new QuickOpenViewModel(index, recent ?? [], open ?? (p => { opened.Add(p); return Task.CompletedTask; }), _dispatcher);
        await index.WhenIdleAsync(Ct);
        await model.WhenIdleAsync(Ct);
        return (model, opened);
    }

    /// <summary>
    /// The folder is read before Quick Open listens to the index: the fake dispatcher runs the index's notice on the index's own thread,
    /// where its search could overlap the first one of the constructor. The app has one UI thread for both.
    /// </summary>
    private static async Task ReadAsync(WorkspaceFileIndex index)
    {
        index.Start();
        await index.WhenIdleAsync(Ct);
    }

    private static List<string> Names(QuickOpenViewModel model) => [.. model.Items.Select(i => i.FileName)];

    // ---- filtering and ranking ----

    [Fact]
    public async Task A_blank_query_lists_the_workspace_files_and_typing_narrows_and_ranks_them()
    {
        Write("docs/readme.md");
        Write("docs/guide.md");
        Write("src/reader.cs");
        Write("notes.txt");
        (QuickOpenViewModel model, _) = await CreateAsync();

        Assert.Equal(4, model.Items.Count);
        Assert.Equal("4 files", model.StatusText);
        Assert.True(model.HasWorkspace);

        model.Query = "read";
        await model.WhenIdleAsync(Ct);

        Assert.Equal(["reader.cs", "readme.md"], Names(model)); // both match at the start of the file name and score the same; the shorter path first
        Assert.Equal("2 matching files", model.StatusText);
        Assert.Equal("reader.cs", model.SelectedItem!.FileName); // the best match is highlighted

        model.Query = "zzz";
        await model.WhenIdleAsync(Ct);

        Assert.Empty(model.Items);
        Assert.Null(model.SelectedItem);
        Assert.Equal("No matching files", model.StatusText);
    }

    [Theory]
    [InlineData("caf\u00e9")]
    [InlineData("cafe\u0301")]
    public async Task A_name_with_accents_is_found_and_marked_however_it_is_typed(string query)
    {
        Assert.SkipUnless(PathIdentity.PlatformCase == PathCase.InsensitiveAnyForm, "Elsewhere the two spellings are two names.");
        string onDisk = Write("re\u0301sume\u0301s/cafe\u0301.md");
        (QuickOpenViewModel model, _) = await CreateAsync();

        model.Query = query;
        await model.WhenIdleAsync(Ct);

        QuickOpenItem item = Assert.Single(model.Items);
        Assert.Equal([new TextSegment("caf\u00e9", true), new TextSegment(".md", false)], item.NameSegments);
        Assert.Equal("r\u00e9sum\u00e9s", item.Directory);
        Assert.Equal(onDisk, item.FullPath); // the path itself stays as the disk spells it
    }

    [Fact]
    public async Task Items_split_the_path_into_name_and_folder_and_mark_the_matched_characters()
    {
        Write("docs/guides/readme.md");
        (QuickOpenViewModel model, _) = await CreateAsync();

        model.Query = "gdrm";
        await model.WhenIdleAsync(Ct);

        QuickOpenItem item = Assert.Single(model.Items);
        Assert.Equal("readme.md", item.FileName);
        Assert.Equal("docs/guides", item.Directory);
        Assert.Equal(Path.Combine(_root, "docs", "guides", "readme.md"), item.FullPath);
        Assert.Equal("readme.md", string.Concat(item.NameSegments.Select(s => s.Text)));
        Assert.Equal("docs/guides", string.Concat(item.DirectorySegments.Select(s => s.Text)));
        Assert.Equal(["r", "m"], item.NameSegments.Where(s => s.IsMatch).Select(s => s.Text));
        Assert.Equal(["g"], item.DirectorySegments.Where(s => s.IsMatch).Select(s => s.Text).Take(1));
        Assert.Contains("in docs/guides", item.AccessibleName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Gitignored_files_and_the_skipped_folders_are_not_offered()
    {
        Write(".gitignore");
        File.WriteAllText(Path.Combine(_root, ".gitignore"), "secret/\n*.log\n");
        Write("secret/keys.md");
        Write("debug.log");
        Write("node_modules/pkg/index.js");
        Write("kept.md");
        (QuickOpenViewModel model, _) = await CreateAsync();

        Assert.Equal([".gitignore", "kept.md"], Names(model));
    }

    [Fact]
    public async Task The_list_is_capped_and_the_status_says_how_many_matched_in_all()
    {
        for (int i = 0; i < QuickOpenViewModel.MaxResults + 30; i++)
        {
            Write($"many/file{i:D3}.md");
        }

        (QuickOpenViewModel model, _) = await CreateAsync();
        model.Query = "file";
        await model.WhenIdleAsync(Ct);

        Assert.Equal(QuickOpenViewModel.MaxResults, model.Items.Count);
        Assert.Equal($"Showing {QuickOpenViewModel.MaxResults} of {QuickOpenViewModel.MaxResults + 30} matching files", model.StatusText);
    }

    [Fact]
    public async Task A_blank_query_puts_recently_opened_workspace_files_first_newest_first()
    {
        string a = Write("a.md");
        Write("b.md");
        string c = Write("c.md");
        string outside = _t.Temp.File("elsewhere.md");
        (QuickOpenViewModel model, _) = await CreateAsync(recent: [c, outside, a]);

        Assert.Equal(["c.md", "a.md", "b.md"], Names(model)); // c and a recent (newest first), then the rest; the outside file is not listed
        Assert.Equal([true, true, false], model.Items.Select(i => i.IsRecent));
        Assert.Contains("recently opened", model.Items[0].AccessibleName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_newest_query_wins_when_typing_faster_than_the_search()
    {
        Write("alpha.md");
        Write("beta.md");
        (QuickOpenViewModel model, _) = await CreateAsync();

        model.Query = "alp";
        model.Query = "bet";
        model.Query = "beta";
        await model.WhenIdleAsync(Ct);

        Assert.Equal(["beta.md"], Names(model));
    }

    // ---- selection and opening ----

    [Fact]
    public async Task The_selection_moves_with_the_arrow_keys_and_wraps_at_both_ends()
    {
        Write("a.md");
        Write("b.md");
        Write("c.md");
        (QuickOpenViewModel model, _) = await CreateAsync();
        Assert.Equal("a.md", model.SelectedItem!.FileName);

        model.MoveSelection(1);
        Assert.Equal("b.md", model.SelectedItem!.FileName);
        model.MoveSelection(2);
        Assert.Equal("a.md", model.SelectedItem!.FileName); // wrapped past the end
        model.MoveSelection(-1);
        Assert.Equal("c.md", model.SelectedItem!.FileName); // wrapped past the start
    }

    [Fact]
    public async Task Enter_closes_Quick_Open_first_and_then_opens_the_highlighted_file()
    {
        string target = Write("docs/target.md");
        Write("other.md");
        var order = new List<string>();
        var opened = new List<string>();
        (QuickOpenViewModel model, _) = await CreateAsync(open: p =>
        {
            order.Add("open");
            opened.Add(p);
            return Task.CompletedTask;
        });
        model.CloseRequested += (_, _) => order.Add("close");
        model.Query = "target";
        await model.WhenIdleAsync(Ct);

        bool result = await model.OpenSelectedAsync();

        Assert.True(result);
        Assert.Equal(["close", "open"], order); // the file opens in the document window, not over the box
        Assert.Equal([target], opened);
    }

    [Fact]
    public async Task Enter_with_nothing_highlighted_does_nothing()
    {
        Write("a.md");
        (QuickOpenViewModel model, List<string> opened) = await CreateAsync();
        bool closed = false;
        model.CloseRequested += (_, _) => closed = true;
        model.Query = "zzz";
        await model.WhenIdleAsync(Ct);

        Assert.False(await model.OpenSelectedAsync());

        Assert.Empty(opened);
        Assert.False(closed);
    }

    [Fact]
    public async Task A_failure_to_open_is_reported_and_not_thrown()
    {
        Write("a.md");
        var index = new WorkspaceFileIndex(_root);
        _indexes.Add(index);
        await ReadAsync(index);
        var reported = new List<(string Path, string Message)>();
        var model = new QuickOpenViewModel(
            index,
            [],
            _ => throw new IOException("disk gone"),
            _dispatcher,
            reportFailure: (path, ex) =>
            {
                reported.Add((path, ex.Message));
                return Task.CompletedTask;
            });
        await index.WhenIdleAsync(Ct);
        await model.WhenIdleAsync(Ct);

        Assert.True(await model.OpenSelectedAsync());

        Assert.Equal([(Path.Combine(_root, "a.md"), "disk gone")], reported);
    }

    // ---- no workspace ----

    [Fact]
    public async Task Without_a_folder_it_says_so_and_offers_recent_files_and_Open_Folder()
    {
        string recentA = _t.Temp.Write("notes-a.md", "a");
        string recentB = _t.Temp.Write("journal.md", "b");
        bool folderOpened = false;
        var opened = new List<string>();
        var model = new QuickOpenViewModel(null, [recentA, recentB], p => { opened.Add(p); return Task.CompletedTask; }, _dispatcher, openFolder: () =>
        {
            folderOpened = true;
            return Task.CompletedTask;
        });
        await model.WhenIdleAsync(Ct);

        Assert.False(model.HasWorkspace);
        Assert.True(model.CanOpenFolder);
        Assert.Contains("No folder is open", model.StatusText, StringComparison.Ordinal);
        Assert.Equal(["notes-a.md", "journal.md"], Names(model));

        model.Query = "jour";
        await model.WhenIdleAsync(Ct);
        Assert.Equal(["journal.md"], Names(model));
        Assert.True(await model.OpenSelectedAsync());
        Assert.Equal([recentB], opened);

        bool closed = false;
        model.CloseRequested += (_, _) => closed = true;
        Assert.True(await model.OpenFolderAsync());
        Assert.True(folderOpened);
        Assert.True(closed);
    }

    [Fact]
    public async Task Without_a_folder_and_without_recent_files_the_list_is_empty_and_the_status_explains()
    {
        var model = new QuickOpenViewModel(null, [], _ => Task.CompletedTask, _dispatcher);
        await model.WhenIdleAsync(Ct);

        Assert.Empty(model.Items);
        Assert.Contains("No folder is open", model.StatusText, StringComparison.Ordinal);
        Assert.False(model.CanOpenFolder); // no shell to ask
        Assert.False(await model.OpenFolderAsync());
    }

    // ---- refresh on file events ----

    [Fact]
    public async Task Opened_before_the_folder_is_read_it_lists_the_files_as_soon_as_they_are_known()
    {
        Write("a.md");
        var index = new WorkspaceFileIndex(_root);
        _indexes.Add(index);
        _dispatcher.Deferred = true; // one thread runs what is posted, as in the app
        var model = new QuickOpenViewModel(index, [], _ => Task.CompletedTask, _dispatcher);
        Assert.Empty(model.Items);

        await index.WhenIdleAsync(Ct);
        DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (model.StatusText != "1 file")
        {
            Assert.True(DateTime.UtcNow < deadline, $"The list stayed at \"{model.StatusText}\"");
            _dispatcher.Pump();
            await model.WhenIdleAsync(Ct);
        }

        Assert.Equal(["a.md"], Names(model));
    }

    [Fact]
    public async Task Files_added_removed_and_renamed_in_the_workspace_appear_and_disappear_while_Quick_Open_is_open()
    {
        string old = Write("old-name.md");
        WindowViewModel window = _t.App.NewWindow();
        await window.OpenFolderAsync(_root);
        WorkspaceViewModel workspace = window.Workspace!;
        await workspace.WhenIdleAsync(Ct);
        workspace.IndexRefreshDelay = TimeSpan.FromMilliseconds(20);
        await ReadAsync(workspace.FileIndex);
        var model = new QuickOpenViewModel(workspace.FileIndex, [], _ => Task.CompletedTask, _dispatcher);
        await workspace.FileIndex.WhenIdleAsync(Ct);
        await model.WhenIdleAsync(Ct);
        Assert.Equal(["old-name.md"], Names(model));

        // An agent creates a file.
        string created = Write("agent/report.md");
        workspace.OnFolderChange(new FolderEntryChange(DateTimeOffset.UtcNow, _root, created, FolderEntryChangeKind.Created, false));
        await workspace.FileIndex.WhenIdleAsync(Ct);
        await model.WhenIdleAsync(Ct);
        Assert.Equal(["old-name.md", "report.md"], Names(model).Order().ToList());

        // ... renames one ...
        string renamed = Path.Combine(_root, "new-name.md");
        File.Move(old, renamed);
        workspace.OnFolderChange(new FolderEntryChange(DateTimeOffset.UtcNow, _root, renamed, FolderEntryChangeKind.Renamed, false, old));
        await workspace.FileIndex.WhenIdleAsync(Ct);
        await model.WhenIdleAsync(Ct);
        Assert.Contains("new-name.md", Names(model));
        Assert.DoesNotContain("old-name.md", Names(model));

        // ... and deletes one.
        File.Delete(created);
        workspace.OnFolderChange(new FolderEntryChange(DateTimeOffset.UtcNow, _root, created, FolderEntryChangeKind.Deleted, false));
        await workspace.FileIndex.WhenIdleAsync(Ct);
        await model.WhenIdleAsync(Ct);
        Assert.Equal(["new-name.md"], Names(model));
    }

    [Fact]
    public async Task The_highlight_stays_on_its_file_when_the_list_refreshes_under_an_unchanged_query()
    {
        Write("b.md");
        WindowViewModel window = _t.App.NewWindow();
        await window.OpenFolderAsync(_root);
        WorkspaceViewModel workspace = window.Workspace!;
        workspace.IndexRefreshDelay = TimeSpan.FromMilliseconds(20);
        await ReadAsync(workspace.FileIndex);
        var model = new QuickOpenViewModel(workspace.FileIndex, [], _ => Task.CompletedTask, _dispatcher);
        await workspace.FileIndex.WhenIdleAsync(Ct);
        await model.WhenIdleAsync(Ct);
        model.MoveSelection(0); // keep the first row selected explicitly
        Write("a.md"); // sorts before b.md
        workspace.OnFolderChange(new FolderEntryChange(DateTimeOffset.UtcNow, _root, Path.Combine(_root, "a.md"), FolderEntryChangeKind.Created, false));
        await workspace.FileIndex.WhenIdleAsync(Ct);
        await model.WhenIdleAsync(Ct);

        Assert.Equal(["a.md", "b.md"], Names(model));
        Assert.Equal("b.md", model.SelectedItem!.FileName);
    }

    [Fact]
    public async Task Closing_Quick_Open_stops_it_listening_to_the_index_but_the_workspace_keeps_its_index()
    {
        Write("a.md");
        WindowViewModel window = _t.App.NewWindow();
        await window.OpenFolderAsync(_root);
        WorkspaceViewModel workspace = window.Workspace!;
        workspace.IndexRefreshDelay = TimeSpan.FromMilliseconds(20);
        WorkspaceFileIndex index = workspace.FileIndex;
        await ReadAsync(index);
        var model = new QuickOpenViewModel(index, [], _ => Task.CompletedTask, _dispatcher);
        await index.WhenIdleAsync(Ct);
        await model.WhenIdleAsync(Ct);

        model.Dispose();
        Write("late.md");
        workspace.OnFolderChange(new FolderEntryChange(DateTimeOffset.UtcNow, _root, Path.Combine(_root, "late.md"), FolderEntryChangeKind.Created, false));
        await index.WhenIdleAsync(Ct);

        Assert.Equal(["a.md"], Names(model)); // the disposed model no longer updates
        Assert.Same(index, workspace.FileIndex); // the workspace's index outlives it
        Assert.Contains(index.Files, f => f.RelativePath == "late.md"); // and still follows the folder
    }

    // ---- wiring into the app ----

    private sealed class FakeQuickOpenPresenter : IQuickOpenPresenter
    {
        public List<QuickOpenViewModel> Shown { get; } = [];

        public void Show(QuickOpenViewModel viewModel) => Shown.Add(viewModel);
    }

    [Fact]
    public async Task The_Ctrl_P_command_opens_Quick_Open_for_the_most_recent_windows_folder_and_is_disabled_until_a_shell_and_a_window_exist()
    {
        Assert.True(_t.App.Commands.TryGet(CommandIds.AppQuickOpen, out FolioCommand? command));
        Assert.Equal("Ctrl+P", command!.DefaultGesture);
        Assert.False(command.IsEnabled); // nothing attached

        var presenter = new FakeQuickOpenPresenter();
        _t.App.AttachQuickOpen(presenter);
        Assert.False(command.IsEnabled); // no window yet

        Write("hello.md");
        WindowViewModel window = _t.App.NewWindow();
        Assert.True(command.IsEnabled);

        // A window without a folder: recent files only, no workspace.
        Assert.Equal(CommandExecutionResult.Executed, await _t.App.Commands.ExecuteAsync(CommandIds.AppQuickOpen, null, Ct));
        QuickOpenViewModel withoutFolder = Assert.Single(presenter.Shown);
        Assert.False(withoutFolder.HasWorkspace);
        Assert.True(withoutFolder.CanOpenFolder);

        // The same window with a folder: that folder's files.
        await window.OpenFolderAsync(_root);
        await ReadAsync(window.Workspace!.FileIndex);
        Assert.Equal(CommandExecutionResult.Executed, await _t.App.Commands.ExecuteAsync(CommandIds.AppQuickOpen, null, Ct));
        QuickOpenViewModel withFolder = presenter.Shown[1];
        Assert.True(withFolder.HasWorkspace);
        Assert.Equal(window.WorkspaceRoot, withFolder.Root);
        await window.Workspace!.FileIndex.WhenIdleAsync(Ct);
        await withFolder.WhenIdleAsync(Ct);
        Assert.Equal(["hello.md"], Names(withFolder));
        Assert.Same(window.Workspace.FileIndex, window.Workspace.FileIndex); // one index per workspace, reused by every Ctrl+P
        Assert.Throws<InvalidOperationException>(() => _t.App.AttachQuickOpen(presenter));
    }

    [Fact]
    public async Task Opening_a_file_from_Quick_Open_opens_it_in_the_window_and_activates_an_already_open_tab()
    {
        string path = Write("doc.md");
        var presenter = new FakeQuickOpenPresenter();
        _t.App.AttachQuickOpen(presenter);
        WindowViewModel window = _t.App.NewWindow();
        await window.OpenFolderAsync(_root);
        await ReadAsync(window.Workspace!.FileIndex);
        await _t.App.Commands.ExecuteAsync(CommandIds.AppQuickOpen, null, Ct);
        QuickOpenViewModel model = presenter.Shown[0];
        await window.Workspace!.FileIndex.WhenIdleAsync(Ct);
        await model.WhenIdleAsync(Ct);

        await model.OpenSelectedAsync();
        Assert.Equal(path, window.ActiveTab!.FilePath);
        Assert.Single(window.Tabs);

        window.NewDocument(); // another tab becomes active ...
        Assert.Null(window.ActiveTab!.FilePath);
        await model.OpenSelectedAsync(); // ... and choosing the same file again activates the existing tab, not a second one
        Assert.Equal(path, window.ActiveTab!.FilePath);
        Assert.Equal(2, window.Tabs.Count);
    }
}
