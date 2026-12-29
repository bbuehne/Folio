using System.Text;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.History;
using Folio.Core.Paths;
using Folio.Core.Text;
using Folio.Core.Watching;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Settings;
using Xunit;
using DocTextEdit = Folio.Core.Documents.TextEdit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// Changes, Show What Changed (folio-d64.5, ADR 0868): the version before the newest outside write against the tab's text, with
/// changes that can be put back, at any time after the write; and, when there is nothing to show, the reason in the status bar
/// (<see cref="DocumentTabViewModel.WhatChangedText"/>), never a dialog.
/// </summary>
public sealed class ShowWhatChangedTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly FakeTimeProvider _time = new();
    private readonly SettingsHarness _settings = new();
    private readonly HistoryStore _store;
    private readonly HistoryRecorder _recorder;

    public ShowWhatChangedTests()
    {
        _t.App.AttachSettings(_settings.Store, new FakeSettingsPresenter(), _time);
        AppPaths paths = AppPaths.Resolve(_t.Temp.File("history-data"), _ => null, _ => throw new InvalidOperationException("no real folders in tests"));
        _store = HistoryStore.For(paths, clock: _time);
        _recorder = new HistoryRecorder(_store, clock: _time);
        _t.App.AttachHistory(_recorder);
    }

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose()
    {
        _recorder.ShutdownAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
        _t.Dispose();
        _settings.Dispose();
    }

    private async Task<(DocumentTabViewModel Tab, ComparisonPage Page)> OpenAsync(string name, string text)
    {
        string path = _t.Temp.Write(name, Encoding.UTF8.GetBytes(text));
        WindowViewModel window = _t.App.MostRecentWindow ?? _t.App.NewWindow();
        DocumentTabViewModel tab = (await window.OpenDocumentAsync(path, Ct)).Tab!;
        await _recorder.WhenIdleAsync(Ct);
        var page = new ComparisonPage(tab);
        tab.PageLink = page;
        return (tab, page);
    }

    private async Task AgentWritesAsync(DocumentTabViewModel tab, string text, string before)
    {
        _time.Advance(TimeSpan.FromMinutes(1));
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        File.WriteAllBytes(tab.FilePath!, bytes);
        var snapshot = new FileContentSnapshot(ContentHash.Compute(bytes), bytes.Length, File.GetLastWriteTimeUtc(tab.FilePath!), bytes);
        Assert.True(_t.App.History!.External(new FileChange(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Changed, ContentHash.Compute(Encoding.UTF8.GetBytes(before)), snapshot)));
        await _recorder.WhenIdleAsync(Ct);
    }

    private async Task RunAsync() =>
        Assert.Equal(CommandExecutionResult.Executed, await _t.App.Commands.ExecuteAsync(CommandIds.ViewShowWhatChanged, null, Ct));

    [Fact]
    public void It_is_in_the_palette_without_a_default_shortcut_and_needs_a_tab()
    {
        FolioCommand command = _t.App.Commands.Commands.Single(c => c.Id == CommandIds.ViewShowWhatChanged);

        Assert.Null(command.DefaultGesture);
        Assert.Null(command.ScopedGesture);
        Assert.False(command.IsEnabled);
        Assert.StartsWith("View: Show What Changed", new CommandPaletteViewModel(_t.App.Commands).Items.Single(i => i.Id == command.Id).AccessibleName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task It_compares_the_version_before_the_newest_outside_write_with_the_buffer_hours_later()
    {
        (DocumentTabViewModel tab, ComparisonPage page) = await OpenAsync("a.md", "one\n");
        await AgentWritesAsync(tab, "two\n", before: "one\n");
        await AgentWritesAsync(tab, "three\n", before: "two\n");
        _time.Advance(TimeSpan.FromHours(5));
        await _recorder.WhenIdleAsync(Ct); // the hourly clean-up has run: these versions are not old by the clock that dated them

        await RunAsync();

        // It failed once on CI without saying what the command had answered.
        Assert.True(page.Comparisons.Count == 1, $"{page.Comparisons.Count} comparisons; the command says '{tab.WhatChangedText}'; {_recorder.Counts}");
        (string text, string label) = page.Comparisons[0];
        Assert.Equal("two\n", text);
        Assert.StartsWith("Before the outside write at ", label, StringComparison.Ordinal);
        Assert.Empty(page.ReadOnlyDiffs);
        Assert.Empty(tab.WhatChangedText);
        Assert.True(tab.IsDiffViewOpen);
        Assert.False(tab.IsHistoryPanelOpen);
        Assert.Empty(_t.Dialogs.Errors);
    }

    [Fact]
    public async Task A_write_of_another_day_is_named_with_its_date()
    {
        (DocumentTabViewModel tab, ComparisonPage page) = await OpenAsync("a.md", "one\n");
        await AgentWritesAsync(tab, "two\n", before: "one\n");
        DateTimeOffset written = _time.GetUtcNow().ToLocalTime();
        var culture = System.Globalization.CultureInfo.CurrentCulture;

        await RunAsync();
        _time.Advance(TimeSpan.FromDays(3));
        await RunAsync();

        Assert.Equal(
            ["Before the outside write at " + written.ToString("HH:mm:ss", culture), "Before the outside write at " + written.ToString("d MMM HH:mm:ss", culture)],
            page.Comparisons.Select(c => c.Label));
    }

    [Fact]
    public async Task An_untitled_document_is_told_to_be_saved_first()
    {
        DocumentTabViewModel tab = _t.App.NewWindow().NewDocument();

        await RunAsync();

        Assert.Equal("Save this document first: Folio keeps the history of saved files only.", tab.WhatChangedText);
        Assert.Empty(_t.Dialogs.Errors);
    }

    [Fact]
    public async Task Without_an_outside_write_it_says_so_until_the_text_changes()
    {
        (DocumentTabViewModel tab, ComparisonPage page) = await OpenAsync("a.md", "one\n");

        await RunAsync();

        Assert.Equal("No change from outside Folio is in this file's history yet.", tab.WhatChangedText);
        Assert.Empty(page.Comparisons);
        tab.ApplyEdits([new DocTextEdit(1, 1, 1, 1, "x")]);
        Assert.Empty(tab.WhatChangedText);
    }

    [Fact]
    public async Task With_history_off_or_an_excluded_file_it_says_that()
    {
        (DocumentTabViewModel secret, _) = await OpenAsync(".env", "KEY=1\n");
        await RunAsync();
        Assert.Equal("History is off for files named like .env, so earlier text is not kept.", secret.WhatChangedText);

        _settings.Store.Update(s => s with { History = s.History with { Enabled = false } });
        (DocumentTabViewModel tab, _) = await OpenAsync("a.md", "one\n");
        await RunAsync();
        Assert.Equal("Local history is off (Settings, Files), so earlier text is not kept.", tab.WhatChangedText);
    }

    [Fact]
    public async Task When_the_earlier_version_is_gone_or_there_is_no_page_it_says_that()
    {
        (DocumentTabViewModel tab, ComparisonPage page) = await OpenAsync("a.md", "one\n");
        await AgentWritesAsync(tab, "two\n", before: "one\n");
        tab.PageLink = null;
        await RunAsync();
        Assert.Equal("The editor could not show the changes. Try again once the document has loaded.", tab.WhatChangedText);

        tab.PageLink = page;
        File.Delete(Path.Combine(_store.BlobsDirectory, ContentHash.Compute(Encoding.UTF8.GetBytes("one\n"))));
        await RunAsync();
        Assert.Equal("The text before the last change from outside Folio is not in this file's history.", tab.WhatChangedText);
        Assert.Empty(page.Comparisons);
    }

    [Fact]
    public async Task A_read_only_comparison_says_why_until_it_is_closed()
    {
        (DocumentTabViewModel tab, ComparisonPage page) = await OpenAsync("a.md", "one\n");
        // Windows-1252 bytes in a file whose tab is UTF-8: not the tab's encoding, so nothing of it may go into the buffer.
        _time.Advance(TimeSpan.FromMinutes(1));
        byte[] legacy = [0x63, 0x61, 0x66, 0xE9, 0x0A];
        var snapshot = new FileContentSnapshot(ContentHash.Compute(legacy), legacy.Length, DateTime.UtcNow, legacy);
        Assert.True(_t.App.History!.External(new FileChange(_time.GetUtcNow(), tab.FilePath!, FileChangeKind.Changed, null, snapshot)));
        await _recorder.WhenIdleAsync(Ct);
        await AgentWritesAsync(tab, "two\n", before: "never kept\n");

        await RunAsync();

        Assert.Empty(page.Comparisons);
        Assert.Equal("caf\u00E9\n", Assert.Single(page.ReadOnlyDiffs).Text);
        Assert.StartsWith("Read-only: ", tab.WhatChangedText, StringComparison.Ordinal);
        tab.NoteHistoryView(null, 0, 0); // closed in the page
        Assert.Empty(tab.WhatChangedText);
    }
}

/// <summary>An editor page that records the comparisons it is asked for and tells the tab what it shows, as the session does.</summary>
internal sealed class ComparisonPage(DocumentTabViewModel tab) : IEditorPageLink
{
    /// <summary>The comparisons whose changes can be put back.</summary>
    public List<(string Text, string Label)> Comparisons { get; } = [];

    /// <summary>The left sides of the read-only diffs.</summary>
    public List<HistoryVersion> ReadOnlyDiffs { get; } = [];

    public Task<bool> OpenComparisonAsync(string versionText, string label, CancellationToken cancellationToken)
    {
        Comparisons.Add((versionText, label));
        tab.NoteHistoryView(null, 0, 0);
        tab.NoteDiffView(DiffKind.History, null);
        return Task.FromResult(true);
    }

    public Task<HistoryViewKind?> OpenVersionDiffAsync(HistoryVersion older, HistoryVersion newer, bool differOnlyInEncoding, CancellationToken cancellationToken)
    {
        ReadOnlyDiffs.Add(older);
        tab.NoteHistoryView(HistoryViewKind.Diff, 0, 0);
        return Task.FromResult<HistoryViewKind?>(HistoryViewKind.Diff);
    }

    public Task<Folio.Core.Changes.ReloadOutcome> ApplyReloadAsync(TextDocument reloaded, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<PageEditOutcome> ReplaceThroughPageAsync(PageReplacement replacement, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<bool> OpenDiffAsync(string diskText, string? diskLabel, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<HtmlExportAttempt> ExportHtmlAsync(ThemeMode? theme, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<RichCopyAttempt> CopyRichSelectionAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Folio.Core.Ipc.RenderReport> RenderReportAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
}
