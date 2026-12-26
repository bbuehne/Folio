using System.ComponentModel;
using Folio.Core.Documents;
using Folio.Core.Recent;
using Folio.Core.Tests;
using Folio.ViewModels.Shell;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

public sealed class WindowViewModelTests
{
    internal static async Task<DocumentTabViewModel> OpenAsync(WindowViewModel window, string path)
    {
        OpenDocumentResult result = await window.OpenDocumentAsync(path, Ct);
        return result.Tab ?? throw new InvalidOperationException($"Open failed: {result.Status}");
    }

    internal static async Task<DocumentTabViewModel> OpenDirtyAsync(WindowViewModel window, string path)
    {
        DocumentTabViewModel tab = await OpenAsync(window, path);
        tab.ApplyEdits([TextEdit.Insert(1, 1, "edit ")]);
        return tab;
    }

    /// <summary>
    /// Holds <paramref name="path"/> open with no sharing until disposed, like another program that has the file open: a save of
    /// it fails with an I/O error. Tests of a failing save use this, not the read-only attribute (folio-hks): opening or activating
    /// a tab starts a background read of that attribute (ADR 0180) that can land after the test set it, and then the tab is
    /// read-only, so its save is skipped without an error instead of failing, and the test checks something else than it means to.
    /// On a Mac nothing in the file's folder can be saved until then, so a file held next to files that are saved needs a folder of its own.
    /// </summary>
    internal static HeldFile HoldOpen(string path) => HeldFile.AgainstReplacing(path);

    /// <summary>Another spelling of the full path <paramref name="path"/>: with the extended prefix on Windows, which other systems do not
    /// have; there through a folder and back.</summary>
    private static string OtherSpelling(string path) =>
        OperatingSystem.IsWindows() ? @"\\?\" + path : Path.Combine(Path.GetDirectoryName(path)!, "sub", "..", Path.GetFileName(path));

    // ---- new / open ----

    [Fact]
    public void New_documents_are_numbered_across_windows_and_become_active()
    {
        using var t = new TestApp();
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();

        DocumentTabViewModel a = w1.NewDocument();
        DocumentTabViewModel b = w1.NewDocument();
        DocumentTabViewModel c = w2.NewDocument();

        Assert.Equal(["Untitled-1", "Untitled-2"], w1.Tabs.Select(x => x.Title));
        Assert.Equal("Untitled-3", c.Title);
        Assert.Same(b, w1.ActiveTab);
        Assert.Same(a, w1.Tabs[0]);
        Assert.Same(c, w2.ActiveTab);
    }

    [Fact]
    public async Task Open_adds_a_tab_activates_it_and_records_a_recent_file()
    {
        using var t = new TestApp();
        string path = t.Temp.CopyFixture("encoding", "utf8-nobom-lf.md");
        WindowViewModel window = t.App.NewWindow();

        OpenDocumentResult result = await window.OpenDocumentAsync(path, Ct);

        Assert.Equal(OpenStatus.Opened, result.Status);
        Assert.Same(result.Tab, window.ActiveTab);
        Assert.Equal(path, result.Tab!.FilePath);
        Assert.Equal([path], t.Recent.Files.Select(e => e.Path));
        Assert.Equal([path], t.App.RecentFiles.Select(e => e.Path));
    }

    [Fact]
    public async Task Opening_an_already_open_path_activates_its_tab_instead_of_opening_it_twice()
    {
        using var t = new TestApp();
        string path = t.Temp.CopyFixture("encoding", "utf8-nobom-lf.md");
        string other = t.Temp.Write("other.md", "other\n");
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel first = await OpenAsync(window, path);
        await OpenAsync(window, other);
        Assert.NotSame(first, window.ActiveTab);

        // Same file spelled differently: case and forward slashes.
        string respelled = path.ToUpperInvariant().Replace('\\', '/');
        OpenDocumentResult again = await window.OpenDocumentAsync(respelled, Ct);

        Assert.Equal(OpenStatus.Activated, again.Status);
        Assert.Same(first, again.Tab);
        Assert.Same(first, window.ActiveTab);
        Assert.Equal(2, window.Tabs.Count);
    }

