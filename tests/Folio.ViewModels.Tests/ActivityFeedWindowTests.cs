using System.Text;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.History;
using Folio.Core.Paths;
using Folio.Core.Watching;
using Folio.ViewModels.Activity;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Focus;
using Folio.ViewModels.Editor;
using Folio.ViewModels.ExternalChanges;
using Folio.ViewModels.Workspace;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// The activity feed and follow mode inside a real window (folio-d64.3.1, ADR 0835): folder events routed by the app to the window
/// whose folder it is, the tree's own ignore rules, open flags from the window's tabs, follow opening a file through the window's
/// open path without activating anything, the window's own user-activity signals, and Show changes from local history.
/// </summary>
public sealed class ActivityFeedWindowTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeFolderChangeSource _source = new();
    private readonly ExternalChangeService _service;
    private readonly string _root;

    public ActivityFeedWindowTests()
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

    private async Task<WindowViewModel> OpenFolderAsync()
    {
        WindowViewModel window = _t.App.NewWindow();
        await window.OpenFolderAsync(_root);
        await window.Workspace!.WhenIdleAsync(Ct);
        return window;
    }

    private Task AgentAsync(string path, FolderEntryChangeKind kind = FolderEntryChangeKind.Changed) =>
        _service.DeliverAsync(new FolderEntryChange(_time.GetUtcNow(), PathPolicy.Normalize(_root), path, kind, false, Length: File.Exists(path) ? new FileInfo(path).Length : null));

    private static List<string> Names(ActivityFeedViewModel feed) => [.. feed.Rows.Select(r => r.Name)];

    [Fact]
    public async Task Folder_events_reach_the_feed_of_the_window_whose_folder_it_is_and_only_files_the_tree_shows()
    {
        Write(".gitignore", "*.log\n");
        WindowViewModel window = await OpenFolderAsync();
        WindowViewModel other = _t.App.NewWindow();

        await AgentAsync(Write("docs/a.md"), FolderEntryChangeKind.Created);
        await AgentAsync(Write("run.log"), FolderEntryChangeKind.Created);
        await AgentAsync(Write(".github/ci.md"), FolderEntryChangeKind.Created);
        _time.Advance(TimeSpan.FromSeconds(1));

        // Ignored entries are shown dimmed by the tree by default, so the feed lists them too; hidden names are not.
        Assert.Equal(["run.log", "a.md"], Names(window.ActivityFeed));
        Assert.Empty(other.ActivityFeed.Rows);

        window.Workspace!.ShowIgnored = false; // the tree leaves ignored entries out: so does the feed
        await window.Workspace.WhenIdleAsync(Ct);
        Assert.Equal(["a.md"], Names(window.ActivityFeed));
        await AgentAsync(Write("run.log", "more\n"));
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(["a.md"], Names(window.ActivityFeed));

        // The rules change: a.md is ignored now; the tree's re-read rules drop its row.
        await AgentAsync(Write(".gitignore", "*.md\n"));
        await window.Workspace.WhenIdleAsync(Ct);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Empty(window.ActivityFeed.Rows);
        await AgentAsync(Write("run.log", "now shown\n"));
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(["run.log"], Names(window.ActivityFeed));
    }

    [Fact]
    public async Task Closing_the_folder_clears_the_feed()
    {
        WindowViewModel window = await OpenFolderAsync();
        await AgentAsync(Write("a.md"), FolderEntryChangeKind.Created);
        Assert.Single(window.ActivityFeed.Rows);

        window.CloseFolder();

        Assert.Empty(window.ActivityFeed.Rows);
        Assert.Equal(0, window.ActivityFeed.FileCount);
    }

    [Fact]
    public async Task The_open_flag_follows_the_window_s_tabs()
    {
        WindowViewModel window = await OpenFolderAsync();
        string path = Write("a.md");
        await AgentAsync(path, FolderEntryChangeKind.Created);
        ActivityRowViewModel row = Assert.Single(window.ActivityFeed.Rows);
        Assert.False(row.IsOpenInTab);

        DocumentTabViewModel tab = (await window.OpenDocumentAsync(path, Ct)).Tab!;
        Assert.True(row.IsOpenInTab);

        await window.CloseTabAsync(tab, Ct);
        Assert.False(row.IsOpenInTab);
    }

    [Fact]
    public async Task Follow_opens_a_new_file_in_a_new_tab_of_the_window_without_activating_anything()
    {
        WindowViewModel window = await OpenFolderAsync();
        DocumentTabViewModel first = (await window.OpenDocumentAsync(Write("first.md"), Ct)).Tab!;
        _time.Advance(TimeSpan.FromSeconds(5)); // past the hold of the user's own open
        _t.WindowManager.Activated.Clear();
        int focusRequests = 0;
        window.RegionFocusRequested += (_, _) => focusRequests++;
        window.ActivityFeed.Follow.IsOn = true;

        string created = Write("docs/agent-report.md", "# Report\n");
        await AgentAsync(created, FolderEntryChangeKind.Created);
        await window.ActivityFeed.Follow.Idle;

        Assert.Equal(2, window.Tabs.Count);
        DocumentTabViewModel opened = window.Tabs[1];
        Assert.Equal(created, opened.FilePath, ignoreCase: true);
        Assert.Same(opened, window.ActiveTab);
        Assert.Empty(_t.WindowManager.Activated); // never activates a window
        Assert.Equal(0, focusRequests); // never moves the keyboard
        Assert.Empty(_t.Dialogs.Errors);
        Assert.DoesNotContain(_t.App.RecentFiles, e => string.Equals(e.Path, created, StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Following: opened agent-report.md", window.ActivityFeed.Follow.Announcement);
        Assert.NotSame(first, window.ActiveTab);
    }

    [Fact]
    public async Task Follow_opens_quietly_a_binary_file_shows_no_dialog_and_switches_nowhere()
    {
        WindowViewModel window = await OpenFolderAsync();
        window.ActivityFeed.Follow.IsOn = true;
        string path = Path.Combine(_root, "data.json");
        File.WriteAllBytes(path, [0x7B, 0x00, 0x00, 0x01, 0x02, 0x00, 0x7D]);

        await AgentAsync(path, FolderEntryChangeKind.Created);
        await window.ActivityFeed.Follow.Idle;

        Assert.Empty(window.Tabs);
        Assert.Empty(_t.Dialogs.Errors);
        Assert.Empty(_t.WindowManager.Activated);
        Assert.Single(window.ActivityFeed.Rows); // still listed
    }

    [Fact]
    public async Task The_window_reports_the_user_s_tab_switches_and_typing_to_follow_mode()
    {
        WindowViewModel window = await OpenFolderAsync();
        DocumentTabViewModel a = (await window.OpenDocumentAsync(Write("a.md"), Ct)).Tab!;
        DocumentTabViewModel b = (await window.OpenDocumentAsync(Write("b.md"), Ct)).Tab!;
        window.ActivityFeed.Follow.IsOn = true;
        _time.Advance(TimeSpan.FromSeconds(5));

        window.ActiveTab = a; // the user switches tabs
        _time.Advance(TimeSpan.FromSeconds(1));
        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), b.FilePath!, FileChangeKind.Changed, "0", null));
        Assert.Same(a, window.ActiveTab);
        _time.Advance(TimeSpan.FromSeconds(2));
        Assert.Same(b, window.ActiveTab); // 3 s after the switch

        a.ApplyEdits([Folio.Core.Documents.TextEdit.Insert(1, 1, "typed ")]); // the user types in a (in the background tab)
        window.ActiveTab = a;
        _time.Advance(TimeSpan.FromSeconds(3));
        a.ApplyEdits([Folio.Core.Documents.TextEdit.Insert(1, 1, "more ")]);
        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), b.FilePath!, FileChangeKind.Changed, "0", null));
        _time.Advance(TimeSpan.FromMilliseconds(2999));
        Assert.Same(a, window.ActiveTab); // held by the typing
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Same(b, window.ActiveTab);
        Assert.Empty(_t.WindowManager.Activated);
    }

    [Fact]
    public async Task Follow_s_own_switch_is_not_taken_for_the_user_s()
    {
        WindowViewModel window = await OpenFolderAsync();
        DocumentTabViewModel a = (await window.OpenDocumentAsync(Write("a.md"), Ct)).Tab!;
        DocumentTabViewModel b = (await window.OpenDocumentAsync(Write("b.md"), Ct)).Tab!;
        _time.Advance(TimeSpan.FromSeconds(5));
        window.ActivityFeed.Follow.IsOn = true;

        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), a.FilePath!, FileChangeKind.Changed, "0", null));
        Assert.Same(a, window.ActiveTab);
        _time.Advance(TimeSpan.FromSeconds(2)); // only the rate limit applies to the next one
        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), b.FilePath!, FileChangeKind.Changed, "0", null));
        Assert.Same(b, window.ActiveTab);

        window.ActiveTab = a; // the user's own switch after follow's still holds it
        _time.Advance(TimeSpan.FromSeconds(2));
        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), b.FilePath!, FileChangeKind.Changed, "0", null));
        Assert.Same(a, window.ActiveTab);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Same(b, window.ActiveTab);
    }

    /// <summary>The Mac shell leaves the keyboard where the user is when follow, not the user, brings a tab to the front (ADR 0901).</summary>
    [Fact]
    public async Task The_window_says_whether_follow_or_the_user_selects_the_tab()
    {
        WindowViewModel window = await OpenFolderAsync();
        DocumentTabViewModel a = (await window.OpenDocumentAsync(Write("a.md"), Ct)).Tab!;
        DocumentTabViewModel b = (await window.OpenDocumentAsync(Write("b.md"), Ct)).Tab!;
        _time.Advance(TimeSpan.FromSeconds(5));
        window.ActivityFeed.Follow.IsOn = true;
        var said = new List<(DocumentTabViewModel? Tab, bool ByFollow)>();
        window.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WindowViewModel.ActiveTab)) said.Add((window.ActiveTab, window.IsFollowSelecting));
        };

        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), a.FilePath!, FileChangeKind.Changed, "0", null));
        Assert.False(window.IsFollowSelecting);
        window.ActiveTab = b;

        Assert.Equal([(a, true), (b, false)], said);
        Assert.False(window.IsFollowSelecting);
    }

    // ---- watch modes (ADR 0838) ----------------------------------------------------------------------------------------

    [Fact]
    public async Task A_Static_tab_s_file_is_listed_from_the_folder_watch_and_the_row_shows_the_tab_s_mode()
    {
        WindowViewModel window = await OpenFolderAsync();
        string watched = Write("live.md");
        string unwatched = Write("static.md");
        DocumentTabViewModel live = (await window.OpenDocumentAsync(watched, Ct)).Tab!;
        DocumentTabViewModel stat = (await window.OpenDocumentAsync(unwatched, Ct)).Tab!;
        stat.WatchMode = Folio.Core.Changes.WatchMode.Static;

        await AgentAsync(Write("live.md", "changed\n")); // the tab's own watch reports this one
        Write("static.md", "changed\n");
        File.SetLastWriteTimeUtc(unwatched, stat.Document.Disk!.LastWriteTimeUtc.AddSeconds(2)); // a later write than the tab's
        await AgentAsync(unwatched); // nothing else would: the folder watch lists it
        _time.Advance(TimeSpan.FromSeconds(1));

        ActivityRowViewModel row = Assert.Single(window.ActivityFeed.Rows);
        Assert.Equal("static.md", row.Name);
        Assert.Equal(Folio.Core.Changes.WatchMode.Static, row.TabWatchMode);
        Assert.Contains("Static: not watching for changes", row.AccessibleName, StringComparison.Ordinal);
        Assert.Equal("x\n", stat.Document.Text); // never reloaded

        stat.WatchMode = Folio.Core.Changes.WatchMode.Monitored; // the row follows the tab's mode
        Assert.Equal(Folio.Core.Changes.WatchMode.Monitored, row.TabWatchMode);
        Assert.Equal("Tab: Monitored", row.WatchModeText); // the row's subtle mode line (folio-q81.2)
        await window.CloseTabAsync(stat, Ct);
        Assert.Null(row.TabWatchMode);
        Assert.Equal(string.Empty, row.WatchModeText);
        Assert.Equal(Folio.Core.Changes.WatchMode.Live, live.WatchMode);
    }

    [Fact]
    public async Task Folio_s_own_save_of_a_Static_tab_is_not_listed_but_an_outside_write_after_it_is()
    {
        WindowViewModel window = await OpenFolderAsync();
        string path = Write("static.md");
        DocumentTabViewModel tab = (await window.OpenDocumentAsync(path, Ct)).Tab!;
        tab.WatchMode = Folio.Core.Changes.WatchMode.Static;

        tab.ApplyEdits([Folio.Core.Documents.TextEdit.Insert(1, 1, "mine ")]);
        Assert.True(await tab.SaveAsync(Ct));
        await AgentAsync(path); // the folder watch sees Folio's own write
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Empty(window.ActivityFeed.Rows);

        File.WriteAllText(path, "agent\n");
        File.SetLastWriteTimeUtc(path, tab.Document.Disk!.LastWriteTimeUtc.AddSeconds(2)); // a later write, whatever the clock's resolution
        await AgentAsync(path);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("static.md", Assert.Single(window.ActivityFeed.Rows).Name);
    }

    [Fact]
    public async Task Follow_never_switches_to_a_Static_tab()
    {
        WindowViewModel window = await OpenFolderAsync();
        DocumentTabViewModel a = (await window.OpenDocumentAsync(Write("a.md"), Ct)).Tab!;
        DocumentTabViewModel b = (await window.OpenDocumentAsync(Write("b.md"), Ct)).Tab!;
        b.WatchMode = Folio.Core.Changes.WatchMode.Static;
        window.ActiveTab = a;
        _time.Advance(TimeSpan.FromSeconds(5));
        window.ActivityFeed.Follow.IsOn = true;

        Write("b.md", "agent\n");
        File.SetLastWriteTimeUtc(b.FilePath!, b.Document.Disk!.LastWriteTimeUtc.AddSeconds(2));
        await AgentAsync(b.FilePath!);
        await window.ActivityFeed.Follow.Idle;
        _time.Advance(TimeSpan.FromSeconds(5));

        Assert.Same(a, window.ActiveTab);
        Assert.Equal("x\n", b.Document.Text);
        Assert.Single(window.ActivityFeed.Rows); // still listed
    }

    [Fact]
    public async Task Follow_may_select_a_Monitored_tab_but_never_reloads_it_or_asks_for_change_marks()
    {
        WindowViewModel window = await OpenFolderAsync();
        DocumentTabViewModel a = (await window.OpenDocumentAsync(Write("a.md"), Ct)).Tab!;
        DocumentTabViewModel b = (await window.OpenDocumentAsync(Write("b.md"), Ct)).Tab!;
        b.WatchMode = Folio.Core.Changes.WatchMode.Monitored;
        window.ActiveTab = a;
        _time.Advance(TimeSpan.FromSeconds(5));
        var asked = new List<string>();
        b.EditorActionRequested += (_, e) => asked.Add(e.Action);
        var switched = new List<FollowSwitchedEventArgs>();
        window.ActivityFeed.Follow.Switched += (_, e) => switched.Add(e);
        window.ActivityFeed.Follow.IsOn = true;

        byte[] bytes = Encoding.UTF8.GetBytes("agent\n");
        File.WriteAllBytes(b.FilePath!, bytes);
        await _service.DeliverAsync(new FileChange(
            _time.GetUtcNow(), b.FilePath!, FileChangeKind.Changed, b.Document.Disk!.Sha256,
            new FileContentSnapshot(Folio.Core.Text.ContentHash.Compute(bytes), bytes.Length, File.GetLastWriteTimeUtc(b.FilePath!), bytes)));
        await window.ActivityFeed.Follow.Idle;

        Assert.Same(b, window.ActiveTab); // selected: its notice is there
        Assert.Equal("x\n", b.Document.Text); // not reloaded
        Assert.True(b.ExternalChange.HasNewerVersionOnDisk);
        Assert.False(Assert.Single(switched).GoToFirstChangeMark);
        Assert.Empty(asked);
    }

    // ---- the panel's wiring (folio-d64.3.2) ----------------------------------------------------------------------------

    [Fact]
    public async Task Follow_asks_the_page_for_the_first_change_mark_of_a_tab_that_was_open_and_not_of_one_it_just_opened()
    {
        WindowViewModel window = await OpenFolderAsync();
        DocumentTabViewModel a = (await window.OpenDocumentAsync(Write("a.md"), Ct)).Tab!;
        DocumentTabViewModel b = (await window.OpenDocumentAsync(Write("b.md"), Ct)).Tab!;
        _time.Advance(TimeSpan.FromSeconds(5));
        var asked = new List<(string Tab, string Action)>();
        a.EditorActionRequested += (_, e) => asked.Add(("a", e.Action));
        b.EditorActionRequested += (_, e) => asked.Add(("b", e.Action));
        window.ActivityFeed.Follow.IsOn = true;

        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), a.FilePath!, FileChangeKind.Changed, "0", null));
        Assert.Equal([("a", EditorActions.FirstChange)], asked); // it was open: the write is marked, the page goes to the first mark
        Assert.Equal("firstChange", EditorActions.FirstChange);

        asked.Clear();
        _time.Advance(TimeSpan.FromSeconds(2));
        string created = Write("new.md");
        await AgentAsync(created, FolderEntryChangeKind.Created);
        await window.ActivityFeed.Follow.Idle;
        Assert.Equal(created, window.ActiveTab!.FilePath, ignoreCase: true);
        Assert.Empty(asked); // a tab follow just opened has no marks: nothing changed under it yet
        Assert.NotSame(b, window.ActiveTab);
    }

    [Fact]
    public async Task While_the_shown_tab_is_on_hold_follow_switches_to_nothing_and_drops_the_write()
    {
        WindowViewModel window = await OpenFolderAsync();
        DocumentTabViewModel a = (await window.OpenDocumentAsync(Write("a.md"), Ct)).Tab!;
        DocumentTabViewModel b = (await window.OpenDocumentAsync(Write("b.md"), Ct)).Tab!;
        window.ActiveTab = a;
        a.SetHold(true);
        _time.Advance(TimeSpan.FromSeconds(5));
        window.ActivityFeed.Follow.IsOn = true;

        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), b.FilePath!, FileChangeKind.Changed, "0", null));
        await AgentAsync(b.FilePath!);
        _time.Advance(TimeSpan.FromSeconds(10));
        Assert.Same(a, window.ActiveTab);
        Assert.False(window.ActivityFeed.Follow.HasPendingSwitch);
        ActivityRowViewModel row = Assert.Single(window.ActivityFeed.Rows, r => r.Name == "b.md");
        Assert.Equal("Tab: Live", row.WatchModeText);

        a.SetHold(false);
        _time.Advance(TimeSpan.FromSeconds(10));
        Assert.Same(a, window.ActiveTab); // the write that came during the hold does not switch later
        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), b.FilePath!, FileChangeKind.Changed, "0", null));
        _time.Advance(TimeSpan.FromSeconds(10));
        Assert.Same(b, window.ActiveTab);

        b.SetHold(true);
        Assert.Equal("Tab: Live, on hold", row.WatchModeText);
        Assert.Contains("on hold", row.AccessibleName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Follow_may_select_a_background_tab_on_hold_but_does_not_look_for_marks_in_it()
    {
        WindowViewModel window = await OpenFolderAsync();
        DocumentTabViewModel a = (await window.OpenDocumentAsync(Write("a.md"), Ct)).Tab!;
        DocumentTabViewModel b = (await window.OpenDocumentAsync(Write("b.md"), Ct)).Tab!;
        b.SetHold(true);
        window.ActiveTab = a;
        _time.Advance(TimeSpan.FromSeconds(5));
        int marks = 0;
        b.EditorActionRequested += (_, _) => marks++;
        window.ActivityFeed.Follow.IsOn = true;
        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), b.FilePath!, FileChangeKind.Changed, "0", null));
        _time.Advance(TimeSpan.FromSeconds(10));
        Assert.Same(b, window.ActiveTab);
        Assert.True(b.IsOnHold);
        Assert.Equal(0, marks);
    }

    [Fact]
    public async Task The_pages_report_of_the_user_s_input_holds_follow_mode_like_scrolling_does()
    {
        WindowViewModel window = await OpenFolderAsync();
        DocumentTabViewModel a = (await window.OpenDocumentAsync(Write("a.md"), Ct)).Tab!;
        DocumentTabViewModel b = (await window.OpenDocumentAsync(Write("b.md"), Ct)).Tab!;
        window.ActiveTab = a;
        _time.Advance(TimeSpan.FromSeconds(5));
        window.ActivityFeed.Follow.IsOn = true;

        a.NoteUserActive(); // the editor page's view.userActive: the wheel, a key or the pointer
        _time.Advance(TimeSpan.FromSeconds(1));
        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), b.FilePath!, FileChangeKind.Changed, "0", null));
        Assert.Same(a, window.ActiveTab);
        _time.Advance(TimeSpan.FromMilliseconds(1999));
        Assert.Same(a, window.ActiveTab);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Same(b, window.ActiveTab);

        // The shell's report for the isolated HTML view and the preview is the same public signal.
        window.ActiveTab = a;
        _time.Advance(TimeSpan.FromSeconds(3));
        window.ActivityFeed.Follow.NoteUserActivity(FollowUserActivity.Scrolling);
        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), b.FilePath!, FileChangeKind.Changed, "0", null));
        _time.Advance(TimeSpan.FromMilliseconds(2999));
        Assert.Same(a, window.ActiveTab);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Same(b, window.ActiveTab);
    }

    [Fact]
    public async Task The_activity_and_follow_commands_toggle_the_panel_and_the_mode_and_the_shortcut_is_unique()
    {
        WindowViewModel window = _t.App.NewWindow();
        Assert.True(_t.App.Commands.TryGet(CommandIds.ViewActivity, out FolioCommand? activity));
        Assert.Equal("Ctrl+Shift+A", activity!.DefaultGesture);
        Assert.Equal(1, _t.App.Commands.Commands.Count(c => c.DefaultGesture == "Ctrl+Shift+A" || c.ScopedGesture == "Ctrl+Shift+A"));
        Assert.True(_t.App.Commands.TryGet(CommandIds.ViewFollowChanges, out FolioCommand? follow));
        Assert.Null(follow!.DefaultGesture);

        int focusRequests = 0;
        window.ActivityPanelFocusRequested += (_, _) => focusRequests++;
        Assert.False(window.IsActivityPanelOpen);
        await _t.App.Commands.ExecuteAsync(CommandIds.ViewActivity, cancellationToken: Ct);
        Assert.True(window.IsActivityPanelOpen);
        Assert.Equal(1, focusRequests); // opening gives the list the keyboard
        await _t.App.Commands.ExecuteAsync(CommandIds.ViewActivity, cancellationToken: Ct);
        Assert.False(window.IsActivityPanelOpen);
        Assert.Equal(1, focusRequests);

        Assert.False(window.ActivityFeed.Follow.IsOn);
        await _t.App.Commands.ExecuteAsync(CommandIds.ViewFollowChanges, cancellationToken: Ct);
        Assert.True(window.ActivityFeed.Follow.IsOn);
        await _t.App.Commands.ExecuteAsync(CommandIds.ViewFollowChanges, cancellationToken: Ct);
        Assert.False(window.ActivityFeed.Follow.IsOn);
    }

    [Fact]
    public async Task The_open_panel_is_the_last_focus_region_after_the_history_panel()
    {
        WindowViewModel window = await OpenFolderAsync();
        DocumentTabViewModel tab = (await window.OpenDocumentAsync(Write("a.md"), Ct)).Tab!;
        window.IsActivityPanelOpen = true;
        tab.HistoryPanel.Toggle();

        FocusLayout layout = FocusRegions.LayoutOf(window, pageLive: false, page: null);
        Assert.True(layout.Activity);
        Assert.Equal([FocusRegion.FolderTree, FocusRegion.TabStrip, FocusRegion.History, FocusRegion.Activity], FocusRegions.Visible(layout));
        Assert.Equal(FocusRegion.Activity, FocusRegions.Next([.. FocusRegions.Visible(layout)], FocusRegion.History, forward: true));
        Assert.Equal(FocusRegion.FolderTree, FocusRegions.Next([.. FocusRegions.Visible(layout)], FocusRegion.Activity, forward: true));
        // Closed while the keyboard was in it: the next region counts from its place, last.
        window.IsActivityPanelOpen = false;
        Assert.Equal(FocusRegion.FolderTree, FocusRegions.Next([.. FocusRegions.Visible(FocusRegions.LayoutOf(window, false, null))], FocusRegion.Activity, forward: true));
        Assert.Equal(FocusRegion.History, FocusRegions.Next([.. FocusRegions.Visible(FocusRegions.LayoutOf(window, false, null))], FocusRegion.Activity, forward: false));
    }
}

