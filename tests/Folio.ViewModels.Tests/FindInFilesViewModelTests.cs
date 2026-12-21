using System.Text.Json;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Search;
using Folio.Core.Session;
using Folio.Core.Workspace;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Search;
using Folio.ViewModels.Shell;
using Xunit;
using DocViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.ViewModels.Tests;

/// <summary>
/// The Find in Files panel's view model (folio-y2u.6, ADR 0504 to 0507) on the real Core engine over temp folders. The UI
/// thread is the test thread: the dispatcher queues posted work (<see cref="FakeDispatcher.Deferred"/>) and the test pumps it,
/// so the tests also check that results reach the view model only through the dispatcher, in batches.
/// </summary>
public sealed class FindInFilesViewModelTests : IDisposable
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(30);

    private readonly TempDir _temp = new();
    private readonly CountingDispatcher _dispatcher = new();
    private readonly FakeHost _host;

    public FindInFilesViewModelTests()
    {
        _host = new FakeHost { Root = _temp.Path };
    }

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose() => _temp.Dispose();

    private string Write(string relative, string text)
    {
        string path = Path.Combine(_temp.Path, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private FindInFilesViewModel Create(TimeProvider? time = null, IWorkspaceFileSystem? fileSystem = null, FindInFilesLimits? limits = null) =>
        new(_host, _dispatcher, time, fileSystem is null && limits is null ? null : () => new FindInFilesEngine(fileSystem, limits));

    /// <summary>Runs queued UI work until <paramref name="condition"/> holds (or fails after <see cref="Bound"/>).</summary>
    private async Task PumpUntilAsync(Func<bool> condition, string what)
    {
        DateTime deadline = DateTime.UtcNow + Bound;
        while (true)
        {
            _dispatcher.Inner.Pump();
            if (condition())
            {
                return;
            }

            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for " + what);
            await Task.Delay(5, Ct);
        }
    }

    private Task PumpUntilIdleAsync(FindInFilesViewModel vm) =>
        PumpUntilAsync(() => vm.WhenIdle.IsCompleted && _dispatcher.Inner.Pending == 0, "the search to finish");

    private static FindInFilesViewModel Opened(FindInFilesViewModel vm)
    {
        vm.Open();
        return vm;
    }

    [Fact]
    public async Task Results_are_grouped_by_file_sorted_by_path_with_match_positions_previews_and_counts()
    {
        Write("b.md", "x needle y\n");
        Write("a.md", "    needle one\nnothing\ntwo NEEDLE\n");
        Write("docs/c.md", "needle\n");
        Write("z.txt", "no match here\n");
        using FindInFilesViewModel vm = Opened(Create());

        vm.Query = "needle";
        vm.SearchNow();
        Assert.True(vm.IsSearching);
        Assert.Equal("Searching...", vm.StatusText);
        await PumpUntilIdleAsync(vm);

        Assert.False(vm.IsSearching);
        Assert.Equal(["a.md", "b.md", "docs/c.md"], vm.Files.Select(f => f.RelativePath));
        Assert.Equal(["a.md", "b.md", "c.md"], vm.Files.Select(f => f.FileName));
        Assert.Equal(["", "", "docs"], vm.Files.Select(f => f.Folder));
        Assert.Equal(Path.Combine(_temp.Path, "docs", "c.md"), vm.Files[2].FullPath);
        Assert.Equal([2, 1, 1], vm.Files.Select(f => f.MatchCount));
        Assert.Equal("a.md, 2 matches", vm.Files[0].Name);
        Assert.True(vm.Files.All(f => f.IsExpanded));

        FindInFilesMatchViewModel first = vm.Files[0].Matches[0];
        Assert.Equal((1, 5, 1, 11), (first.Line, first.Column, first.EndLine, first.EndColumn));
        Assert.Equal(("", "needle", " one"), (first.PreviewBefore, first.PreviewMatch, first.PreviewAfter)); // indentation dropped
        Assert.Equal("Line 1: needle one", first.Name);
        FindInFilesMatchViewModel second = vm.Files[0].Matches[1];
        Assert.Equal((3, 5), (second.Line, second.Column));
        Assert.Equal(("two ", "NEEDLE", ""), (second.PreviewBefore, second.PreviewMatch, second.PreviewAfter)); // case-insensitive
        Assert.Same(vm.Files[0], second.File);

        Assert.Equal(4, vm.MatchCount);
        Assert.Equal("4 matches in 3 files.", vm.StatusText);
        Assert.Equal(string.Empty, vm.DetailText);
        Assert.Null(vm.ErrorText);
        Assert.Equal(FindInFilesStatus.Completed, vm.LastSummary!.Status);
    }

    [Fact]
    public void A_match_far_into_a_long_line_keeps_little_text_before_it_but_its_name_keeps_the_whole_preview()
    {
        int keep = FindInFilesMatchViewModel.KeptContextBefore;
        string before = new string('x', 100) + " \U0001F600" + new string('y', keep - 1); // the cut would start inside the emoji
        string preview = before + "agent tail";
        var far = new SearchMatch(9, 501, 5, 9, 506, preview, 400, before.Length, 5);
        string words = "lorem ipsum dolor sit amet, and then the ";
        var wordy = new SearchMatch(4, 42, 5, 4, 47, words + "agent", 0, words.Length, 5);
        string limit = new string('z', FindInFilesMatchViewModel.MaxContextBefore);
        var near = new SearchMatch(2, 27, 5, 2, 32, "  " + limit + "agent", 0, 2 + limit.Length, 5);
        var file = new FindInFilesFileViewModel(new FileSearchResult("C:/w/a.md", "a.md", DocumentEncoding.Utf8, [far, wordy, near], false));

        FindInFilesMatchViewModel farRow = file.Matches[0];
        Assert.Equal("…" + new string('y', keep - 1), farRow.PreviewBefore); // keeping all would split the surrogate pair: one fewer
        Assert.Equal(("agent", " tail"), (farRow.PreviewMatch, farRow.PreviewAfter));
        Assert.Equal($"Line 9: …{preview}", farRow.Name);

        Assert.Equal("…and then the ", file.Matches[1].PreviewBefore); // cut at a word start within the kept characters
        Assert.Equal($"Line 4: {words}agent", file.Matches[1].Name);

        FindInFilesMatchViewModel nearRow = file.Matches[2];
        Assert.Equal((limit, "agent"), (nearRow.PreviewBefore, nearRow.PreviewMatch)); // up to the limit: not cut, indentation dropped
        Assert.Equal($"Line 2: {limit}agent", nearRow.Name);
    }

    [Fact]
    public async Task The_skipped_folders_setting_is_read_when_a_search_starts()
    {
        Write("a.md", "needle\n");
        Write("node_modules/dep.md", "needle\n");
        Write("dist/out.md", "needle\n");
        using FindInFilesViewModel vm = Opened(Create());
        vm.Query = "needle";

        vm.SearchNow(); // the default four names
        await PumpUntilIdleAsync(vm);
        Assert.Equal(["a.md", "dist/out.md"], vm.Files.Select(f => f.RelativePath));

        _host.ExcludedFolders = ["dist"]; // takes effect for the next search
        vm.SearchNow();
        await PumpUntilIdleAsync(vm);
        Assert.Equal(["a.md", "node_modules/dep.md"], vm.Files.Select(f => f.RelativePath));

        _host.ExcludedFolders = [];
        vm.SearchNow();
        await PumpUntilIdleAsync(vm);
        Assert.Equal(["a.md", "dist/out.md", "node_modules/dep.md"], vm.Files.Select(f => f.RelativePath));
    }

    [Fact]
    public async Task Options_and_globs_reach_the_engine()
    {
        Write("a.md", "Word word words\n");
        Write("b.txt", "word\n");
        Write("sub/c.md", "word\n");
        using FindInFilesViewModel vm = Opened(Create());

        vm.Query = "word";
        vm.MatchCase = true;
        vm.WholeWord = true;
        vm.Include = "*.md";
        vm.Exclude = "sub/**";
        vm.SearchNow();
        await PumpUntilIdleAsync(vm);
        FindInFilesFileViewModel only = Assert.Single(vm.Files);
        Assert.Equal("a.md", only.RelativePath);
        Assert.Equal(6, Assert.Single(only.Matches).Column);

        vm.Include = string.Empty;
        vm.Exclude = string.Empty;
        vm.IsRegex = true;
        vm.WholeWord = false;
        vm.Query = "w(or)d";
        vm.SearchNow();
        await PumpUntilIdleAsync(vm);
        Assert.Equal(["a.md", "b.txt", "sub/c.md"], vm.Files.Select(f => f.RelativePath));
        Assert.Equal(2, vm.Files[0].MatchCount); // "word", "word" of "words"; "Word" differs in case
    }

    [Fact]
    public async Task Results_stream_in_while_the_search_is_still_running()
    {
        Write("fast.md", "needle\n");
        Write("slow.md", "needle\n");
        using var fs = new GatedFileSystem("slow.md");
        using FindInFilesViewModel vm = Opened(Create(fileSystem: fs));

        vm.Query = "needle";
        vm.SearchNow();
        await PumpUntilAsync(() => vm.Files.Count == 1, "the first file's result");
        Assert.Equal("fast.md", vm.Files[0].RelativePath);
        Assert.True(vm.IsSearching);
        Assert.Equal("Searching... 1 match in 1 file so far.", vm.StatusText);
        Assert.False(vm.WhenIdle.IsCompleted);

        fs.Release();
        await PumpUntilIdleAsync(vm);
        Assert.Equal(["fast.md", "slow.md"], vm.Files.Select(f => f.RelativePath));
        Assert.Equal("2 matches in 2 files.", vm.StatusText);
    }

    [Fact]
    public async Task A_new_search_cancels_the_previous_one_whose_late_results_never_appear()
    {
        Write("a.md", "foo bar\n");
        Write("slow.md", "foo\n");
        using var fs = new GatedFileSystem("slow.md");
        using FindInFilesViewModel vm = Opened(Create(fileSystem: fs));

        vm.Query = "foo";
        vm.SearchNow();
        await PumpUntilAsync(() => vm.Files.Count == 1, "the first search's fast result");
        FindInFilesRun first = vm.CurrentRun!;

        fs.Gated = null; // the new search reads every file at once; the old run's held read stays held until released
        vm.Query = "bar";
        vm.SearchNow();
        Assert.Empty(vm.Files); // the old results are gone at once
        await PumpUntilIdleAsync(vm);
        fs.Release();
        FindInFilesSummary old = await first.Completion.WaitAsync(Bound, Ct);
        Assert.Equal(FindInFilesStatus.Cancelled, old.Status);
        await Task.Delay(50, Ct);
        _dispatcher.Inner.Pump();

        FindInFilesFileViewModel only = Assert.Single(vm.Files);
        Assert.Equal("a.md", only.RelativePath);
        Assert.Equal(5, only.Matches[0].Column);
        Assert.Equal("1 match in 1 file.", vm.StatusText);
        Assert.NotSame(first, vm.CurrentRun);
    }

    [Fact]
    public async Task Ten_thousand_matches_arrive_in_a_few_batches_and_the_cap_is_reported()
    {
        // 400 files of 30 matches: 12,000 matches, over the engine's 10,000 cap (ADR 0501).
        string line = string.Concat(Enumerable.Repeat("hit ", 30)) + "\n";
        for (int i = 0; i < 400; i++)
        {
            Write($"f{i:D3}.txt", line);
        }

        using FindInFilesViewModel vm = Opened(Create());
        vm.Query = "hit";
        vm.SearchNow();
        await PumpUntilIdleAsync(vm);

        Assert.Equal(10_000, vm.MatchCount);
        Assert.Equal(10_000, vm.Files.Sum(f => f.Matches.Count));
        Assert.True(vm.LastSummary!.Truncated);
        Assert.Equal($"{FindInFilesViewModel.Count(10_000, "match", "matches")} in {FindInFilesViewModel.Count(vm.Files.Count, "file", "files")}. "
            + $"Stopped at {FindInFilesViewModel.Count(10_000, "match", "matches")}: narrow the search to see the rest.", vm.StatusText);
        Assert.Equal(vm.Files.Select(f => f.RelativePath).Order(StringComparer.OrdinalIgnoreCase), vm.Files.Select(f => f.RelativePath));

        // Coalesced deliveries: never more than one queued at a time, so far fewer UI posts than files (ADR 0505).
        int files = vm.Files.Count;
        Assert.True(_dispatcher.Posts < files, $"{_dispatcher.Posts} UI posts for {files} files: results were not batched");
        Assert.True(_dispatcher.MaxQueued <= 2, $"up to {_dispatcher.MaxQueued} posts were queued at once (one delivery plus the summary at most)");
    }

    [Fact]
    public async Task A_delivery_stops_adding_files_once_its_time_budget_is_spent_and_the_rest_follow_in_order()
    {
        // Slow inserts (folio-00c): every file added to the list costs 10 ms of (fake) time, so a 15 ms budget allows two files
        // per UI-thread delivery instead of up to 200. Nothing may be lost, duplicated or reordered by putting the rest back.
        string line = string.Concat(Enumerable.Repeat("hit ", 30)) + "\n";
        for (int i = 0; i < 60; i++)
        {
            Write($"f{i:D3}.txt", line);
        }

        var time = new FakeTimeProvider();
        using FindInFilesViewModel vm = Opened(Create(time));
        var insertsPerRun = new Dictionary<int, int>();
        ((System.Collections.Specialized.INotifyCollectionChanged)vm.Files).CollectionChanged += (_, e) =>
        {
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Add)
            {
                insertsPerRun[_dispatcher.Runs] = insertsPerRun.GetValueOrDefault(_dispatcher.Runs) + 1;
                time.Advance(TimeSpan.FromMilliseconds(10));
            }
        };

        vm.Query = "hit";
        vm.SearchNow();
        await PumpUntilIdleAsync(vm);

        Assert.Equal(60, vm.Files.Count);
        Assert.Equal(60 * 30, vm.MatchCount);
        Assert.Equal(Enumerable.Range(0, 60).Select(i => $"f{i:D3}.txt"), vm.Files.Select(f => f.RelativePath));
        Assert.True(insertsPerRun.Values.Max() <= 2, $"a delivery added {insertsPerRun.Values.Max()} files past its 15 ms budget");
        Assert.True(_dispatcher.MaxQueued <= 2, $"up to {_dispatcher.MaxQueued} posts were queued at once");
    }

    [Fact]
    public async Task Status_texts_cover_no_folder_empty_query_no_matches_invalid_regex_skipped_files_and_cancel()
    {
        Write("a.md", "alpha\n");
        Write("bin.dat", "x\0y needle\0\0");
        using var fs = new GatedFileSystem("slow.md");
        using FindInFilesViewModel vm = Opened(Create(fileSystem: fs));
        Assert.Equal("Type text to find in the folder's files.", vm.StatusText);

        vm.Query = "needle";
        vm.SearchNow();
        await PumpUntilIdleAsync(vm);
        Assert.Equal("No matches in 1 file searched.", vm.StatusText);
        Assert.Equal("1 binary file skipped.", vm.DetailText);

        vm.IsRegex = true;
        vm.Query = "(unclosed";
        vm.SearchNow();
        await PumpUntilIdleAsync(vm);
        Assert.Equal(FindInFilesStatus.InvalidQuery, vm.LastSummary!.Status);
        Assert.False(string.IsNullOrWhiteSpace(vm.ErrorText));
        Assert.Equal(vm.LastSummary.ErrorMessage, vm.ErrorText);
        Assert.Equal("No search was run.", vm.StatusText);

        // Escape while a search runs cancels it; the results so far stay.
        Write("slow.md", "alpha\n");
        vm.IsRegex = false;
        vm.Query = "alpha";
        vm.SearchNow();
        await PumpUntilAsync(() => vm.Files.Count == 1, "the fast result");
        Assert.Null(vm.ErrorText);
        Assert.True(vm.Escape());
        Assert.Equal("Cancelling... 1 match in 1 file so far.", vm.StatusText);
        fs.Release();
        await PumpUntilIdleAsync(vm);
        Assert.Equal(FindInFilesStatus.Cancelled, vm.LastSummary!.Status);
        Assert.Equal("Search cancelled: 1 match in 1 file found before it stopped.", vm.StatusText);
        Assert.Single(vm.Files);
        Assert.False(vm.Escape()); // nothing running: the shell closes the panel instead

        vm.Query = string.Empty;
        vm.SearchNow();
        Assert.Empty(vm.Files);
        Assert.Equal("Type text to find in the folder's files.", vm.StatusText);

        _host.Root = null;
        vm.OnRootChanged();
        Assert.False(vm.HasRoot);
        Assert.Equal("Open a folder (File > Open Folder) to search in its files.", vm.StatusText);
        FindInFilesRun? before = vm.CurrentRun;
        vm.Query = "alpha";
        vm.SearchNow();
        Assert.Same(before, vm.CurrentRun); // nothing to search without a folder
        Assert.False(vm.IsSearching);
        Assert.Empty(vm.Files);
    }

    [Fact]
    public async Task Typing_searches_once_after_the_quiet_time_and_not_while_the_panel_is_closed()
    {
        Write("a.md", "abc\n");
        var time = new FakeTimeProvider();
        using FindInFilesViewModel vm = Create(time);

        vm.Query = "a"; // panel closed: no search
        time.Advance(TimeSpan.FromSeconds(1));
        _dispatcher.Inner.Pump();
        Assert.Null(vm.CurrentRun);

        vm.Open(); // opening with a query typed earlier searches it at once
        Assert.Equal("a", vm.CurrentRun!.Query.Pattern);
        await PumpUntilIdleAsync(vm);
        FindInFilesRun opened = vm.CurrentRun;

        vm.Query = "ab";
        time.Advance(TimeSpan.FromMilliseconds(200));
        vm.Query = "abc";
        time.Advance(FindInFilesViewModel.TypingDelay - TimeSpan.FromMilliseconds(1));
        _dispatcher.Inner.Pump();
        Assert.Same(opened, vm.CurrentRun); // still quiet-time: no search for "ab" or "abc" yet

        time.Advance(TimeSpan.FromMilliseconds(1));
        _dispatcher.Inner.Pump();
        Assert.Equal("abc", vm.CurrentRun!.Query.Pattern);
        FindInFilesRun run = vm.CurrentRun;
        await PumpUntilIdleAsync(vm);
        Assert.Single(vm.Files);

        // An option change also searches after the quiet time; Escape before it fires drops it.
        vm.MatchCase = true;
        Assert.True(vm.Escape());
        time.Advance(TimeSpan.FromSeconds(1));
        _dispatcher.Inner.Pump();
        Assert.Same(run, vm.CurrentRun);
    }

    [Fact]
    public async Task Opening_with_a_selection_seed_searches_it_at_once_and_asks_for_focus()
    {
        Write("a.md", "find me\n");
        using FindInFilesViewModel vm = Create();
        int focusRequests = 0;
        vm.FocusRequested += (_, _) => focusRequests++;

        vm.Open("find me");
        Assert.True(vm.IsOpen);
        Assert.Equal(1, focusRequests);
        Assert.Equal("find me", vm.Query);
        Assert.Equal("find me", vm.CurrentRun!.Query.Pattern);
        await PumpUntilIdleAsync(vm);
        Assert.Single(vm.Files);

        FindInFilesRun run = vm.CurrentRun;
        vm.Open("two\nlines"); // a multi-line selection is not a query
        Assert.Equal("find me", vm.Query);
        Assert.Same(run, vm.CurrentRun);
        Assert.Equal(2, focusRequests);

        vm.Close();
        Assert.False(vm.IsOpen);
        Assert.Single(vm.Files); // kept for the next open
    }

    [Fact]
    public void The_seed_is_the_editors_last_reported_single_line_selection()
    {
        TextDocument doc = TextDocument.Create("first line\r\nsecond line\r\n", DocumentEncoding.Utf8, LineEnding.CrLf);
        string Seed(long anchorLine, long anchorColumn, long activeLine, long activeColumn) =>
            EditorViewStates.SingleLineSelectionText(StateWith(anchorLine, anchorColumn, activeLine, activeColumn), doc)!;

        Assert.Equal("cond", Seed(2, 3, 2, 7));
        Assert.Equal("cond", Seed(2, 7, 2, 3)); // selected backwards
        Assert.Null(Seed(2, 3, 2, 3)); // a caret only
        Assert.Null(Seed(1, 3, 2, 3)); // two lines
        Assert.Null(Seed(2, 3, 2, 99)); // past the line (stale report)
        Assert.Null(EditorViewStates.SingleLineSelectionText(TabViewState.Empty, doc));
    }

    private static TabViewState StateWith(long anchorLine, long anchorColumn, long activeLine, long activeColumn)
    {
        var state = new EditorViewState
        {
            Cursor = new Position { Line = activeLine, Column = activeColumn },
            Selections = [new Selection
            {
                Anchor = new Position { Line = anchorLine, Column = anchorColumn },
                Active = new Position { Line = activeLine, Column = activeColumn },
            }],
            FirstVisibleLine = 1,
            ScrollTop = 0,
            Zoom = 1,
            ViewMode = Folio.Core.Bridge.Protocol.ViewMode.Raw,
        };
        return EditorViewStates.ToTabViewState(state, TabViewState.Empty);
    }

    [Fact]
    public async Task Activating_a_match_opens_the_file_in_the_window_and_reveals_the_match_then_reuses_the_tab()
    {
        using var t = new TestApp();
        string root = t.Temp.File("ws");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "notes.md"), "intro\n\n  the target here\nand target again\n");
        WindowViewModel window = t.App.NewWindow();
        await window.OpenFolderAsync(root);
        Assert.Equal(Path.GetFullPath(root), window.FindInFiles.Root);

        t.Dispatcher.Deferred = true;
        FindInFilesViewModel vm = window.FindInFiles;
        vm.Open("target");
        await PumpUntilAsync(t.Dispatcher, () => vm.WhenIdle.IsCompleted && vm.Files.Count == 1, "the search");
        FindInFilesFileViewModel file = Assert.Single(vm.Files);
        Assert.Equal(2, file.MatchCount);
        t.Dispatcher.Deferred = false;

        await vm.ActivateAsync(file.Matches[0]);
        DocumentTabViewModel tab = Assert.Single(window.Tabs);
        Assert.Same(tab, window.ActiveTab);
        Assert.Equal(Path.Combine(root, "notes.md"), tab.FilePath);
        Assert.Equal((3, 7), (tab.PendingRevealLine, tab.PendingRevealColumn));
        Assert.Equal((3, 13), tab.PendingRevealEnd); // the whole match is selected (folio-y2u.11, ADR 0532)
        Assert.Same(file.Matches[0], vm.SelectedItem);
        Assert.Equal(DocViewMode.Split, tab.ViewMode); // opened Rendered by default (ADR 0733), the reveal shows the editor

        // The second match: the same tab, now showing the rendered view only, switches to Split and reveals line 4.
        tab.ViewMode = DocViewMode.Rendered;
        window.NewDocument(); // another tab in front
        await vm.ActivateAsync(file.Matches[1]);
        Assert.Equal(2, window.Tabs.Count);
        Assert.Same(tab, window.ActiveTab);
        Assert.Equal(DocViewMode.Split, tab.ViewMode);
        Assert.Equal((4, 5), (tab.PendingRevealLine, tab.PendingRevealColumn));
        Assert.Equal((4, 11), tab.PendingRevealEnd);

        // Activating a file row opens nothing (the tree folds it itself).
        await vm.ActivateAsync(file);
        Assert.True(file.IsExpanded);
        Assert.Equal(2, window.Tabs.Count);
    }

    [Fact]
    public async Task The_window_command_opens_its_panel_and_closing_the_folder_clears_the_results()
    {
        using var t = new TestApp();
        string root = t.Temp.File("ws");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "a.md"), "zebra\n");
        WindowViewModel window = t.App.NewWindow();
        Assert.Null(window.FindInFiles.Root);
        Assert.False(window.ShowsLeftPane); // no folder, no panel

        Assert.True(t.App.Commands.TryGet(CommandIds.SearchFindInFiles, out FolioCommand? command));
        Assert.Equal("Ctrl+Shift+F", command!.DefaultGesture);
        await command.ExecuteAsync(null, Ct);
        Assert.True(window.FindInFiles.IsOpen);
        Assert.True(window.ShowsLeftPane);
        Assert.False(window.ShowsWorkspaceTree);
        Assert.Equal("Open a folder (File > Open Folder) to search in its files.", window.FindInFiles.StatusText);

        await window.OpenFolderAsync(root);
        Assert.True(window.FindInFiles.HasRoot);
        Assert.False(window.ShowsWorkspaceTree); // the panel takes the left pane while it is open

        t.Dispatcher.Deferred = true;
        await command.ExecuteAsync("zebra", Ct);
        await PumpUntilAsync(t.Dispatcher, () => window.FindInFiles.WhenIdle.IsCompleted && window.FindInFiles.Files.Count == 1, "the search");
        t.Dispatcher.Deferred = false;

        window.CloseFolder();
        Assert.Empty(window.FindInFiles.Files);
        Assert.False(window.FindInFiles.HasRoot);

        window.FindInFiles.Close();
        Assert.False(window.ShowsLeftPane);
    }

    private static async Task PumpUntilAsync(FakeDispatcher dispatcher, Func<bool> condition, string what)
    {
        DateTime deadline = DateTime.UtcNow + Bound;
        while (true)
        {
            dispatcher.Pump();
            if (condition())
            {
                return;
            }

            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for " + what);
            await Task.Delay(5, Ct);
        }
    }

    private sealed class FakeHost : IFindInFilesHost
    {
        public string? Root { get; set; }

        public IReadOnlyList<string> ExcludedFolders { get; set; } = WorkspaceDefaults.ExcludedDirectoryNames;

        public Task<DocumentTabViewModel?> OpenFileAsync(string path) => throw new NotSupportedException("Opening is tested through a real window.");
    }

    /// <summary>A deferred <see cref="FakeDispatcher"/> that counts posts and the most that were queued at once.</summary>
    private sealed class CountingDispatcher : IUiDispatcher
    {
        public FakeDispatcher Inner { get; } = new() { Deferred = true };

        public int Posts { get; private set; }

        public int MaxQueued { get; private set; }

        /// <summary>How many posted actions have started running (the current one included).</summary>
        public int Runs { get; private set; }

        public bool CheckAccess() => Inner.CheckAccess();

        public void Post(Action action)
        {
            lock (Inner)
            {
                Posts++;
                Inner.Post(() =>
                {
                    Runs++;
                    action();
                });
                MaxQueued = Math.Max(MaxQueued, Inner.Pending);
            }
        }

        public Task InvokeAsync(Action action)
        {
            Post(action);
            return Task.CompletedTask;
        }
    }

    /// <summary>The real file system, except that reading files named <see cref="Gated"/> waits until <see cref="Release"/>.</summary>
    private sealed class GatedFileSystem(string gatedName) : IWorkspaceFileSystem, IDisposable
    {
        private readonly PhysicalWorkspaceFileSystem _inner = PhysicalWorkspaceFileSystem.Instance;
        private readonly ManualResetEventSlim _gate = new(false);

        public string? Gated { get; set; } = gatedName;

        public void Release() => _gate.Set();

        public IEnumerable<WorkspaceEntry> EnumerateDirectory(string directoryPath) => _inner.EnumerateDirectory(directoryPath);

        public byte[] ReadFile(string filePath, long maxBytes)
        {
            if (Gated is { } name && string.Equals(Path.GetFileName(filePath), name, StringComparison.OrdinalIgnoreCase))
            {
                _gate.Wait(Bound);
            }

            return _inner.ReadFile(filePath, maxBytes);
        }

        public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

        public bool FileExists(string path) => _inner.FileExists(path);

        public void Dispose()
        {
            _gate.Set();
            _gate.Dispose();
        }
    }
}