    [Fact]
    public async Task Two_overlapping_opens_of_the_same_file_produce_one_tab()
    {
        using var t = new TestApp();
        string path = t.Temp.Write("a.md", "a\n");
        WindowViewModel window = t.App.NewWindow();

        OpenDocumentResult[] results = await Task.WhenAll(
            window.OpenDocumentAsync(path, Ct),
            window.OpenDocumentAsync(path, Ct));

        Assert.Single(window.Tabs);
        Assert.Equal([OpenStatus.Opened, OpenStatus.Activated], results.Select(r => r.Status).Order());
        Assert.All(results, r => Assert.Same(window.Tabs[0], r.Tab));
    }

    [Fact]
    public async Task Opening_a_path_open_in_another_window_activates_that_window()
    {
        using var t = new TestApp();
        string path = t.Temp.Write("a.md", "a\n");
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        DocumentTabViewModel tab = await OpenAsync(w1, path);
        t.WindowManager.Activated.Clear();

        OpenDocumentResult result = await w2.OpenDocumentAsync(path, Ct);

        Assert.Equal(OpenStatus.Activated, result.Status);
        Assert.Same(tab, result.Tab);
        Assert.Empty(w2.Tabs);
        Assert.Equal([w1], t.WindowManager.Activated);
        Assert.Same(w1, t.App.MostRecentWindow);
    }

    [Fact]
    public async Task A_file_with_the_read_only_attribute_opens_read_only_with_a_reason_and_is_not_touched()
    {
        using var t = new TestApp();
        string path = t.Temp.Write("ro.md", "locked\n");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        WindowViewModel window = t.App.NewWindow();

        OpenDocumentResult result = await window.OpenDocumentAsync(path, Ct);

        Assert.Equal(OpenStatus.Opened, result.Status);
        DocumentTabViewModel tab = result.Tab!;
        Assert.True(tab.IsReadOnly);
        Assert.True(tab.IsReadOnlyFile);
        Assert.False(string.IsNullOrEmpty(tab.ReadOnlyMessage));
        Assert.False(tab.CanSave);
        Assert.Empty(t.Dialogs.Errors);
        Assert.Equal("locked\n", await File.ReadAllTextAsync(path, Ct));
    }