/// <summary>Show changes (ADR 0835) over a real local history store: the version before the newest outside write against the tab's text.</summary>
public sealed class ActivityFeedShowChangesTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly FakeTimeProvider _time = new();
    private readonly SettingsHarness _settings = new();
    private readonly HistoryRecorder _recorder;

    public ActivityFeedShowChangesTests()
    {
        _t.App.ActivityTime = _time;
        _t.App.AttachSettings(_settings.Store, new FakeSettingsPresenter(), _time);
        AppPaths paths = AppPaths.Resolve(_t.Temp.File("history-data"), _ => null, _ => throw new InvalidOperationException("no real folders in tests"));
        _recorder = new HistoryRecorder(HistoryStore.For(paths, clock: _time), clock: _time);
        _t.App.AttachHistory(_recorder);
    }

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose()
    {
        _recorder.ShutdownAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
        _t.Dispose();
        _settings.Dispose();
    }

    private async Task<(WindowViewModel Window, DocumentTabViewModel Tab)> OpenAsync(string text)
    {
        string root = _t.Temp.File("ws");
        Directory.CreateDirectory(root);
        string path = Path.Combine(root, "a.md");
        File.WriteAllText(path, text);
        WindowViewModel window = _t.App.NewWindow();
        await window.OpenFolderAsync(root);
        DocumentTabViewModel tab = (await window.OpenDocumentAsync(path, Ct)).Tab!;
        await _recorder.WhenIdleAsync(Ct);
        return (window, tab);
    }

    /// <summary>Another program wrote <paramref name="text"/> over <paramref name="before"/>; history stores it as the monitor's capture does.</summary>
    private async Task AgentWritesAsync(WindowViewModel window, DocumentTabViewModel tab, string text, string? before)
    {
        _time.Advance(TimeSpan.FromSeconds(30));
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        File.WriteAllBytes(tab.FilePath!, bytes);
        var snapshot = new FileContentSnapshot(Folio.Core.Text.ContentHash.Compute(bytes), bytes.Length, File.GetLastWriteTimeUtc(tab.FilePath!), bytes);
        string? previous = before is null ? null : Folio.Core.Text.ContentHash.Compute(Encoding.UTF8.GetBytes(before));
        var change = new FileChange(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Changed, previous, snapshot);
        Assert.True(_t.App.History!.External(change));
        await _recorder.WhenIdleAsync(Ct);
        window.ActivityFeed.OnWatchedFileChange(change);
    }

    [Fact]
    public async Task Show_changes_diffs_the_version_before_the_newest_outside_write_against_the_current_text()
    {
        (WindowViewModel window, DocumentTabViewModel tab) = await OpenAsync("one\n");
        await AgentWritesAsync(window, tab, "two\n", before: "one\n");
        await AgentWritesAsync(window, tab, "three\n", before: "two\n");
        var page = new ComparisonPage(tab);
        tab.PageLink = page;
        window.ActiveTab = null;
        ActivityRowViewModel row = Assert.Single(window.ActivityFeed.Rows);
        Assert.True(row.CanShowChanges);
        Assert.Empty(row.ChangesNote);

        await row.ShowChangesCommand.ExecuteAsync(null);

        (string text, string label) = Assert.Single(page.Comparisons); // against the live buffer, its changes can be put back (ADR 0868)
        Assert.Equal("two\n", text);
        Assert.StartsWith("Before the outside write at ", label, StringComparison.Ordinal);
        Assert.Empty(page.ReadOnlyDiffs);
        Assert.Same(tab, window.ActiveTab); // put in front first
        Assert.StartsWith("Showing what the outside write at ", window.ActivityFeed.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_the_previous_hash_the_next_older_version_is_the_left_side()
    {
        (WindowViewModel window, DocumentTabViewModel tab) = await OpenAsync("one\n");
        tab.ApplyEdits([new Folio.Core.Documents.TextEdit(1, 1, 1, 1, "typed ")]); // the tab was not reloaded here: make the texts differ
        await AgentWritesAsync(window, tab, "two\n", before: null);
        var page = new ComparisonPage(tab);
        tab.PageLink = page;

        await Assert.Single(window.ActivityFeed.Rows).ShowChangesCommand.ExecuteAsync(null);

        Assert.Equal("one\n", Assert.Single(page.Comparisons).Text); // the opened version
    }

    [Fact]
    public async Task Show_changes_says_so_when_no_outside_write_is_in_history_or_the_page_is_not_ready()
    {
        (WindowViewModel window, DocumentTabViewModel tab) = await OpenAsync("one\n");
        window.ActivityFeed.OnWatchedFileChange(new FileChange(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Changed, "0", null)); // not stored
        ActivityRowViewModel row = Assert.Single(window.ActivityFeed.Rows);

        await row.ShowChangesCommand.ExecuteAsync(null);
        Assert.Equal("No outside write of a.md is in local history yet. Changes are kept from the next write on.", window.ActivityFeed.StatusText);

        await AgentWritesAsync(window, tab, "two\n", before: "one\n");
        await row.ShowChangesCommand.ExecuteAsync(null); // no page attached
        Assert.Equal("The editor could not show the comparison. Try again once the document has loaded.", window.ActivityFeed.StatusText);
    }
}
