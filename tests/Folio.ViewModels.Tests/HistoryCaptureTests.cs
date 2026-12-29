using System.Text;
using Folio.Core.Documents;
using Folio.Core.History;
using Folio.Core.Paths;
using Folio.Core.Text;
using Folio.Core.Watching;
using Folio.ViewModels.ExternalChanges;
using Folio.ViewModels.History;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// Local history capture from open tabs (folio-d64.1.2, ADR 0833): the version at open, every external change the monitor
/// reports, every save; the on/off setting live; a failing store never failing a save or a reload. A real store in a temp data
/// directory, behind a store wrapper that can hold, fail or throw.
/// </summary>
public sealed class HistoryCaptureTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly FakeChangeSource _source = new();
    private readonly FakeTimeProvider _time = new();
    private readonly SettingsHarness _settings = new();
    private readonly ExternalChangeService _service;
    private readonly HistoryStore _real;
    private readonly WrappedStore _store;
    private readonly HistoryRecorder _recorder;

    public HistoryCaptureTests()
    {
        _t.App.AttachSettings(_settings.Store, new FakeSettingsPresenter(), _time);
        _service = new ExternalChangeService(
            _source, _t.Dispatcher, _t.Dialogs, _t.App.CloseTabFromNoticeAsync, _settings.Store, NullLogger.Instance, _time, options: null, startReader: false);
        _t.App.AttachChangeMonitor(_service);
        AppPaths paths = AppPaths.Resolve(_t.Temp.File("history-data"), _ => null, _ => throw new InvalidOperationException("no real folders in tests"));
        _real = HistoryStore.For(paths, clock: _time);
        _store = new WrappedStore(_real);
        _recorder = new HistoryRecorder(_store, clock: _time);
        _t.App.AttachHistory(_recorder);
    }

    private static CancellationToken Ct => TestToken.Ct;

    private HistoryCapture Capture => _t.App.History!;

    public void Dispose()
    {
        _store.Release();
        _recorder.ShutdownAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
        _t.Dispose();
        _source.Dispose();
        _settings.Dispose();
    }

    private async Task<DocumentTabViewModel> OpenAsync(string path)
    {
        WindowViewModel window = _t.App.MostRecentWindow ?? _t.App.NewWindow();
        OpenDocumentResult result = await window.OpenDocumentAsync(path, Ct);
        return result.Tab!;
    }

    private Task<DocumentTabViewModel> OpenAsync(string name, string text) => OpenAsync(_t.Temp.Write(name, text));

    private static string Hash(string text) => ContentHash.Compute(Encoding.UTF8.GetBytes(text));

    /// <summary>
    /// Another program writes <paramref name="text"/>; the monitor reports it with the last hash it knew (the previous write's,
    /// or the tab's at open), as <see cref="FileChangeMonitor"/> does. Then the clock moves past the reload rate limit, so the
    /// tab's own reload runs as usual; without <paramref name="letReload"/> it does not, so the next write comes while this one waits.
    /// </summary>
    private async Task ExternalWriteAsync(DocumentTabViewModel tab, string text, bool letReload = true)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        File.WriteAllBytes(tab.FilePath!, bytes);
        string sha = ContentHash.Compute(bytes);
        var snapshot = new FileContentSnapshot(sha, bytes.Length, File.GetLastWriteTimeUtc(tab.FilePath!), bytes);
        string? previous = _lastSeen.TryGetValue(tab.FilePath!, out string? seen) ? seen : tab.Document.Disk?.Sha256;
        _lastSeen[tab.FilePath!] = sha;
        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Changed, previous, snapshot));
        if (letReload)
        {
            _time.Advance(TimeSpan.FromSeconds(10));
        }
    }

    private readonly Dictionary<string, string> _lastSeen = new(StringComparer.OrdinalIgnoreCase);

    private async Task<IReadOnlyList<HistoryEntry>> VersionsAsync(string path)
    {
        await _recorder.WhenIdleAsync(Ct);
        HistoryListResult list = await _real.ListAsync(path, Ct);
        Assert.True(list.Succeeded, list.Error);
        return [.. list.Entries.Reverse()]; // oldest first
    }

    private static void Type(DocumentTabViewModel tab, string text) => tab.ApplyEdits([new TextEdit(1, 1, 1, 1, text)]);

    // ---- opened -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Opening_a_file_records_one_opened_version_and_reopening_it_unchanged_adds_nothing()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        string path = tab.FilePath!;

        HistoryEntry opened = Assert.Single(await VersionsAsync(path));
        Assert.Equal(HistoryVersionKind.Opened, opened.Kind);
        Assert.Equal(Hash("one\n"), opened.Hash);

        Assert.True(await _t.App.MostRecentWindow!.CloseTabAsync(tab, Ct));
        Assert.Null(tab.History); // a closed tab no longer feeds history
        await OpenAsync(path);

        Assert.Single(await VersionsAsync(path));
        Assert.Equal(1, _recorder.Counts.AlreadyCurrent);
    }

    [Fact]
    public async Task Revert_records_the_bytes_it_read_as_an_opened_version()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        File.WriteAllText(tab.FilePath!, "changed while nobody watched\n"); // the monitor missed it (no event delivered)

        Assert.True(await tab.RevertAsync(Ct));

        IReadOnlyList<HistoryEntry> versions = await VersionsAsync(tab.FilePath!);
        Assert.Equal([HistoryVersionKind.Opened, HistoryVersionKind.Opened], versions.Select(v => v.Kind));
        Assert.Equal(Hash("changed while nobody watched\n"), versions[1].Hash);
    }

    // ---- a growing log (ADR 0846) -------------------------------------------------------------------------------------

    [Fact]
    public async Task Appends_within_the_interval_are_coalesced_and_the_newest_is_recorded_before_a_rotation()
    {
        DocumentTabViewModel tab = await OpenAsync("app.log", "l0\n");
        var text = new StringBuilder("l0\n");
        for (int i = 1; i <= 5; i++)
        {
            text.Append($"l{i}\n");
            await ExternalWriteAsync(tab, text.ToString()); // 10 s apart
            Assert.Equal(text.ToString(), tab.Document.Text); // every append is shown
        }

        await ExternalWriteAsync(tab, "rotated\n"); // not an append: the held append goes first

        IReadOnlyList<HistoryEntry> versions = await VersionsAsync(tab.FilePath!);
        Assert.Equal(
            [Hash("l0\n"), Hash("l0\nl1\n"), Hash(text.ToString()), Hash("rotated\n")],
            versions.Select(v => v.Hash));
        Assert.Equal([HistoryVersionKind.Opened, HistoryVersionKind.External, HistoryVersionKind.External, HistoryVersionKind.External], versions.Select(v => v.Kind));
    }

    [Fact]
    public async Task Two_appends_to_the_same_shown_text_that_do_not_hold_each_other_are_both_recorded()
    {
        DocumentTabViewModel tab = await OpenAsync("app.log", "a\n");
        string path = tab.FilePath!;
        await ExternalWriteAsync(tab, "a\nb\n", letReload: false);
        await ExternalWriteAsync(tab, "a\nb\nc\n", letReload: false); // held back, and the reload waits for its rate limit
        Assert.Equal("a\nb\n", tab.Document.Text);
        await ExternalWriteAsync(tab, "a\nb\nd\n", letReload: false); // cut back and written again: also an append to the shown text
        await ExternalWriteAsync(tab, "a\nb\nd\ne\n"); // holds the one before
        Assert.True(await _t.App.MostRecentWindow!.CloseTabAsync(tab, Ct));

        Assert.Equal(
            [Hash("a\n"), Hash("a\nb\n"), Hash("a\nb\nc\n"), Hash("a\nb\nd\ne\n")],
            (await VersionsAsync(path)).Select(v => v.Hash));
    }

    [Fact]
    public async Task An_append_after_the_interval_is_recorded_at_once()
    {
        DocumentTabViewModel tab = await OpenAsync("app.log", "a\n");
        await ExternalWriteAsync(tab, "a\nb\n");
        _time.Advance(HistoryCapture.AppendRecordInterval);
        await ExternalWriteAsync(tab, "a\nb\nc\n");

        IReadOnlyList<HistoryEntry> versions = await VersionsAsync(tab.FilePath!);
        Assert.Equal([Hash("a\n"), Hash("a\nb\n"), Hash("a\nb\nc\n")], versions.Select(v => v.Hash));
    }

    [Fact]
    public async Task Closing_the_tab_records_the_append_its_interval_held_back()
    {
        DocumentTabViewModel tab = await OpenAsync("app.log", "a\n");
        string path = tab.FilePath!;
        await ExternalWriteAsync(tab, "a\nb\n");
        await ExternalWriteAsync(tab, "a\nb\nc\n"); // held

        Assert.Equal(2, (await VersionsAsync(path)).Count);
        Assert.True(await _t.App.MostRecentWindow!.CloseTabAsync(tab, Ct));

        Assert.Equal([Hash("a\n"), Hash("a\nb\n"), Hash("a\nb\nc\n")], (await VersionsAsync(path)).Select(v => v.Hash));
    }

    [Fact]
    public async Task A_Monitored_tab_records_every_growth_as_before()
    {
        DocumentTabViewModel tab = await OpenAsync("app.log", "a\n");
        tab.SetWatchModeCommand.Execute(Folio.Core.Changes.WatchMode.Monitored);
        Assert.Null(tab.ExternalChange.AppendBase);
        await ExternalWriteAsync(tab, "a\nb\n");
        await ExternalWriteAsync(tab, "a\nb\nc\n");

        Assert.Equal(3, (await VersionsAsync(tab.FilePath!)).Count);
        Assert.Equal(Folio.Core.Changes.ExternalChangeKind.ChangedOnDisk, tab.ExternalChange.Kind); // the notice, not a reload
        Assert.Equal("a\n", tab.Document.Text);
    }

    // ---- external -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Two_agent_writes_are_two_external_versions_with_the_previous_hashes_in_order()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "v0\n");

        await ExternalWriteAsync(tab, "v1\n");
        await ExternalWriteAsync(tab, "v2\n");

        IReadOnlyList<HistoryEntry> versions = await VersionsAsync(tab.FilePath!);
        Assert.Equal([HistoryVersionKind.Opened, HistoryVersionKind.External, HistoryVersionKind.External], versions.Select(v => v.Kind));
        Assert.Equal([Hash("v0\n"), Hash("v1\n"), Hash("v2\n")], versions.Select(v => v.Hash));
        Assert.Equal(Hash("v0\n"), versions[1].PreviousHash);
        Assert.Equal(Hash("v1\n"), versions[2].PreviousHash);
        Assert.Equal("v2\n", tab.Document.Text); // the reload happened as usual
    }

    [Fact]
    public async Task A_burst_of_agent_writes_while_the_store_is_busy_is_recorded_completely_and_in_order()
    {
        _store.Hold = true; // the opened version sits in the store, so the burst queues up behind it
        DocumentTabViewModel tab = await OpenAsync("a.md", "v0\n");
        for (int i = 1; i <= 40; i++)
        {
            await ExternalWriteAsync(tab, $"v{i}\n");
        }

        Assert.True(_recorder.PendingCount > 0);
        _store.Release();

        IReadOnlyList<HistoryEntry> versions = await VersionsAsync(tab.FilePath!);
        Assert.Equal(41, versions.Count);
        for (int i = 1; i <= 40; i++)
        {
            Assert.Equal(HistoryVersionKind.External, versions[i].Kind);
            Assert.Equal(Hash($"v{i}\n"), versions[i].Hash);
            Assert.Equal(Hash($"v{i - 1}\n"), versions[i].PreviousHash);
        }

        Assert.Equal(0, _recorder.Counts.Dropped);
    }

    [Fact]
    public async Task A_deleted_file_is_a_deleted_version_without_content_naming_the_last_content()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        File.Delete(tab.FilePath!);
        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Deleted, Hash("one\n"), null));

        IReadOnlyList<HistoryEntry> versions = await VersionsAsync(tab.FilePath!);
        HistoryEntry deleted = versions[^1];
        Assert.Equal(HistoryVersionKind.Deleted, deleted.Kind);
        Assert.Null(deleted.Hash);
        Assert.Equal(Hash("one\n"), deleted.PreviousHash);
    }

    [Fact]
    public async Task A_large_change_without_bytes_records_nothing_and_does_not_read_the_file()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await VersionsAsync(tab.FilePath!);
        byte[] large = Encoding.UTF8.GetBytes(new string('x', 4096));
        File.WriteAllBytes(tab.FilePath!, large);

        // Locked against every other open: had capture tried to read the file it would have failed and been counted as a
        // fault; it must not try at all.
        using (new FileStream(tab.FilePath!, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var snapshot = new FileContentSnapshot(ContentHash.Compute(large), large.Length, DateTime.UtcNow, Bytes: null);
            await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Changed, Hash("one\n"), snapshot));
            await _recorder.WhenIdleAsync(Ct);
        }

        Assert.Single(await VersionsAsync(tab.FilePath!));
        Assert.Equal(1, Capture.SkippedWithoutBytes);
        Assert.Equal(1, _recorder.Counts.Accepted); // only the opened version was ever queued
        Assert.Equal(0, _recorder.Counts.Faulted);
    }

    [Fact]
    public async Task A_change_to_a_file_no_tab_has_open_is_not_recorded()
    {
        string path = _t.Temp.Write("closed.md", "x\n");
        byte[] bytes = Encoding.UTF8.GetBytes("y\n");
        var snapshot = new FileContentSnapshot(ContentHash.Compute(bytes), bytes.Length, DateTime.UtcNow, bytes);

        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), path, FileChangeKind.Changed, Hash("x\n"), snapshot));

        Assert.Empty(await VersionsAsync(path));
        Assert.Equal(0, _recorder.Counts.Accepted);
    }

    [Fact]
    public async Task Outside_writes_are_recorded_only_while_the_tab_is_Monitored_or_Live()
    {
        // ADR 0838: a Static tab reads nothing, so its file's outside writes are not in history; Monitored and Live record them
        // whether or not the tab reloads.
        DocumentTabViewModel tab = await OpenAsync("a.md", "v0\n");

        tab.WatchMode = Folio.Core.Changes.WatchMode.Static;
        await ExternalWriteAsync(tab, "v1\n"); // an event that still arrives after the watch was disposed
        Assert.Equal([HistoryVersionKind.Opened], (await VersionsAsync(tab.FilePath!)).Select(v => v.Kind));

        tab.WatchMode = Folio.Core.Changes.WatchMode.Monitored;
        await ExternalWriteAsync(tab, "v2\n");
        Assert.Equal("v0\n", tab.Document.Text); // Monitored: not reloaded, but recorded

        tab.WatchMode = Folio.Core.Changes.WatchMode.Live;
        await tab.ExternalChange.ReloadCommand.ExecuteAsync(null);
        await ExternalWriteAsync(tab, "v3\n");
        Assert.Equal("v3\n", tab.Document.Text);

        IReadOnlyList<HistoryEntry> versions = await VersionsAsync(tab.FilePath!);
        Assert.Equal([Hash("v0\n"), Hash("v2\n"), Hash("v3\n")], versions.Select(v => v.Hash));
        Assert.Equal(HistoryVersionKind.External, versions[1].Kind);
        Assert.Equal(HistoryVersionKind.External, versions[2].Kind);
    }

    // ---- versions a save replaced before the monitor reported them (ADR 0853) ----

    [Fact]
    public async Task A_version_written_during_a_save_goes_into_history_before_the_save_and_leaves_no_other_copy()
    {
        var kept = new KeptVersionStore(_t.Temp.File("kept"));
        _t.App.AttachKeptVersions(kept);
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");
        _source.OnRegister = () => File.WriteAllText(tab.FilePath!, "theirs\n");

        Assert.True(await tab.SaveAsync(Ct));

        IReadOnlyList<HistoryEntry> versions = await VersionsAsync(tab.FilePath!);
        Assert.Equal([Hash("one\n"), Hash("theirs\n"), Hash("mine one\n")], versions.Select(v => v.Hash));
        Assert.Equal(HistoryVersionKind.External, versions[1].Kind);
        Assert.Contains("Local History", Assert.Single(_t.Dialogs.Errors).Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(kept.Directory));
    }

    [Fact]
    public async Task A_version_written_during_a_save_is_kept_as_a_file_when_history_is_off()
    {
        var kept = new KeptVersionStore(_t.Temp.File("kept"));
        _t.App.AttachKeptVersions(kept);
        _settings.Store.Update(s => s with { History = s.History with { Enabled = false } });
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");
        _source.OnRegister = () => File.WriteAllText(tab.FilePath!, "theirs\n");

        Assert.True(await tab.SaveAsync(Ct));

        string copy = Assert.Single(Directory.GetFiles(kept.Directory));
        Assert.Equal("theirs\n", await File.ReadAllTextAsync(copy, Ct));
        Assert.Contains(copy, Assert.Single(_t.Dialogs.Errors).Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_unreported_version_the_user_agreed_to_overwrite_is_in_history_once()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "mine ");
        File.WriteAllText(tab.FilePath!, "theirs\n"); // no event
        _t.Dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await tab.SaveAsync(Ct));
        Assert.Empty(_t.Dialogs.Errors);

        Type(tab, "more ");
        await ExternalWriteAsync(tab, "reported\n");
        _t.Dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await tab.SaveAsync(Ct));

        IReadOnlyList<HistoryEntry> versions = await VersionsAsync(tab.FilePath!);
        Assert.Equal(
            [Hash("one\n"), Hash("theirs\n"), Hash("mine one\n"), Hash("reported\n"), Hash("more mine one\n")],
            versions.Select(v => v.Hash));
    }

    // ---- saved --------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("utf8-bom-crlf.md")]
    [InlineData("utf8-nobom-lf.md")]
    [InlineData("utf16le-bom-crlf.md")]
    [InlineData("no-trailing-newline-crlf.md")]
    [InlineData("mixed-line-endings.md")]
    public async Task A_save_records_the_exact_bytes_written(string fixture)
    {
        string path = _t.Temp.CopyFixture("encoding", fixture);
        DocumentTabViewModel tab = await OpenAsync(path);
        Type(tab, "edited ");

        Assert.True(await tab.SaveAsync(Ct));

        byte[] onDisk = await File.ReadAllBytesAsync(path, Ct);
        IReadOnlyList<HistoryEntry> versions = await VersionsAsync(path);
        Assert.Equal([HistoryVersionKind.Opened, HistoryVersionKind.Saved], versions.Select(v => v.Kind));
        Assert.Equal(ContentHash.Compute(onDisk), versions[1].Hash);
        HistoryReadResult read = await _real.ReadAsync(versions[1].Hash!, Ct);
        Assert.Equal(onDisk, read.Bytes);
    }

    [Fact]
    public async Task Save_As_records_a_saved_version_under_the_new_path()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\r\n");
        string target = _t.Temp.File("b.md");
        _t.Dialogs.SaveAsAnswers.Enqueue(target);

        Assert.True(await tab.SaveAsAsync(Ct));

        HistoryEntry saved = Assert.Single(await VersionsAsync(target));
        Assert.Equal(HistoryVersionKind.Saved, saved.Kind);
        Assert.Equal(Hash("one\r\n"), saved.Hash);
    }

    // ---- secret files (folio-a0n.2) -------------------------------------------------------------------------------------

    private string BlobsDirectory => Path.Combine(_real.RootDirectory, "blobs");

    private int BlobCount => Directory.Exists(BlobsDirectory) ? Directory.GetFiles(BlobsDirectory).Length : 0;

    [Theory]
    [InlineData(".env")]
    [InlineData(".env.local")]
    [InlineData("server.pem")]
    [InlineData("id_rsa")]
    [InlineData("credentials.json")]
    public async Task Opening_a_secret_file_records_nothing(string name)
    {
        DocumentTabViewModel tab = await OpenAsync(name, "API_KEY=sk-live-123\n");

        Assert.Empty(await VersionsAsync(tab.FilePath!));
        Assert.Equal(0, BlobCount);
        Assert.Equal(0, _recorder.Counts.Accepted);
        Assert.Equal(1, _recorder.Counts.Excluded);
    }

    [Fact]
    public async Task Outside_writes_to_an_open_secret_file_record_nothing_and_leave_no_too_large_note()
    {
        DocumentTabViewModel tab = await OpenAsync(".env", "A=1\n");

        await ExternalWriteAsync(tab, "A=2\n");
        Assert.Equal("A=2\n", tab.Document.Text); // the tab still follows the file; only history skips it
        byte[] large = Encoding.UTF8.GetBytes(new string('x', 4096));
        File.WriteAllBytes(tab.FilePath!, large);
        var withoutBytes = new FileContentSnapshot(ContentHash.Compute(large), large.Length, DateTime.UtcNow, Bytes: null);
        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Changed, Hash("A=2\n"), withoutBytes));
        await _service.DeliverAsync(new FileChange(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Deleted, ContentHash.Compute(large), null));

        Assert.Empty(await VersionsAsync(tab.FilePath!));
        Assert.Equal(0, BlobCount);
        Assert.Null(Capture.LastNotKept(tab.FilePath));
        Assert.Equal(0, Capture.SkippedWithoutBytes);
        Assert.Equal(0, _recorder.Counts.Accepted);
    }

    [Fact]
    public async Task A_name_the_user_excluded_is_not_recorded_opened_changed_or_saved_and_the_setting_applies_at_once()
    {
        _settings.Store.Update(s => s with { History = s.History with { Exclude = Folio.Core.Settings.StringListSetting.From(["*.secret"]) } });
        Assert.Equal(["*.secret"], Capture.ExcludedPatterns);

        DocumentTabViewModel tab = await OpenAsync("plan.secret", "A=1\n");
        await ExternalWriteAsync(tab, "A=2\n");
        Type(tab, "x");
        Assert.True(await tab.SaveAsync(Ct));

        Assert.Empty(await VersionsAsync(tab.FilePath!));
        Assert.Equal(0, BlobCount);
        Assert.Equal(0, _recorder.Counts.Accepted);
        Assert.Equal(2, _recorder.Counts.Excluded); // opened, saved (the outside write is skipped before the recorder)
        Assert.Null(Capture.LastNotKept(tab.FilePath));

        _settings.Store.Update(s => s with { History = s.History with { Exclude = Folio.Core.Settings.StringListSetting.Empty } });
        Assert.Empty(Capture.ExcludedPatterns);
        DocumentTabViewModel other = await OpenAsync("plan2.secret", "B=1\n");
        Assert.NotEmpty(await VersionsAsync(other.FilePath!));
    }

    [Fact]
    public async Task Saving_a_secret_file_records_nothing()
    {
        DocumentTabViewModel tab = await OpenAsync("id_ed25519", "-----BEGIN OPENSSH PRIVATE KEY-----\n");
        Type(tab, "x");

        Assert.True(await tab.SaveAsync(Ct));

        Assert.Empty(await VersionsAsync(tab.FilePath!));
        Assert.Equal(0, BlobCount);
        Assert.Equal(2, _recorder.Counts.Excluded); // opened, saved
        Assert.Empty(_t.Dialogs.Errors);
    }

    [Fact]
    public async Task Save_As_to_a_secret_name_records_nothing_under_the_new_path_and_keeps_the_old_files_history()
    {
        DocumentTabViewModel tab = await OpenAsync("draft.md", "TOKEN=abc\n");
        string draft = tab.FilePath!;
        string target = _t.Temp.File(".env.production");
        _t.Dialogs.SaveAsAnswers.Enqueue(target);

        Assert.True(await tab.SaveAsAsync(Ct));
        await ExternalWriteAsync(tab, "TOKEN=def\n");

        Assert.Empty(await VersionsAsync(target));
        Assert.Equal([HistoryVersionKind.Opened], (await VersionsAsync(draft)).Select(v => v.Kind));
    }

    [Fact]
    public void A_rename_to_a_secret_name_records_nothing()
    {
        Assert.False(Capture.Moved(_t.Temp.File("id_rsa"), Hash("x\n")));
        Assert.Equal(1, _recorder.Counts.Excluded);
    }

    [Fact]
    public async Task An_environment_template_keeps_its_history()
    {
        DocumentTabViewModel tab = await OpenAsync(".env.example", "API_KEY=\n");

        Assert.Equal([HistoryVersionKind.Opened], (await VersionsAsync(tab.FilePath!)).Select(v => v.Kind));
    }

    // ---- failures -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_store_that_throws_never_fails_a_save_or_a_reload()
    {
        _store.Throw = true;
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "x");

        Assert.True(await tab.SaveAsync(Ct));
        Assert.False(tab.IsDirty);
        await ExternalWriteAsync(tab, "agent\n");
        Assert.Equal("agent\n", tab.Document.Text);
        await _recorder.WhenIdleAsync(Ct);

        Assert.Empty(_t.Dialogs.Errors);
        Assert.Equal(3, _recorder.Counts.Faulted); // opened, saved, external: all failed quietly
        Assert.Equal("agent\n", await File.ReadAllTextAsync(tab.FilePath!, Ct));
    }

    [Fact]
    public async Task A_store_that_reports_failure_never_fails_a_save()
    {
        _store.FailWith = HistoryRecordStatus.Failed;
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Type(tab, "x");

        Assert.True(await tab.SaveAsync(Ct));
        await _recorder.WhenIdleAsync(Ct);

        Assert.Empty(_t.Dialogs.Errors);
        Assert.Equal(2, _recorder.Counts.NotStored);
    }

    // ---- settings -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Turning_history_off_in_settings_stops_recording_at_once_and_on_again_resumes()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await VersionsAsync(tab.FilePath!);

        _settings.Store.Update(s => s with { History = s.History with { Enabled = false } });
        Assert.False(_recorder.IsEnabled);
        await ExternalWriteAsync(tab, "two\n");
        Type(tab, "x");
        Assert.True(await tab.SaveAsync(Ct));
        Assert.Single(await VersionsAsync(tab.FilePath!));

        _settings.Store.Update(s => s with { History = s.History with { Enabled = true } });
        await ExternalWriteAsync(tab, "three\n");
        IReadOnlyList<HistoryEntry> versions = await VersionsAsync(tab.FilePath!);
        Assert.Equal([HistoryVersionKind.Opened, HistoryVersionKind.External], versions.Select(v => v.Kind));
        Assert.Equal(Hash("three\n"), versions[1].Hash);
    }

    [Fact]
    public void The_caps_follow_the_settings_live()
    {
        Assert.Equal(new HistoryOptions(), _store.Options with { }); // the defaults on attach

        _settings.Store.Update(s => s with { History = s.History with { MaxAgeDays = 3, MaxVersionsPerFile = 9, MaxTotalBytes = 32L * 1024 * 1024 } });

        Assert.Equal(TimeSpan.FromDays(3), _real.Options.MaxAge);
        Assert.Equal(9, _real.Options.MaxVersionsPerFile);
        Assert.Equal(32L * 1024 * 1024, _real.Options.MaxTotalBytes);
        Assert.True(_real.Options.Enabled);
    }

    /// <summary>The real store, optionally held (records wait until released), failing or throwing.</summary>
    private sealed class WrappedStore(HistoryStore inner) : IHistoryStore
    {
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Hold { get; set; }

        public bool Throw { get; set; }

        public HistoryRecordStatus? FailWith { get; set; }

        public HistoryOptions Options
        {
            get => inner.Options;
            set => inner.Options = value;
        }

        public void Release() => _release.TrySetResult();

        public async Task<HistoryRecordResult> RecordAsync(HistoryRecordRequest request, CancellationToken cancellationToken = default)
        {
            if (Hold)
            {
                await _release.Task.WaitAsync(cancellationToken);
            }

            if (Throw)
            {
                throw new IOException("the history disk is gone");
            }

            if (FailWith is { } status)
            {
                return new HistoryRecordResult(status, null, false, "scripted");
            }

            return await inner.RecordAsync(request, cancellationToken);
        }

        public Task<HistoryMaintenanceResult> MaintainAsync(CancellationToken cancellationToken = default) => inner.MaintainAsync(cancellationToken);

        public string RootDirectory => inner.RootDirectory;

        public Task<HistoryListResult> ListAsync(string path, CancellationToken cancellationToken = default) => inner.ListAsync(path, cancellationToken);

        public Task<HistoryReadResult> ReadAsync(string hash, CancellationToken cancellationToken = default) => inner.ReadAsync(hash, cancellationToken);

        public Task<HistoryMaintenanceResult> ClearFileAsync(string path, CancellationToken cancellationToken = default) => inner.ClearFileAsync(path, cancellationToken);

        public Task<HistoryMaintenanceResult> ClearAllAsync(CancellationToken cancellationToken = default) => inner.ClearAllAsync(cancellationToken);

        public Task<HistorySpaceUsed> GetSpaceUsedAsync(CancellationToken cancellationToken = default) => inner.GetSpaceUsedAsync(cancellationToken);
    }
}
