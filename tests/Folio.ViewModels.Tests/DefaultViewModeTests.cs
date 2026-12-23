using Folio.Core.Documents;
using Folio.Core.Paths;
using Folio.Core.Session;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Documents;
using Folio.ViewModels.QuickOpen;
using Folio.ViewModels.Session;
using Folio.ViewModels.Shell;
using Folio.ViewModels.Workspace;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>
/// <c>view.defaultMode</c> (folio-4x5.15, ADR 0733): every route that opens a file from disk starts it in the setting's view when
/// the format offers it, else raw; restored tabs keep their mode; untitled tabs are raw; line reveals show the editor.
/// </summary>
public sealed class DefaultViewModeTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly SettingsHarness _settings = new();

    public DefaultViewModeTests()
    {
        _t.App.AttachSettings(_settings.Store, new FakeSettingsPresenter());
    }

    public void Dispose()
    {
        _t.Dispose();
        _settings.Dispose();
    }

    private void SetDefault(DefaultViewMode mode) =>
        Assert.True(_settings.Store.Update(s => s with { View = s.View with { DefaultMode = mode } }).Success);

    private async Task<DocumentTabViewModel> OpenAsync(string name, string text = "# a\n")
    {
        WindowViewModel window = _t.App.MostRecentWindow ?? _t.App.NewWindow();
        OpenDocumentResult result = await window.OpenDocumentAsync(_t.Temp.Write(name, text), Ct);
        Assert.Equal(OpenStatus.Opened, result.Status);
        return result.Tab!;
    }

    // ---- the policy ----

    [Fact]
    public async Task Without_settings_attached_a_markdown_file_opens_rendered()
    {
        using var t = new TestApp(); // no settings store: the documented default applies
        DocumentTabViewModel tab = (await t.App.NewWindow().OpenDocumentAsync(t.Temp.Write("a.md", "# a\n"), Ct)).Tab!;

        Assert.Equal(ViewMode.Rendered, tab.ViewMode);
    }

    [Theory]
    [InlineData("a.md", DefaultViewMode.Rendered, ViewMode.Rendered)]
    [InlineData("a.md", DefaultViewMode.Split, ViewMode.Split)]
    [InlineData("a.md", DefaultViewMode.Raw, ViewMode.Raw)]
    [InlineData("a.html", DefaultViewMode.Rendered, ViewMode.Rendered)]
    [InlineData("a.html", DefaultViewMode.Split, ViewMode.Split)]
    [InlineData("a.csv", DefaultViewMode.Rendered, ViewMode.Rendered)]
    [InlineData("a.tsv", DefaultViewMode.Split, ViewMode.Split)]
    [InlineData("a.log", DefaultViewMode.Rendered, ViewMode.Rendered)] // the log view (ADR 0874)
    [InlineData("a.log", DefaultViewMode.Raw, ViewMode.Raw)]
    [InlineData("a.jsonl", DefaultViewMode.Rendered, ViewMode.Rendered)]
    [InlineData("a.jsonl", DefaultViewMode.Split, ViewMode.Split)]
    [InlineData("a.ipynb", DefaultViewMode.Rendered, ViewMode.Rendered)] // the notebook view (ADR 0875)
    [InlineData("a.ipynb", DefaultViewMode.Raw, ViewMode.Raw)]
    [InlineData("a.ipynb", DefaultViewMode.Split, ViewMode.Split)]
    [InlineData("a.txt", DefaultViewMode.Rendered, ViewMode.Raw)]
    [InlineData("a.txt", DefaultViewMode.Split, ViewMode.Raw)]
    [InlineData("a.tex", DefaultViewMode.Rendered, ViewMode.Rendered)] // the compiled PDF (ADR 0201, 0203); was Raw under ADR 0200
    [InlineData("a.json", DefaultViewMode.Split, ViewMode.Raw)]
    [InlineData("a.unknownext", DefaultViewMode.Rendered, ViewMode.Raw)]
    public async Task A_file_opens_in_the_setting_when_its_format_offers_it_else_raw(string name, DefaultViewMode setting, ViewMode expected)
    {
        SetDefault(setting);

        DocumentTabViewModel tab = await OpenAsync(name, "a,b\n1,2\n");

        Assert.Equal(expected, tab.ViewMode);
    }

    [Fact]
    public async Task A_markdown_csv_or_html_file_above_the_preview_limit_opens_raw()
    {
        Assert.True(_settings.Store.Update(s => s with { LargeFile = s.LargeFile with { PreviewThresholdBytes = LargeFileSettings.MinPreviewThresholdBytes } }).Success);
        string big = new('x', (int)LargeFileSettings.MinPreviewThresholdBytes + 1);
        string exact = new('x', (int)LargeFileSettings.MinPreviewThresholdBytes);

        Assert.Equal(ViewMode.Raw, (await OpenAsync("big.md", big)).ViewMode);
        Assert.Equal(ViewMode.Raw, (await OpenAsync("big.csv", big)).ViewMode);
        Assert.Equal(ViewMode.Raw, (await OpenAsync("big.log", big)).ViewMode);
        Assert.Equal(ViewMode.Raw, (await OpenAsync("big.jsonl", big)).ViewMode);
        Assert.Equal(ViewMode.Raw, (await OpenAsync("big.ipynb", big)).ViewMode);
        Assert.Equal(ViewMode.Rendered, (await OpenAsync("exact.md", exact)).ViewMode); // the page's rule: above, not at
        Assert.Equal(ViewMode.Raw, (await OpenAsync("big.html", big)).ViewMode); // ADR 0804: the same limit for HTML
        Assert.Equal(ViewMode.Rendered, (await OpenAsync("exact.html", exact)).ViewMode);

        SetDefault(DefaultViewMode.Split);
        Assert.Equal(ViewMode.Raw, (await OpenAsync("big2.md", big)).ViewMode);
    }

    [Fact]
    public void The_preview_limit_counts_utf8_bytes_like_the_page()
    {
        Assert.False(OpenViewMode.ExceedsPreviewLimit(new string('x', 10), 10));
        Assert.True(OpenViewMode.ExceedsPreviewLimit(new string('x', 11), 10));
        Assert.True(OpenViewMode.ExceedsPreviewLimit(new string('é', 6), 10)); // 12 bytes in 6 units
        Assert.False(OpenViewMode.ExceedsPreviewLimit(new string('é', 5), 10)); // exactly 10 bytes
        Assert.True(OpenViewMode.ExceedsPreviewLimit("\U0001F600\U0001F600\U0001F600", 10)); // 12 bytes in 6 units
    }

    [Fact]
    public async Task A_settings_change_applies_to_the_next_open_and_leaves_open_tabs_alone()
    {
        DocumentTabViewModel first = await OpenAsync("a.md");
        SetDefault(DefaultViewMode.Raw);
        DocumentTabViewModel second = await OpenAsync("b.md");

        Assert.Equal(ViewMode.Rendered, first.ViewMode);
        Assert.Equal(ViewMode.Raw, second.ViewMode);
    }

    [Fact]
    public async Task Opening_a_file_that_is_already_open_keeps_its_view()
    {
        DocumentTabViewModel tab = await OpenAsync("a.md");
        tab.ViewMode = ViewMode.Raw;

        OpenDocumentResult again = await _t.App.MostRecentWindow!.OpenDocumentAsync(tab.FilePath!, Ct);

        Assert.Equal(OpenStatus.Activated, again.Status);
        Assert.Equal(ViewMode.Raw, tab.ViewMode);
    }

    [Fact]
    public void A_new_untitled_document_is_raw()
    {
        SetDefault(DefaultViewMode.Split);

        DocumentTabViewModel tab = _t.App.NewWindow().NewDocument();

        Assert.Equal(ViewMode.Raw, tab.ViewMode);
    }

    // ---- every open route ----

    [Fact]
    public async Task The_open_dialog_uses_the_setting()
    {
        SetDefault(DefaultViewMode.Split);
        _t.App.NewWindow();
        _t.Dialogs.OpenAnswers.Enqueue([_t.Temp.Write("a.md", "# a\n")]);

        await _t.App.Commands.ExecuteAsync(CommandIds.FileOpen, null, Ct);

        Assert.Equal(ViewMode.Split, _t.App.MostRecentWindow!.ActiveTab!.ViewMode);
    }

    [Fact]
    public async Task Recent_files_use_the_setting()
    {
        _t.App.NewWindow();
        string path = _t.Temp.Write("a.md", "# a\n");

        await _t.App.Commands.ExecuteAsync(CommandIds.FileOpenRecent, path, Ct);

        Assert.Equal(ViewMode.Rendered, _t.App.MostRecentWindow!.ActiveTab!.ViewMode);
    }

    [Fact]
    public async Task Command_line_second_instance_pipe_and_drop_paths_use_the_setting()
    {
        // OpenPathsAsync is the route of the command line, a second launch, the instance pipe and dropped files.
        SetDefault(DefaultViewMode.Split);
        string md = _t.Temp.Write("a.md", "# a\n");
        string txt = _t.Temp.Write("b.txt", "b\n");

        IReadOnlyList<OpenDocumentResult> results = await _t.App.OpenPathsAsync([md, txt], newWindow: true, Ct);

        Assert.Equal(ViewMode.Split, results[0].Tab!.ViewMode);
        Assert.Equal(ViewMode.Raw, results[1].Tab!.ViewMode);
    }

    [Fact]
    public async Task Link_navigation_uses_the_setting()
    {
        DocumentTabViewModel from = await OpenAsync("from.md", "[b](b.md)\n");
        string b = _t.Temp.Write("b.md", "# b\n");

        await _t.App.OpenLinkedDocumentAsync(from, b, "b");

        DocumentTabViewModel tab = _t.App.MostRecentWindow!.ActiveTab!;
        Assert.Equal(b, tab.FilePath);
        Assert.Equal(ViewMode.Rendered, tab.ViewMode); // a heading fragment is revealed in the preview (ADR 0284)
    }

    [Fact]
    public async Task Quick_open_uses_the_setting()
    {
        var presenter = new CapturingQuickOpenPresenter();
        _t.App.AttachQuickOpen(presenter);
        string root = _t.Temp.File("ws");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "notes.md"), "# notes\n");
        WindowViewModel window = _t.App.NewWindow();
        await window.OpenFolderAsync(root);
        await window.Workspace!.FileIndex.WhenIdleAsync(Ct);

        _t.App.ShowQuickOpen();
        QuickOpenViewModel model = Assert.Single(presenter.Shown);
        // The folder is indexed in the background; search again until the file is listed (bounded, no fixed sleep).
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        for (int attempt = 0; model.SelectedItem is null; attempt++)
        {
            Assert.True(DateTime.UtcNow < deadline, "Quick Open never listed notes.md: " + model.StatusText);
            await window.Workspace.FileIndex.WhenIdleAsync(Ct);
            model.Query = attempt % 2 == 0 ? "notes" : "note";
            await model.WhenIdleAsync(Ct);
            _t.Dispatcher.Pump();
        }

        Assert.True(await model.OpenSelectedAsync());

        Assert.Equal(Path.Combine(root, "notes.md"), window.ActiveTab!.FilePath);
        Assert.Equal(ViewMode.Rendered, window.ActiveTab.ViewMode);
        model.Dispose();
    }

    [Fact]
    public async Task The_workspace_tree_uses_the_setting()
    {
        SetDefault(DefaultViewMode.Split);
        string root = _t.Temp.File("ws");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "notes.md"), "# notes\n");
        WindowViewModel window = _t.App.NewWindow();
        await window.OpenFolderAsync(root);
        WorkspaceViewModel workspace = window.Workspace!;
        await workspace.WhenIdleAsync(Ct);

        await workspace.OpenAsync(Assert.Single(workspace.Items));

        Assert.Equal(ViewMode.Split, window.ActiveTab!.ViewMode);
    }

    [Fact]
    public async Task A_find_in_files_match_opens_with_the_editor_shown()
    {
        string root = _t.Temp.File("ws");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "notes.md"), "intro\nthe target\n");
        WindowViewModel window = _t.App.NewWindow();
        await window.OpenFolderAsync(root);
        Search.FindInFilesViewModel vm = window.FindInFiles;

        _t.Dispatcher.Deferred = true;
        vm.Open("target");
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        while (!(vm.WhenIdle.IsCompleted && vm.Files.Count == 1))
        {
            _t.Dispatcher.Pump();
            Assert.True(DateTime.UtcNow < deadline, "the search did not finish");
            await Task.Delay(5, Ct);
        }

        _t.Dispatcher.Pump();
        _t.Dispatcher.Deferred = false;

        DocumentTabViewModel? tab = await vm.OpenMatchAsync(Assert.Single(vm.Files).Matches[0]);

        // The default is Rendered, but a line reveal needs the editor: Split (ADR 0506, 0733).
        Assert.Equal(ViewMode.Split, tab!.ViewMode);
        Assert.Equal(2, tab.PendingRevealLine);
    }

    // ---- restore and explicit modes ----

    [Fact]
    public async Task Restored_tabs_keep_their_saved_view()
    {
        SetDefault(DefaultViewMode.Rendered);
        string dataDir = _t.Temp.File("appdata");
        AppPaths paths = AppPaths.Resolve(dataDir, _ => null, _ => dataDir);
        string rawPath = _t.Temp.Write("raw.md", "raw\n");
        string splitPath = _t.Temp.Write("split.md", "split\n");
        TextDocument raw = (await DocumentFile.LoadAsync(rawPath, cancellationToken: Ct)).Document!;
        TextDocument split = (await DocumentFile.LoadAsync(splitPath, cancellationToken: Ct)).Document!;
        using (var writer = new SessionStore(paths))
        {
            await writer.ExitAsync(new SessionSnapshot(
            [
                new WindowSnapshot(null,
                [
                    new TabSnapshot(Guid.NewGuid().ToString("N"), raw, false) { Path = rawPath, ViewMode = "raw" },
                    new TabSnapshot(Guid.NewGuid().ToString("N"), split, false) { Path = splitPath, ViewMode = "split" },
                ], ActiveTabIndex: 0),
            ]), Ct);
        }

        using var reader = new SessionStore(paths);
        SessionRestoreResult result = await reader.RestoreAsync(Ct);
        using var session = new SessionCoordinator(_t.App, new FakePersistence(), _t.Dispatcher);
        await session.RestoreAsync(result, [new PlacementRect(0, 0, 1920, 1040)], Ct);

        WindowViewModel w = Assert.Single(_t.App.Windows);
        Assert.Equal([ViewMode.Raw, ViewMode.Split], w.Tabs.Select(x => x.ViewMode));
    }

    [Fact]
    public async Task A_mode_set_after_opening_wins()
    {
        // Automation (open-window viewMode), Folio.Snap and folio mcp open (viewMode) set the tab's mode after the open.
        DocumentTabViewModel tab = await OpenAsync("a.md");
        tab.ViewMode = ViewMode.Raw;

        Assert.Equal(ViewMode.Raw, tab.ViewMode);
    }

    // ---- line reveals ----

    [Fact]
    public async Task Showing_the_editor_for_a_reveal_turns_rendered_into_split_and_leaves_raw_and_split()
    {
        DocumentTabViewModel rendered = await OpenAsync("a.md");
        rendered.ShowEditorForReveal();
        Assert.Equal(ViewMode.Split, rendered.ViewMode);

        DocumentTabViewModel raw = await OpenAsync("b.md");
        raw.ViewMode = ViewMode.Raw;
        raw.ShowEditorForReveal();
        Assert.Equal(ViewMode.Raw, raw.ViewMode);

        DocumentTabViewModel text = await OpenAsync("c.txt", "c\n");
        text.ShowEditorForReveal();
        Assert.Equal(ViewMode.Raw, text.ViewMode);
    }

    private sealed class CapturingQuickOpenPresenter : IQuickOpenPresenter
    {
        public List<QuickOpenViewModel> Shown { get; } = [];

        public void Show(QuickOpenViewModel viewModel) => Shown.Add(viewModel);
    }
}
