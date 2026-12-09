using Folio.Core.Documents;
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
        string b = t.Temp.Write("b.md", "b\n");
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        await OpenDirtyAsync(w1, a);
        DocumentTabViewModel tb = await OpenDirtyAsync(w2, b);
        File.SetAttributes(b, FileAttributes.ReadOnly);
        int shutdowns = 0;
        t.App.ShutdownRequested += (_, _) => shutdowns++;
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Save);

        Assert.False(await t.App.ExitAsync(Ct));

        Assert.Equal(2, t.App.Windows.Count);
        Assert.Empty(t.WindowManager.Closed);
        Assert.True(tb.IsDirty);
        Assert.Equal(0, shutdowns);
        Assert.Equal("edit a\n", await File.ReadAllTextAsync(a, Ct)); // saved before the failure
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

        t.Recent.AddFile(@"C:\Docs\a.md");

        Assert.Empty(t.App.RecentFiles); // not yet: posted, not run
        Assert.Equal(1, t.Dispatcher.Pending);
        t.Dispatcher.Pump();
        Assert.Equal([@"C:\Docs\a.md"], t.App.RecentFiles.Select(e => e.Path));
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
