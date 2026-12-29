using System.Text;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.History;
using Folio.Core.Paths;
using Folio.Core.Text;
using Folio.Core.Watching;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.ExternalChanges;
using Folio.ViewModels.Focus;
using Folio.ViewModels.Session;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using TextEdit = Folio.Core.Documents.TextEdit;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;
using RenderReport = Folio.Core.Ipc.RenderReport;

namespace Folio.ViewModels.Tests;

/// <summary>
/// Hold updates (folio-d64.4, ADR 0872): a Live tab keeps the text it shows while the file changes. Above all a hold never weakens a
/// save: it asks, autosave waits, and a tab with unsaved text is told at once, exactly as without a hold. Events are delivered
/// directly (no reader thread), the clock is fake, files and history live in a temp folder.
/// </summary>
public sealed class HoldUpdatesTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly FakeChangeSource _source = new();
    private readonly FakeTimeProvider _time = new();
    private readonly ExternalChangeService _service;
    private readonly HistoryStore _history;
    private readonly HistoryRecorder _recorder;
    private readonly Dictionary<string, string> _lastSeen = new(StringComparer.OrdinalIgnoreCase);

    public HoldUpdatesTests()
    {
        _service = new ExternalChangeService(
            _source, _t.Dispatcher, _t.Dialogs, _t.App.CloseTabFromNoticeAsync, settings: null, NullLogger.Instance, _time, options: null, startReader: false);
        _t.App.AttachChangeMonitor(_service);
        _t.App.AttachKeptVersions(new KeptVersionStore(_t.Temp.File("kept")));
        _history = HistoryStore.For(AppPaths.Resolve(_t.Temp.File("history-data"), _ => null, _ => throw new InvalidOperationException("no real folders in tests")), clock: _time);
        _recorder = new HistoryRecorder(_history, clock: _time);
        _t.App.AttachHistory(_recorder);
    }

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose()
    {
        _recorder.ShutdownAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
        _t.Dispose();
        _source.Dispose();
    }

    private static string Hash(string text) => ContentHash.Compute(Encoding.UTF8.GetBytes(text));

    private async Task<DocumentTabViewModel> OpenAsync(string name, string text, bool hold = true)
    {
        string path = _t.Temp.Write(name, text);
        WindowViewModel window = _t.App.MostRecentWindow ?? _t.App.NewWindow();
        DocumentTabViewModel tab = (await window.OpenDocumentAsync(path, Ct)).Tab!;
        tab.SetHold(hold);
        Assert.Equal(hold, tab.IsOnHold);
        return tab;
    }

    /// <summary>Another program writes; the monitor reports it. The clock then passes the reload rate limit.</summary>
    private async Task WriteAsync(DocumentTabViewModel tab, string text, FileChangeKind kind = FileChangeKind.Changed)
    {
        string path = tab.FilePath!;
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        File.WriteAllBytes(path, bytes);
        string sha = ContentHash.Compute(bytes);
        string? previous = _lastSeen.TryGetValue(path, out string? seen) ? seen : tab.Document.Disk?.Sha256;
        _lastSeen[path] = sha;
        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), path, kind, previous, new FileContentSnapshot(sha, bytes.Length, File.GetLastWriteTimeUtc(path), bytes)));
        _time.Advance(TimeSpan.FromSeconds(10));
    }

    private async Task DeleteAsync(DocumentTabViewModel tab, string? renamedTo = null)
    {
        File.Delete(tab.FilePath!);
        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Deleted, null, null, renamedTo));
        _time.Advance(TimeSpan.FromSeconds(10)); // past the grace period
    }

    private static void Type(DocumentTabViewModel tab, string text) => tab.ApplyEdits([new TextEdit(1, 1, 1, 1, text)]);

    private static string OnDisk(DocumentTabViewModel tab) => File.ReadAllText(tab.FilePath!);

    // ---- the hold itself ----

    [Fact]
    public async Task The_text_stays_while_the_file_changes_and_ending_the_hold_shows_the_newest_version_as_an_outside_change()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await WriteAsync(tab, "two\n");
        await WriteAsync(tab, "three\n");
        Assert.Equal("one\n", tab.Document.Text);
        Assert.True(tab.ExternalChange.HasNewerVersionOnDisk);
        Assert.Equal(WatchMode.Live, tab.WatchMode); // the mode itself is untouched

        var causes = new List<DocumentChangeCause>();
        tab.DocumentChanged += (_, e) => causes.Add(e.Cause);
        tab.ExternalChange.ResumeCommand.Execute(null);

        Assert.False(tab.IsOnHold);
        Assert.Equal("three\n", tab.Document.Text);
        Assert.Equal([DocumentChangeCause.ExternalReload], causes); // one reload, with the usual change marks
        Assert.False(tab.ExternalChange.ShowsBar);
        await WriteAsync(tab, "four\n"); // Live again
        Assert.Equal("four\n", tab.Document.Text);
    }

    [Fact]
    public async Task Reload_in_the_bar_shows_the_newest_version_and_the_hold_goes_on()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await WriteAsync(tab, "two\n");
        await tab.ExternalChange.ReloadCommand.ExecuteAsync(null);
        Assert.Equal("two\n", tab.Document.Text);
        Assert.True(tab.IsOnHold);
        Assert.Equal("Updates are on hold. No newer version of \"a.md\" is waiting.", tab.ExternalChange.Message);
        await WriteAsync(tab, "three\n");
        Assert.Equal("two\n", tab.Document.Text);
    }

    [Fact]
    public async Task Only_a_Live_tab_with_a_file_can_be_put_on_hold()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n", hold: false);
        foreach (WatchMode mode in new[] { WatchMode.Monitored, WatchMode.Static })
        {
            tab.WatchMode = mode;
            Assert.False(tab.CanHoldUpdates);
            tab.SetHold(true);
            Assert.False(tab.IsOnHold);
        }

        DocumentTabViewModel untitled = _t.App.MostRecentWindow!.NewDocument();
        untitled.SetHold(true);
        Assert.False(untitled.IsOnHold);
    }

    [Theory]
    [InlineData(WatchMode.Monitored, "one\n")]
    [InlineData(WatchMode.Static, "one\n")]
    [InlineData(WatchMode.Live, "two\n")]
    public async Task Choosing_a_watch_mode_ends_the_hold_and_only_Live_loads(WatchMode mode, string shown)
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await WriteAsync(tab, "two\n");
        int reloads = 0;
        tab.DocumentChanged += (_, _) => reloads++;

        tab.SetWatchModeCommand.Execute(mode);

        Assert.False(tab.IsOnHold);
        Assert.Equal(mode, tab.WatchMode);
        Assert.Equal(mode, tab.ExternalChange.Machine!.WatchMode);
        Assert.Equal(shown, tab.Document.Text);
        Assert.Equal(mode == WatchMode.Live ? 1 : 0, reloads); // Monitored and Static never load on the way
        Assert.Equal(mode != WatchMode.Static, tab.ExternalChange.IsWatching);
    }

    [Fact]
    public async Task The_command_toggles_the_active_tab_and_is_off_where_there_is_nothing_to_hold()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n", hold: false);
        Assert.True(_t.App.Commands.TryGet(CommandIds.ViewHoldUpdates, out FolioCommand? command));
        Assert.Equal("Hold Updates", command!.DisplayName);
        Assert.Null(command.DefaultGesture);
        Assert.True(command.IsEnabled);
        int refreshed = 0;
        command.CanExecuteChanged += (_, _) => refreshed++;
        await _t.App.Commands.ExecuteAsync(CommandIds.ViewHoldUpdates, cancellationToken: Ct);
        Assert.True(tab.IsOnHold);
        await _t.App.Commands.ExecuteAsync(CommandIds.ViewHoldUpdates, cancellationToken: Ct);
        Assert.False(tab.IsOnHold);
        tab.WatchMode = WatchMode.Monitored;
        Assert.False(command.IsEnabled);
        Assert.True(refreshed > 0); // the menu item is told
    }

    [Fact]
    public async Task The_words_of_the_status_bar_say_it()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Assert.Equal("On hold", tab.WatchModeLabel);
        Assert.Equal("Watch mode: Live, on hold", tab.WatchModeAccessibleName);
        Assert.Equal("Live, on hold: newer versions wait until you choose Resume updates", tab.WatchModeDescription);
        tab.SetHold(false);
        Assert.Equal("Live", tab.WatchModeLabel);
    }

    [Fact]
    public async Task A_hold_moves_with_the_tab_to_another_window_and_is_not_saved_with_the_session()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await WriteAsync(tab, "two\n");
        WindowViewModel other = _t.App.NewWindow();
        _t.App.MoveTabToWindow(tab, other, 0);
        Assert.True(tab.IsOnHold);
        await WriteAsync(tab, "three\n");
        Assert.Equal("one\n", tab.Document.Text);

        using var coordinator = new SessionCoordinator(_t.App, new FakePersistence(), _t.Dispatcher);
        Assert.Contains(coordinator.BuildSnapshot().Windows.SelectMany(w => w.Tabs), s => s.WatchMode == WatchMode.Live);
        Assert.DoesNotContain(coordinator.BuildSnapshot().Windows.SelectMany(w => w.Tabs), s => s.WatchMode == WatchMode.Monitored);
    }

    // ---- the count and what is said ----

    [Fact]
    public async Task The_bar_is_there_from_the_start_and_counts_at_least_what_was_seen()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Assert.True(tab.ExternalChange.ShowsBar);
        Assert.Equal("Updates are on hold. No newer version of \"a.md\" is waiting.", tab.ExternalChange.Message);
        Assert.True(FocusRegions.LayoutOf(_t.App.MostRecentWindow!, pageLive: false, page: null).ChangeBanner); // F6 reaches it

        await WriteAsync(tab, "two\n");
        Assert.Equal("Updates are on hold. \"a.md\" changed on disk at least once.", tab.ExternalChange.Message);
        await WriteAsync(tab, "three\n");
        await WriteAsync(tab, "three\n"); // the same content is no new version
        Assert.Equal("Updates are on hold. \"a.md\" changed on disk at least 2 times.", tab.ExternalChange.Message);

        await WriteAsync(tab, "one\n"); // back to what is shown
        Assert.Equal("Updates are on hold. No newer version of \"a.md\" is waiting.", tab.ExternalChange.Message);
    }

    [Fact]
    public async Task Waiting_changes_are_announced_once_and_not_for_each_write()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n", hold: false);
        int said = 0;
        tab.ExternalChange.AnnouncementDue += (_, _) => said++;
        tab.SetHold(true);
        Assert.Equal(1, said); // the hold itself
        for (int i = 0; i < 20; i++)
        {
            await WriteAsync(tab, $"v{i}\n");
        }

        Assert.Equal(2, said); // the first waiting change
        Type(tab, "mine ");
        Assert.Equal(ExternalChangeKind.Diverged, tab.ExternalChange.Kind);
        Assert.Equal(3, said); // now there is a conflict: that is news
        await DeleteAsync(tab);
        Assert.Equal(4, said);
    }

    [Fact]
    public async Task Without_a_hold_each_notice_is_announced_as_before()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n", hold: false);
        tab.WatchMode = WatchMode.Monitored;
        int said = 0;
        tab.ExternalChange.AnnouncementDue += (_, _) => said++;
        await WriteAsync(tab, "two\n");
        await WriteAsync(tab, "three\n");
        Assert.Equal(2, said);
        Assert.Equal("\"a.md\" changed on disk.", tab.ExternalChange.Message); // and no count
    }

    // ---- unsaved text, saving, autosave ----

    [Fact]
    public async Task Unsaved_text_is_told_at_once_and_a_save_asks_and_declining_writes_nothing()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");
        await WriteAsync(tab, "theirs\n");

        Assert.Equal(ExternalChangeKind.Diverged, tab.ExternalChange.Kind);
        Assert.Equal("Updates are on hold. \"a.md\" changed on disk at least once, and you have changes that are not saved.", tab.ExternalChange.Message);
        Assert.True(tab.IsExternallyChanged);
        _t.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await tab.SaveAsync(Ct));
        Assert.Equal("File changed on disk", Assert.Single(_t.Dialogs.Confirms).Title);
        Assert.Equal("theirs\n", OnDisk(tab));
        Assert.Equal("mine one\n", tab.Document.Text);

        _t.Dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await tab.SaveAsync(Ct));
        Assert.Equal("mine one\n", OnDisk(tab));
        Assert.True(tab.IsOnHold);
        Assert.Equal("Updates are on hold. No newer version of \"a.md\" is waiting.", tab.ExternalChange.Message);
    }

    [Fact]
    public async Task Typing_after_a_version_began_to_wait_makes_the_save_ask_and_autosave_wait()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await WriteAsync(tab, "theirs\n"); // the tab is clean and keeps the old text
        Type(tab, "mine ");

        Assert.Equal(ExternalChangeKind.Diverged, tab.ExternalChange.Kind);
        Assert.Equal(SaveOutcome.Skipped, await tab.AutosaveAsync(Ct));
        Assert.Equal(AutosaveBlock.ExternalChange, tab.AutosaveBlock);
        Assert.Equal("theirs\n", OnDisk(tab));
        _t.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await tab.SaveAsync(Ct));
        Assert.Equal("theirs\n", OnDisk(tab));
    }

    [Fact]
    public async Task A_clean_tab_that_shows_an_older_version_asks_before_a_save_overwrites_the_newer_one()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await WriteAsync(tab, "theirs\n");
        _t.Dialogs.ConfirmAnswers.Enqueue(false);
        await tab.SaveAsync(Ct);
        Assert.Equal("theirs\n", OnDisk(tab));
        Assert.Equal("one\n", tab.Document.Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_change_no_event_has_reported_yet_stops_a_save_and_autosave(bool autosave)
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");
        File.WriteAllText(tab.FilePath!, "theirs\n");
        if (autosave)
        {
            Assert.Equal(SaveOutcome.Skipped, await tab.AutosaveAsync(Ct));
        }
        else
        {
            _t.Dialogs.ConfirmAnswers.Enqueue(false);
            Assert.False(await tab.SaveAsync(Ct));
            Assert.Single(_t.Dialogs.Confirms);
        }

        Assert.Equal("theirs\n", OnDisk(tab));
        Assert.True(tab.IsExternallyChanged);
    }

    [Fact]
    public async Task Ending_the_hold_with_unsaved_text_keeps_the_text_and_the_notice()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");
        await WriteAsync(tab, "theirs\n");
        tab.SetHold(false);
        _time.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal("mine one\n", tab.Document.Text);
        Assert.Equal(ExternalChangeKind.Diverged, tab.ExternalChange.Kind);
        Assert.Equal("\"a.md\" changed on disk, and you have changes that are not saved.", tab.ExternalChange.Message);
        _t.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await tab.SaveAsync(Ct));
        Assert.Equal("theirs\n", OnDisk(tab));
    }

    [Fact]
    public async Task Keep_mine_during_a_hold_still_makes_the_save_ask_and_ending_the_hold_loads_nothing()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");
        await WriteAsync(tab, "theirs\n");
        tab.ExternalChange.KeepMineCommand.Execute(null);
        Assert.Equal("Updates are on hold. Your text differs from \"a.md\" on disk.", tab.ExternalChange.Message);
        tab.SetHold(false);
        _time.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal("mine one\n", tab.Document.Text);
        _t.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await tab.SaveAsync(Ct));
        Assert.Equal("theirs\n", OnDisk(tab));
    }

    [Fact]
    public async Task Save_and_autosave_over_an_unchanged_file_work_as_usual()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "a ");
        Assert.True(await tab.SaveAsync(Ct));
        Type(tab, "b ");
        Assert.Equal(SaveOutcome.Saved, await tab.AutosaveAsync(Ct));
        Assert.Empty(_t.Dialogs.Confirms);
        Assert.Equal("b a one\n", OnDisk(tab));
        Assert.True(tab.IsOnHold);
    }

    // ---- deleted, renamed, replaced ----

    [Fact]
    public async Task A_deleted_file_is_told_on_hold_and_the_text_is_said_to_be_older()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await WriteAsync(tab, "two\n");
        await DeleteAsync(tab);
        Assert.Equal(ExternalChangeKind.Deleted, tab.ExternalChange.Kind);
        Assert.Equal("one\n", tab.Document.Text);
        Assert.EndsWith("The text here is older than the last version that was on disk; local history may have that version.", tab.ExternalChange.Message, StringComparison.Ordinal);

        tab.SetHold(false); // nothing to load; the notice stays
        Assert.Equal(ExternalChangeKind.Deleted, tab.ExternalChange.Kind);
        Assert.Equal("one\n", tab.Document.Text);
        _t.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await tab.SaveAsync(Ct));
        Assert.False(File.Exists(tab.FilePath!)); // a save does not bring it back unasked
    }

    [Fact]
    public async Task A_deleted_file_whose_text_is_shown_says_only_that()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await DeleteAsync(tab);
        Assert.DoesNotContain("older", tab.ExternalChange.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_replaced_file_waits_like_any_other_change()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await DeleteAsync(tab);
        await WriteAsync(tab, "replaced\n", FileChangeKind.Reappeared);
        Assert.Equal(ExternalChangeKind.ChangedOnDisk, tab.ExternalChange.Kind);
        Assert.Equal("one\n", tab.Document.Text);
        tab.SetHold(false);
        _time.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal("replaced\n", tab.Document.Text);
    }

    // ---- history, a growing log, Show What Changed, agents ----

    [Fact]
    public async Task Every_version_written_during_a_hold_is_kept_in_history_also_two_that_both_start_with_the_shown_text()
    {
        DocumentTabViewModel tab = await OpenAsync("run.log", "a\n");
        Assert.Null(tab.ExternalChange.AppendBase); // no version may be taken for a longer copy of the one before
        await WriteAsync(tab, "a\nb\n");
        await WriteAsync(tab, "a\nc\n"); // does not contain the version before it
        await WriteAsync(tab, "a\nc\nd\n");
        Assert.Equal("a\n", tab.Document.Text);

        await _recorder.WhenIdleAsync(Ct);
        HistoryListResult list = await _history.ListAsync(tab.FilePath!, Ct);
        Assert.Equal([Hash("a\n"), Hash("a\nb\n"), Hash("a\nc\n"), Hash("a\nc\nd\n")], list.Entries.Reverse().Select(e => e.Hash));

        tab.SetHold(false);
        Assert.Equal("a\nc\nd\n", tab.Document.Text);
        Assert.NotNull(tab.ExternalChange.AppendBase); // the log is followed cheaply again
    }

    /// <summary>The log view shows what the tab's text holds (ADR 0874), so a held text is a held view: no added line reaches it.</summary>
    [Theory]
    [InlineData("run.log")]
    [InlineData("run.jsonl")]
    public async Task A_followed_log_gets_no_new_lines_on_hold_and_all_of_them_at_once_after_it(string name)
    {
        DocumentTabViewModel tab = await OpenAsync(name, "a\n");
        Assert.Equal(Documents.ViewMode.Rendered, tab.ViewMode);
        Assert.True(tab.FollowEnd);
        var causes = new List<DocumentChangeCause>();
        tab.DocumentChanged += (_, e) => causes.Add(e.Cause);

        await WriteAsync(tab, "a\nb\n");
        await WriteAsync(tab, "a\nb\nc\n");
        Assert.Empty(causes);
        Assert.Equal("a\n", tab.Document.Text);

        tab.SetHold(false);
        Assert.Equal([DocumentChangeCause.ExternalReload], causes);
        Assert.Equal("a\nb\nc\n", tab.Document.Text);
        Assert.True(tab.FollowEnd);
    }

    [Fact]
    public async Task Show_What_Changed_compares_with_the_waiting_version_and_loads_nothing()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await WriteAsync(tab, "two\n");
        var page = new FakePage();
        tab.PageLink = page;
        await _t.App.Commands.ExecuteAsync(CommandIds.ViewShowWhatChanged, cancellationToken: Ct);
        Assert.Equal(["two\n"], page.Diffs);
        Assert.Equal("one\n", tab.Document.Text);
        Assert.Equal(string.Empty, tab.WhatChangedText);
    }

    [Fact]
    public async Task The_render_report_says_that_the_tab_shows_an_older_version()
    {
        DocumentTabViewModel tab = await OpenAsync("a.txt", "one\n");
        RenderReport before = await tab.RenderReportAsync(Ct);
        await WriteAsync(tab, "two\n");
        RenderReport report = await tab.RenderReportAsync(Ct);
        Assert.StartsWith(before.Note!, report.Note, StringComparison.Ordinal);
        Assert.Contains("updates on hold: the tab shows an older version than the file on disk", report.Note, StringComparison.Ordinal);
        tab.WatchMode = WatchMode.Monitored;
        report = await tab.RenderReportAsync(Ct);
        Assert.Contains("The tab shows an older version than the file on disk", report.Note, StringComparison.Ordinal);
        tab.WatchMode = WatchMode.Live;
        Assert.Equal(before.Note, (await tab.RenderReportAsync(Ct)).Note);
    }

    private sealed class FakePage : IEditorPageLink
    {
        public List<string> Diffs { get; } = [];

        public Task<bool> OpenDiffAsync(string diskText, string? diskLabel, CancellationToken cancellationToken)
        {
            Diffs.Add(diskText);
            return Task.FromResult(true);
        }

        public Task RunEditAsync(EditCommand command, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<HtmlExportAttempt> ExportHtmlAsync(ThemeMode? theme, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ReloadOutcome> ApplyReloadAsync(TextDocument reloaded, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PageEditOutcome> ReplaceThroughPageAsync(PageReplacement replacement, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RichCopyAttempt> CopyRichSelectionAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RenderReport> RenderReportAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
