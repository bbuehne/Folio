using Folio.Core.Documents;
using Folio.Core.Session;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Shell;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;
using static Folio.ViewModels.Tests.WindowViewModelTests;

namespace Folio.ViewModels.Tests;

public sealed class AppViewModelTests
{
    // ---- most recent window ----

    [Fact]
    public void New_windows_become_most_recent_and_activation_reorders()
    {
        using var t = new TestApp();
        Assert.Null(t.App.MostRecentWindow);

        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        Assert.Same(w2, t.App.MostRecentWindow);
        Assert.Equal([w1, w2], t.WindowManager.Shown);

        t.App.NotifyWindowActivated(w1);
        Assert.Same(w1, t.App.MostRecentWindow);
        Assert.Equal([w1, w2], t.App.Windows); // creation order is unchanged
    }

    [Fact]
    public async Task A_window_that_comes_to_the_front_looks_again_whether_its_file_may_be_written()
    {
        using var t = new TestApp();
        using var dir = new TempDir();
        string path = dir.Write("a.md", "x\n");
        await t.App.OpenPathsAsync([path], newWindow: false, Ct);
        WindowViewModel window = Assert.Single(t.App.Windows);
        DocumentTabViewModel tab = window.ActiveTab!;
        await tab.RefreshFileAttributesAsync();
        Assert.False(tab.IsReadOnlyFile);

        tab.AttributeReader = _ => FileProtection.Locked; // locked in Finder meanwhile; the window was the last one used all along
        t.App.NotifyWindowActivated(window);
        await tab.RefreshFileAttributesAsync(); // waits for the read above or a newer one
        Assert.True(tab.IsReadOnlyFile);
    }

    [Fact]
    public async Task An_answer_about_a_file_that_comes_after_its_tab_was_closed_changes_nothing_in_the_window()
    {
        using var t = new TestApp();
        using var dir = new TempDir();
        await t.App.OpenPathsAsync([dir.Write("a.md", "x\n"), dir.Write("b.md", "y\n")], newWindow: false, Ct);
        WindowViewModel window = Assert.Single(t.App.Windows);
        DocumentTabViewModel tab = window.ActiveTab!;
        using var release = new ManualResetEventSlim();
        tab.AttributeReader = _ =>
        {
            release.Wait(Ct);
            return FileProtection.Locked;
        };
        Task read = tab.RefreshFileAttributesAsync();
        Assert.True(await window.CloseTabAsync(tab, Ct));
        DocumentTabViewModel left = window.ActiveTab!;
        await left.RefreshFileAttributesAsync();
        var changed = new List<string?>();
        window.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        release.Set();
        await read.WaitAsync(TimeSpan.FromSeconds(30), Ct);

        Assert.Same(left, Assert.Single(window.Tabs));
        Assert.False(left.IsReadOnlyFile);
        Assert.Empty(changed);
    }

    [Fact]
    public async Task Closing_the_most_recent_window_falls_back_to_the_previous_one()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        WindowViewModel w3 = t.App.NewWindow();
        t.App.NotifyWindowActivated(w1);
        t.App.NotifyWindowActivated(w3); // order now: w3, w1, w2

        Assert.True(await w3.CloseAsync(Ct));

