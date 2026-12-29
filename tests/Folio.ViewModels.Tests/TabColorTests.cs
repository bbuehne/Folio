using Folio.Core.Documents;
using Folio.Core.Paths;
using Folio.Core.Session;
using Folio.Core.TabColors;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Session;
using Folio.ViewModels.Shell;
using Folio.ViewModels.TabColors;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>
/// Tab colors in the view models (folio-7s4, ADR 0823): rules by path across windows, the Tab Color dialog model, the palette
/// command, untitled tabs in the session, tear-off, and the automatic per-run repository colors. Repository roots go through the
/// service's marker seam, so the tests never depend on whether the temp folder sits inside some repository.
/// </summary>
public sealed class TabColorTests
{
    private sealed class FakeDialogPresenter : ITabColorDialogPresenter
    {
        public List<TabColorDialogViewModel> Shown { get; } = [];

        public void Show(TabColorDialogViewModel viewModel) => Shown.Add(viewModel);
    }

    private static async Task<DocumentTabViewModel> OpenAsync(WindowViewModel window, string path) =>
        (await window.OpenDocumentAsync(path, Ct)).Tab!;

    private static string Write(TestApp t, string relative, string text = "x\n")
    {
        string path = t.Temp.File(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>Only the folders in <paramref name="repos"/> hold a .git marker.</summary>
    private static void ReposAt(TestApp t, params string[] repos) =>
        t.App.TabColors.MarkerExists = d => repos.Any(r => string.Equals(d, r, StringComparison.OrdinalIgnoreCase));

    private static TabColorDialogViewModel Dialog(TestApp t, DocumentTabViewModel tab)
    {
        var presenter = new FakeDialogPresenter();
        t.App.AttachTabColorDialog(presenter);
        tab.ShowColorDialog();
        return Assert.Single(presenter.Shown);
    }

    private static TabColorStore Rules(TestApp t) => t.App.TabColors.Store;

    // ---- rules by path ----

    [Fact]
    public async Task Rules_on_every_level_coexist_the_deepest_wins_and_every_window_updates_live()
    {
        using var t = new TestApp();
        ReposAt(t);
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        DocumentTabViewModel a = await OpenAsync(w1, Write(t, @"repo\docs\a.md"));
        DocumentTabViewModel b = await OpenAsync(w2, Write(t, @"repo\docs\sub\b.md"));
        DocumentTabViewModel c = await OpenAsync(w1, Write(t, @"repo\c.md"));
        var changed = new List<string?>();
        b.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Rules(t).SetRule(t.Temp.File("repo"), TabColor.Green);
        Rules(t).SetRule(t.Temp.File(@"repo\docs"), TabColor.Blue);
        Rules(t).SetRule(a.FilePath!, TabColor.Pink);

        Assert.Equal(new TabColorResolution(TabColor.Pink, TabColorSource.File, a.FilePath), a.ColorResolution);
        Assert.Equal(TabColor.Blue, b.EffectiveColor); // another window, a subfolder: updated live
        Assert.Equal(TabColor.Green, c.EffectiveColor);
        Assert.Contains(nameof(DocumentTabViewModel.EffectiveColor), changed);
        Assert.Equal($"Color: Blue, from folder {t.Temp.File(@"repo\docs")}", b.ColorDescription);
        Assert.Equal($"{b.TabToolTip}{Environment.NewLine}Color: Blue, from folder {t.Temp.File(@"repo\docs")}", b.TabHoverText);
        Assert.Equal("Color: Pink, set on this file", a.ColorDescription);

        Rules(t).RemoveRule(t.Temp.File(@"repo\docs")); // the parent's and the file's rules stay
        Assert.Equal(TabColor.Pink, a.EffectiveColor);
        Assert.Equal(TabColor.Green, b.EffectiveColor);
        Rules(t).RemoveRule(t.Temp.File("repo"));
        Assert.Null(b.EffectiveColor);
        Assert.Equal(b.TabToolTip, b.TabHoverText);
    }

    [Fact]
    public async Task A_file_tab_has_no_own_color_and_an_untitled_tab_takes_only_its_own()
    {
        using var t = new TestApp();
        ReposAt(t);
        WindowViewModel w = t.App.NewWindow();
        DocumentTabViewModel file = await OpenAsync(w, Write(t, @"docs\a.md"));
        Rules(t).SetRule(t.Temp.File("docs"), TabColor.Blue);
        DocumentTabViewModel untitled = w.NewDocument();

        Assert.Throws<InvalidOperationException>(() => file.OwnColor = TabColor.Red);
        file.OwnColor = null; // allowed, no change
        Assert.Null(untitled.EffectiveColor);
        untitled.OwnColor = TabColor.Yellow;
        Assert.Equal(new TabColorResolution(TabColor.Yellow, TabColorSource.Tab, null), untitled.ColorResolution);
    }

    [Fact]
    public async Task Saving_an_untitled_tab_turns_its_color_into_a_file_rule_and_a_followed_move_takes_the_rules_along()
    {
        using var t = new TestApp();
        ReposAt(t);
        WindowViewModel w = t.App.NewWindow();
        DocumentTabViewModel untitled = w.NewDocument();
        untitled.OwnColor = TabColor.Cyan;
        string saved = t.Temp.File(@"plain\saved.md");
        Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
        t.Dialogs.SaveAsAnswers.Enqueue(saved);
        Assert.True(await untitled.SaveAsAsync(Ct));

        Assert.Null(untitled.OwnColor);
        Assert.Equal(TabColor.Cyan, Rules(t).RuleAt(saved)!.Color);
        Assert.Equal(TabColorSource.File, untitled.ColorResolution.Source);

        string target = t.Temp.File(@"plain\renamed.md");
        File.Move(saved, target);
        t.App.FollowMove(saved, target);
        Assert.Equal(target, untitled.FilePath);
        Assert.Null(Rules(t).RuleAt(saved));
        Assert.Equal(TabColor.Cyan, untitled.EffectiveColor); // the renamed file keeps its color
    }

    [Fact]
    public async Task Tear_off_and_moving_between_windows_keep_the_tab_color()
    {
        using var t = new TestApp();
        ReposAt(t);
        WindowViewModel w1 = t.App.NewWindow();
        DocumentTabViewModel a = await OpenAsync(w1, Write(t, @"docs\a.md"));
        DocumentTabViewModel b = await OpenAsync(w1, Write(t, @"docs\b.md"));
        _ = await OpenAsync(w1, Write(t, @"x\c.md"));
        Rules(t).SetRule(a.FilePath!, TabColor.Pink);
        Rules(t).SetRule(t.Temp.File("docs"), TabColor.Teal);

        WindowViewModel torn = t.App.DetachTab(a)!;
        Assert.Same(a, Assert.Single(torn.Tabs));
        Assert.Equal(TabColor.Pink, a.EffectiveColor);
        t.App.MoveTabToWindow(b, torn, 1);
        Assert.Equal(TabColor.Teal, b.EffectiveColor);

        Rules(t).RemoveRule(a.FilePath);
        Assert.Equal(TabColor.Teal, a.EffectiveColor);
    }

    // ---- the dialog ----

    [Fact]
    public async Task The_dialog_starts_on_the_repository_root_with_higher_levels_collapsed()
    {
        using var t = new TestApp();
        string repo = t.Temp.File("repo");
        ReposAt(t, repo);
        WindowViewModel w = t.App.NewWindow();
        DocumentTabViewModel tab = await OpenAsync(w, Write(t, @"repo\docs\guide.md"));

        TabColorDialogViewModel d = Dialog(t, tab);

        Assert.True(d.HasPath);
        Assert.Equal(repo, d.RepositoryRoot);
        Assert.Equal(repo, d.SelectedSegment!.Path);
        Assert.True(d.SelectedSegment.IsRepositoryRoot);
        Assert.Equal(tab.FilePath, d.Segments[^1].Path);
        Assert.True(d.Segments[^1].IsFile);
        Assert.Equal("guide.md", d.Segments[^1].Label);
        Assert.Equal(TabColorRules.Levels(tab.FilePath).Count, d.Segments.Count);
        Assert.All(d.Segments.Take(d.AnchorIndex), s => Assert.True(s.IsHidden));
        Assert.All(d.Segments.Skip(d.AnchorIndex), s => Assert.False(s.IsHidden));
        Assert.True(d.CanExpand);
        Assert.Equal(d.AnchorIndex == 1 ? "Show 1 higher folder" : $"Show {d.AnchorIndex} higher folders", d.ExpandName);
        Assert.Equal("None", d.SelectedSwatch.Name);
        Assert.Contains("repository root", d.SelectedSegment.AccessibleName, StringComparison.Ordinal);
        Assert.Contains($"level {d.AnchorIndex + 1} of {d.Segments.Count}", d.SelectedSegment.AccessibleName, StringComparison.Ordinal);
        Assert.StartsWith(d.Segments[0].Label == "/" ? "Folder /, level 1" : "Drive ", d.Segments[0].AccessibleName, StringComparison.Ordinal);

        d.Expand();
        Assert.False(d.CanExpand);
        Assert.All(d.Segments, s => Assert.False(s.IsHidden));
    }

    [Fact]
    public async Task Without_a_repository_the_dialog_starts_on_the_files_folder()
    {
        using var t = new TestApp();
        ReposAt(t);
        WindowViewModel w = t.App.NewWindow();
        DocumentTabViewModel tab = await OpenAsync(w, Write(t, @"notes\a.md"));

        TabColorDialogViewModel d = Dialog(t, tab);

        Assert.Null(d.RepositoryRoot);
        Assert.Equal(t.Temp.File("notes"), d.SelectedSegment!.Path);
        Assert.Equal(d.Segments.Count - 2, d.AnchorIndex);
    }

    [Fact]
    public async Task Apply_sets_or_removes_the_rule_at_the_selected_level_only_and_children_override_without_replacing()
    {
        using var t = new TestApp();
        string repo = t.Temp.File("repo");
        ReposAt(t, repo);
        WindowViewModel w = t.App.NewWindow();
        DocumentTabViewModel tab = await OpenAsync(w, Write(t, @"repo\docs\a.md"));
        DocumentTabViewModel sibling = await OpenAsync(w, Write(t, @"repo\b.md"));

        TabColorDialogViewModel d = Dialog(t, tab);
        d.SelectSwatch(d.AllSwatches.Single(s => s.Color == TabColor.Green));
        Assert.Equal(TabColor.Green, d.SelectedSegment!.DisplayColor); // the selected level previews the pick
        Assert.Equal("Green for every file in repo. This tab will be Green.", d.Summary);
        d.Apply();
        Assert.Equal(TabColor.Green, tab.EffectiveColor);
        Assert.Equal(TabColor.Green, sibling.EffectiveColor);

        // The file itself: a child rule that overrides the repository's for this file only.
        d.SelectSegment(d.Segments[^1]);
        Assert.Equal("None", d.SelectedSwatch.Name);
        d.SelectSwatch(d.AllSwatches.Single(s => s.Color == TabColor.Indigo));
        d.Apply();
        Assert.Equal(TabColor.Indigo, tab.EffectiveColor);
        Assert.Equal(TabColor.Green, sibling.EffectiveColor);
        Assert.Equal(TabColor.Green, Rules(t).RuleAt(repo)!.Color); // the parent's rule stays
        Assert.Equal(TabColor.Green, d.Segments.Single(s => s.Path == repo).RuleColor); // the breadcrumb shows inheritance

        // A rule closer to the file wins, and the summary says so.
        d.SelectSegment(d.Segments.Single(s => s.Path == repo));
        Assert.Equal(TabColor.Green, d.SelectedSwatch.Color);
        d.SelectSwatch(d.AllSwatches.Single(s => s.Color == TabColor.Red));
        Assert.Equal("Red for every file in repo. This tab will be Indigo, from this file's own color, which is closer to the file.", d.Summary);

        // None at a level removes that level's rule only.
        d.SelectSegment(d.Segments[^1]);
        d.SelectSwatch(d.AllSwatches[0]);
        Assert.Equal("Removes the color set on this file. This tab will be Green, from repo.", d.Summary);
        d.Apply();
        Assert.Null(Rules(t).RuleAt(tab.FilePath));
        Assert.Equal(TabColor.Green, tab.EffectiveColor);
    }

    [Fact]
    public async Task Arrow_moves_walk_the_levels_and_swatches_and_left_from_the_first_level_opens_the_expander()
    {
        using var t = new TestApp();
        string repo = t.Temp.File("repo");
        ReposAt(t, repo);
        WindowViewModel w = t.App.NewWindow();
        DocumentTabViewModel tab = await OpenAsync(w, Write(t, @"repo\docs\a.md"));
        TabColorDialogViewModel d = Dialog(t, tab);
        int anchor = d.AnchorIndex;

        d.MoveSegment(1);
        Assert.Equal(t.Temp.File(@"repo\docs"), d.SelectedSegment!.Path);
        d.MoveSegment(5);
        Assert.True(d.SelectedSegment.IsFile); // clamped at the end
        d.MoveSegment(-2);
        Assert.Equal(repo, d.SelectedSegment.Path);
        d.MoveSegment(-1); // past the first shown level: opens the "..." and steps up
        Assert.True(d.IsExpanded);
        Assert.Same(d.Segments[anchor - 1], d.SelectedSegment);

        d.MoveSwatch(1);
        Assert.Equal("Red", d.SelectedSwatch.Name);
        d.MoveSwatch(20);
        Assert.Equal("Pink", d.SelectedSwatch.Name);
        d.MoveSwatch(-20);
        Assert.Equal("None", d.SelectedSwatch.Name);
    }

    [Fact]
    public async Task Two_swatch_sets_share_the_space_the_toggle_and_the_Alt_peek_switch_them_and_names_include_the_set()
    {
        using var t = new TestApp();
        ReposAt(t);
        WindowViewModel w = t.App.NewWindow();
        DocumentTabViewModel tab = await OpenAsync(w, Write(t, @"docs\a.md"));
        TabColorDialogViewModel d = Dialog(t, tab);

        Assert.Equal(1, d.ActiveSet);
        Assert.Equal(["None", "Red", "Orange", "Yellow", "Green", "Teal", "Blue", "Purple", "Pink"], d.Swatches.Select(s => s.Name));
        Assert.Equal("Blue, color set 1", d.Swatches.Single(s => s.Name == "Blue").AccessibleName);
        Assert.Equal("No color", d.Swatches[0].AccessibleName);
        Assert.Equal("TabColorSwatch_Blue", d.Swatches.Single(s => s.Name == "Blue").AutomationId);
        Assert.Equal("Show color set 2", d.ToggleSetName);
        Assert.Equal(17, d.AllSwatches.Count);

        var raised = new List<string?>();
        d.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        d.ToggleSet();
        Assert.Equal(2, d.ActiveSet);
        Assert.Contains(nameof(TabColorDialogViewModel.Swatches), raised);
        Assert.Equal(["None", "Brown", "Olive", "Lime", "Cyan", "Indigo", "Magenta", "Slate", "Coral"], d.Swatches.Select(s => s.Name));
        Assert.Equal("Indigo, color set 2", d.Swatches.Single(s => s.Name == "Indigo").AccessibleName);
        Assert.Equal("Show color set 1", d.ToggleSetName);
        d.ToggleSet();

        d.BeginPeek();
        d.BeginPeek(); // key repeat while held
        Assert.Equal(2, d.ActiveSet);
        d.SelectSwatch(d.Swatches.Single(s => s.Name == "Slate"));
        d.EndPeek();
        Assert.Equal(1, d.ActiveSet);
        Assert.Equal("Slate", d.SelectedSwatch.Name); // the pick stays though its set is not on show
        Assert.Throws<ArgumentOutOfRangeException>(() => d.ActiveSet = 3);

        d.Apply();
        Assert.Equal(TabColor.Slate, Rules(t).RuleAt(t.Temp.File("docs"))!.Color);
        var presenter2 = new FakeDialogPresenter();
        TabColorDialogViewModel again = new(tab, t.App.TabColors);
        Assert.Equal(2, again.ActiveSet); // opens on the set that holds the color the tab shows
        Assert.Equal("Slate", again.SelectedSwatch.Name);
        Assert.Empty(presenter2.Shown);
    }

    [Fact]
    public async Task A_rule_above_the_repository_opens_the_dialog_expanded()
    {
        using var t = new TestApp();
        string repo = t.Temp.File(@"work\repo");
        ReposAt(t, repo);
        WindowViewModel w = t.App.NewWindow();
        DocumentTabViewModel tab = await OpenAsync(w, Write(t, @"work\repo\a.md"));
        Rules(t).SetRule(t.Temp.File("work"), TabColor.Olive);

        TabColorDialogViewModel d = Dialog(t, tab);

        Assert.True(d.IsExpanded);
        Assert.Equal(TabColor.Olive, d.Segments.Single(s => s.Path == t.Temp.File("work")).DisplayColor);
        Assert.Contains("color Olive", d.Segments.Single(s => s.Path == t.Temp.File("work")).AccessibleName, StringComparison.Ordinal);
        Assert.Equal(repo, d.SelectedSegment!.Path); // still starts on the repository root
    }

    [Fact]
    public async Task An_untitled_tab_gets_a_dialog_without_a_path_that_sets_its_own_color()
    {
        using var t = new TestApp();
        WindowViewModel w = t.App.NewWindow();
        DocumentTabViewModel untitled = w.NewDocument();

        TabColorDialogViewModel d = Dialog(t, untitled);

        Assert.False(d.HasPath);
        Assert.Null(d.SelectedSegment);
        Assert.False(d.CanExpand);
        d.SelectSwatch(d.AllSwatches.Single(s => s.Color == TabColor.Coral));
        Assert.Equal("This tab will be Coral.", d.Summary);
        d.Apply();
        Assert.Equal(TabColor.Coral, untitled.OwnColor);
        Assert.Empty(Rules(t).Rules);
    }

    [Fact]
    public async Task The_palette_command_opens_the_dialog_for_the_active_tab()
    {
        using var t = new TestApp();
        ReposAt(t);
        WindowViewModel w = t.App.NewWindow();
        _ = await OpenAsync(w, Write(t, @"docs\other.md"));
        DocumentTabViewModel active = await OpenAsync(w, Write(t, @"docs\active.md"));
        w.ActiveTab = active;
        ICommandRegistry commands = t.App.Commands;
        Assert.True(commands.TryGet(CommandIds.TabColor, out FolioCommand? command));
        Assert.Equal("Tab Color...", command!.DisplayName);
        Assert.Null(command.DefaultGesture);
        Assert.False(command.IsEnabled); // no dialog attached yet
        Assert.False(active.CanShowColorDialog && t.App.CanShowTabColorDialog);

        var presenter = new FakeDialogPresenter();
        t.App.AttachTabColorDialog(presenter);
        Assert.Throws<InvalidOperationException>(() => t.App.AttachTabColorDialog(presenter));
        Assert.Equal(CommandExecutionResult.Executed, await commands.ExecuteAsync(CommandIds.TabColor, cancellationToken: Ct));
        Assert.Same(active, Assert.Single(presenter.Shown).Tab);
        Assert.Equal("Tab Color: active.md", presenter.Shown[0].Title);
    }

    // ---- session and persistence ----

    [Fact]
    public async Task Only_an_untitled_tabs_own_color_goes_into_the_session()
    {
        using var t = new TestApp();
        ReposAt(t);
        var store = new FakePersistence();
        using var session = new SessionCoordinator(t.App, store, t.Dispatcher);
        WindowViewModel w = t.App.NewWindow();
        DocumentTabViewModel file = await OpenAsync(w, Write(t, @"docs\a.md"));
        DocumentTabViewModel untitled = w.NewDocument();
        Rules(t).SetRule(file.FilePath!, TabColor.Blue);
        session.Start();
        int before = store.Updates.Count;

        untitled.OwnColor = TabColor.Purple;

        Assert.True(store.Updates.Count > before);
        Assert.Equal([null, "purple"], store.Updates[^1].Windows[0].Tabs.Select(x => x.Color));
        untitled.OwnColor = null;
        Assert.All(store.Updates[^1].Windows[0].Tabs, x => Assert.Null(x.Color));
    }

    [Fact]
    public async Task A_session_restores_untitled_colors_and_ignores_colors_on_file_tabs_and_unknown_ones()
    {
        using var t = new TestApp();
        AppPaths paths = SessionCoordinatorTests.PathsOf(t);
        string aPath = Write(t, @"docs\a.md");
        TextDocument a = (await DocumentFile.LoadAsync(aPath, cancellationToken: Ct)).Document!;
        TextDocument draft = TextDocument.Create("draft", DocumentEncoding.Utf8, LineEnding.Lf);
        TextDocument draft2 = TextDocument.Create("draft2", DocumentEncoding.Utf8, LineEnding.Lf);
        using (var writer = new SessionStore(paths))
        {
            await writer.ExitAsync(new SessionSnapshot(
            [
                new WindowSnapshot(null,
                [
                    new TabSnapshot(Guid.NewGuid().ToString("N"), a, false) { Path = aPath, Color = "teal" },
                    new TabSnapshot(Guid.NewGuid().ToString("N"), draft, true) { UntitledNumber = 2, Color = "PINK" },
                    new TabSnapshot(Guid.NewGuid().ToString("N"), draft2, true) { UntitledNumber = 3, Color = "chartreuse" },
                ], 0),
            ]), Ct);
        }

        using var reader = new SessionStore(paths);
        SessionRestoreResult result = await reader.RestoreAsync(Ct);
        using var session = new SessionCoordinator(t.App, new FakePersistence(), t.Dispatcher);
        await session.RestoreAsync(result, [new PlacementRect(0, 0, 1920, 1040)], Ct);

        WindowViewModel w = Assert.Single(t.App.Windows);
        Assert.Equal([null, TabColor.Pink, null], w.Tabs.Select(x => x.OwnColor));
        Assert.Null(w.Tabs[0].EffectiveColor);
    }

    [Fact]
    public async Task Attaching_the_persisted_store_recolors_open_tabs_and_rules_written_by_one_run_color_the_next()
    {
        using var t = new TestApp();
        AppPaths paths = SessionCoordinatorTests.PathsOf(t);
        string file = Write(t, @"docs\a.md");
        using (var first = new TabColorStore(paths))
        {
            first.SetRule(t.Temp.File("docs").ToUpperInvariant(), TabColor.Yellow);
        }

        WindowViewModel w = t.App.NewWindow();
        DocumentTabViewModel tab = await OpenAsync(w, file);
        Assert.Null(tab.EffectiveColor); // in-memory rules until the store is attached

        using var store = new TabColorStore(paths);
        t.App.AttachTabColors(store);
        Assert.Equal(TabColor.Yellow, tab.EffectiveColor);
        Assert.Throws<InvalidOperationException>(() => t.App.AttachTabColors(store));

        // A change from a background thread reaches the UI thread through the dispatcher.
        t.Dispatcher.Deferred = true;
        await Task.Run(() => store.RemoveRule(t.Temp.File("docs")), Ct);
        Assert.Equal(TabColor.Yellow, tab.EffectiveColor);
        t.Dispatcher.Pump();
        Assert.Null(tab.EffectiveColor);
    }

    [Fact]
    public void The_dialogs_repository_search_gives_up_on_a_slow_disk()
    {
        using var t = new TestApp();
        using var gate = new ManualResetEventSlim();
        t.App.TabColors.MarkerExists = _ =>
        {
            gate.Wait(TimeSpan.FromSeconds(10));
            return true;
        };

        string? result = t.App.TabColors.FindRepositoryRoot(@"C:\ws\deep\a.md");
        gate.Set();

        Assert.Null(result);
    }

    // ---- automatic repository colors ----

    private static async Task<(TestApp T, string RepoA, string RepoB)> TwoReposAsync()
    {
        var t = new TestApp();
        string repoA = t.Temp.File("alpha");
        string repoB = t.Temp.File("beta");
        ReposAt(t, repoA, repoB);
        _ = Write(t, @"alpha\a1.md");
        _ = Write(t, @"alpha\docs\a2.md");
        _ = Write(t, @"beta\b1.md");
        _ = Write(t, @"loose\c.md");

        // Repository searches run on the thread pool and report back through the dispatcher. The real one marshals to the UI thread;
        // the fake one does that only while Deferred (otherwise it runs the refresh on the pool thread, racing the test).
        t.Dispatcher.Deferred = true;
        await Task.CompletedTask;
        return (t, repoA, repoB);
    }

    // Waits for the background repository searches, then runs the refresh they queued on the (deferred) fake dispatcher.
    private static async Task SettleAsync(TestApp t)
    {
        await t.App.TabColors.RepositorySearchesIdle();
        t.Dispatcher.Pump();
    }

    [Fact]
    public async Task Repositories_get_colors_in_order_of_first_appearance_the_same_in_every_window_and_stable_across_close_and_reopen()
    {
        (TestApp t, string repoA, string repoB) = await TwoReposAsync();
        using (t)
        {
            t.App.SetAutomaticTabColors(true);
            WindowViewModel w1 = t.App.NewWindow();
            WindowViewModel w2 = t.App.NewWindow();
            DocumentTabViewModel b1 = await OpenAsync(w1, t.Temp.File(@"beta\b1.md"));
            await SettleAsync(t);
            DocumentTabViewModel a1 = await OpenAsync(w1, t.Temp.File(@"alpha\a1.md"));
            await SettleAsync(t);
            DocumentTabViewModel a2 = await OpenAsync(w2, t.Temp.File(@"alpha\docs\a2.md"));
            DocumentTabViewModel loose = await OpenAsync(w2, t.Temp.File(@"loose\c.md"));
            await SettleAsync(t);

            Assert.Equal(new TabColorResolution(TabColor.Blue, TabColorSource.Automatic, repoB), b1.ColorResolution); // first seen
            Assert.Equal(TabColor.Green, a1.EffectiveColor);
            Assert.Equal(TabColor.Green, a2.EffectiveColor); // another window, a subfolder: the same color
            Assert.Null(loose.EffectiveColor); // outside every repository
            Assert.Equal("Color: Blue (automatic, repository beta)", b1.ColorDescription);

            await w1.CloseTabAsync(b1, Ct);
            DocumentTabViewModel again = await OpenAsync(w2, t.Temp.File(@"beta\b1.md"));
            await SettleAsync(t);
            Assert.Equal(TabColor.Blue, again.EffectiveColor); // stable for the run

            Assert.Empty(Rules(t).Rules); // nothing becomes a rule
        }
    }

    [Fact]
    public async Task A_repository_search_is_over_only_after_what_it_found_was_announced()
    {
        using var announcing = new ManualResetEventSlim();
        using var goOn = new ManualResetEventSlim();
        var service = new TabColorService(TabColorStore.InMemory()) { AutomaticEnabled = true, MarkerExists = _ => true };
        service.RepositoriesFound += (_, _) =>
        {
            announcing.Set();
            goOn.Wait(TimeSpan.FromSeconds(30));
        };

        service.Resolve(null, Path.Combine(Path.GetTempPath(), "alpha", "a.md"));
        Assert.True(announcing.Wait(TimeSpan.FromSeconds(30), Ct));
        Task idle = service.RepositorySearchesIdle();
        Assert.False(idle.IsCompleted);
        goOn.Set();
        await idle.WaitAsync(TimeSpan.FromSeconds(30), Ct);
    }

    [Fact]
    public async Task Automatic_colors_are_never_saved_and_a_new_run_assigns_afresh()
    {
        (TestApp t, string _, string repoB) = await TwoReposAsync();
        using (t)
        {
            AppPaths paths = SessionCoordinatorTests.PathsOf(t);
            using var store = new TabColorStore(paths);
            t.App.AttachTabColors(store);
            t.App.SetAutomaticTabColors(true);
            WindowViewModel w = t.App.NewWindow();
            _ = await OpenAsync(w, t.Temp.File(@"alpha\a1.md"));
            await SettleAsync(t);
            DocumentTabViewModel b = await OpenAsync(w, t.Temp.File(@"beta\b1.md"));
            await SettleAsync(t);
            Assert.Equal(TabColor.Green, b.EffectiveColor);
            store.Flush();
            Assert.Empty(store.Rules);
            Assert.False(File.Exists(store.FilePath)); // nothing was ever written

            // The next run (a new service) sees beta first: it gets the first color.
            var next = new TabColorService(TabColorStore.InMemory()) { AutomaticEnabled = true, MarkerExists = t.App.TabColors.MarkerExists };
            Assert.Null(next.Resolve(null, b.FilePath).Color); // the search runs in the background first
            await next.RepositorySearchesIdle();
            Assert.Equal(new TabColorResolution(TabColor.Blue, TabColorSource.Automatic, repoB), next.Resolve(null, b.FilePath));
        }
    }

    [Fact]
    public async Task Explicit_rules_beat_automatic_colors_and_automatic_colors_avoid_explicit_ones_in_use()
    {
        (TestApp t, string repoA, string repoB) = await TwoReposAsync();
        using (t)
        {
            WindowViewModel w = t.App.NewWindow();
            DocumentTabViewModel a1 = await OpenAsync(w, t.Temp.File(@"alpha\a1.md"));
            DocumentTabViewModel a2 = await OpenAsync(w, t.Temp.File(@"alpha\docs\a2.md"));
            Rules(t).SetRule(t.Temp.File(@"alpha\docs"), TabColor.Blue); // explicit, in use by an open tab: the first automatic color
            t.Dispatcher.Pump();
            t.App.SetAutomaticTabColors(true);
            await SettleAsync(t);

            Assert.Equal(TabColorSource.Folder, a2.ColorResolution.Source); // the rule wins
            Assert.Equal(TabColor.Blue, a2.EffectiveColor);
            Assert.Equal(TabColor.Green, a1.EffectiveColor); // Blue is in use explicitly: skipped
            Assert.Equal(TabColorSource.Automatic, a1.ColorResolution.Source);

            Rules(t).SetRule(repoA, TabColor.Purple); // a rule on the repository itself beats its automatic color
            t.Dispatcher.Pump();
            Assert.Equal(new TabColorResolution(TabColor.Purple, TabColorSource.Folder, repoA), a1.ColorResolution);
            _ = repoB;
        }
    }

    [Fact]
    public void When_the_palette_runs_out_the_least_used_color_is_reused()
    {
        var colors = new RepositoryColors();
        TabColor[] first = [.. Enumerable.Range(0, 16).Select(i => colors.ColorFor($@"C:\r{i}", []))];
        Assert.Equal(TabColorPalette.AutomaticOrder, first); // set 1, then set 2, in the automatic order
        Assert.Equal(TabColor.Blue, colors.ColorFor(@"C:\r16", [])); // all used once: the first in the automatic order
        Assert.Equal(TabColor.Orange, colors.ColorFor(@"C:\r17", [TabColor.Green])); // Blue and Green are used twice now
        Assert.Equal(TabColor.Blue, colors.ColorFor(@"C:\R16", [])); // known repositories keep theirs, case ignored
        Assert.Null(colors.Peek(@"C:\unknown"));
        Assert.Equal(18, colors.Assigned.Count);
    }

    [Fact]
    public async Task Turning_the_setting_off_removes_automatic_colors_at_once_and_on_again_brings_the_same_back()
    {
        (TestApp t, string _, string _) = await TwoReposAsync();
        using (t)
        {
            using var settings = new SettingsHarness();
            t.App.AttachSettings(settings.Store, new FakeSettingsPresenter());
            WindowViewModel w = t.App.NewWindow();
            DocumentTabViewModel a = await OpenAsync(w, t.Temp.File(@"alpha\a1.md"));
            await SettleAsync(t);
            Assert.Null(a.EffectiveColor); // off by default

            settings.Store.Update(s => s with { Display = s.Display with { ColorTabsByRepository = true } });
            t.Dispatcher.Pump();
            await SettleAsync(t);
            Assert.Equal(TabColor.Blue, a.EffectiveColor);

            settings.Store.Update(s => s with { Display = s.Display with { ColorTabsByRepository = false } });
            t.Dispatcher.Pump();
            Assert.Null(a.EffectiveColor);

            DocumentTabViewModel b = await OpenAsync(w, t.Temp.File(@"beta\b1.md"));
            settings.Store.Update(s => s with { Display = s.Display with { ColorTabsByRepository = true } });
            t.Dispatcher.Pump();
            await SettleAsync(t);
            Assert.Equal(TabColor.Blue, a.EffectiveColor);
            Assert.Equal(TabColor.Green, b.EffectiveColor);
        }
    }

    [Fact]
    public async Task The_dialog_marks_the_automatic_color_at_the_repository_and_Apply_makes_it_a_saved_rule()
    {
        (TestApp t, string repoA, string _) = await TwoReposAsync();
        using (t)
        {
            t.App.SetAutomaticTabColors(true);
            WindowViewModel w = t.App.NewWindow();
            DocumentTabViewModel a = await OpenAsync(w, t.Temp.File(@"alpha\docs\a2.md"));
            await SettleAsync(t);
            Assert.Equal(TabColor.Blue, a.EffectiveColor);

            TabColorDialogViewModel d = Dialog(t, a);
            TabColorSegmentViewModel root = d.SelectedSegment!;
            Assert.Equal(repoA, root.Path);
            Assert.Equal(TabColor.Blue, root.AutomaticColor);
            Assert.True(root.IsAutomatic);
            Assert.Null(root.RuleColor);
            Assert.Equal("Blue", d.SelectedSwatch.Name);
            d.SelectSegment(d.Segments[^1]);
            Assert.Contains("color Blue (automatic, not saved)", root.AccessibleName, StringComparison.Ordinal);
            Assert.Equal(TabColor.Blue, root.DisplayColor);
            d.SelectSegment(root);

            d.Apply();
            t.Dispatcher.Pump();
            Assert.Equal(TabColor.Blue, Rules(t).RuleAt(repoA)!.Color);
            Assert.Equal(TabColorSource.Folder, a.ColorResolution.Source);
            Assert.False(root.IsAutomatic);
        }
    }
}
