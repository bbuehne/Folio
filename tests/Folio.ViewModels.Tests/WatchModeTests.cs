using System.Text;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Session;
using Folio.Core.Text;
using Folio.Core.Watching;
using Folio.ViewModels.ExternalChanges;
using Folio.ViewModels.Session;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// The per-tab watch mode in the view models (ADR 0838): the tab owns the mode and its command, the change view model follows it
/// (watch disposed in Static, re-watched with the last hash when leaving it), the Static save check and autosave pause, the
/// "newer version on disk" flag, the default for new tabs from <c>watchMode.default</c> (and the old key), and the session.
/// Events are delivered directly (no reader thread); the clock is fake; files live in a temp folder.
/// </summary>
public sealed class WatchModeTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly FakeChangeSource _source = new();
    private readonly FakeTimeProvider _time = new();
    private readonly ExternalChangeService _service;

    public WatchModeTests()
    {
        _service = new ExternalChangeService(
            _source, _t.Dispatcher, _t.Dialogs, _t.App.CloseTabFromNoticeAsync, settings: null, NullLogger.Instance, _time, options: null, startReader: false);
        _t.App.AttachChangeMonitor(_service);
    }

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose()
    {
        _t.Dispose();
        _source.Dispose();
    }

    private static string Hash(string text) => ContentHash.Compute(Encoding.UTF8.GetBytes(text));

    private async Task<DocumentTabViewModel> OpenAsync(string name, string text)
    {
        string path = _t.Temp.Write(name, text);
        WindowViewModel window = _t.App.MostRecentWindow ?? _t.App.NewWindow();
        return (await window.OpenDocumentAsync(path, Ct)).Tab!;
    }

    /// <summary>Another program writes <paramref name="text"/>; the monitor reports it (as it would for a watched file).</summary>
    private Task ExternalWriteAsync(DocumentTabViewModel tab, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        File.WriteAllBytes(tab.FilePath!, bytes);
        var snapshot = new FileContentSnapshot(ContentHash.Compute(bytes), bytes.Length, File.GetLastWriteTimeUtc(tab.FilePath!), bytes);
        return _service.DeliverAsync(new FileChange(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Changed, tab.Document.Disk?.Sha256, snapshot));
    }

    /// <summary>Another program writes <paramref name="text"/> and nothing reports it (a Static tab watches nothing).</summary>
    private static void SilentWrite(DocumentTabViewModel tab, string text) => File.WriteAllBytes(tab.FilePath!, Encoding.UTF8.GetBytes(text));

    private static void Type(DocumentTabViewModel tab, string text) => tab.ApplyEdits([new TextEdit(1, 1, 1, 1, text)]);

    private static string OnDisk(DocumentTabViewModel tab) => File.ReadAllText(tab.FilePath!);

    // ---- the mode, its command and its words ----

    [Fact]
    public async Task A_new_tab_starts_Live_and_is_watched()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");

        Assert.Equal(WatchMode.Live, tab.WatchMode);
        Assert.True(tab.ExternalChange.IsWatching);
        Assert.False(tab.ExternalChange.WatchModeDiffersFromDefault);
        Assert.Equal(WatchMode.Live, tab.ExternalChange.Machine!.WatchMode);
    }

    [Fact]
    public async Task The_command_sets_the_mode_and_the_words_follow_it()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        var changed = new List<string?>();
        tab.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.True(tab.SetWatchModeCommand.CanExecute(WatchMode.Static));
        tab.SetWatchModeCommand.Execute(WatchMode.Static);

        Assert.Equal(WatchMode.Static, tab.WatchMode);
        Assert.Equal("Static: not watching for changes", tab.WatchModeDescription);
        Assert.Contains(nameof(DocumentTabViewModel.WatchMode), changed);
        Assert.Contains(nameof(DocumentTabViewModel.WatchModeDescription), changed);
        Assert.True(tab.ExternalChange.WatchModeDiffersFromDefault);

        tab.SetWatchModeCommand.Execute(WatchMode.Monitored);
        Assert.Equal("Monitored: shows when a newer version is on disk", tab.WatchModeDescription);
        Assert.Throws<ArgumentOutOfRangeException>(() => tab.WatchMode = (WatchMode)9);
        Assert.Equal(WatchMode.Monitored, tab.WatchMode);
    }

    // ---- switching ----

    [Fact]
    public async Task Static_disposes_the_watch_and_an_event_that_still_arrives_changes_nothing()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        FakeChangeSource.FakeWatch watch = Assert.Single(_source.Watches);

        tab.WatchMode = WatchMode.Static;

        Assert.True(watch.Disposed);
        Assert.Empty(_source.Active);
        Assert.False(tab.ExternalChange.IsWatching);
        Assert.Equal(WatchMode.Static, tab.ExternalChange.Machine!.WatchMode);

        await ExternalWriteAsync(tab, "two\n"); // queued before the dispose, delivered after
        Assert.Equal("one\n", tab.Document.Text);
        Assert.Null(tab.ExternalChange.Notice);
        Assert.False(tab.IsExternallyChanged);
    }

    [Fact]
    public async Task Leaving_Static_watches_again_with_the_last_hash_so_a_change_made_meanwhile_is_reported_and_handled_by_the_new_mode()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        tab.WatchMode = WatchMode.Static;
        SilentWrite(tab, "two\n");

        tab.WatchMode = WatchMode.Monitored;

        FakeChangeSource.FakeWatch again = Assert.Single(_source.Active);
        Assert.Equal(Hash("one\n"), again.KnownSha256); // the monitor compares with this at once
        Assert.True(tab.ExternalChange.IsWatching);

        await ExternalWriteAsync(tab, "two\n"); // what the monitor reports for that comparison
        Assert.Equal("one\n", tab.Document.Text);
        Assert.Equal(ExternalChangeKind.ChangedOnDisk, tab.ExternalChange.Kind);
        Assert.True(tab.ExternalChange.HasNewerVersionOnDisk);
    }

    [Fact]
    public async Task Static_to_Live_reloads_the_change_made_meanwhile()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        tab.WatchMode = WatchMode.Static;
        SilentWrite(tab, "two\n");

        tab.WatchMode = WatchMode.Live;
        Assert.Equal(Hash("one\n"), Assert.Single(_source.Active).KnownSha256);
        await ExternalWriteAsync(tab, "two\n");

        Assert.Equal("two\n", tab.Document.Text);
        Assert.Null(tab.ExternalChange.Notice);
    }

    [Fact]
    public async Task Live_to_Monitored_shows_later_changes_as_a_notice_and_does_not_reload()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        tab.WatchMode = WatchMode.Monitored;
        Assert.Single(_source.Active); // still watched

        await ExternalWriteAsync(tab, "two\n");

        Assert.Equal("one\n", tab.Document.Text);
        Assert.Equal(ExternalChangeKind.ChangedOnDisk, tab.ExternalChange.Kind);
        Assert.True(tab.IsExternallyChanged); // saving would ask
    }

    [Fact]
    public async Task Any_to_Static_keeps_an_open_notice_until_it_is_answered()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        tab.WatchMode = WatchMode.Monitored;
        await ExternalWriteAsync(tab, "two\n");
        ExternalChangeNotice notice = tab.ExternalChange.Notice!;

        tab.WatchMode = WatchMode.Static;

        Assert.Same(notice, tab.ExternalChange.Notice);
        Assert.False(tab.ExternalChange.HasNewerVersionOnDisk); // the dot is a Monitored tab's
        await tab.ExternalChange.ReloadCommand.ExecuteAsync(null);
        Assert.Equal("two\n", tab.Document.Text);
        Assert.Null(tab.ExternalChange.Notice);
    }

    [Fact]
    public async Task A_tab_moved_to_another_window_keeps_its_mode_and_stays_unwatched_in_Static()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        tab.WatchMode = WatchMode.Static;
        WindowViewModel other = _t.App.NewWindow();

        _t.App.MoveTabToWindow(tab, other, 0);

        Assert.Equal(WatchMode.Static, tab.WatchMode);
        Assert.Empty(_source.Active);
        Assert.False(tab.ExternalChange.IsWatching);
    }

    // ---- the "newer version on disk" flag (q48) ----

    [Fact]
    public async Task A_Monitored_tab_with_a_newer_version_shows_the_dot_instead_of_the_info_glyph_and_other_modes_keep_the_glyph()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        tab.WatchMode = WatchMode.Monitored;
        var raised = 0;
        tab.ExternalChange.PropertyChanged += (_, e) => raised += e.PropertyName == nameof(ExternalChangeViewModel.ShowsChangedOnDiskMarker) ? 1 : 0;
        Assert.False(tab.ExternalChange.ShowsChangedOnDiskMarker);

        await ExternalWriteAsync(tab, "two\n");
        Assert.True(tab.ExternalChange.IsMarked);
        Assert.True(tab.ExternalChange.HasNewerVersionOnDisk);
        Assert.False(tab.ExternalChange.ShowsChangedOnDiskMarker); // the dot says it (owner, 2026-12-18)

        // The same notice in Static: no dot, so the glyph comes back (and is raised for the binding).
        raised = 0;
        tab.WatchMode = WatchMode.Static;
        Assert.True(tab.ExternalChange.ShowsChangedOnDiskMarker);
        Assert.True(raised > 0);

        await tab.ExternalChange.ReloadCommand.ExecuteAsync(null);
        Assert.False(tab.ExternalChange.ShowsChangedOnDiskMarker);
    }

    [Fact]
    public async Task A_Live_tab_with_unsaved_text_and_a_change_on_disk_keeps_the_info_glyph()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");

        await ExternalWriteAsync(tab, "two\n");

        Assert.Equal(ExternalChangeKind.Diverged, tab.ExternalChange.Kind);
        Assert.False(tab.ExternalChange.HasNewerVersionOnDisk);
        Assert.True(tab.ExternalChange.ShowsChangedOnDiskMarker);
    }

    [Fact]
    public async Task The_newer_version_flag_is_raised_by_a_change_in_Monitored_and_cleared_by_Reload_Keep_mine_or_the_file_returning()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        tab.WatchMode = WatchMode.Monitored;
        var raised = 0;
        tab.ExternalChange.PropertyChanged += (_, e) => raised += e.PropertyName == nameof(ExternalChangeViewModel.HasNewerVersionOnDisk) ? 1 : 0;
        Assert.False(tab.ExternalChange.HasNewerVersionOnDisk);

        await ExternalWriteAsync(tab, "two\n");
        Assert.True(tab.ExternalChange.HasNewerVersionOnDisk);
        Assert.True(raised > 0);
        await tab.ExternalChange.ReloadCommand.ExecuteAsync(null);
        Assert.False(tab.ExternalChange.HasNewerVersionOnDisk);

        await ExternalWriteAsync(tab, "three\n");
        Assert.True(tab.ExternalChange.HasNewerVersionOnDisk);
        tab.ExternalChange.KeepMineCommand.Execute(null);
        Assert.False(tab.ExternalChange.HasNewerVersionOnDisk);
        Assert.True(tab.ExternalChange.ShowsDiffersFromDisk);

        await tab.ExternalChange.ReloadCommand.ExecuteAsync(null); // no notice: nothing to do
        DocumentTabViewModel b = await OpenAsync("b.md", "same\n");
        b.WatchMode = WatchMode.Monitored;
        await ExternalWriteAsync(b, "other\n");
        Assert.True(b.ExternalChange.HasNewerVersionOnDisk);
        await ExternalWriteAsync(b, "same\n"); // back to what the tab shows
        Assert.False(b.ExternalChange.HasNewerVersionOnDisk);
        Assert.Null(b.ExternalChange.Notice);
    }

    [Fact]
    public async Task The_newer_version_flag_is_never_raised_in_Live()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");
        await ExternalWriteAsync(tab, "two\n");

        Assert.Equal(ExternalChangeKind.Diverged, tab.ExternalChange.Kind);
        Assert.False(tab.ExternalChange.HasNewerVersionOnDisk);
    }

    // ---- the Static save check ----

    [Fact]
    public async Task Save_in_Static_over_an_unchanged_file_writes_without_asking()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        tab.WatchMode = WatchMode.Static;
        Type(tab, "mine ");

        Assert.True(await tab.SaveAsync(Ct));

        Assert.Empty(_t.Dialogs.Confirms);
        Assert.Equal("mine one\n", OnDisk(tab));
        Assert.False(tab.IsDirty);
        Assert.Contains(_source.SelfSaves, s => s.Sha256 == Hash("mine one\n")); // still announced to the monitor
    }

    [Fact]
    public async Task Save_in_Static_over_a_file_changed_on_disk_asks_and_declining_writes_nothing()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        tab.WatchMode = WatchMode.Static;
        Type(tab, "mine ");
        SilentWrite(tab, "theirs\n");
        _t.Dialogs.ConfirmAnswers.Enqueue(false);

        Assert.False(await tab.SaveAsync(Ct));

        ConfirmRequest asked = Assert.Single(_t.Dialogs.Confirms);
        Assert.Equal("File changed on disk", asked.Title); // the existing overwrite prompt (ADR 0343)
        Assert.Equal("theirs\n", OnDisk(tab));
        Assert.True(tab.IsDirty);
        Assert.True(tab.IsExternallyChanged); // the tab now knows: autosave stays paused, the next save asks too
        Assert.True(tab.ExternalChange.IsDiverged);
        Assert.Equal(AutosaveBlock.ExternalChange, tab.AutosaveBlock);

        _t.Dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await tab.SaveAsync(Ct));
        Assert.Equal(2, _t.Dialogs.Confirms.Count);
        Assert.Equal("mine one\n", OnDisk(tab));
        Assert.False(tab.IsExternallyChanged);
        Assert.False(tab.ExternalChange.IsDiverged);

        Type(tab, "again ");
        Assert.True(await tab.SaveAsync(Ct)); // in sync with what it wrote: no question
        Assert.Equal(2, _t.Dialogs.Confirms.Count);
    }

    [Fact]
    public async Task Save_in_Static_over_a_deleted_file_asks_before_recreating_it()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        tab.WatchMode = WatchMode.Static;
        Type(tab, "mine ");
        File.Delete(tab.FilePath!);
        _t.Dialogs.ConfirmAnswers.Enqueue(false);

        Assert.False(await tab.SaveAsync(Ct));

        Assert.Single(_t.Dialogs.Confirms);
        Assert.False(File.Exists(tab.FilePath!));
    }

    [Fact]
    public async Task Save_in_Static_when_the_file_cannot_be_read_asks()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        tab.WatchMode = WatchMode.Static;
        tab.DiskHashReader = (_, _) => throw new IOException("locked");
        Type(tab, "mine ");
        _t.Dialogs.ConfirmAnswers.Enqueue(false);

        Assert.False(await tab.SaveAsync(Ct));

        Assert.Single(_t.Dialogs.Confirms);
        Assert.Equal("one\n", OnDisk(tab));
    }

    [Theory]
    [InlineData(WatchMode.Live)]
    [InlineData(WatchMode.Monitored)]
    [InlineData(WatchMode.Static)]
    public async Task Save_reads_the_file_once_first_in_every_mode(WatchMode mode)
    {
        // Until folio-yzu.1 only Static looked at the file and Live relied on the watch, which reports late or never (ADR 0853).
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        tab.WatchMode = mode;
        int reads = 0;
        tab.DiskHashReader = (_, _) => { reads++; return Task.FromResult(Hash("one\n")); };
        Type(tab, "mine ");

        Assert.True(await tab.SaveAsync(Ct));

        Assert.Equal(1, reads);
        Assert.Empty(_t.Dialogs.Confirms);
    }

    [Fact]
    public async Task Autosave_in_Static_never_overwrites_a_changed_file_and_pauses_with_the_existing_notice()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        tab.WatchMode = WatchMode.Static;
        Type(tab, "mine ");
        SilentWrite(tab, "theirs\n");

        Assert.Equal(SaveOutcome.Skipped, await tab.AutosaveAsync(Ct));

        Assert.Equal("theirs\n", OnDisk(tab));
        Assert.Empty(_t.Dialogs.Confirms); // autosave never asks
        Assert.Equal(AutosaveBlock.ExternalChange, tab.AutosaveBlock);
        Assert.True(tab.IsDirty);

        Assert.Equal(SaveOutcome.Skipped, await tab.AutosaveAsync(Ct)); // stays paused until the user resolves it
        Assert.Equal("theirs\n", OnDisk(tab));
    }

    [Fact]
    public async Task Autosave_in_Static_over_an_unchanged_file_saves()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        tab.WatchMode = WatchMode.Static;
        Type(tab, "mine ");

        Assert.Equal(SaveOutcome.Saved, await tab.AutosaveAsync(Ct));

        Assert.Equal("mine one\n", OnDisk(tab));
        Assert.Equal(AutosaveBlock.None, tab.AutosaveBlock);
    }

    // ---- the default for new tabs ----

    [Fact]
    public async Task The_setting_is_the_mode_of_new_tabs_only_and_open_tabs_keep_theirs()
    {
        using var settings = new SettingsHarness();
        settings.Store.Update(s => s with { WatchModeDefault = WatchMode.Monitored });
        using var t = new TestApp();
        using var source = new FakeChangeSource();
        var service = new ExternalChangeService(source, t.Dispatcher, t.Dialogs, t.App.CloseTabFromNoticeAsync, settings.Store, null, _time, null, startReader: false);
        t.App.AttachChangeMonitor(service);
        WindowViewModel window = t.App.NewWindow();

        DocumentTabViewModel first = (await window.OpenDocumentAsync(t.Temp.Write("a.md", "a\n"), Ct)).Tab!;
        Assert.Equal(WatchMode.Monitored, first.WatchMode);
        Assert.False(first.ExternalChange.WatchModeDiffersFromDefault);

        settings.Store.Update(s => s with { WatchModeDefault = WatchMode.Static });
        Assert.Equal(WatchMode.Static, service.DefaultWatchMode);
        Assert.Equal(WatchMode.Monitored, first.WatchMode); // unchanged
        Assert.True(first.ExternalChange.WatchModeDiffersFromDefault);
        Assert.True(first.ExternalChange.IsWatching);

        DocumentTabViewModel second = (await window.OpenDocumentAsync(t.Temp.Write("b.md", "b\n"), Ct)).Tab!;
        Assert.Equal(WatchMode.Static, second.WatchMode);
        Assert.False(second.ExternalChange.IsWatching);
        Assert.Single(source.Active); // only the Monitored tab is watched
    }

    [Theory]
    [InlineData("""{ "autoReloadWhenClean": false }""", false, WatchMode.Live)] // no longer read (0.9.13): only the start-up migration converts it
    [InlineData("""{ "autoReloadWhenClean": false }""", true, WatchMode.Monitored)]
    [InlineData("""{ "autoReloadWhenClean": true }""", true, WatchMode.Live)]
    [InlineData("""{ "hotExit": true }""", true, WatchMode.Live)]
    [InlineData("""{ "watchMode": { "default": "monitored" } }""", false, WatchMode.Monitored)]
    public async Task A_settings_file_from_before_the_watch_modes_gets_its_default_for_new_tabs_through_the_start_up_migration(
        string json, bool migrate, WatchMode expected)
    {
        using var settings = new SettingsHarness(json);
        if (migrate)
        {
            Assert.True(settings.Store.MigrateLegacyWatchMode().Success);
        }

        using var t = new TestApp();
        using var source = new FakeChangeSource();
        var service = new ExternalChangeService(source, t.Dispatcher, t.Dialogs, t.App.CloseTabFromNoticeAsync, settings.Store, null, _time, null, startReader: false);
        t.App.AttachChangeMonitor(service);

        DocumentTabViewModel tab = (await t.App.NewWindow().OpenDocumentAsync(t.Temp.Write("a.md", "a\n"), Ct)).Tab!;

        Assert.Equal(expected, tab.WatchMode);
    }

    // ---- the session (q50) ----

    [Fact]
    public async Task The_mode_is_saved_with_the_session_and_restored_and_an_older_session_gets_the_default()
    {
        WindowViewModel window = _t.App.NewWindow();
        DocumentTabViewModel stat = (await window.OpenDocumentAsync(_t.Temp.Write("s.md", "s\n"), Ct)).Tab!;
        DocumentTabViewModel mon = (await window.OpenDocumentAsync(_t.Temp.Write("m.md", "m\n"), Ct)).Tab!;
        DocumentTabViewModel live = (await window.OpenDocumentAsync(_t.Temp.Write("l.md", "l\n"), Ct)).Tab!;
        stat.WatchMode = WatchMode.Static;
        mon.WatchMode = WatchMode.Monitored;
        var persistence = new FakePersistence();
        SessionSnapshot snapshot;
        using (var coordinator = new SessionCoordinator(_t.App, persistence, _t.Dispatcher))
        {
            snapshot = coordinator.BuildSnapshot();
            coordinator.Start();
            int before = persistence.Updates.Count;
            live.WatchMode = WatchMode.Monitored; // a mode change is a session change
            Assert.True(persistence.Updates.Count > before);
            live.WatchMode = WatchMode.Live;
        }

        Assert.Equal([WatchMode.Static, WatchMode.Monitored, WatchMode.Live], snapshot.Windows[0].Tabs.Select(x => x.WatchMode));

        // Write it with the real store, drop the mode of the last tab as an older Folio would, and restore into a new app whose
        // default for new tabs is Monitored.
        using var t2 = new TestApp();
        Folio.Core.Paths.AppPaths paths = SessionCoordinatorTests.PathsOf(t2);
        TabSnapshot[] tabs = [.. snapshot.Windows[0].Tabs];
        tabs[2] = tabs[2] with { WatchMode = null };
        using (var writer = new SessionStore(paths))
        {
            await writer.ExitAsync(new SessionSnapshot([new WindowSnapshot(null, tabs, 0)]), Ct);
        }

        using var settings = new SettingsHarness();
        settings.Store.Update(s => s with { WatchModeDefault = WatchMode.Monitored });
        using var source = new FakeChangeSource();
        t2.App.AttachChangeMonitor(new ExternalChangeService(source, t2.Dispatcher, t2.Dialogs, t2.App.CloseTabFromNoticeAsync, settings.Store, null, _time, null, startReader: false));
        using var reader = new SessionStore(paths);
        SessionRestoreResult result = await reader.RestoreAsync(Ct);
        using var session = new SessionCoordinator(t2.App, new FakePersistence(), t2.Dispatcher);
        await session.RestoreAsync(result, [new PlacementRect(0, 0, 1920, 1040)], Ct);

        WindowViewModel restored = Assert.Single(t2.App.Windows);
        Assert.Equal(["s.md", "m.md", "l.md"], restored.Tabs.Select(x => x.Title));
        Assert.Equal([WatchMode.Static, WatchMode.Monitored, WatchMode.Monitored], restored.Tabs.Select(x => x.WatchMode));
        Assert.False(restored.Tabs[0].ExternalChange.IsWatching); // restored Static: never watched
        Assert.Equal(2, source.Active.Count());
    }

    // ---- observers ----

    [Fact]
    public async Task The_service_reports_a_tab_s_mode_change()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        var reported = new List<DocumentTabViewModel>();
        _service.WatchModeChanged += (_, t) => reported.Add(t);

        tab.WatchMode = WatchMode.Static;
        tab.WatchMode = WatchMode.Static; // no change, no report

        Assert.Equal([tab], reported);
    }

    [Fact]
    public async Task Watched_file_changes_are_not_reported_for_a_Static_tab()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        var reported = new List<FileChange>();
        _service.WatchedFileChanged += (_, c) => reported.Add(c);

        tab.WatchMode = WatchMode.Static;
        await ExternalWriteAsync(tab, "two\n");
        Assert.Empty(reported);

        tab.WatchMode = WatchMode.Monitored;
        await ExternalWriteAsync(tab, "three\n");
        Assert.Single(reported);
    }

    [Fact]
    public async Task An_untracked_tab_can_be_set_and_keeps_its_mode_when_it_is_tracked()
    {
        string path = _t.Temp.Write("a.md", "one\n");
        TextDocument loaded = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;
        var tab = new DocumentTabViewModel(loaded, _t.Dialogs) { WatchMode = WatchMode.Static };

        _t.App.NewWindow().AddTab(tab, 0);

        Assert.Equal(WatchMode.Static, tab.WatchMode);
        Assert.Empty(_source.Active);
        Assert.False(tab.ExternalChange.IsWatching);
    }
}