    [Fact]
    public async Task Making_a_tab_active_notices_that_its_file_became_writable()
    {
        using var t = new TestApp();
        string a = t.Temp.Write("a.md", "a\n");
        string b = t.Temp.Write("b.md", "b\n");
        File.SetAttributes(a, FileAttributes.ReadOnly);
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tabA = await OpenAsync(window, a);
        await OpenAsync(window, b);
        Assert.True(tabA.IsReadOnly);
        File.SetAttributes(a, FileAttributes.Normal);

        var cleared = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        tabA.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DocumentTabViewModel.IsReadOnly) && !tabA.IsReadOnly)
            {
                cleared.TrySetResult();
            }
        };
        window.ActiveTab = tabA;

        await cleared.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        Assert.False(tabA.IsReadOnly);
    }

    [Fact]
    public async Task Opening_a_folder_opens_it_as_the_window_workspace_not_as_a_tab()
    {
        // M5 (folio-y2u.1, ADR 0525) replaced the "folders open in a later version" notice of ADR 0181 with the workspace.
        using var t = new TestApp();
        string folder = t.Temp.File("docs");
        Directory.CreateDirectory(folder);
        WindowViewModel window = t.App.NewWindow();

        OpenDocumentResult result = await window.OpenDocumentAsync(folder, Ct);

        Assert.Equal(OpenStatus.Folder, result.Status);
        Assert.Null(result.Tab);
        Assert.Empty(window.Tabs);
        Assert.Empty(t.Dialogs.Errors);
        Assert.Equal(folder, window.WorkspaceRoot);
        Assert.True(window.IsSidebarVisible);
        Assert.Empty(t.App.RecentFiles);
        Assert.Contains(t.Recent.Folders, e => string.Equals(e.Path, folder, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_folder_among_several_paths_does_not_stop_the_files()
    {
        using var t = new TestApp();
        string folder = t.Temp.File("docs");
        Directory.CreateDirectory(folder);
        string file = t.Temp.Write("a.md", "a\n");

        IReadOnlyList<OpenDocumentResult> results = await t.App.OpenPathsAsync([folder, file], newWindow: false, Ct);

        Assert.Equal([OpenStatus.Folder, OpenStatus.Opened], results.Select(r => r.Status));
        Assert.Empty(t.Dialogs.Errors);
        WindowViewModel window = Assert.Single(t.App.Windows);
        Assert.Equal(folder, window.WorkspaceRoot);
        Assert.Single(window.Tabs);
    }

    [Fact]
    public async Task A_folder_sent_to_a_running_Folio_becomes_the_workspace_of_its_most_recent_window_and_keeps_its_tabs()
    {
        // Explorer's "Open with Folio" on a folder (ADR 0737) arrives like any second launch: OpenPathsAsync(newWindow: false).
        using var t = new TestApp();
        string file = t.Temp.Write("a.md", "a\n");
        await t.App.OpenPathsAsync([file], newWindow: false, Ct);
        WindowViewModel window = Assert.Single(t.App.Windows);
        string folder = t.Temp.File("project");
        Directory.CreateDirectory(folder);

        IReadOnlyList<OpenDocumentResult> results = await t.App.OpenPathsAsync([folder], newWindow: false, Ct);

        Assert.Equal([OpenStatus.Folder], results.Select(r => r.Status));
        Assert.Same(window, Assert.Single(t.App.Windows));
        Assert.Equal(folder, window.WorkspaceRoot);
        Assert.Single(window.Tabs);
        Assert.Empty(t.Dialogs.Errors);
    }

    [Fact]
    public async Task A_folder_sent_to_a_window_that_shows_another_folder_opens_in_a_new_window_and_the_same_folder_is_not_reopened()
    {
        using var t = new TestApp();
        string first = t.Temp.File("first");
        string second = t.Temp.File("second");
        Directory.CreateDirectory(first);
        Directory.CreateDirectory(second);
        await t.App.OpenPathsAsync([first], newWindow: false, Ct);
        WindowViewModel original = Assert.Single(t.App.Windows);

        await t.App.OpenPathsAsync([second], newWindow: false, Ct);

        Assert.Equal(2, t.App.Windows.Count);
        Assert.Equal(first, original.WorkspaceRoot); // never replaced (ADR 0525)
        WindowViewModel added = Assert.Single(t.App.Windows, w => !ReferenceEquals(w, original));
        Assert.Equal(second, added.WorkspaceRoot);
        Assert.Same(added, t.App.MostRecentWindow); // the folder's window comes forward, not the one the request targeted

        // The same folder again (Explorer verb used twice) goes to the window that already shows it: no third window,
        // whichever window is the most recent.
        t.App.NotifyWindowActivated(original);
        IReadOnlyList<OpenDocumentResult> again = await t.App.OpenPathsAsync([second], newWindow: false, Ct);
        Assert.Equal(2, t.App.Windows.Count);
        Assert.Same(added, Assert.Single(again).Window);
        Assert.Same(added, t.App.MostRecentWindow);
        Assert.Equal(first, original.WorkspaceRoot);
    }

    [Fact]
    public async Task A_file_and_a_folder_in_one_request_keep_the_target_window_in_front()
    {
        using var t = new TestApp();
        string first = t.Temp.File("first");
        string second = t.Temp.File("second");
        Directory.CreateDirectory(first);
        Directory.CreateDirectory(second);
        string file = t.Temp.Write("a.md", "a\n");
        await t.App.OpenPathsAsync([first], newWindow: false, Ct);
        WindowViewModel original = Assert.Single(t.App.Windows);

        await t.App.OpenPathsAsync([second, file], newWindow: false, Ct);

        Assert.Equal(2, t.App.Windows.Count);
        Assert.Single(original.Tabs);
        Assert.Same(original, t.App.MostRecentWindow); // a tab opened in the target: it stays the window in front
    }

    [Fact]
    public async Task A_file_already_open_in_another_window_brings_that_window_forward()
    {
        using var t = new TestApp();
        string file = t.Temp.Write("a.md", "a\n");
        await t.App.OpenPathsAsync([file], newWindow: false, Ct);
        WindowViewModel showing = Assert.Single(t.App.Windows);
        WindowViewModel other = t.App.NewWindow();
        t.App.NotifyWindowActivated(other);

        await t.App.OpenPathsAsync([file], newWindow: false, Ct);

        Assert.Equal(2, t.App.Windows.Count);
        Assert.Empty(other.Tabs);
        Assert.Same(showing, t.App.MostRecentWindow);
    }

    [Fact]
    public async Task Open_of_a_missing_file_shows_an_error_and_adds_nothing()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();

        OpenDocumentResult result = await window.OpenDocumentAsync(t.Temp.File("nope.md"), Ct);

        Assert.Equal(OpenStatus.Failed, result.Status);
        Assert.Null(result.Tab);
        Assert.Empty(window.Tabs);
        Assert.Contains("nope.md", Assert.Single(t.Dialogs.Errors).Title);
        Assert.Empty(t.Recent.Files);
    }

    [Fact]
    public async Task Open_of_a_binary_file_is_refused_politely()
    {
        using var t = new TestApp();
        string path = t.Temp.CopyFixture("binary", "sample.bin");
        WindowViewModel window = t.App.NewWindow();

        OpenDocumentResult result = await window.OpenDocumentAsync(path, Ct);

        Assert.Equal(OpenStatus.Binary, result.Status);
        Assert.Empty(window.Tabs);
        Assert.Single(t.Dialogs.Errors);
    }

    // ---- close tab ----

    [Fact]
    public async Task Closing_the_active_tab_activates_the_right_neighbour_else_the_left()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel a = window.NewDocument();
        DocumentTabViewModel b = window.NewDocument();
        DocumentTabViewModel c = window.NewDocument();
        window.ActiveTab = b;

        Assert.True(await window.CloseTabAsync(b, Ct));
        Assert.Same(c, window.ActiveTab);

        Assert.True(await window.CloseTabAsync(c, Ct));
        Assert.Same(a, window.ActiveTab);

        Assert.True(await window.CloseTabAsync(a, Ct));
        Assert.Null(window.ActiveTab);
        Assert.Empty(window.Tabs);
        Assert.False(window.IsClosed); // An empty window stays open.
        Assert.Empty(t.Dialogs.UnsavedPrompts);
    }

    [Fact]
    public async Task Closing_a_dirty_tab_and_cancelling_keeps_it_open()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tab = await OpenDirtyAsync(window, t.Temp.Write("a.md", "a\n"));
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Cancel);

        Assert.False(await window.CloseTabAsync(tab, Ct));

        Assert.Contains(tab, window.Tabs);
        Assert.True(tab.IsDirty);
    }

    // ---- close window (batched prompt) ----

    [Fact]
    public async Task Closing_a_window_with_clean_tabs_closes_without_a_prompt()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        window.NewDocument();
        await OpenAsync(window, t.Temp.Write("a.md", "a\n"));

        Assert.True(await window.CloseAsync(Ct));

        Assert.True(window.IsClosed);
        Assert.Equal([window], t.WindowManager.Closed);
        Assert.Empty(t.App.Windows);
        Assert.Empty(t.Dialogs.UnsavedPrompts);
    }

    [Fact]
    public async Task Closing_a_window_asks_once_for_all_dirty_tabs_and_save_saves_them_all()
    {
        using var t = new TestApp();
        string a = t.Temp.Write("a.md", "a\n");
        string b = t.Temp.Write("b.md", "b\n");
        string c = t.Temp.Write("c.md", "c\n");
        WindowViewModel window = t.App.NewWindow();
        await OpenDirtyAsync(window, a);
        await OpenAsync(window, c); // clean: must not be listed
        await OpenDirtyAsync(window, b);
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Save);

        Assert.True(await window.CloseAsync(Ct));

        IReadOnlyList<UnsavedDocument> prompt = Assert.Single(t.Dialogs.UnsavedPrompts);
        Assert.Equal(["a.md", "b.md"], prompt.Select(d => d.Title));
        Assert.Equal("edit a\n", await File.ReadAllTextAsync(a, Ct));
        Assert.Equal("edit b\n", await File.ReadAllTextAsync(b, Ct));
        Assert.Equal("c\n", await File.ReadAllTextAsync(c, Ct));
        Assert.True(window.IsClosed);
    }

    [Fact]
    public async Task Closing_a_window_with_dont_save_discards_and_cancel_keeps_everything()
    {
        using var t = new TestApp();
        string a = t.Temp.Write("a.md", "a\n");
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tab = await OpenDirtyAsync(window, a);

        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Cancel);
        Assert.False(await window.CloseAsync(Ct));
        Assert.False(window.IsClosed);
        Assert.Contains(tab, window.Tabs);
        Assert.Empty(t.WindowManager.Closed);

        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.DontSave);
        Assert.True(await window.CloseAsync(Ct));
        Assert.True(window.IsClosed);
        Assert.Equal("a\n", await File.ReadAllTextAsync(a, Ct));
    }

    [Fact]
    public async Task Partial_save_failure_aborts_the_close_and_leaves_remaining_tabs_dirty()
    {
        using var t = new TestApp();
        string a = t.Temp.Write("a.md", "a\n");
        string b = t.Temp.WriteInFolder("held", "b.md", "b\n");
        string c = t.Temp.Write("c.md", "c\n");
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel ta = await OpenDirtyAsync(window, a);
        DocumentTabViewModel tb = await OpenDirtyAsync(window, b);
        DocumentTabViewModel tc = await OpenDirtyAsync(window, c);
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Save);

        using (HoldOpen(b))
        {
            // On Windows the locked file cannot be checked first, so the save asks (ADR 0853); the write then fails as this test wants.
            t.Dialogs.ConfirmAnswers.Enqueue(true);
            Assert.False(await window.CloseAsync(Ct));
        }

        Assert.False(window.IsClosed);
        Assert.Empty(t.WindowManager.Closed);
        Assert.Equal(3, window.Tabs.Count);
        Assert.False(ta.IsDirty); // saved before the failure
        Assert.Equal("edit a\n", await File.ReadAllTextAsync(a, Ct));
        Assert.True(tb.IsDirty); // failed, buffer kept
        Assert.Equal("edit b\n", tb.Document.Text);
        Assert.True(tc.IsDirty); // never attempted
        Assert.Equal("c\n", await File.ReadAllTextAsync(c, Ct));
        Assert.Single(t.Dialogs.Errors);
    }

    [Fact]
    public async Task Cancelling_the_save_as_dialog_of_an_untitled_tab_aborts_the_close()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tab = window.NewDocument();
        tab.ApplyEdits([TextEdit.Insert(1, 1, "draft")]);
        t.Dialogs.UnsavedAnswers.Enqueue(UnsavedChangesChoice.Save);
        t.Dialogs.SaveAsAnswers.Enqueue(null);

        Assert.False(await window.CloseAsync(Ct));

        Assert.False(window.IsClosed);
        Assert.Equal("draft", tab.Document.Text);
    }

    // ---- save all ----

    [Fact]
    public async Task Save_all_saves_dirty_tabs_only_and_stops_at_the_first_failure()
    {
        using var t = new TestApp();
        string a = t.Temp.Write("a.md", "a\n");
        string b = t.Temp.WriteInFolder("held", "b.md", "b\n");
        string c = t.Temp.Write("c.md", "c\n");
        string d = t.Temp.Write("d.md", "d\n");
        WindowViewModel window = t.App.NewWindow();
        await OpenDirtyAsync(window, a);
        await OpenAsync(window, d);
        await OpenDirtyAsync(window, b);
        DocumentTabViewModel tc = await OpenDirtyAsync(window, c);
        DateTime dBefore = File.GetLastWriteTimeUtc(d);

        using (HoldOpen(b))
        {
            // On Windows the locked file cannot be checked first, so the save asks (ADR 0853); the write then fails as this test wants.
            t.Dialogs.ConfirmAnswers.Enqueue(true);
            Assert.False(await window.SaveAllAsync(Ct));
        }

        Assert.Equal("edit a\n", await File.ReadAllTextAsync(a, Ct));
        Assert.Equal("b\n", await File.ReadAllTextAsync(b, Ct));
        Assert.Equal("c\n", await File.ReadAllTextAsync(c, Ct));
        Assert.Equal(dBefore, File.GetLastWriteTimeUtc(d));
        Assert.True(tc.IsDirty);
        Assert.Single(t.Dialogs.Errors); // b failed with a message; c was never attempted

        Assert.True(await window.SaveAllAsync(Ct)); // b is free again
        Assert.False(window.HasDirtyTabs);
        Assert.Equal("edit c\n", await File.ReadAllTextAsync(c, Ct));
    }

    // ---- reorder, active, title, notifications ----

    [Fact]
    public void Move_tab_reorders_and_validates_the_index()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel a = window.NewDocument();
        DocumentTabViewModel b = window.NewDocument();
        DocumentTabViewModel c = window.NewDocument();

        window.MoveTab(c, 0);
        Assert.Equal([c, a, b], window.Tabs);
        window.MoveTab(c, 2);
        Assert.Equal([a, b, c], window.Tabs);

        Assert.Throws<ArgumentOutOfRangeException>(() => window.MoveTab(a, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => window.MoveTab(a, -1));
        Assert.Throws<ArgumentException>(() => window.MoveTab(DocumentTabViewModel.CreateUntitled(99, t.Dialogs), 0));
    }

    [Fact]
    public void Active_tab_must_belong_to_the_window_and_next_previous_wrap_around()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel a = window.NewDocument();
        DocumentTabViewModel b = window.NewDocument();

        Assert.Throws<ArgumentException>(() => window.ActiveTab = DocumentTabViewModel.CreateUntitled(9, t.Dialogs));

        window.ActivateNextTab();
        Assert.Same(a, window.ActiveTab);
        window.ActivatePreviousTab();
        Assert.Same(b, window.ActiveTab);
    }

    [Fact]
    public void Window_notifies_for_active_tab_title_and_dirty_changes()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        var changed = new List<string?>();
        ((INotifyPropertyChanged)window).PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        DocumentTabViewModel tab = window.NewDocument();
        Assert.Contains(nameof(WindowViewModel.ActiveTab), changed);
        Assert.Equal("Untitled-1 - Folio", window.Title);

        changed.Clear();
        tab.ApplyEdits([TextEdit.Insert(1, 1, "x")]);
        Assert.Contains(nameof(WindowViewModel.HasDirtyTabs), changed);
        Assert.Contains(nameof(WindowViewModel.Title), changed);
        Assert.Equal("Untitled-1* - Folio", window.Title);
        Assert.True(window.HasDirtyTabs);
    }

    [Fact]
    public async Task A_closed_window_rejects_new_tabs()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        Assert.True(await window.CloseAsync(Ct));
        Assert.Throws<ObjectDisposedException>(() => window.NewDocument());
    }

    // ---- save as raises recent ----

    [Fact]
    public async Task Save_as_adds_the_new_path_to_recent_files()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tab = window.NewDocument();
        tab.ApplyEdits([TextEdit.Insert(1, 1, "hi")]);
        string target = t.Temp.File("new.md");
        t.Dialogs.SaveAsAnswers.Enqueue(target);

        Assert.True(await tab.SaveAsync(Ct));

        Assert.True(t.Recent.Contains(RecentKind.File, target));
    }

    // ---- path identity shared with the recent lists (ADR 0059, folio-72m.19) ----

    [Fact]
    public async Task Tabs_and_recents_agree_on_extended_prefix_separators_dot_segments_and_trailing_separators()
    {
        using var t = new TestApp();
        string path = t.Temp.Write("a.md", "a\n");
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel first = await OpenAsync(window, path);
        string dir = Path.GetDirectoryName(path)!;

        string[] spellings =
        [
            OtherSpelling(path),
            path.Replace('\\', '/'),
            Path.Combine(dir, "sub", "..", "a.md"),
            path + Path.DirectorySeparatorChar,
            path.ToUpperInvariant(),
        ];

        foreach (string spelling in spellings)
        {
            OpenDocumentResult again = await window.OpenDocumentAsync(spelling, Ct);
            Assert.True(again.Status == OpenStatus.Activated, spelling);
            Assert.Same(first, again.Tab);
        }

        Assert.Single(window.Tabs);
        // One recent entry, whichever spelling was used last.
        Assert.Single(t.Recent.Files);
        Assert.All(spellings, s => Assert.True(t.Recent.Contains(RecentKind.File, s), s));
    }

    [Fact]
    public async Task Overlapping_opens_in_different_spellings_share_one_load()
    {
        using var t = new TestApp();
        string path = t.Temp.Write("a.md", "a\n");
        WindowViewModel window = t.App.NewWindow();

        OpenDocumentResult[] results = await Task.WhenAll(
            window.OpenDocumentAsync(path, Ct),
            window.OpenDocumentAsync(OtherSpelling(path), Ct),
            window.OpenDocumentAsync(path.Replace('\\', '/'), Ct));

        Assert.Single(window.Tabs);
        Assert.All(results, r => Assert.Same(window.Tabs[0], r.Tab));
    }

    [Fact]
    public async Task Opening_a_path_open_elsewhere_with_an_extended_prefix_activates_the_other_window()
    {
        using var t = new TestApp();
        string path = t.Temp.Write("a.md", "a\n");
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        DocumentTabViewModel tab = await OpenAsync(w1, path);

        OpenDocumentResult again = await w2.OpenDocumentAsync(OtherSpelling(path), Ct);

        Assert.Equal(OpenStatus.Activated, again.Status);
        Assert.Same(tab, again.Tab);
        Assert.Empty(w2.Tabs);
        Assert.Contains(w1, t.WindowManager.Activated);
    }

    // ---- Save As onto a path another tab has open (ADR 0063 amendment) ----

    [Fact]
    public async Task Save_as_onto_a_path_another_tab_has_open_is_refused_and_shows_that_tab()
    {
        using var t = new TestApp();
        string taken = t.Temp.Write("taken.md", "taken\n");
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel owner = await OpenAsync(window, taken);
        DocumentTabViewModel untitled = window.NewDocument();
        untitled.ApplyEdits([TextEdit.Insert(1, 1, "mine")]);
        Assert.Same(untitled, window.ActiveTab);
        t.Dialogs.SaveAsAnswers.Enqueue(taken.ToUpperInvariant().Replace('\\', '/'));

        bool saved = await untitled.SaveAsAsync(Ct);

        Assert.False(saved);
        (string title, string message) = Assert.Single(t.Dialogs.Errors);
        Assert.Contains("Untitled-1", title, StringComparison.Ordinal);
        Assert.Contains("taken.md", message, StringComparison.Ordinal);
        Assert.Same(owner, window.ActiveTab);
        Assert.True(untitled.IsUntitled);
        Assert.True(untitled.IsDirty);
        Assert.Equal("taken\n", await File.ReadAllTextAsync(taken, Ct));
        Assert.False(untitled.IsBusy);
    }

    [Fact]
    public async Task Save_as_onto_a_path_open_in_another_window_activates_that_window()
    {
        using var t = new TestApp();
        string taken = t.Temp.Write("taken.md", "taken\n");
        string mine = t.Temp.Write("mine.md", "mine\n");
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        DocumentTabViewModel owner = await OpenAsync(w1, taken);
        DocumentTabViewModel tab = await OpenDirtyAsync(w2, mine);
        t.Dialogs.SaveAsAnswers.Enqueue(OtherSpelling(taken));

        Assert.False(await tab.SaveAsAsync(Ct));

        Assert.Single(t.Dialogs.Errors);
        Assert.Same(owner, w1.ActiveTab);
        Assert.Contains(w1, t.WindowManager.Activated);
        Assert.Equal("taken\n", await File.ReadAllTextAsync(taken, Ct));
        Assert.Equal(mine, tab.FilePath);
        Assert.True(tab.IsDirty);
    }

    [Fact]
    public async Task Save_as_onto_the_tabs_own_path_in_another_spelling_still_saves()
    {
        using var t = new TestApp();
        string path = t.Temp.Write("a.md", "a\n");
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tab = await OpenDirtyAsync(window, path);
        t.Dialogs.SaveAsAnswers.Enqueue(path.Replace('\\', '/'));

        Assert.True(await tab.SaveAsAsync(Ct));

        Assert.Empty(t.Dialogs.Errors);
        Assert.False(tab.IsDirty);
        Assert.StartsWith("edit ", await File.ReadAllTextAsync(path, Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Save_as_to_a_free_path_works_after_the_other_tab_closed()
    {
        using var t = new TestApp();
        string taken = t.Temp.Write("taken.md", "taken\n");
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel owner = await OpenAsync(window, taken);
        DocumentTabViewModel untitled = window.NewDocument();
        untitled.ApplyEdits([TextEdit.Insert(1, 1, "mine")]);
        Assert.True(await window.CloseTabAsync(owner, Ct));
        t.Dialogs.SaveAsAnswers.Enqueue(taken);

        Assert.True(await untitled.SaveAsAsync(Ct));

        Assert.Empty(t.Dialogs.Errors);
        Assert.Equal("mine", await File.ReadAllTextAsync(taken, Ct));
    }
}
