using System.Text;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.History;
using Folio.Core.Paths;
using Folio.Core.Watching;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Focus;
using Folio.ViewModels.History;
using Folio.ViewModels.Settings;
using Folio.ViewModels.Shell;
using Xunit;
using DocTextEdit = Folio.Core.Documents.TextEdit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// The History panel of a tab (folio-d64.1.4, ADR 0833 panel addendum) over a real history store in a temp data directory and a
/// scripted editor page: the list (newest first, kinds, times, size changes) and its refresh when a version is stored, selection
/// to the page's read-only views, Compare with current and previous, Restore (one replacement through the page, dirty, the tab's
/// encoding, undecodable bytes asked about), Clear this file's history, history off, a change too large to keep, and the
/// command. Posts to the UI thread are held (<see cref="FakeDispatcher.Deferred"/>) and pumped by the test, so the recorder's
/// worker never runs panel code.
/// </summary>
public sealed class HistoryPanelViewModelTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly FakeTimeProvider _time = new();
    private readonly SettingsHarness _settings = new();
    private readonly HistoryStore _store;
    private readonly HistoryRecorder _recorder;

    public HistoryPanelViewModelTests()
    {
        _t.App.AttachSettings(_settings.Store, new FakeSettingsPresenter(), _time);
        AppPaths paths = AppPaths.Resolve(_t.Temp.File("history-data"), _ => null, _ => throw new InvalidOperationException("no real folders in tests"));
        _store = HistoryStore.For(paths, clock: _time);
        _recorder = new HistoryRecorder(_store, clock: _time);
        _t.App.AttachHistory(_recorder);
        _t.Dispatcher.Deferred = true; // posts wait for SettleAsync: the recorder's worker never runs panel code
    }

    private static CancellationToken Ct => TestToken.Ct;

    private HistoryCapture Capture => _t.App.History!;

    public void Dispose()
    {
        _recorder.ShutdownAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
        _t.Dispose();
        _settings.Dispose();
    }

    private async Task<DocumentTabViewModel> OpenAsync(string name, byte[] bytes)
    {
        string path = _t.Temp.Write(name, bytes);
        WindowViewModel window = _t.App.MostRecentWindow ?? _t.App.NewWindow();
        DocumentTabViewModel tab = (await window.OpenDocumentAsync(path, Ct)).Tab!;
        await SettleAsync();
        return tab;
    }

    private Task<DocumentTabViewModel> OpenAsync(string name, string text) => OpenAsync(name, Encoding.UTF8.GetBytes(text));

    /// <summary>Lets the recorder finish, then runs the UI-thread posts it made (the panels' refresh), then waits for the panels.</summary>
    private async Task SettleAsync(params HistoryPanelViewModel[] panels)
    {
        await _recorder.WhenIdleAsync(Ct);
        _t.Dispatcher.Pump();
        foreach (HistoryPanelViewModel panel in panels)
        {
            await panel.Idle;
        }
    }

    /// <summary>Another program wrote <paramref name="bytes"/> <paramref name="after"/> after now; stored as the monitor's capture would be.</summary>
    private async Task AgentWritesAsync(DocumentTabViewModel tab, byte[] bytes, TimeSpan after)
    {
        _time.Advance(after);
        File.WriteAllBytes(tab.FilePath!, bytes);
        var snapshot = new FileContentSnapshot(Folio.Core.Text.ContentHash.Compute(bytes), bytes.Length, File.GetLastWriteTimeUtc(tab.FilePath!), bytes);
        Assert.True(Capture.External(new FileChange(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Changed, tab.Document.Disk?.Sha256, snapshot)));
        await SettleAsync();
    }

    private Task AgentWritesAsync(DocumentTabViewModel tab, string text, TimeSpan after) => AgentWritesAsync(tab, Encoding.UTF8.GetBytes(text), after);

    private HistoryPanelViewModel OpenPanel(DocumentTabViewModel tab, FakePage? page = null)
    {
        if (page is not null)
        {
            tab.PageLink = page;
        }

        HistoryPanelViewModel panel = tab.HistoryPanel;
        panel.Clock = _time;
        panel.Open();
        return panel;
    }

    private static string Kinds(HistoryPanelViewModel panel) => string.Join(" | ", panel.Items.Select(i => i.KindText));

    // ---- list ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_panel_lists_versions_newest_first_with_kind_relative_time_size_and_size_change()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await AgentWritesAsync(tab, "one\ntwo\n", TimeSpan.FromMinutes(1));
        _time.Advance(TimeSpan.FromMinutes(5));

        HistoryPanelViewModel panel = OpenPanel(tab);
        await panel.Idle;

        Assert.True(panel.IsOpen);
        Assert.True(tab.IsHistoryPanelOpen);
        Assert.Equal("Changed outside Folio | Opened", Kinds(panel));
        HistoryItemViewModel agent = panel.Items[0];
        Assert.Equal("5 min ago", agent.TimeText);
        Assert.Equal("8 B", agent.SizeText);
        Assert.Equal("+4 B", agent.SizeChangeText);
        Assert.Equal("first version", panel.Items[1].SizeChangeText);
        Assert.Equal("6 min ago", panel.Items[1].TimeText);
        DateTimeOffset local = agent.Entry.Time.ToLocalTime();
        Assert.Equal(local.ToString("dddd, d MMMM yyyy HH:mm:ss", System.Globalization.CultureInfo.CurrentCulture), agent.AbsoluteTimeText);
        Assert.Equal("Changed outside Folio, 5 min ago, 8 B, +4 B", agent.Name);
        Assert.EndsWith(" · agent", agent.Label, StringComparison.Ordinal);
        Assert.Empty(panel.NoteText);
    }

    [Fact]
    public async Task A_version_stored_while_the_panel_is_open_appears_at_the_top_and_the_selection_stays()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        HistoryPanelViewModel panel = OpenPanel(tab);
        await panel.Idle;
        HistoryItemViewModel opened = Assert.Single(panel.Items);
        await panel.SetSelectionAsync([opened]);

        tab.ApplyEdits([new DocTextEdit(1, 1, 1, 1, "zero\n")]);
        Assert.True(await tab.SaveAsync(Ct));
        await SettleAsync(panel);

        Assert.Equal("Saved by you | Opened", Kinds(panel));
        Assert.Same(opened, panel.Items[1]); // the same row object: a list keeps its selection
        Assert.Same(opened, Assert.Single(panel.Selected));
    }

    [Fact]
    public async Task An_untitled_tab_says_history_starts_once_it_is_saved()
    {
        WindowViewModel window = _t.App.NewWindow();
        DocumentTabViewModel tab = window.NewDocument();
        HistoryPanelViewModel panel = OpenPanel(tab);
        await panel.Idle;

        Assert.Empty(panel.Items);
        Assert.False(panel.HasItems);
        Assert.Contains("Save this document", panel.EmptyText, StringComparison.Ordinal);
        Assert.False(panel.CanClear);
    }

    [Fact]
    public async Task History_turned_off_says_so_and_keeps_listing_what_was_kept()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        HistoryPanelViewModel panel = OpenPanel(tab);
        await panel.Idle;

        _settings.Store.Update(s => s with { History = s.History with { Enabled = false } });
        _t.Dispatcher.Pump();

        Assert.Contains("Local history is off", panel.NoteText, StringComparison.Ordinal);
        await panel.RefreshAsync();
        Assert.Single(panel.Items);

        _settings.Store.Update(s => s with { History = s.History with { Enabled = true } });
        _t.Dispatcher.Pump();
        Assert.Empty(panel.NoteText);
    }

    [Fact]
    public async Task A_change_too_large_to_keep_is_noted_with_its_time_and_size_until_a_newer_version_is_kept()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        HistoryPanelViewModel panel = OpenPanel(tab);
        await panel.Idle;

        // The monitor sends no bytes above its content limit: the file is not read, the version is not kept.
        _time.Advance(TimeSpan.FromMinutes(2));
        var snapshot = new FileContentSnapshot(new string('a', 64), 600L * 1024 * 1024, DateTime.UtcNow, Bytes: null);
        Assert.False(Capture.External(new FileChange(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Changed, null, snapshot)));
        _t.Dispatcher.Pump();

        string at = _time.GetUtcNow().ToLocalTime().ToString("HH:mm", System.Globalization.CultureInfo.CurrentCulture);
        Assert.Equal($"A change at {at} (600 MB) was too large to keep.", panel.NoteText);
        Assert.Single(panel.Items);

        await AgentWritesAsync(tab, "small again\n", TimeSpan.FromMinutes(1));
        await SettleAsync(panel);
        Assert.Empty(panel.NoteText);
        Assert.Equal(2, panel.Items.Count);
    }

    // ---- secret files (folio-a0n.2) -------------------------------------------------------------------------------------

    [Fact]
    public async Task A_secret_file_says_history_is_off_for_it_instead_of_an_empty_list()
    {
        DocumentTabViewModel tab = await OpenAsync(".env", "API_KEY=sk-live-123\n");
        HistoryPanelViewModel panel = OpenPanel(tab);
        await panel.Idle;

        Assert.Empty(panel.Items);
        Assert.Equal(".env", panel.Exclusion?.Pattern);
        Assert.Equal("History is off for this file: files named like .env usually hold secrets, so Folio does not keep their versions.", panel.NoteText);
        Assert.Equal("No versions are kept for this file.", panel.EmptyText);
        Assert.False(panel.CanClear);
    }

    [Fact]
    public async Task A_name_the_user_excluded_says_so_and_names_the_pattern_and_follows_the_setting()
    {
        DocumentTabViewModel tab = await OpenAsync("plan.secret", "x\n");
        HistoryPanelViewModel panel = OpenPanel(tab);
        await panel.Idle;
        Assert.Null(panel.Exclusion);
        Assert.DoesNotContain("History is off", panel.NoteText, StringComparison.Ordinal);

        _settings.Store.Update(s => s with { History = s.History with { Exclude = Folio.Core.Settings.StringListSetting.From(["*.secret"]) } });
        await SettleAsync(panel);

        Assert.Equal(new HistoryExclusionPattern("*.secret", HistoryExclusionGroup.User), panel.Exclusion);
        // The version recorded when the file opened, before the name was excluded, is not purged: listed, with how to remove it.
        Assert.StartsWith("History is off for this file: its name matches *.secret, a name you excluded in Settings, so Folio does not keep its versions.", panel.NoteText, StringComparison.Ordinal);
        Assert.Contains("The versions below were kept before", panel.NoteText, StringComparison.Ordinal);
        Assert.Single(panel.Items);
        Assert.True(panel.CanClear);
        Assert.DoesNotContain("hold secrets", panel.NoteText, StringComparison.Ordinal); // not the built-in wording

        _settings.Store.Update(s => s with { History = s.History with { Exclude = Folio.Core.Settings.StringListSetting.Empty } });
        await SettleAsync(panel);

        Assert.Null(panel.Exclusion);
        Assert.DoesNotContain("History is off", panel.NoteText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_built_in_match_keeps_the_secret_wording_even_when_the_user_also_excluded_the_name()
    {
        _settings.Store.Update(s => s with { History = s.History with { Exclude = Folio.Core.Settings.StringListSetting.From([".env"]) } });
        DocumentTabViewModel tab = await OpenAsync(".env", "A=1\n");
        HistoryPanelViewModel panel = OpenPanel(tab);
        await panel.Idle;

        Assert.Equal(HistoryExclusionGroup.Environment, panel.Exclusion?.Group);
        Assert.Contains("usually hold secrets", panel.NoteText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_secret_file_with_versions_kept_before_lists_them_says_how_to_remove_them_and_can_clear_them()
    {
        // History recorded before the name was excluded (an older Folio) is not purged automatically; simulated by giving the
        // secret file's key a copy of another file's index.
        DocumentTabViewModel notes = await OpenAsync("notes.md", "API_KEY=old\n");
        string secret = _t.Temp.Write("id_rsa", "API_KEY=old\n");
        string files = Path.Combine(_store.RootDirectory, "files");
        File.Copy(Path.Combine(files, HistoryStore.FileKey(notes.FilePath!) + ".jsonl"), Path.Combine(files, HistoryStore.FileKey(secret) + ".jsonl"));
        DocumentTabViewModel tab = (await _t.App.MostRecentWindow!.OpenDocumentAsync(secret, Ct)).Tab!;
        await SettleAsync();

        HistoryPanelViewModel panel = OpenPanel(tab);
        await panel.Idle;

        Assert.Single(panel.Items); // nothing was added by opening it
        Assert.StartsWith("History is off for this file: files named like id_rsa usually hold secrets", panel.NoteText, StringComparison.Ordinal);
        Assert.Contains("Clear this file's history", panel.NoteText, StringComparison.Ordinal);
        Assert.True(panel.CanClear);

        _t.Dialogs.ConfirmAnswers.Enqueue(true);
        await panel.ClearFileHistoryAsync();
        await SettleAsync(panel);
        Assert.Empty(panel.Items);
        Assert.Equal("No versions are kept for this file.", panel.EmptyText);
        Assert.DoesNotContain("Clear this file's history", panel.NoteText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Save_As_to_a_secret_name_turns_the_note_on_and_an_ordinary_name_leaves_it_off()
    {
        DocumentTabViewModel tab = await OpenAsync("draft.md", "TOKEN=abc\n");
        HistoryPanelViewModel panel = tab.HistoryPanel;
        Assert.Null(panel.Exclusion);
        Assert.Empty(panel.NoteText);

        _t.Dialogs.SaveAsAnswers.Enqueue(_t.Temp.File("deploy.pem"));
        Assert.True(await tab.SaveAsAsync(Ct));
        await SettleAsync();

        Assert.Equal("*.pem", panel.Exclusion?.Pattern);
        Assert.Contains("files named like *.pem usually hold secrets", panel.NoteText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_environment_template_has_no_secret_note()
    {
        DocumentTabViewModel tab = await OpenAsync(".env.example", "API_KEY=\n");
        HistoryPanelViewModel panel = OpenPanel(tab);
        await panel.Idle;

        Assert.Null(panel.Exclusion);
        Assert.Empty(panel.NoteText);
        Assert.Single(panel.Items);
    }

    [Fact]
    public void Settings_list_the_built_in_secret_names_read_only_whether_or_not_a_history_service_is_attached()
    {
        using var settings = new SettingsViewModel(_settings.Store, _t.Dispatcher, _t.Dialogs);

        Assert.True(settings.Rows["#historyExcluded"].IsVisible);
        string[] lines = settings.HistoryExcludedPatternsText.Split(Environment.NewLine);
        Assert.Equal(4, lines.Length);
        Assert.Equal("Environment files: .env, .env.*, *.env", lines[0]);
        Assert.StartsWith("Keys and certificates: *.pem, *.key, ", lines[1], StringComparison.Ordinal);
        Assert.Contains("id_rsa", lines[1], StringComparison.Ordinal);
        Assert.StartsWith("Passwords and tokens: .npmrc, ", lines[2], StringComparison.Ordinal);
        Assert.StartsWith("Infrastructure: *.tfvars", lines[3], StringComparison.Ordinal);
        Assert.All(HistoryExclusions.BuiltIn, p => Assert.Contains(p.Pattern, settings.HistoryExcludedPatternsText, StringComparison.Ordinal));
        Assert.Contains(".env.example", settings.Rows["#historyExcluded"].Info.Description, StringComparison.Ordinal);
    }

    // ---- views --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Selecting_one_version_shows_it_read_only_in_the_page_with_its_text_label_and_language()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "# One\r\n");
        await AgentWritesAsync(tab, "# Two\n", TimeSpan.FromMinutes(1));
        var page = new FakePage(tab);
        HistoryPanelViewModel panel = OpenPanel(tab, page);
        await panel.Idle;

        await panel.SetSelectionAsync([panel.Items[1]]);

        HistoryVersion shown = Assert.Single(page.Versions);
        Assert.Equal("# One\r\n", shown.Text); // terminators as the file had them
        Assert.Equal(panel.Items[1].Label, shown.Label);
        Assert.EndsWith(" · opened", shown.Label, StringComparison.Ordinal);
        Assert.Equal("markdown", shown.LanguageId);
        Assert.Empty(page.Diffs);
        Assert.Equal("Showing a version, rendered and read-only", panel.ViewStatusText);
        Assert.True(tab.IsHistoryViewOpen);
        Assert.False(tab.IsDirty); // a view never touches the document
        Assert.Equal("# One\r\n", tab.Document.Text); // the tab was not reloaded here (no monitor): it holds what it opened
    }

    [Fact]
    public async Task Selecting_two_versions_compares_the_older_on_the_left_and_flags_a_line_ending_only_difference()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "a\nb\n");
        await AgentWritesAsync(tab, "a\nB\n", TimeSpan.FromMinutes(1));
        await AgentWritesAsync(tab, "a\r\nB\r\n", TimeSpan.FromMinutes(1));
        var page = new FakePage(tab);
        HistoryPanelViewModel panel = OpenPanel(tab, page);
        await panel.Idle;

        // Reported in any order: the panel sorts newest first and puts the older on the left.
        await panel.SetSelectionAsync([panel.Items[2], panel.Items[1]]);
        (HistoryVersion left, HistoryVersion right, bool onlyEncoding) = Assert.Single(page.Diffs);
        Assert.Equal("a\nb\n", left.Text);
        Assert.Equal("a\nB\n", right.Text);
        Assert.False(onlyEncoding);

        await panel.SetSelectionAsync([panel.Items[0], panel.Items[1]]);
        (left, right, onlyEncoding) = page.Diffs[1];
        Assert.Equal("a\nB\n", left.Text);
        Assert.Equal("a\r\nB\r\n", right.Text);
        Assert.True(onlyEncoding);
        page.ReportDiff(changeCount: 0);
        Assert.Equal("Comparing: the text is the same; only line endings or the encoding differ", panel.ViewStatusText);

        await panel.SetSelectionAsync([.. panel.Items]);
        Assert.Equal(2, page.Diffs.Count); // three selected: nothing new is shown
        Assert.Equal("Select one version to see it, or two to compare them.", panel.StatusText);
    }

    [Fact]
    public async Task Compare_with_current_puts_the_unsaved_buffer_on_the_right_and_compare_with_previous_the_older_version_on_the_left()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await AgentWritesAsync(tab, "two\n", TimeSpan.FromMinutes(1));
        var page = new FakePage(tab);
        HistoryPanelViewModel panel = OpenPanel(tab, page);
        await panel.Idle;
        tab.ApplyEdits([new DocTextEdit(1, 1, 1, 1, "typed ")]);

        await panel.SetSelectionAsync([panel.Items[0]]);
        Assert.True(panel.CanCompareWithCurrent);
        Assert.True(panel.CanCompareWithPrevious);
        await panel.CompareWithCurrentAsync();
        // Against the page's live buffer, whose changes can be put back (ADR 0868): only the version travels.
        Assert.Equal(("two\n", panel.Items[0].Label), Assert.Single(page.Comparisons));
        Assert.Empty(page.Diffs);
        Assert.Empty(panel.StatusText);
        Assert.Equal("Comparing with your text...", panel.ViewStatusText);
        page.ReportComparison(5);
        Assert.Equal("Comparing with your text: 5 changes (F8 for the next, Alt+Enter puts one back)", panel.ViewStatusText);
        page.ReportComparison(1);
        Assert.Equal("Comparing with your text: 1 change (F8 for the next, Alt+Enter puts one back)", panel.ViewStatusText);
        page.ReportComparison(0);
        Assert.Equal("Comparing with your text: no differences", panel.ViewStatusText);

        await panel.CompareWithPreviousAsync();
        (HistoryVersion left, HistoryVersion right, _) = Assert.Single(page.Diffs); // two stored versions: read-only
        Assert.Equal("one\n", left.Text);
        Assert.Equal("two\n", right.Text);
        page.ReportDiff(changeCount: 1, currentChange: 1);
        Assert.Equal("Comparing: change 1 of 1 (F8 for the next)", panel.ViewStatusText);

        await panel.SetSelectionAsync([panel.Items[1]]); // the oldest has no previous
        Assert.False(panel.CanCompareWithPrevious);
    }

    [Fact]
    public async Task Compare_with_current_is_read_only_and_says_why_when_the_versions_text_must_not_go_into_the_tab()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "now\n");
        await AgentWritesAsync(tab, Cafe1252, TimeSpan.FromMinutes(1)); // not valid UTF-8
        var page = new FakePage(tab);
        HistoryPanelViewModel panel = OpenPanel(tab, page);
        await panel.Idle;

        await panel.SetSelectionAsync([panel.Items[0]]);
        await panel.CompareWithCurrentAsync();

        Assert.Empty(page.Comparisons);
        (HistoryVersion left, HistoryVersion right, bool onlyEncoding) = Assert.Single(page.Diffs);
        Assert.Equal(("caf\u00E9\n", "now\n", "Current", false), (left.Text, right.Text, right.Label, onlyEncoding));
        Assert.Equal("Read-only: the older version is not UTF-8 like this tab, so its changes cannot be put back.", panel.StatusText);
    }

    [Theory]
    [InlineData(TextEncodingKind.Utf16LittleEndian, new byte[] { 0x63, 0x61, 0x66, 0xE9 }, "Read-only: Folio is not sure of the older version's encoding, so its changes cannot be put back.")]
    [InlineData(TextEncodingKind.Utf8, new byte[] { 0xEF, 0xBB, 0xBF, 0x61, 0xFF, 0x0A }, "Read-only: some of the older version cannot be read as text, so its changes cannot be put back.")]
    public async Task Compare_with_current_is_read_only_when_the_encoding_is_a_guess_or_bytes_are_unreadable(TextEncodingKind tabEncoding, byte[] version, string why)
    {
        DocumentTabViewModel tab = await OpenAsync("a.txt", "now\n");
        Assert.True(await tab.ReopenWithEncodingAsync(tabEncoding));
        Assert.False(tab.IsReadOnly);
        await AgentWritesAsync(tab, version, TimeSpan.FromMinutes(1));
        var page = new FakePage(tab);
        HistoryPanelViewModel panel = OpenPanel(tab, page);
        await panel.Idle;

        await panel.SetSelectionAsync([panel.Items[0]]);
        await panel.CompareWithCurrentAsync();

        Assert.Empty(page.Comparisons);
        Assert.Single(page.Diffs);
        Assert.Equal(why, panel.StatusText);
    }

    [Fact]
    public async Task Compare_with_current_is_read_only_in_a_tab_that_cannot_be_edited()
    {
        // Not UTF-8 as a whole and not text in a legacy encoding either: the tab opens read-only.
        DocumentTabViewModel tab = await OpenAsync("a.md", [0xEF, 0xBB, 0xBF, 0x61, 0xFF, 0x0A]);
        Assert.True(tab.IsReadOnly);
        await AgentWritesAsync(tab, "two\n", TimeSpan.FromMinutes(1));
        var page = new FakePage(tab);
        HistoryPanelViewModel panel = OpenPanel(tab, page);
        await panel.Idle;

        await panel.SetSelectionAsync([panel.Items[0]]);
        await panel.CompareWithCurrentAsync();

        Assert.Empty(page.Comparisons);
        Assert.Single(page.Diffs);
        Assert.Equal("Read-only: this tab cannot be edited, so changes cannot be put back.", panel.StatusText);
    }

    [Fact]
    public async Task Compare_with_current_keeps_the_read_only_view_when_only_line_endings_differ()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\ntwo\n");
        await AgentWritesAsync(tab, "one\r\ntwo\r\n", TimeSpan.FromMinutes(1));
        var page = new FakePage(tab);
        HistoryPanelViewModel panel = OpenPanel(tab, page);
        await panel.Idle;

        await panel.SetSelectionAsync([panel.Items[0]]);
        await panel.CompareWithCurrentAsync();

        Assert.Empty(page.Comparisons); // no lines to put back
        Assert.True(Assert.Single(page.Diffs).OnlyEncoding);
        Assert.Equal("Comparing: the text is the same; only line endings or the encoding differ", panel.ViewStatusText);
        Assert.Empty(panel.StatusText);
    }

    [Fact]
    public async Task Closing_the_panel_closes_the_comparison_it_opened_but_not_a_diff_against_the_disk()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await AgentWritesAsync(tab, "two\n", TimeSpan.FromMinutes(1));
        var page = new FakePage(tab);
        HistoryPanelViewModel panel = OpenPanel(tab, page);
        await panel.Idle;
        await panel.SetSelectionAsync([panel.Items[0]]);
        await panel.CompareWithCurrentAsync();
        Assert.True(tab.IsDiffViewOpen);

        panel.Close();

        Assert.Equal(1, page.DiffCloses);
        Assert.False(tab.IsDiffViewOpen);
        Assert.Empty(panel.ViewStatusText);

        panel.Open();
        await panel.Idle;
        tab.NoteDiffView(DiffKind.Disk, 3); // the change banner's Show diff
        Assert.Empty(panel.ViewStatusText);
        panel.Close();
        Assert.Equal(1, page.DiffCloses);
        Assert.True(tab.IsDiffViewOpen);
    }

    [Fact]
    public async Task A_version_no_longer_in_the_store_says_so_and_shows_nothing()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        var page = new FakePage(tab);
        HistoryPanelViewModel panel = OpenPanel(tab, page);
        await panel.Idle;
        File.Delete(Path.Combine(_store.BlobsDirectory, panel.Items[0].Entry.Hash!));

        await panel.SetSelectionAsync([panel.Items[0]]);

        Assert.Empty(page.Versions);
        Assert.Equal("This version is no longer in history (it was cleared or removed).", panel.StatusText);
    }

    // ---- restore ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Restore_puts_the_version_in_as_one_unsaved_replacement_through_the_page_and_the_next_save_is_recorded_as_restored()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "mine\n");
        tab.ApplyEdits([new DocTextEdit(1, 1, 1, 5, "saved")]);
        Assert.True(await tab.SaveAsync(Ct)); // the file now holds "saved"
        await SettleAsync();
        var page = new FakePage(tab);
        HistoryPanelViewModel panel = OpenPanel(tab, page);
        await panel.Idle;
        Assert.Equal("Saved by you | Opened", Kinds(panel));
        await panel.SetSelectionAsync([panel.Items[1]]); // "mine", opened
        Assert.True(panel.CanRestore);

        await panel.RestoreAsync();

        PageReplacement replacement = Assert.Single(page.Replacements); // one doc.applyEdits batch: one undo step in Monaco
        Assert.Equal(ApplyEditsReason.Revert, replacement.Reason);
        Assert.False(replacement.Highlight);
        Assert.True(replacement.WaitWhileBusy);
        Assert.Equal("mine\n", tab.Document.Text);
        Assert.True(tab.IsDirty);
        Assert.Equal("saved\n", File.ReadAllText(tab.FilePath!)); // nothing written
        Assert.Equal(1, page.Closes); // the version view gives the editor back
        Assert.StartsWith("Restored the version from ", panel.StatusText, StringComparison.Ordinal);

        Assert.True(await tab.SaveAsync(Ct));
        await SettleAsync(panel);
        Assert.Equal(HistoryVersionKind.Restored, panel.Items[0].Entry.Kind);
        Assert.Equal("Restored", panel.Items[0].KindText);

        tab.ApplyEdits([new DocTextEdit(1, 1, 1, 1, "more ")]);
        Assert.True(await tab.SaveAsync(Ct));
        await SettleAsync(panel);
        Assert.Equal(HistoryVersionKind.Saved, panel.Items[0].Entry.Kind); // only the save of the restored text counts
    }

    [Fact]
    public async Task Restore_decodes_with_the_tabs_encoding_and_keeps_it()
    {
        byte[] cafe = [0x63, 0x61, 0x66, 0xE9, 0x0A]; // "café\n" in Windows-1252
        DocumentTabViewModel tab = await OpenAsync("w.txt", cafe);
        Assert.Equal(TextEncodingKind.Windows1252, tab.Document.Encoding.Kind);
        await AgentWritesAsync(tab, [0x6F, 0x6C, 0xE9, 0x0A], TimeSpan.FromMinutes(1)); // "olé\n"
        var page = new FakePage(tab);
        HistoryPanelViewModel panel = OpenPanel(tab, page);
        await panel.Idle;

        await panel.SetSelectionAsync([panel.Items[0]]);
        await panel.RestoreAsync();

        Assert.Equal("olé\n", tab.Document.Text);
        Assert.Equal(TextEncodingKind.Windows1252, tab.Document.Encoding.Kind);
        Assert.Empty(_t.Dialogs.Confirms); // valid in the tab's encoding: nothing to ask
    }

    [Fact]
    public async Task Restore_of_bytes_not_valid_in_the_tabs_encoding_asks_first_and_says_how_they_were_read()
    {
        DocumentTabViewModel tab = await OpenAsync("a.txt", "plain\n");
        byte[] utf16 = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("wide\n")];
        await AgentWritesAsync(tab, utf16, TimeSpan.FromMinutes(1));
        var page = new FakePage(tab);
        HistoryPanelViewModel panel = OpenPanel(tab, page);
        await panel.Idle;
        await panel.SetSelectionAsync([panel.Items[0]]);
        TextDocument before = tab.Document;

        _t.Dialogs.ConfirmAnswers.Enqueue(false);
        await panel.RestoreAsync();
        ConfirmRequest asked = Assert.Single(_t.Dialogs.Confirms);
        Assert.Equal("Restore as text?", asked.Title);
        Assert.Contains("is not valid UTF-8", asked.Message, StringComparison.Ordinal);
        Assert.Contains("read as UTF-16 LE", asked.Message, StringComparison.Ordinal);
        Assert.Same(before, tab.Document); // declined: nothing changed
        Assert.Empty(page.Replacements);
        Assert.Equal("Not restored.", panel.StatusText);

        _t.Dialogs.ConfirmAnswers.Enqueue(true);
        await panel.RestoreAsync();
        Assert.Equal("wide\n", tab.Document.Text);
        Assert.Equal(TextEncodingKind.Utf8, tab.Document.Encoding.Kind); // the tab keeps its encoding
        Assert.Contains("It was read as UTF-16 LE", panel.StatusText, StringComparison.Ordinal);
    }

    private static readonly byte[] Cafe1252 = [0x63, 0x61, 0x66, 0xE9, 0x0A]; // "café\n" in Windows-1252

    /// <summary>Opens <paramref name="now"/>, stores <paramref name="version"/> as an outside write, and restores that version.</summary>
    private async Task<(DocumentTabViewModel Tab, HistoryPanelViewModel Panel, FakePage Page)> RestoreIntoAsync(byte[] now, byte[] version, TextEncodingKind? reopenAs = null)
    {
        DocumentTabViewModel tab = await OpenAsync("a.txt", now);
        if (reopenAs is { } kind)
        {
            Assert.True(await tab.ReopenWithEncodingAsync(kind));
        }

        await AgentWritesAsync(tab, version, TimeSpan.FromMinutes(1));
        var page = new FakePage(tab);
        HistoryPanelViewModel panel = OpenPanel(tab, page);
        await panel.Idle;
        await panel.SetSelectionAsync([panel.Items[0]]);
        await panel.RestoreAsync();
        return (tab, panel, page);
    }

    [Fact]
    public async Task Restore_of_a_utf8_version_into_a_windows1252_tab_puts_in_the_text_the_preview_showed()
    {
        (DocumentTabViewModel tab, HistoryPanelViewModel panel, FakePage page) = await RestoreIntoAsync(Cafe1252, Encoding.UTF8.GetBytes("olé café\n"));

        Assert.Equal("olé café\n", Assert.Single(page.Versions).Text); // the preview
        Assert.Equal("olé café\n", tab.Document.Text);
        Assert.Equal(TextEncodingKind.Windows1252, tab.Document.Encoding.Kind);
        Assert.Empty(_t.Dialogs.Confirms); // it says what it is, and it fits: nothing to ask
        Assert.Contains("It was read as UTF-8, its own encoding", panel.StatusText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(TextEncodingKind.Utf8)]
    [InlineData(TextEncodingKind.Utf16LittleEndian)]
    [InlineData(TextEncodingKind.Utf16BigEndian)]
    public async Task Restore_of_a_version_with_a_byte_order_mark_follows_it(TextEncodingKind kind)
    {
        Encoding encoding = kind switch
        {
            TextEncodingKind.Utf8 => new UTF8Encoding(true),
            TextEncodingKind.Utf16LittleEndian => Encoding.Unicode,
            _ => Encoding.BigEndianUnicode,
        };
        byte[] now = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("now\n")];
        (DocumentTabViewModel tab, _, _) = await RestoreIntoAsync(now, [.. encoding.GetPreamble(), .. encoding.GetBytes("été!\n")]);

        Assert.Equal("été!\n", tab.Document.Text);
        Assert.Equal(DocumentEncoding.Utf16LeBom, tab.Document.Encoding);
        Assert.Empty(_t.Dialogs.Confirms);
    }

    [Theory]
    [InlineData("abcd\r\n")]
    [InlineData("caf\u00E9 ok\n")]
    public async Task Restore_of_eight_bit_text_of_even_length_into_a_utf16_tab_is_not_read_as_utf16(string text)
    {
        byte[] version = CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetBytes(text);
        Assert.Equal(0, version.Length % 2); // valid UTF-16 too, as Chinese-looking nonsense
        byte[] now = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("now\n")];
        (DocumentTabViewModel tab, _, _) = await RestoreIntoAsync(now, version);

        Assert.Equal(text, tab.Document.Text);
        Assert.Equal(DocumentEncoding.Utf16LeBom, tab.Document.Encoding);
    }

    [Fact]
    public async Task Restore_of_plain_ascii_into_a_windows1252_tab_says_nothing_about_encodings()
    {
        (DocumentTabViewModel tab, HistoryPanelViewModel panel, _) = await RestoreIntoAsync(Cafe1252, "plain\n"u8.ToArray());

        Assert.Equal("plain\n", tab.Document.Text);
        Assert.Equal(TextEncodingKind.Windows1252, tab.Document.Encoding.Kind);
        Assert.DoesNotContain("read as", panel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Restore_of_text_the_tabs_encoding_cannot_hold_says_so_and_offers_to_change_the_encoding()
    {
        byte[] version = Encoding.UTF8.GetBytes("a → b\n");
        _t.Dialogs.ConfirmAnswers.Enqueue(false);
        (DocumentTabViewModel tab, HistoryPanelViewModel panel, FakePage page) = await RestoreIntoAsync(Cafe1252, version);

        ConfirmRequest asked = Assert.Single(_t.Dialogs.Confirms);
        Assert.Contains("Windows-1252 cannot represent", asked.Message, StringComparison.Ordinal);
        Assert.Contains("U+2192", asked.Message, StringComparison.Ordinal);
        Assert.Contains("UTF-8", asked.Message, StringComparison.Ordinal);
        Assert.Equal("café\n", tab.Document.Text);
        Assert.Empty(page.Replacements);
        Assert.Equal("Not restored.", panel.StatusText);

        _t.Dialogs.ConfirmAnswers.Enqueue(true);
        await panel.RestoreAsync();
        Assert.Equal("a → b\n", tab.Document.Text);
        Assert.Equal(DocumentEncoding.Utf8, tab.Document.Encoding);
        Assert.Equal("UTF-8", tab.EncodingDisplay);
        Assert.Contains("The tab is UTF-8 now", panel.StatusText, StringComparison.Ordinal);
        _t.Dialogs.ConfirmAnswers.Enqueue(true); // overwrite the outside write
        Assert.True(await tab.SaveAsync(Ct));
        Assert.Equal(version, File.ReadAllBytes(tab.FilePath!));
    }

    [Fact]
    public async Task Restore_asks_which_reading_is_right_when_the_bytes_do_not_tell()
    {
        // "Ã©" and "é" in Windows-1252: detection sees damaged UTF-8, but the user reopened the file as Windows-1252.
        byte[] version = [0xC3, 0xA9, 0x20, 0xE9, 0x0A];
        _t.Dialogs.ChoiceAnswers.Enqueue("tab");
        (DocumentTabViewModel tab, HistoryPanelViewModel panel, _) = await RestoreIntoAsync("now\n"u8.ToArray(), version, TextEncodingKind.Windows1252);

        ChoiceRequest asked = Assert.Single(_t.Dialogs.Choices);
        Assert.Equal(["detected", "tab"], asked.Options.Select(o => o.Id));
        Assert.Equal("Ã© é\n", tab.Document.Text);
        Assert.Contains("It was read as Windows-1252", panel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Restore_of_a_binary_version_is_refused_with_a_message_and_restore_is_off_for_a_read_only_tab()
    {
        DocumentTabViewModel tab = await OpenAsync("a.txt", "plain\n");
        await AgentWritesAsync(tab, [0x00, 0x01, 0x02, 0x00, 0xFF, 0x00, 0x13], TimeSpan.FromMinutes(1));
        var page = new FakePage(tab);
        HistoryPanelViewModel panel = OpenPanel(tab, page);
        await panel.Idle;
        await panel.SetSelectionAsync([panel.Items[0]]);

        await panel.RestoreAsync();

        (string title, _) = Assert.Single(_t.Dialogs.Errors);
        Assert.Equal("Cannot restore this version", title);
        Assert.Equal("plain\n", tab.Document.Text);
        Assert.Empty(page.Replacements);

        tab.SetFileReadOnly(true);
        Assert.False(panel.CanRestore);
    }

    [Fact]
    public async Task Restore_overtaken_by_an_edit_keeps_the_edit_and_says_so()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await AgentWritesAsync(tab, "two\n", TimeSpan.FromMinutes(1));
        var page = new FakePage(tab) { Outcome = PageEditOutcome.Overtaken };
        HistoryPanelViewModel panel = OpenPanel(tab, page);
        await panel.Idle;
        await panel.SetSelectionAsync([panel.Items[1]]);

        await panel.RestoreAsync();

        Assert.Equal("one\n", tab.Document.Text); // what the tab held: the page did not commit
        Assert.False(tab.IsDirty);
        Assert.Equal("Not restored: the document changed meanwhile. Your edit is kept.", panel.StatusText);
    }

    // ---- clear --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Clear_this_files_history_asks_and_removes_only_this_files_versions()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        DocumentTabViewModel other = await OpenAsync("b.md", "other\n");
        var page = new FakePage(tab);
        HistoryPanelViewModel panel = OpenPanel(tab, page);
        await panel.Idle;
        Assert.True(panel.CanClear);

        _t.Dialogs.ConfirmAnswers.Enqueue(false);
        await panel.ClearFileHistoryAsync();
        Assert.Single(panel.Items);

        _t.Dialogs.ConfirmAnswers.Enqueue(true);
        await panel.ClearFileHistoryAsync();
        await SettleAsync(panel);

        Assert.Equal("Clear this file's history?", _t.Dialogs.Confirms[^1].Title);
        Assert.Empty(panel.Items);
        Assert.Equal("This file's history was cleared.", panel.StatusText);
        Assert.Single((await _store.ListAsync(other.FilePath!, Ct)).Entries);
        Assert.Equal("one\n", File.ReadAllText(tab.FilePath!)); // the file itself is untouched
    }

    // ---- command, layout, settings ------------------------------------------------------------------------------------

    [Fact]
    public async Task The_view_history_command_toggles_the_active_tabs_panel_and_makes_it_the_last_focus_region()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        Assert.True(_t.App.Commands.TryGet(CommandIds.ViewHistory, out FolioCommand? command));
        Assert.Equal("Ctrl+Alt+H", command!.DefaultGesture);
        Assert.Equal(1, _t.App.Commands.Commands.Count(c => c.DefaultGesture == "Ctrl+Alt+H"));

        await _t.App.Commands.ExecuteAsync(CommandIds.ViewHistory, cancellationToken: Ct);
        Assert.True(tab.HistoryPanel.IsOpen);
        Assert.True(tab.IsHistoryPanelOpen);
        FocusLayout layout = FocusRegions.LayoutOf(_t.App.MostRecentWindow!, pageLive: true, page: null);
        Assert.Equal(FocusRegion.History, FocusRegions.Visible(layout)[^1]);
        Assert.Equal(FocusRegion.TabStrip, FocusRegions.Next(FocusRegions.Visible(layout), FocusRegion.History, forward: true));

        await _t.App.Commands.ExecuteAsync(CommandIds.ViewHistory, cancellationToken: Ct);
        Assert.False(tab.HistoryPanel.IsOpen);
        Assert.DoesNotContain(FocusRegion.History, FocusRegions.Visible(FocusRegions.LayoutOf(_t.App.MostRecentWindow!, pageLive: true, page: null)));
    }

    [Fact]
    public async Task Settings_measure_the_space_used_and_clear_all_history_after_asking()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md", "one\n");
        await AgentWritesAsync(tab, "two\n", TimeSpan.FromMinutes(1));
        HistoryPanelViewModel panel = OpenPanel(tab);
        await panel.Idle;
        using var settings = new SettingsViewModel(_settings.Store, _t.Dispatcher, _t.Dialogs, services: new SettingsWindowServices
        {
            HistoryFolder = Capture.Store.RootDirectory,
            GetHistorySpaceUsed = () => Capture.Store.GetSpaceUsedAsync(),
            ClearHistory = () => Capture.ClearAllAsync(),
        });
        await settings.HistoryIdle;

        Assert.True(settings.HasHistoryService);
        Assert.Equal(_store.RootDirectory, settings.HistoryFolderText);
        HistorySpaceUsed used = await _store.GetSpaceUsedAsync(Ct);
        Assert.Equal($"{HistoryItemViewModel.FormatBytes(used.TotalBytes)} used, for 1 file.", settings.HistorySpaceText);
        Assert.True(settings.ClearHistoryCommand.CanExecute(null));

        _t.Dialogs.ConfirmAnswers.Enqueue(true);
        await settings.ClearHistoryCommand.ExecuteAsync(null);
        await settings.HistoryIdle;
        await SettleAsync(panel);

        Assert.Equal("Clear all local history?", _t.Dialogs.Confirms[^1].Title);
        Assert.Equal("History cleared.", settings.HistoryStatusText);
        Assert.Equal("Nothing stored yet.", settings.HistorySpaceText);
        Assert.Empty(panel.Items); // open panels follow
        Assert.Equal("two\n", File.ReadAllText(tab.FilePath!));
    }

    [Fact]
    public void Settings_without_a_history_service_hide_the_stored_history_card()
    {
        using var settings = new SettingsViewModel(_settings.Store, _t.Dispatcher, _t.Dialogs);
        Assert.False(settings.HasHistoryService);
        Assert.False(settings.Rows["#historyStorage"].IsVisible);
        Assert.False(settings.ClearHistoryCommand.CanExecute(null));
        Assert.True(settings.Rows["history.enabled"].IsVisible);
    }

    /// <summary>The editor page as the panel sees it: records the version views, the diffs and the replacements it is sent.</summary>
    private sealed class FakePage(DocumentTabViewModel tab) : IEditorPageLink
    {
        public List<HistoryVersion> Versions { get; } = [];

        public List<(HistoryVersion Left, HistoryVersion Right, bool OnlyEncoding)> Diffs { get; } = [];

        public List<PageReplacement> Replacements { get; } = [];

        public int Closes { get; private set; }

        /// <summary>The comparisons with the live buffer, whose changes can be put back (ADR 0868).</summary>
        public List<(string Text, string Label)> Comparisons { get; } = [];

        public int DiffCloses { get; private set; }

        public Task<bool> OpenComparisonAsync(string versionText, string label, CancellationToken cancellationToken)
        {
            Comparisons.Add((versionText, label));
            tab.NoteHistoryView(null, 0, 0); // the page shows one of them at a time
            tab.NoteDiffView(DiffKind.History, null);
            return Task.FromResult(true);
        }

        public void ReportComparison(int changeCount) => tab.NoteDiffView(DiffKind.History, changeCount);

        public void CloseDiff()
        {
            DiffCloses++;
            tab.NoteDiffView(null, null);
        }

        /// <summary>What a replacement ends in; Applied commits it as the page's echo would.</summary>
        public PageEditOutcome Outcome { get; set; } = PageEditOutcome.Applied;

        public Task<HistoryViewKind?> OpenVersionAsync(HistoryVersion version, CancellationToken cancellationToken)
        {
            Versions.Add(version);
            tab.NoteDiffView(null, null);
            tab.NoteHistoryView(HistoryViewKind.Rendered, 0, 0);
            return Task.FromResult<HistoryViewKind?>(HistoryViewKind.Rendered);
        }

        public Task<HistoryViewKind?> OpenVersionDiffAsync(HistoryVersion older, HistoryVersion newer, bool differOnlyInEncoding, CancellationToken cancellationToken)
        {
            Diffs.Add((older, newer, differOnlyInEncoding));
            tab.NoteDiffView(null, null); // the page closes a comparison with the buffer
            tab.NoteHistoryView(HistoryViewKind.Diff, 0, 0);
            return Task.FromResult<HistoryViewKind?>(HistoryViewKind.Diff);
        }

        public void ReportDiff(int changeCount, int currentChange = 0) => tab.NoteHistoryView(HistoryViewKind.Diff, changeCount, currentChange);

        public void CloseHistoryView()
        {
            Closes++;
            tab.NoteHistoryView(null, 0, 0);
        }

        public Task<PageEditOutcome> ReplaceThroughPageAsync(PageReplacement replacement, CancellationToken cancellationToken)
        {
            Replacements.Add(replacement);
            if (Outcome == PageEditOutcome.Applied)
            {
                replacement.Commit();
            }

            return Task.FromResult(Outcome);
        }

        public Task<Folio.Core.Changes.ReloadOutcome> ApplyReloadAsync(TextDocument reloaded, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> OpenDiffAsync(string diskText, string? diskLabel, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<HtmlExportAttempt> ExportHtmlAsync(ThemeMode? theme, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RichCopyAttempt> CopyRichSelectionAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Folio.Core.Ipc.RenderReport> RenderReportAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