        Assert.Same(w1, t.App.MostRecentWindow);
        Assert.Equal([w1, w2], t.App.Windows);
    }

    // ---- preview links (folio-7aq.5, ADR 0232) ----

    [Fact]
    public async Task A_linked_document_opens_in_the_window_of_the_tab_it_was_clicked_in()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        string a = t.Temp.Write("a.md", "a\n");
        string b = t.Temp.Write("b.md", "b\n");
        DocumentTabViewModel from = (await w1.OpenDocumentAsync(a, Ct)).Tab!;
        t.App.NotifyWindowActivated(w2);

        Assert.Equal(Folio.Core.Bridge.Protocol.LinkOpenOutcome.Document, await t.App.OpenLinkedDocumentAsync(from, b));
        Assert.Contains(w1.Tabs, tab => tab.FilePath == b);
        Assert.Empty(w2.Tabs);

        // Already open: activated, not opened twice.
        Assert.Equal(Folio.Core.Bridge.Protocol.LinkOpenOutcome.Document, await t.App.OpenLinkedDocumentAsync(from, b));
        Assert.Single(w1.Tabs, tab => tab.FilePath == b);
    }

    // ---- link fragments (folio-dz3, ADR 0284) ----

    [Fact]
    public async Task A_link_with_a_fragment_asks_the_opened_markdown_tab_to_reveal_that_heading()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        string a = t.Temp.Write("a.md", "a\n");
        string b = t.Temp.Write("b.md", "# Setup\n");
        DocumentTabViewModel from = (await w1.OpenDocumentAsync(a, Ct)).Tab!;

        Assert.Equal(Folio.Core.Bridge.Protocol.LinkOpenOutcome.Document, await t.App.OpenLinkedDocumentAsync(from, b, "setup"));

        DocumentTabViewModel opened = Assert.Single(w1.Tabs, tab => tab.FilePath == b);
        Assert.Equal("setup", opened.PendingRevealFragment);
        Assert.Null(from.PendingRevealFragment);
    }

    [Fact]
    public async Task A_link_with_a_fragment_to_an_already_open_tab_activates_it_and_reveals_again()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        string a = t.Temp.Write("a.md", "a\n");
        string b = t.Temp.Write("b.md", "# Setup\n\n# Other\n");
        DocumentTabViewModel from = (await w1.OpenDocumentAsync(a, Ct)).Tab!;
        DocumentTabViewModel target = (await w1.OpenDocumentAsync(b, Ct)).Tab!;
        w1.ActiveTab = from;
        var changes = new List<string?>();
        target.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DocumentTabViewModel.PendingRevealFragment))
            {
                changes.Add(target.PendingRevealFragment);
            }
        };

        await t.App.OpenLinkedDocumentAsync(from, b, "other");
        target.PendingRevealFragment = null; // the page consumed it
        await t.App.OpenLinkedDocumentAsync(from, b, "other");

        Assert.Single(w1.Tabs, tab => tab.FilePath == b);
        Assert.Same(target, w1.ActiveTab);
        Assert.Equal("other", target.PendingRevealFragment);
        Assert.Equal(["other", null, "other"], changes);
    }

    [Fact]
    public async Task A_link_without_a_fragment_or_to_a_non_markdown_document_requests_no_reveal()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        string a = t.Temp.Write("a.md", "a\n");
        string md = t.Temp.Write("b.md", "# Setup\n");
        string html = t.Temp.Write("c.html", "<h1 id=\"setup\">Setup</h1>\n");
        DocumentTabViewModel from = (await w1.OpenDocumentAsync(a, Ct)).Tab!;

        await t.App.OpenLinkedDocumentAsync(from, md, fragment: null);
        await t.App.OpenLinkedDocumentAsync(from, md, fragment: "");
        await t.App.OpenLinkedDocumentAsync(from, html, "setup"); // the isolated HTML view handles its own fragments

        Assert.All(w1.Tabs, tab => Assert.Null(tab.PendingRevealFragment));
        Assert.Equal(3, w1.Tabs.Count);
    }

    [Fact]
    public async Task A_missing_linked_document_shows_a_message_and_reports_not_found()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        DocumentTabViewModel from = (await w1.OpenDocumentAsync(t.Temp.Write("a.md", "a\n"), Ct)).Tab!;

        Assert.Equal(Folio.Core.Bridge.Protocol.LinkOpenOutcome.NotFound, await t.App.OpenLinkedDocumentAsync(from, Path.Combine(t.Temp.Path, "missing.md")));
        Assert.Contains(t.Dialogs.Errors, e => e.Title == "Link target not found");
        Assert.Single(w1.Tabs);

        // A folder is refused (with the folder message), not opened.
        Assert.Equal(Folio.Core.Bridge.Protocol.LinkOpenOutcome.Refused, await t.App.OpenLinkedDocumentAsync(from, t.Temp.Path));
        Assert.Single(w1.Tabs);
    }

    // ---- open from single instance / command line ----

    [Fact]
    public async Task Open_paths_goes_to_the_most_recent_window_and_brings_it_forward()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        t.App.NotifyWindowActivated(w1);
        string a = t.Temp.Write("a.md", "a\n");
        string b = t.Temp.Write("b.md", "b\n");
        t.WindowManager.Activated.Clear();

        IReadOnlyList<OpenDocumentResult> results = await t.App.OpenPathsAsync([a, b], newWindow: false, Ct);

        Assert.All(results, r => Assert.Equal(OpenStatus.Opened, r.Status));
        Assert.Equal(["a.md", "b.md"], w1.Tabs.Select(x => x.Title));
        Assert.Empty(w2.Tabs);
        Assert.Contains(w1, t.WindowManager.Activated);
        Assert.Equal(2, t.App.Windows.Count);
    }

    [Fact]
    public async Task Open_paths_with_new_window_creates_one_and_it_becomes_most_recent()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        string a = t.Temp.Write("a.md", "a\n");

        await t.App.OpenPathsAsync([a], newWindow: true, Ct);

        Assert.Equal(2, t.App.Windows.Count);
        Assert.Empty(w1.Tabs);
        Assert.Equal("a.md", t.App.MostRecentWindow!.ActiveTab!.Title);
    }

    [Fact]
    public async Task Open_paths_with_no_window_creates_one()
    {
        using var t = new TestApp();
        string a = t.Temp.Write("a.md", "a\n");

        await t.App.OpenPathsAsync([a], newWindow: false, Ct);

        Assert.Single(t.App.Windows);
        Assert.Single(t.App.Windows[0].Tabs);
    }

    [Fact]
    public async Task A_failing_path_does_not_stop_the_other_paths()
    {
        using var t = new TestApp();
        string ok = t.Temp.Write("ok.md", "x\n");

        IReadOnlyList<OpenDocumentResult> results =
            await t.App.OpenPathsAsync([t.Temp.File("missing.md"), ok], newWindow: false, Ct);

        Assert.Equal([OpenStatus.Failed, OpenStatus.Opened], results.Select(r => r.Status));
        Assert.Single(t.Dialogs.Errors);
    }

    // ---- move, detach, merge ----

    [Fact]
    public void Detach_moves_the_tab_into_a_new_window_and_tells_the_shell()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        DocumentTabViewModel a = w1.NewDocument();
        DocumentTabViewModel b = w1.NewDocument();

        WindowViewModel? w2 = w1.DetachTab(b);

        Assert.NotNull(w2);
        Assert.Equal([a], w1.Tabs);
        Assert.Same(a, w1.ActiveTab);
        Assert.Equal([b], w2.Tabs);
        Assert.Same(b, w2.ActiveTab);
        Assert.Same(w2, t.App.MostRecentWindow);
        Assert.Equal([w1, w2], t.WindowManager.Shown);
        Assert.Equal([(b, w1, w2)], t.WindowManager.Moves);
    }

    [Fact]
    public void Detaching_the_only_tab_of_a_window_does_nothing()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        DocumentTabViewModel a = w1.NewDocument();

        Assert.Null(w1.DetachTab(a));

        Assert.Single(t.App.Windows);
        Assert.Empty(t.WindowManager.Moves);
    }

    [Fact]
    public void Moving_the_last_tab_out_of_a_window_closes_that_window()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        DocumentTabViewModel a = w1.NewDocument();
        DocumentTabViewModel b = w2.NewDocument();

        t.App.MoveTabToWindow(a, w2, 0);

        Assert.Equal([a, b], w2.Tabs);
        Assert.Same(a, w2.ActiveTab);
        Assert.True(w1.IsClosed);
        Assert.Equal([w1], t.WindowManager.Closed);
        Assert.Equal([w2], t.App.Windows);
    }

    [Fact]
    public void Moving_a_dirty_tab_keeps_its_buffer_and_dirty_state()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        DocumentTabViewModel a = w1.NewDocument();
        w1.NewDocument();
        a.ApplyEdits([TextEdit.Insert(1, 1, "unsaved")]);

        t.App.MoveTabToWindow(a, w2, 0);

        Assert.True(a.IsDirty);
        Assert.Equal("unsaved", a.Document.Text);
        Assert.True(w2.HasDirtyTabs);
        Assert.False(w1.HasDirtyTabs);
    }

    [Fact]
    public void Merge_all_moves_every_tab_into_the_most_recent_window_and_closes_the_rest()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        WindowViewModel w3 = t.App.NewWindow(); // empty
        DocumentTabViewModel a1 = w1.NewDocument();
        DocumentTabViewModel a2 = w1.NewDocument();
        DocumentTabViewModel b1 = w2.NewDocument();
        DocumentTabViewModel b2 = w2.NewDocument();
        w1.ActiveTab = a1;
        t.App.NotifyWindowActivated(w1);
        t.WindowManager.Activated.Clear();

        int moved = t.App.MergeAllWindows();

        Assert.Equal(2, moved);
        Assert.Equal([a1, a2, b1, b2], w1.Tabs);
        Assert.Same(a1, w1.ActiveTab); // the user's view does not change
        Assert.Equal([w1], t.App.Windows);
        Assert.True(w2.IsClosed);
        Assert.True(w3.IsClosed);
        Assert.Equal(2, t.WindowManager.Closed.Count);
        Assert.Contains(w2, t.WindowManager.Closed);
        Assert.Contains(w3, t.WindowManager.Closed);
        Assert.Equal([(b1, w2, w1), (b2, w2, w1)], t.WindowManager.Moves);
        Assert.Equal([w1], t.WindowManager.Activated);
    }

    [Fact]
    public void Merge_all_with_one_window_moves_nothing()
    {
        using var t = new TestApp();
        t.App.NewWindow().NewDocument();
        Assert.Equal(0, t.App.MergeAllWindows());
        Assert.Empty(t.WindowManager.Moves);
    }

    // ---- move, detach, merge: edge cases (folio-72m.10, ADR 0140) ----

    [Fact]
    public void Detach_with_a_placement_opens_the_new_window_there()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        w1.NewDocument();
        DocumentTabViewModel b = w1.NewDocument();
        var placement = new WindowPlacement(new PlacementRect(300, 200, 900, 600), IsMaximized: false);

        WindowViewModel? w2 = t.App.DetachTab(b, placement);

        Assert.NotNull(w2);
        Assert.Equal(placement, w2.Placement);
        Assert.Same(w2, t.WindowManager.Shown[^1]); // the placement was set before the shell showed the window
        Assert.Equal([b], w2.Tabs);
    }

    [Fact]
    public void Detaching_the_only_tab_with_a_placement_opens_no_window()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        DocumentTabViewModel a = w1.NewDocument();

        Assert.Null(t.App.DetachTab(a, new WindowPlacement(new PlacementRect(0, 0, 800, 600), false)));

        Assert.Equal([w1], t.App.Windows);
        Assert.Equal([a], w1.Tabs);
    }

    [Fact]
    public async Task Moving_to_a_closed_window_throws_and_the_tab_stays_where_it_was()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        DocumentTabViewModel a = w1.NewDocument();
        Assert.True(await w2.CloseAsync(Ct));

        Assert.Throws<ArgumentException>(() => t.App.MoveTabToWindow(a, w2, 0));

        Assert.Equal([a], w1.Tabs);
        Assert.Same(a, w1.ActiveTab);
        Assert.False(w1.IsClosed);
        Assert.Empty(t.WindowManager.Moves);
    }

    [Fact]
    public void Moving_a_tab_that_is_in_no_window_throws()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        DocumentTabViewModel a = w1.NewDocument();
        w1.NewDocument();
        w1.RemoveTab(a);

        Assert.Throws<ArgumentException>(() => t.App.MoveTabToWindow(a, w1, 0));
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(2, 2)]
    [InlineData(99, 2)]
    public void Moving_within_the_same_window_reorders_with_the_index_clamped(int index, int expected)
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        DocumentTabViewModel a = w1.NewDocument();
        w1.NewDocument();
        w1.NewDocument();

        t.App.MoveTabToWindow(a, w1, index);

        Assert.Equal(expected, w1.Tabs.IndexOf(a));
        Assert.Empty(t.WindowManager.Moves);
        Assert.False(w1.IsClosed);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(1, 1)]
    [InlineData(7, 2)]
    public void Moving_to_another_window_inserts_at_the_clamped_index_and_activates_there(int index, int expected)
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        DocumentTabViewModel a = w1.NewDocument();
        DocumentTabViewModel stay = w1.NewDocument();
        w2.NewDocument();
        w2.NewDocument();

        t.App.MoveTabToWindow(a, w2, index);

        Assert.Equal(expected, w2.Tabs.IndexOf(a));
        Assert.Same(a, w2.ActiveTab);
        Assert.Equal([stay], w1.Tabs);
        Assert.Same(stay, w1.ActiveTab);
    }

    [Fact]
    public async Task A_moved_tab_keeps_its_view_mode_view_state_path_and_document()
    {
        using var t = new TestApp();
        string path = t.Temp.Write("a.md", "# A\n\ntext\n");
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        DocumentTabViewModel a = await OpenAsync(w1, path);
        w1.NewDocument();
        a.ViewMode = ViewMode.Split;
        var state = new TabViewState
        {
            CaretLine = 3,
            CaretColumn = 2,
            FirstVisibleLine = 1,
            Blobs = new Dictionary<string, string>(StringComparer.Ordinal) { ["monaco"] = "{\"zoom\":1.25}" },
        };
        a.ViewState = state;
        TextDocument document = a.Document;

        t.App.MoveTabToWindow(a, w2, 0);

        Assert.Equal(ViewMode.Split, a.ViewMode);
        Assert.Same(state, a.ViewState);
        Assert.Same(document, a.Document);
        Assert.Equal(path, a.FilePath, ignoreCase: true);
        Assert.False(a.IsDirty);

        // Still one tab per path across windows: opening it again activates the moved tab.
        OpenDocumentResult again = await w1.OpenDocumentAsync(path, Ct);
        Assert.Equal(OpenStatus.Activated, again.Status);
        Assert.Same(a, again.Tab);
    }

    [Fact]
    public void Edits_after_a_move_reach_the_target_window_and_not_the_source()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        DocumentTabViewModel a = w1.NewDocument();
        w1.NewDocument();
        t.App.MoveTabToWindow(a, w2, 0);
        int sourceTitleChanges = 0, targetTitleChanges = 0;
        w1.PropertyChanged += (_, e) => sourceTitleChanges += e.PropertyName == nameof(WindowViewModel.Title) ? 1 : 0;
        w2.PropertyChanged += (_, e) => targetTitleChanges += e.PropertyName == nameof(WindowViewModel.Title) ? 1 : 0;

        a.ApplyEdits([TextEdit.Insert(1, 1, "x")]);

        Assert.True(w2.HasDirtyTabs);
        Assert.False(w1.HasDirtyTabs);
        Assert.Equal(0, sourceTitleChanges); // the source window no longer listens to the tab
        Assert.True(targetTitleChanges > 0);
        Assert.EndsWith("* - Folio", w2.Title, StringComparison.Ordinal);
    }

    [Fact]
    public void Merge_all_does_not_activate_each_moved_tab()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        DocumentTabViewModel a = w1.NewDocument();
        w2.NewDocument();
        w2.NewDocument();
        t.App.NotifyWindowActivated(w1);
        var activeChanges = new List<DocumentTabViewModel?>();
        w1.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WindowViewModel.ActiveTab)) activeChanges.Add(w1.ActiveTab);
        };

        t.App.MergeAllWindows();

        Assert.Empty(activeChanges); // a shown tab creates its editor (ADR 0130); merged tabs are not shown one by one
        Assert.Same(a, w1.ActiveTab);
        Assert.Equal(3, w1.Tabs.Count);
    }

    [Fact]
    public void Merge_all_into_an_empty_most_recent_window_activates_the_first_moved_tab()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        DocumentTabViewModel b1 = w1.NewDocument();
        DocumentTabViewModel b2 = w1.NewDocument();
        WindowViewModel empty = t.App.NewWindow(); // most recent

        Assert.Equal(2, t.App.MergeAllWindows());

        Assert.Equal([empty], t.App.Windows);
        Assert.Equal([b1, b2], empty.Tabs);
        Assert.Same(b1, empty.ActiveTab);
    }

    [Fact]
    public void Merge_all_keeps_dirty_buffers_and_never_prompts()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        DocumentTabViewModel dirty = w1.NewDocument();
        dirty.ApplyEdits([TextEdit.Insert(1, 1, "unsaved")]);
        w2.NewDocument();

        t.App.MergeAllWindows();

        Assert.Equal("unsaved", dirty.Document.Text);
        Assert.True(dirty.IsDirty);
        Assert.Empty(t.Dialogs.UnsavedPrompts);
        Assert.Single(t.App.Windows);
    }

    // ---- exit ----

    [Fact]
    public async Task Exit_prompts_once_across_all_windows_and_save_saves_everything()
    {
        using var t = new TestApp();
        string a = t.Temp.Write("a.md", "a\n");
        string b = t.Temp.Write("b.md", "b\n");
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        await OpenDirtyAsync(w1, a);
        await OpenDirtyAsync(w2, b);
        int shutdowns = 0;
        t.App.ShutdownRequested += (_, _) => shutdowns++;
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Save);

        Assert.True(await t.App.ExitAsync(Ct));

        IReadOnlyList<UnsavedDocument> prompt = Assert.Single(t.Dialogs.UnsavedPrompts);
        Assert.Equal(["a.md", "b.md"], prompt.Select(d => d.Title));
        Assert.Equal("edit a\n", await File.ReadAllTextAsync(a, Ct));
        Assert.Equal("edit b\n", await File.ReadAllTextAsync(b, Ct));
        Assert.Empty(t.App.Windows);
        Assert.Equal(1, shutdowns);
    }

    [Fact]
    public async Task Exit_cancel_closes_nothing_and_dont_save_discards()
    {
        using var t = new TestApp();
        string a = t.Temp.Write("a.md", "a\n");
        WindowViewModel w1 = t.App.NewWindow();
        await OpenDirtyAsync(w1, a);
        int shutdowns = 0;
        t.App.ShutdownRequested += (_, _) => shutdowns++;

        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Cancel);
        Assert.False(await t.App.ExitAsync(Ct));
        Assert.Single(t.App.Windows);
        Assert.Equal(0, shutdowns);

        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.DontSave);
        Assert.True(await t.App.ExitAsync(Ct));
        Assert.Empty(t.App.Windows);
        Assert.Equal(1, shutdowns);
        Assert.Equal("a\n", await File.ReadAllTextAsync(a, Ct));
    }

    [Fact]
    public async Task Exit_with_a_failing_save_closes_nothing()
    {
        using var t = new TestApp();
        string a = t.Temp.Write("a.md", "a\n");
        string b = t.Temp.WriteInFolder("held", "b.md", "b\n");
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        await OpenDirtyAsync(w1, a);
        DocumentTabViewModel tb = await OpenDirtyAsync(w2, b);
        int shutdowns = 0;
        t.App.ShutdownRequested += (_, _) => shutdowns++;
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Save);

        using (HoldOpen(b))
        {
            // On Windows the locked file cannot be checked first, so the save asks (ADR 0853); the write then fails as this test wants.
            t.Dialogs.ConfirmAnswers.Enqueue(true);
            Assert.False(await t.App.ExitAsync(Ct));
        }

        Assert.Equal(2, t.App.Windows.Count);
        Assert.Empty(t.WindowManager.Closed);
        Assert.True(tb.IsDirty);
        Assert.Equal(0, shutdowns);
        Assert.Equal("edit a\n", await File.ReadAllTextAsync(a, Ct)); // saved before the failure
        Assert.Equal("b\n", await File.ReadAllTextAsync(b, Ct));
        Assert.Single(t.Dialogs.Errors); // the failure was reported, not skipped
    }

    [Fact]
    public async Task Exit_with_nothing_dirty_does_not_prompt()
    {
        using var t = new TestApp();
        t.App.NewWindow().NewDocument();
        t.App.NewWindow();

        Assert.True(await t.App.ExitAsync(Ct));

        Assert.Empty(t.Dialogs.UnsavedPrompts);
        Assert.Empty(t.App.Windows);
    }

    [Fact]
    public async Task Closing_the_last_window_requests_shutdown_once()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        int shutdowns = 0;
        t.App.ShutdownRequested += (_, _) => shutdowns++;

        await w1.CloseAsync(Ct);
        Assert.Equal(0, shutdowns);
        await w2.CloseAsync(Ct);
        Assert.Equal(1, shutdowns);
    }

    // ---- Core events are marshalled through the dispatcher ----

    [Fact]
    public void Recent_files_update_on_the_ui_thread_only()
    {
        using var t = new TestApp();
        Assert.Empty(t.App.RecentFiles);
        var changed = new List<string?>();
        t.App.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        t.Dispatcher.Deferred = true;

        string path = t.Temp.File("a.md");
        t.Recent.AddFile(path);

        Assert.Empty(t.App.RecentFiles); // not yet: posted, not run
        Assert.Equal(1, t.Dispatcher.Pending);
        t.Dispatcher.Pump();
        Assert.Equal([path], t.App.RecentFiles.Select(e => e.Path));
        Assert.Contains(nameof(AppViewModel.RecentFiles), changed);
    }

    [Fact]
    public void Theme_changes_are_marshalled_and_notified()
    {
        using var t = new TestApp();
        Assert.Equal(ThemeVariant.Light, t.App.Theme);
        var changed = new List<string?>();
        t.App.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        t.Dispatcher.Deferred = true;

        t.Theme.Set(ThemeVariant.Dark);
        Assert.Equal(ThemeVariant.Light, t.App.Theme);

        t.Dispatcher.Pump();
        Assert.Equal(ThemeVariant.Dark, t.App.Theme);
        Assert.Contains(nameof(AppViewModel.Theme), changed);
    }
}
