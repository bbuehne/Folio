using System.Text;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Export;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;
using static Folio.ViewModels.Tests.WindowViewModelTests;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// Copy as Rich Text (folio-u6y.3, ADR 0620 to 0622) from the command down to the clipboard seam: the
/// <c>clipboard.richSelection</c> request to a scripted page over a real <see cref="BridgeEndpoint"/>, the folder image
/// resolved under the policy the page was given (never the page's word), CF_HTML, RTF and CRLF text handed to
/// <see cref="Shell.IClipboard.SetRichTextAsync"/>, and every failure shown with the clipboard unchanged. The page side is
/// covered by Vitest and Playwright, the builders by Folio.Core.Tests, the WPF clipboard write by Folio.App.Wpf.Tests.
/// </summary>
public sealed class CopyRichTextTests : IAsyncDisposable
{
    private const string Nonce = "00112233445566778899aabbccddeeff";

    private static readonly byte[] Png =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R',
        0, 0, 0, 4, 0, 0, 0, 2, 8, 6, 0, 0, 0, 1, 2,
    ];

    private readonly TestUiThread _ui = new();
    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeClipboard _clipboard = new();
    private readonly BridgeTestPage _page = new();
    private readonly CommandRegistry _commands = new();
    private BridgeSession? _session;
    private DocumentTabViewModel? _tab;
    private string _docPath = "";

    private BridgeSession Session => _session!;

    private DocumentTabViewModel Tab => _tab!;

    public async ValueTask DisposeAsync()
    {
        await _ui.RunAsync(() =>
        {
            _session?.Dispose();
            return Task.CompletedTask;
        });
        await _page.DisposeAsync();
        _ui.Dispose();
        _dir.Dispose();
    }

    private async Task StartAsync(string name = "notes.md", string text = "# Notes\n\n![chart](images/chart.png)\n", bool connect = true)
    {
        _docPath = Path.Combine(_dir.Path, name);
        Directory.CreateDirectory(Path.Combine(_dir.Path, "images"));
        await File.WriteAllBytesAsync(Path.Combine(_dir.Path, "images", "chart.png"), Png, Ct);
        await File.WriteAllBytesAsync(_docPath, Encoding.UTF8.GetBytes(text), Ct);
        DocumentLoadResult load = await DocumentFile.LoadAsync(_docPath, cancellationToken: Ct);
        await _ui.RunAsync(() =>
        {
            _tab = new DocumentTabViewModel(load.Document!, _dialogs);
            var context = new EditorHostContext(
                new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, FolioSettings.Defaults, _commands, "en-US", _clipboard);
            _session = new BridgeSession(_tab, context, _commands, _dialogs, _ui, NullLogger.Instance, new BridgeSessionOptions());
            _session.Attach(_page.Endpoint);
            _page.Endpoint.SetHelloHandler(_session.HelloAsync);
            _page.Endpoint.HandshakeCompleted += (_, _) => _ = OpenInPageAsync();
            return Task.CompletedTask;
        });
        if (!connect) return;
        await _page.ConnectAsync();
        await _page.WaitForAsync("doc.open");
        await _ui.RunAsync(() => TestUiThread.UntilAsync(() => Session.IsDocumentOpen, "the document to open"));
    }

    private async Task OpenInPageAsync()
    {
        DocOpenPayload payload = await Session.CreateOpenPayloadAsync(CancellationToken.None);
        DocOpenResult result = await _page.Endpoint.RequestAsync(BridgeMessages.DocOpen, payload);
        Session.NotifyDocumentOpened(result.Version);
    }

    private Task<T> OnUi<T>(Func<Task<T>> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = _ui.RunAsync(async () =>
        {
            try
            {
                done.SetResult(await work());
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        });
        return done.Task;
    }

    /// <summary>The page's answer: a heading and one image token for <paramref name="relativeUrl"/> under the policy doc.open sent.</summary>
    private void PageSelects(string relativeUrl = "images/chart.png")
    {
        string resourceBase = _page.OpenPayloads.Last().ContentPolicy!.ResourceBase!;
        string token = $"folio-export-image-{Nonce}-0";
        _page.RichSelection = new ClipboardRichSelectionResult
        {
            Empty = false,
            Html = $"<div><h1>Notes ü</h1><p><img alt=\"chart\" src=\"{token}\"></p></div>",
            Text = "Notes ü\n\n[chart]\n",
            Rtf = $"{{\\rtf1\\ansi {{\\pard\\b Notes \\u252?\\par}}{{\\pard {{\\*\\folioimage {token}}}\\par}}}}",
            Images = [new RichClipboardImage { Token = token, Url = resourceBase + relativeUrl, Alt = "chart", Width = 40, Height = 20 }],
        };
    }

    [Fact]
    public async Task Copying_asks_the_page_resolves_the_folder_image_and_puts_html_rtf_and_text_on_the_clipboard()
    {
        await StartAsync();
        PageSelects();
        byte[] source = await File.ReadAllBytesAsync(_docPath, Ct);

        Assert.True(await OnUi(() => Tab.CopyRichTextAsync(Ct)));

        Assert.Equal(Session.DocId, Assert.Single(_page.RichSelectionRequests).DocId);
        Shell.ClipboardRichText placed = _clipboard.RichText!;
        CfHtmlDocument html = CfHtml.Parse(placed.CfHtml);
        string fileUrl = new Uri(Path.Combine(_dir.Path, "images", "chart.png")).AbsoluteUri;
        Assert.Equal($"<div><h1>Notes ü</h1><p><img alt=\"chart\" src=\"{fileUrl}\"></p></div>", html.Fragment);
        Assert.Equal(new Uri(_docPath).AbsoluteUri, html.SourceUrl);
        Assert.Contains($"{{\\pict\\pngblip\\picw4\\pich2\\picwgoal600\\pichgoal300\n{Convert.ToHexString(Png)}\n}}", placed.Rtf, StringComparison.Ordinal);
        Assert.DoesNotContain("folioimage", placed.Rtf, StringComparison.Ordinal);
        Assert.Equal("Notes ü\r\n\r\n[chart]\r\n", placed.Text);
        Assert.Empty(_dialogs.Errors);
        Assert.Equal(source, await File.ReadAllBytesAsync(_docPath, Ct)); // the document is never written
    }

    [Fact]
    public async Task An_image_outside_the_folder_is_its_alt_text_whatever_url_the_page_sends()
    {
        await StartAsync();
        PageSelects("../outside.png");
        await File.WriteAllBytesAsync(Path.Combine(Path.GetDirectoryName(_dir.Path)!, "outside.png"), Png, Ct);

        Assert.True(await OnUi(() => Tab.CopyRichTextAsync(Ct)));

        Shell.ClipboardRichText placed = _clipboard.RichText!;
        Assert.Equal("<div><h1>Notes ü</h1><p>[chart]</p></div>", CfHtml.Parse(placed.CfHtml).Fragment);
        Assert.DoesNotContain("pict", placed.Rtf, StringComparison.Ordinal);
        Assert.Empty(_dialogs.Errors); // a missing image is logged, not a dialog
    }

    [Fact]
    public async Task Nothing_selected_is_told_and_the_clipboard_is_unchanged()
    {
        await StartAsync();
        await _clipboard.SetTextAsync("before");

        Assert.False(await OnUi(() => Tab.CopyRichTextAsync(Ct)));

        Assert.Single(_page.RichSelectionRequests);
        Assert.Null(_clipboard.RichText);
        Assert.Equal("before", _clipboard.Text);
        (string title, string message) = Assert.Single(_dialogs.Errors);
        Assert.Equal("Nothing to copy", title);
        Assert.Contains("rendered view", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_page_refusal_is_shown_and_the_clipboard_is_unchanged()
    {
        await StartAsync();
        _page.RichSelectionError = new BridgeError { Code = ErrorCode.Internal, Message = "selection vanished" };

        Assert.False(await OnUi(() => Tab.CopyRichTextAsync(Ct)));

        Assert.Null(_clipboard.RichText);
        (string title, string message) = Assert.Single(_dialogs.Errors);
        Assert.Equal("Could not copy from \"notes.md\"", title);
        Assert.Contains("selection vanished", message, StringComparison.Ordinal);
        Assert.Contains("clipboard was not changed", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_busy_clipboard_is_shown()
    {
        await StartAsync();
        PageSelects();
        _clipboard.RichTextFailure = new IOException("Another program is using the clipboard.");

        Assert.False(await OnUi(() => Tab.CopyRichTextAsync(Ct)));

        Assert.Contains("Another program is using the clipboard.", Assert.Single(_dialogs.Errors).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_page_answer_with_marker_comments_is_refused()
    {
        await StartAsync();
        _page.RichSelection = new ClipboardRichSelectionResult { Empty = false, Html = "<div><!--EndFragment-->x</div>", Text = "x", Rtf = "", Images = [] };

        Assert.False(await OnUi(() => Tab.CopyRichTextAsync(Ct)));

        Assert.Null(_clipboard.RichText);
        Assert.Contains("could not be prepared", Assert.Single(_dialogs.Errors).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_an_editor_page_the_user_is_told()
    {
        await StartAsync(connect: false);

        Assert.False(await OnUi(() => Tab.CopyRichTextAsync(Ct)));

        Assert.Contains("not ready", Assert.Single(_dialogs.Errors).Message, StringComparison.Ordinal);
        Assert.Null(_clipboard.RichText);
    }

    [Fact]
    public async Task Only_markdown_can_be_copied_as_rich_text()
    {
        await StartAsync("data.csv", "a,b\n1,2\n", connect: false);

        bool copied = await OnUi(async () =>
        {
            Assert.False(Tab.CanCopyRichText);
            return await Tab.CopyRichTextAsync(Ct);
        });

        Assert.False(copied);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task The_command_is_registered_in_the_Markdown_category_without_a_gesture_and_enabled_for_a_markdown_tab()
    {
        using var t = new TestApp();
        Assert.True(t.App.Commands.TryGet(CommandIds.MarkdownCopyRichText, out FolioCommand? command));
        Assert.Equal("markdown.copyRichText", CommandIds.MarkdownCopyRichText);
        Assert.Equal("Copy as Rich Text", command!.DisplayName);
        Assert.Equal("Markdown", command.Category);
        Assert.Null(command.DefaultGesture);
        Assert.False(command.IsEnabled); // no tab

        WindowViewModel window = t.App.NewWindow();
        await OpenAsync(window, t.Temp.Write("a.md", "# a\n"));
        Assert.True(command.IsEnabled);
        await OpenAsync(window, t.Temp.Write("b.txt", "b\n"));
        Assert.False(command.IsEnabled);
    }
}
