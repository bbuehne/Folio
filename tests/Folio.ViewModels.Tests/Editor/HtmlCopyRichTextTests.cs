using System.Text;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Export;
using Folio.Core.Preview;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static Folio.ViewModels.Tests.WindowViewModelTests;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// Copy as Rich Text of an HTML document (folio-u6y.8, ADR 0623) from the tab down to the clipboard seam: the isolated view's
/// answer (a fake <see cref="IHtmlViewSelection"/> returning what the fixed script would) is cleaned by Core, its images decided
/// by the view's own folder rules, and CF_HTML, RTF and CRLF text reach <see cref="Shell.IClipboard"/>. A text field's selection
/// is plain text; nothing selected is quiet for the view's Ctrl+C and told for the command; failures leave the clipboard alone.
/// </summary>
public sealed class HtmlCopyRichTextTests : IDisposable
{
    private static readonly byte[] Png =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R',
        0, 0, 0, 4, 0, 0, 0, 2, 8, 6, 0, 0, 0, 1, 2,
    ];

    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeDispatcher _dispatcher = new();
    private readonly FakeClipboard _clipboard = new();
    private readonly FakeSelection _view = new();
    private HtmlPreviewSession? _session;
    private DocumentTabViewModel? _tab;
    private string _path = "";

    public void Dispose()
    {
        _session?.Dispose();
        _dir.Dispose();
    }

    private sealed class FakeSelection : IHtmlViewSelection
    {
        public string? Answer { get; set; }

        public int Reads { get; private set; }

        public Task<string?> ReadSelectionJsonAsync(CancellationToken cancellationToken)
        {
            Reads++;
            return Task.FromResult(Answer);
        }
    }

    private async Task<DocumentTabViewModel> StartAsync(string text = "<h1>Report</h1><p><img src=\"images/chart.png\" alt=\"chart\"></p>", bool attach = true)
    {
        string folder = Path.Combine(_dir.Path, "site");
        Directory.CreateDirectory(Path.Combine(folder, "images"));
        await File.WriteAllBytesAsync(Path.Combine(folder, "images", "chart.png"), Png, TestContext.Current.CancellationToken);
        _path = Path.Combine(folder, "index.html");
        await File.WriteAllBytesAsync(_path, Encoding.UTF8.GetBytes(text), TestContext.Current.CancellationToken);
        DocumentLoadResult load = await DocumentFile.LoadAsync(_path, cancellationToken: TestContext.Current.CancellationToken);
        _tab = new DocumentTabViewModel(load.Document!, _dialogs);
        _tab.ViewMode = Documents.ViewMode.Rendered;
        var context = new EditorHostContext(
            new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, new CommandRegistry(), "en-US", _clipboard);
        _session = new HtmlPreviewSession(_tab, context, _dispatcher, NullLogger.Instance);
        if (attach) _session.AttachSelectionReader(_view);
        return _tab;
    }

    private static string Selection(string html) =>
        "{\"kind\":\"selection\",\"html\":" + System.Text.Json.JsonSerializer.Serialize(html) + "}";

    [Fact]
    public async Task The_selection_is_cleaned_and_its_folder_image_resolved_by_the_views_rules()
    {
        DocumentTabViewModel tab = await StartAsync();
        byte[] source = await File.ReadAllBytesAsync(_path, TestContext.Current.CancellationToken);
        _view.Answer = Selection("<h1 onclick=\"x()\" style=\"color:red\">Report</h1><script>steal()</script><p><img src=\"images/chart.png\" alt=\"chart\" onerror=\"x()\"></p>");

        Assert.True(tab.CanCopyRichText);
        Assert.True(await tab.CopyRichTextAsync(TestContext.Current.CancellationToken));

        Shell.ClipboardRichText placed = _clipboard.RichText!;
        string fileUrl = new Uri(Path.Combine(_dir.Path, "site", "images", "chart.png")).AbsoluteUri;
        CfHtmlDocument html = CfHtml.Parse(placed.CfHtml);
        Assert.Equal($"<div><h1>Report</h1><p><img src=\"{fileUrl}\" alt=\"chart\"></p></div>", html.Fragment);
        Assert.Equal(new Uri(_path).AbsoluteUri, html.SourceUrl);
        Assert.Contains("\\pngblip\\picw4\\pich2", placed.Rtf, StringComparison.Ordinal);
        Assert.Equal("Report\r\n\r\n[chart]\r\n", placed.Text);
        Assert.Empty(_dialogs.Errors);
        Assert.Equal(source, await File.ReadAllBytesAsync(_path, TestContext.Current.CancellationToken)); // never written
    }

    [Fact]
    public async Task A_text_fields_selection_is_copied_as_plain_text()
    {
        DocumentTabViewModel tab = await StartAsync();
        _view.Answer = "{\"kind\":\"field\",\"text\":\"one\\ntwo <b>\"}";

        Assert.True(await tab.CopyRichTextAsync(quietWhenNothingSelected: true, TestContext.Current.CancellationToken));

        Assert.Null(_clipboard.RichText);
        Assert.Equal("one\r\ntwo <b>", _clipboard.Text);
    }

    [Fact]
    public async Task Nothing_selected_is_quiet_for_the_views_copy_and_told_for_the_command()
    {
        DocumentTabViewModel tab = await StartAsync();
        await _clipboard.SetTextAsync("before");
        _view.Answer = "{\"kind\":\"none\"}";

        Assert.False(await tab.CopyRichTextAsync(quietWhenNothingSelected: true, TestContext.Current.CancellationToken));
        Assert.Empty(_dialogs.Errors);

        Assert.False(await tab.CopyRichTextAsync(TestContext.Current.CancellationToken));
        Assert.Equal("Nothing to copy", Assert.Single(_dialogs.Errors).Title);
        Assert.Equal("before", _clipboard.Text);
        Assert.Null(_clipboard.RichText);
    }

    [Fact]
    public async Task A_selection_of_only_removed_markup_is_nothing_to_copy()
    {
        DocumentTabViewModel tab = await StartAsync();
        _view.Answer = Selection("<script>x()</script><iframe src=\"https://evil.example/\"></iframe>");

        Assert.False(await tab.CopyRichTextAsync(quietWhenNothingSelected: true, TestContext.Current.CancellationToken));
        Assert.Null(_clipboard.RichText);
        Assert.Empty(_dialogs.Errors);
    }

    [Theory]
    [InlineData("\"<p>forged</p>\"", "did not give its selection")]
    [InlineData("{\"kind\":\"tooLarge\"}", "too large")]
    public async Task An_answer_that_is_not_the_scripts_or_too_large_is_shown_and_nothing_is_copied(string answer, string message)
    {
        DocumentTabViewModel tab = await StartAsync();
        _view.Answer = answer;

        Assert.False(await tab.CopyRichTextAsync(quietWhenNothingSelected: true, TestContext.Current.CancellationToken));
        Assert.Contains(message, Assert.Single(_dialogs.Errors).Message, StringComparison.Ordinal);
        Assert.Null(_clipboard.RichText);
        Assert.Null(_clipboard.Text);
    }

    [Fact]
    public async Task In_raw_view_the_rendered_view_is_not_asked()
    {
        DocumentTabViewModel tab = await StartAsync();
        tab.ViewMode = Documents.ViewMode.Raw;
        _view.Answer = Selection("<p>x</p>");

        Assert.False(await tab.CopyRichTextAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, _view.Reads);
        Assert.Equal("Nothing to copy", Assert.Single(_dialogs.Errors).Title);
    }

    [Fact]
    public async Task Without_a_view_or_after_the_session_ends_the_user_is_told()
    {
        DocumentTabViewModel tab = await StartAsync(attach: false);
        Assert.False(await tab.CopyRichTextAsync(TestContext.Current.CancellationToken));
        Assert.Contains("not ready", Assert.Single(_dialogs.Errors).Message, StringComparison.Ordinal);

        _session!.Dispose();
        Assert.False(await tab.CopyRichTextAsync(quietWhenNothingSelected: true, TestContext.Current.CancellationToken));
        Assert.Single(_dialogs.Errors); // the tab has no view now: nothing selected, quietly
    }

    [Fact]
    public async Task A_busy_clipboard_is_shown()
    {
        DocumentTabViewModel tab = await StartAsync();
        _view.Answer = Selection("<p>x</p>");
        _clipboard.RichTextFailure = new IOException("Another program is using the clipboard.");

        Assert.False(await tab.CopyRichTextAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Another program is using the clipboard.", Assert.Single(_dialogs.Errors).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_command_is_enabled_for_html_tabs()
    {
        using var t = new TestApp();
        Assert.True(t.App.Commands.TryGet(CommandIds.MarkdownCopyRichText, out FolioCommand? command));
        WindowViewModel window = t.App.NewWindow();
        await OpenAsync(window, t.Temp.Write("page.html", "<p>a</p>"));
        Assert.True(command!.IsEnabled);
        await OpenAsync(window, t.Temp.Write("paper.tex", "\\documentclass{article}"));
        Assert.False(command.IsEnabled);
        await OpenAsync(window, t.Temp.Write("data.csv", "a,b\n"));
        Assert.False(command.IsEnabled);
    }
}
