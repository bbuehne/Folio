using Folio.Core.Paths;
using Folio.Core.Watching;
using Folio.ViewModels.Activity;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>A window as the activity feed sees it: a root, the tree's hidden paths, open tabs, and a record of what follow did.</summary>
internal sealed class FakeFeedHost : IActivityFeedHost
{
    private readonly FakeDialogs _dialogs = new();
    private int _untitled;

    public string? Root { get; set; }

    /// <summary>Paths the tree hides.</summary>
    public HashSet<string> Hidden { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Open tabs by path, in any window.</summary>
    public Dictionary<string, DocumentTabViewModel> Open { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The tabs of this window.</summary>
    public HashSet<DocumentTabViewModel> ThisWindow { get; } = [];

    public DocumentTabViewModel? ActiveTab { get; set; }

    public List<DocumentTabViewModel> FollowSelections { get; } = [];

    public List<string> FollowOpens { get; } = [];

    public List<string> UserOpens { get; } = [];

    public List<DocumentTabViewModel> UserShows { get; } = [];

    /// <summary>When set, follow's opens wait for it (a slow load); else they complete at once.</summary>
    public TaskCompletionSource? OpenGate { get; set; }

    /// <summary>Paths follow cannot open (binary, gone).</summary>
    public HashSet<string> Unopenable { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool TreeHides(string fullPath, bool isDirectory) => Hidden.Contains(fullPath);

    public DocumentTabViewModel? FindOpenTab(string fullPath) => Open.GetValueOrDefault(fullPath);

    public bool IsInThisWindow(DocumentTabViewModel tab) => ThisWindow.Contains(tab);

    public void SelectTabForFollow(DocumentTabViewModel tab)
    {
        FollowSelections.Add(tab);
        ActiveTab = tab;
    }

    public async Task<DocumentTabViewModel?> OpenForFollowAsync(string fullPath)
    {
        FollowOpens.Add(fullPath);
        if (OpenGate is { } gate)
        {
            await gate.Task;
        }

        if (Unopenable.Contains(fullPath))
        {
            return null;
        }

        return AddTab(fullPath, thisWindow: true);
    }

    public Task OpenAsync(string fullPath)
    {
        UserOpens.Add(fullPath);
        return Task.CompletedTask;
    }

    public void ShowTabForUser(DocumentTabViewModel tab) => UserShows.Add(tab);

    public DocumentTabViewModel AddTab(string fullPath, bool thisWindow)
    {
        DocumentTabViewModel tab = DocumentTabViewModel.CreateUntitled(++_untitled, _dialogs);
        Open[fullPath] = tab;
        if (thisWindow)
        {
            ThisWindow.Add(tab);
        }

        return tab;
    }
}

/// <summary>
/// The activity feed and follow mode of a window (folio-d64.3.1, ADR 0835) against a fake window and a fake clock: one row per file,
/// coalescing and the 250 ms re-order, the 1,000-file cap, clearing, filtering, renames, open flags, Show changes availability, and
/// follow mode's guards (rate limit, user-activity hold, the deferred newest switch, opening a file that is not open, off).
/// </summary>
public sealed class ActivityFeedViewModelTests : IDisposable
{
    private readonly FakeTimeProvider _time = new();
    private readonly FakeDispatcher _dispatcher = new();
    private readonly FakeFeedHost _host = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-feed-tests", "ws");
    private readonly ActivityFeedViewModel _feed;

    public ActivityFeedViewModelTests()
    {
        _host.Root = _root;
        _feed = new ActivityFeedViewModel(_host, _dispatcher, _time);
    }

    public void Dispose() => _feed.Dispose();

    private string P(string relative) => Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));

    private FolderEntryChange Folder(string relative, FolderEntryChangeKind kind, bool isDirectory = false, string? oldRelative = null, long? length = null) =>
        new(_time.GetUtcNow(), _root, P(relative), kind, isDirectory, oldRelative is null ? null : P(oldRelative), length);

    private FileChange TabWrite(string fullPath, FileChangeKind kind = FileChangeKind.Changed, string? renamedTo = null) =>
        new(_time.GetUtcNow(), fullPath, kind, "0", null, renamedTo);

    private void Write(string relative) => _feed.OnFolderChange(Folder(relative, FolderEntryChangeKind.Changed));

    private List<string> Shown() => [.. _feed.Rows.Select(r => r.RelativePath.Replace(Path.DirectorySeparatorChar, '/'))];

    // ---- rows, coalescing, order ----------------------------------------------------------------------------------------

    [Fact]
    public void A_burst_to_one_file_is_one_row_with_its_count_and_the_list_reorders_at_most_every_250_ms()
    {
        Write("a.md"); // the first change after a quiet spell is shown at once
        Assert.Equal(["a.md"], Shown());

        _time.Advance(TimeSpan.FromMilliseconds(50));
        Write("b.md");
        Write("a.md");
        Write("a.md");
        _time.Advance(TimeSpan.FromMilliseconds(100));
        Write("c.md");

        // Within 250 ms of the last re-order: rows update in place, new rows and the order wait.
        Assert.Equal(["a.md"], Shown());
        Assert.Equal(3, _feed.Rows[0].Count);
        Assert.Equal("3 changes", _feed.Rows[0].CountText);

        _time.Advance(TimeSpan.FromMilliseconds(99));
        Assert.Equal(["a.md"], Shown());
        _time.Advance(TimeSpan.FromMilliseconds(1)); // 250 ms after the first re-order
        Assert.Equal(["c.md", "a.md", "b.md"], Shown());
        Assert.Equal([1, 3, 1], _feed.Rows.Select(r => r.Count));
        Assert.Equal(3, _feed.FileCount);
    }

    [Fact]
    public void Rows_say_what_happened_where_and_when_and_carry_the_watch_size()
    {
        _feed.OnFolderChange(Folder("docs/a.md", FolderEntryChangeKind.Created, length: 1300));
        ActivityRowViewModel row = Assert.Single(_feed.Rows);

        Assert.Equal("a.md", row.Name);
        Assert.Equal("docs", row.Folder);
        Assert.Equal(ActivityKind.Created, row.Kind);
        Assert.Equal("Created", row.KindText);
        Assert.Equal("1.3 KB", row.SizeText);
        Assert.Equal("just now", row.TimeText);
        Assert.False(row.IsOpenInTab);
        Assert.Equal("Open", row.OpenText);

        _time.Advance(TimeSpan.FromSeconds(42));
        _feed.RefreshTimes();
        Assert.Equal("42 s ago", row.TimeText);
        _time.Advance(TimeSpan.FromMinutes(5));
        _feed.RefreshTimes();
        Assert.Equal("5 min ago", row.TimeText);
        Assert.Equal("a.md, docs, Created, 1 change, 5 min ago, 1.3 KB", row.AccessibleName);

        _feed.OnFolderChange(Folder("docs/a.md", FolderEntryChangeKind.Deleted));
        Assert.Equal("Deleted", row.KindText);
        Assert.Empty(row.SizeText);
        Assert.Equal(2, row.Count);
    }

    [Fact]
    public void A_rename_moves_the_row_and_says_from_where()
    {
        Write("draft.md");
        Write("draft.md");
        _time.Advance(TimeSpan.FromSeconds(1));
        _feed.OnFolderChange(Folder("final/report.md", FolderEntryChangeKind.Renamed, oldRelative: "draft.md", length: 10));
        _time.Advance(TimeSpan.FromSeconds(1));

        ActivityRowViewModel row = Assert.Single(_feed.Rows);
        Assert.Equal(P("final/report.md"), row.FullPath);
        Assert.Equal(ActivityKind.Renamed, row.Kind);
        Assert.Equal("Renamed from draft.md", row.KindText);
        Assert.Equal(3, row.Count);

        // A rename of a file the feed had not seen is a row of its own.
        _feed.OnFolderChange(Folder("b.md", FolderEntryChangeKind.Renamed, oldRelative: "old/b.md"));
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("Renamed from " + Path.Combine("old", "b.md"), _feed.Rows[0].KindText);

        // A folder renamed: the rows under it follow, their history kept.
        _feed.OnFolderChange(Folder("done", FolderEntryChangeKind.Renamed, isDirectory: true, oldRelative: "final"));
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Contains(_feed.Rows, r => r.FullPath == P("done/report.md") && r.Count == 3);
        Assert.DoesNotContain(_feed.Rows, r => r.FullPath == P("final/report.md"));
    }

    [Fact]
    public void A_deleted_folder_marks_the_rows_under_it_deleted()
    {
        Write("out/a.md");
        Write("out/b.md");
        Write("keep.md");
        _time.Advance(TimeSpan.FromSeconds(1));

        _feed.OnFolderChange(Folder("out", FolderEntryChangeKind.Deleted, isDirectory: true));
        _time.Advance(TimeSpan.FromSeconds(1));

        Assert.All(_feed.Rows.Where(r => r.Folder == "out"), r => Assert.Equal(ActivityKind.Deleted, r.Kind));
        Assert.Equal(ActivityKind.Changed, _feed.Rows.Single(r => r.Name == "keep.md").Kind);
    }

    [Fact]
    public void The_feed_keeps_at_most_1000_files_and_drops_the_oldest_activity()
    {
        Write("first.md");
        Write("second.md");
        for (int i = 0; i < ActivityFeedViewModel.MaxFiles - 2; i++)
        {
            Write($"f{i}.md");
        }

        Write("first.md"); // first.md is active again: second.md now has the oldest activity
        Write("one-more.md");
        _time.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(ActivityFeedViewModel.MaxFiles, _feed.FileCount);
        Assert.Equal(ActivityFeedViewModel.MaxFiles, _feed.Rows.Count);
        Assert.DoesNotContain(_feed.Rows, r => r.Name == "second.md");
        Assert.Equal(["one-more.md", "first.md"], Shown().Take(2));
    }

    [Fact]
    public void Closing_the_folder_or_opening_another_clears_the_feed_and_a_pending_follow()
    {
        _feed.Follow.IsOn = true;
        _feed.Follow.NoteUserActivity(FollowUserActivity.Typing);
        Write("a.md");
        Assert.True(_feed.Follow.HasPendingSwitch);

        _host.Root = Path.Combine(Path.GetTempPath(), "folio-feed-tests", "other");
        _feed.OnRootChanged();

        Assert.Empty(_feed.Rows);
        Assert.Equal(0, _feed.FileCount);
        Assert.False(_feed.Follow.HasPendingSwitch);
        Assert.True(_feed.Follow.IsOn); // the mode is the window's; only the folder's activity goes
        _time.Advance(TimeSpan.FromSeconds(10));
        Assert.Empty(_host.FollowOpens);

        _host.Root = null;
        _feed.OnRootChanged();
        Assert.Equal("No folder is open. Changes to the files open in this window's tabs are listed here.", _feed.EmptyText);
        _feed.OnFolderChange(Folder("late.md", FolderEntryChangeKind.Created)); // a late event of the closed folder's watch
        Assert.Empty(_feed.Rows);
    }

    // ---- filtering ------------------------------------------------------------------------------------------------------

    [Fact]
    public void Folders_skipped_folders_what_the_tree_hides_and_Folio_scratch_files_are_not_listed()
    {
        _host.Hidden.Add(P("build.log"));
        _feed.OnFolderChange(Folder("docs", FolderEntryChangeKind.Created, isDirectory: true));
        Write("node_modules/pkg/index.js");
        Write("src/bin/Debug/app.dll");
        Write("build.log");
        Write(".~a.md.1234.folio-tmp");
        Write("a.md");

        Assert.Equal(["a.md"], Shown());
        Assert.Equal(1, _feed.FileCount);
    }

    [Fact]
    public void When_the_tree_rules_change_rows_it_now_hides_are_dropped()
    {
        Write("a.log");
        Write("a.md");
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(2, _feed.Rows.Count);

        _host.Hidden.Add(P("a.log"));
        _feed.OnTreeRulesChanged();

        Assert.Equal(["a.md"], Shown());
        Write("a.log"); // a later write of a hidden file is not listed either
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(["a.md"], Shown());
    }

    [Fact]
    public void The_name_filter_narrows_the_rows_at_once_and_keeps_the_files()
    {
        Write("docs/guide.md");
        Write("notes.txt");
        Write("docs/api.md");
        _time.Advance(TimeSpan.FromSeconds(1));

        _feed.FilterText = "DOCS";
        Assert.Equal(["docs/api.md", "docs/guide.md"], Shown());
        Assert.Equal(3, _feed.FileCount);

        _feed.FilterText = "nothing-matches";
        Assert.True(_feed.IsEmpty);
        Assert.Equal("No changed file matches the filter.", _feed.EmptyText);

        Write("docs/new.md"); // filtered while it arrives
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Empty(_feed.Rows);

        _feed.FilterText = string.Empty;
        Assert.Equal(["docs/new.md", "docs/api.md", "notes.txt", "docs/guide.md"], Shown());
    }

    [Fact]
    public void The_name_filter_finds_a_name_with_accents_however_the_disk_spells_it()
    {
        Assert.SkipUnless(PathIdentity.PlatformCase == PathCase.InsensitiveAnyForm, "Elsewhere the two spellings are two names.");
        Write("cafe\u0301.md");
        Write("other.md");
        _time.Advance(TimeSpan.FromSeconds(1));

        _feed.FilterText = "caf\u00e9";

        Assert.Single(_feed.Rows);
    }

    // ---- sources --------------------------------------------------------------------------------------------------------

    [Fact]
    public void An_open_file_counts_its_tab_s_writes_not_the_folder_watch_s_so_own_saves_and_doubles_are_not_counted()
    {
        string path = P("a.md");
        _host.AddTab(path, thisWindow: true);

        Write("a.md"); // a save of Folio's own, or the same write the tab reports: the tab's watch decides
        Assert.Empty(_feed.Rows);

        _feed.OnWatchedFileChange(TabWrite(path));
        ActivityRowViewModel row = Assert.Single(_feed.Rows);
        Assert.Equal(1, row.Count);
        Assert.True(row.IsOpenInTab);

        // Created, deleted and renamed come from the folder watch; the tab's own deleted event is not counted again.
        _feed.OnWatchedFileChange(TabWrite(path, FileChangeKind.Deleted));
        Assert.Equal(1, row.Count);
        _feed.OnFolderChange(Folder("a.md", FolderEntryChangeKind.Deleted));
        Assert.Equal(2, row.Count);
    }

    [Fact]
    public void Without_a_folder_only_this_window_s_tabs_are_listed_with_all_their_events()
    {
        _host.Root = null;
        _feed.OnRootChanged();
        string mine = Path.Combine(Path.GetTempPath(), "elsewhere", "mine.md");
        string theirs = Path.Combine(Path.GetTempPath(), "elsewhere", "theirs.md");
        _host.AddTab(mine, thisWindow: true);
        _host.AddTab(theirs, thisWindow: false);

        _feed.OnWatchedFileChange(TabWrite(theirs));
        _feed.OnWatchedFileChange(TabWrite(mine));
        _feed.OnWatchedFileChange(TabWrite(mine, FileChangeKind.Deleted, renamedTo: Path.Combine(Path.GetTempPath(), "elsewhere", "moved.md")));
        _time.Advance(TimeSpan.FromSeconds(1));

        ActivityRowViewModel row = Assert.Single(_feed.Rows);
        Assert.Equal("moved.md", row.Name);
        Assert.Equal(ActivityKind.Renamed, row.Kind);
        Assert.Equal(Path.Combine(Path.GetTempPath(), "elsewhere"), row.Folder); // outside a folder: the full folder
    }

    [Fact]
    public void The_open_flag_and_Show_changes_follow_tabs_opening_and_closing()
    {
        Write("a.md");
        ActivityRowViewModel row = Assert.Single(_feed.Rows);
        Assert.False(row.IsOpenInTab);
        Assert.False(row.CanShowChanges);
        Assert.False(row.ShowChangesCommand.CanExecute(null));
        Assert.Equal("Not open: open it to see its changes from the next write on.", row.ChangesNote);

        DocumentTabViewModel tab = _host.AddTab(P("a.md"), thisWindow: true);
        _feed.OnTabsChanged();
        Assert.True(row.IsOpenInTab);
        Assert.Equal("Go to tab", row.OpenText);
        Assert.False(row.CanShowChanges); // no local history attached to this tab
        Assert.Equal("Local history is not available for this tab, so its changes cannot be shown.", row.ChangesNote);

        _host.Open.Remove(P("a.md"));
        _host.ThisWindow.Remove(tab);
        _feed.OnTabsChanged();
        Assert.False(row.IsOpenInTab);
    }

    [Fact]
    public async Task Open_goes_through_the_window_and_a_deleted_file_is_not_opened()
    {
        Write("a.md");
        _feed.OnFolderChange(Folder("gone.md", FolderEntryChangeKind.Deleted));
        _time.Advance(TimeSpan.FromSeconds(1));

        await _feed.Rows.Single(r => r.Name == "a.md").OpenCommand.ExecuteAsync(null);
        await _feed.Rows.Single(r => r.Name == "gone.md").OpenCommand.ExecuteAsync(null);

        Assert.Equal([P("a.md")], _host.UserOpens);
        Assert.Equal("gone.md was deleted, so it cannot be opened.", _feed.StatusText);
    }

    // ---- follow mode ----------------------------------------------------------------------------------------------------

    [Fact]
    public void Follow_is_off_by_default_and_does_nothing_while_off()
    {
        DocumentTabViewModel tab = _host.AddTab(P("a.md"), thisWindow: true);
        Assert.False(_feed.Follow.IsOn);

        _feed.OnWatchedFileChange(TabWrite(P("a.md")));
        Write("b.md");
        _time.Advance(TimeSpan.FromSeconds(10));

        Assert.Empty(_host.FollowSelections);
        Assert.Empty(_host.FollowOpens);
        Assert.NotSame(tab, _host.ActiveTab);
    }

    [Fact]
    public void Follow_switches_to_an_open_tab_announces_it_and_asks_for_the_first_change_mark()
    {
        DocumentTabViewModel tab = _host.AddTab(P("a.md"), thisWindow: true);
        var switches = new List<FollowSwitchedEventArgs>();
        var announced = new List<string>();
        _feed.Follow.Switched += (_, e) => switches.Add(e);
        _feed.Follow.Announced += (_, text) => announced.Add(text);
        _feed.Follow.IsOn = true;

        _feed.OnWatchedFileChange(TabWrite(P("a.md")));

        Assert.Same(tab, Assert.Single(_host.FollowSelections));
        FollowSwitchedEventArgs e = Assert.Single(switches);
        Assert.Same(tab, e.Tab);
        Assert.False(e.OpenedNewTab);
        Assert.True(e.GoToFirstChangeMark);
        Assert.Equal(["Following: switched to a.md"], announced);
        Assert.Equal("Following: switched to a.md", _feed.Follow.Announcement);
    }

    [Fact]
    public void Follow_switches_at_most_once_per_2_seconds_and_then_to_the_newest_file()
    {
        DocumentTabViewModel a = _host.AddTab(P("a.md"), thisWindow: true);
        DocumentTabViewModel b = _host.AddTab(P("b.md"), thisWindow: true);
        DocumentTabViewModel c = _host.AddTab(P("c.md"), thisWindow: true);
        _feed.Follow.IsOn = true;

        _feed.OnWatchedFileChange(TabWrite(P("a.md")));
        _time.Advance(TimeSpan.FromMilliseconds(300));
        _feed.OnWatchedFileChange(TabWrite(P("b.md")));
        _time.Advance(TimeSpan.FromMilliseconds(300));
        _feed.OnWatchedFileChange(TabWrite(P("c.md")));
        Assert.Equal([a], _host.FollowSelections);
        Assert.Equal(P("c.md"), _feed.Follow.PendingPath);

        _time.Advance(TimeSpan.FromMilliseconds(1399)); // 1.999 s after the first switch
        Assert.Equal([a], _host.FollowSelections);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal([a, c], _host.FollowSelections); // b was superseded: one switch, to the newest
        Assert.False(_feed.Follow.HasPendingSwitch);
        Assert.DoesNotContain(b, _host.FollowSelections);
    }

    [Fact]
    public void Follow_waits_3_seconds_after_the_user_s_typing_scrolling_or_tab_switching()
    {
        DocumentTabViewModel a = _host.AddTab(P("a.md"), thisWindow: true);
        DocumentTabViewModel b = _host.AddTab(P("b.md"), thisWindow: true);
        _feed.Follow.IsOn = true;

        foreach (FollowUserActivity activity in Enum.GetValues<FollowUserActivity>())
        {
            _host.FollowSelections.Clear();
            _host.ActiveTab = a; // the user is on a
            _time.Advance(TimeSpan.FromSeconds(5));
            _feed.Follow.NoteUserActivity(activity);
            _time.Advance(TimeSpan.FromSeconds(1));
            _feed.OnWatchedFileChange(TabWrite(P("a.md")));
            _time.Advance(TimeSpan.FromSeconds(1));
            _feed.Follow.NoteUserActivity(activity); // still active: the hold starts again
            _time.Advance(TimeSpan.FromMilliseconds(2999));
            Assert.Empty(_host.FollowSelections);
            _feed.OnWatchedFileChange(TabWrite(P("b.md")));
            _time.Advance(TimeSpan.FromMilliseconds(1));
            Assert.Equal([b], _host.FollowSelections); // held back, then the newest file
        }

        Assert.DoesNotContain(a, _host.FollowSelections);
    }

    [Fact]
    public void Follow_opens_a_file_that_is_not_open_in_a_new_tab_and_switches_to_it()
    {
        var switches = new List<FollowSwitchedEventArgs>();
        _feed.Follow.Switched += (_, e) => switches.Add(e);
        _feed.Follow.IsOn = true;

        _feed.OnFolderChange(Folder("docs/new.md", FolderEntryChangeKind.Created));

        Assert.Equal([P("docs/new.md")], _host.FollowOpens);
        DocumentTabViewModel opened = _host.Open[P("docs/new.md")];
        Assert.Same(opened, Assert.Single(_host.FollowSelections));
        Assert.True(Assert.Single(switches).OpenedNewTab);
        Assert.False(switches[0].GoToFirstChangeMark); // just opened: no marks yet
        Assert.Equal("Following: opened new.md", _feed.Follow.Announcement);
    }

    [Fact]
    public void Follow_does_not_open_unknown_formats_nor_switch_to_another_window_s_tab()
    {
        DocumentTabViewModel elsewhere = _host.AddTab(P("other.md"), thisWindow: false);
        _feed.Follow.IsOn = true;

        _feed.OnFolderChange(Folder("image.png", FolderEntryChangeKind.Created));
        _time.Advance(TimeSpan.FromSeconds(3));
        _feed.OnWatchedFileChange(TabWrite(P("other.md")));
        _time.Advance(TimeSpan.FromSeconds(3));
        _host.Unopenable.Add(P("binary.txt"));
        _feed.OnFolderChange(Folder("binary.txt", FolderEntryChangeKind.Created));

        Assert.Equal([P("binary.txt")], _host.FollowOpens); // tried, quietly refused by the window
        Assert.Empty(_host.FollowSelections);
        Assert.NotSame(elsewhere, _host.ActiveTab);
        Assert.Equal(3, _feed.FileCount); // all listed in the feed all the same
    }

    /// <summary>Folio knows logs since ADR 0874 and images since ADR 0875, but they are still an agent's output: follow never opens one by itself.</summary>
    [Theory]
    [InlineData("run.log")]
    [InlineData("run.jsonl")]
    [InlineData("run.ndjson")]
    [InlineData("shot.png")]
    [InlineData("shot.JPG")]
    [InlineData("chart.svg")]
    public void Follow_does_not_open_logs_or_images(string name)
    {
        _feed.Follow.IsOn = true;

        _feed.OnFolderChange(Folder(name, FolderEntryChangeKind.Created));
        _time.Advance(TimeSpan.FromSeconds(3));

        Assert.Empty(_host.FollowOpens);
        Assert.Equal(1, _feed.FileCount); // listed in the feed all the same
    }

    [Fact]
    public void Follow_opens_a_notebook()
    {
        _feed.Follow.IsOn = true;

        _feed.OnFolderChange(Folder("study.ipynb", FolderEntryChangeKind.Created));
        _time.Advance(TimeSpan.FromSeconds(3));

        Assert.Equal([P("study.ipynb")], _host.FollowOpens);
    }

    [Fact]
    public async Task Turning_follow_off_drops_a_pending_switch_and_stops_one_in_flight()
    {
        DocumentTabViewModel a = _host.AddTab(P("a.md"), thisWindow: true);
        _feed.Follow.IsOn = true;
        _feed.Follow.NoteUserActivity(FollowUserActivity.Scrolling);
        _feed.OnWatchedFileChange(TabWrite(P("a.md")));
        Assert.True(_feed.Follow.HasPendingSwitch);

        _feed.Follow.IsOn = false;
        Assert.False(_feed.Follow.HasPendingSwitch);
        _time.Advance(TimeSpan.FromSeconds(10));
        Assert.Empty(_host.FollowSelections);

        // In flight: the file is loading when follow is turned off. It opens (nothing is lost) but nothing is switched to.
        _feed.Follow.IsOn = true;
        _host.OpenGate = new TaskCompletionSource();
        _feed.OnFolderChange(Folder("slow.md", FolderEntryChangeKind.Created));
        Assert.Equal([P("slow.md")], _host.FollowOpens);
        _feed.Follow.IsOn = false;
        _host.OpenGate.SetResult();
        await _feed.Follow.Idle;

        Assert.Empty(_host.FollowSelections);
        Assert.NotSame(a, _host.ActiveTab);
        Assert.Empty(_feed.Follow.Announcement);
    }

    [Fact]
    public async Task User_activity_while_a_followed_file_loads_holds_the_switch_until_the_guards_allow()
    {
        _feed.Follow.IsOn = true;
        _host.OpenGate = new TaskCompletionSource();
        _feed.OnFolderChange(Folder("slow.md", FolderEntryChangeKind.Created));
        _time.Advance(TimeSpan.FromMilliseconds(500));
        _feed.Follow.NoteUserActivity(FollowUserActivity.Typing);
        _host.OpenGate.SetResult();
        await _feed.Follow.Idle;

        Assert.Empty(_host.FollowSelections);
        Assert.Equal(P("slow.md"), _feed.Follow.PendingPath);
        _time.Advance(TimeSpan.FromSeconds(3));
        Assert.Same(_host.Open[P("slow.md")], Assert.Single(_host.FollowSelections));
    }

    [Fact]
    public void Deletions_do_not_trigger_follow()
    {
        _host.AddTab(P("a.md"), thisWindow: true);
        _feed.Follow.IsOn = true;

        _feed.OnFolderChange(Folder("a.md", FolderEntryChangeKind.Deleted));
        _time.Advance(TimeSpan.FromSeconds(5));

        Assert.Empty(_host.FollowSelections);
        Assert.Empty(_host.FollowOpens);
    }
}
