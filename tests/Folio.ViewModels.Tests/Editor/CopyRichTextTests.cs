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

    private async Task StartAsync(string name = "notes.md", string text = "# Notes\n\n![chart](images/chart.png)\n", bool connect = true, IPreviewPictureSource? pictures = null, IBlockRenderSurface? surface = null)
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
            _session.Attach(_page.Endpoint, pictures: pictures, surface: surface);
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

    /// <summary>The page's answer with an inline formula and a diagram offered as pictures (folio-u6y.6).</summary>
    private void PageSelectsBlocks()
    {
        string formula = $"folio-block-picture-{Nonce}-0";
        string diagram = $"folio-block-picture-{Nonce}-1";
        _page.RichSelection = new ClipboardRichSelectionResult
        {
            Empty = false,
            Html = $"<div><p>Area <img src=\"{formula}\" alt=\"$r^2$\" width=\"20\" height=\"10\" style=\"vertical-align:middle\"></p><div><img src=\"{diagram}\" alt=\"graph TD\" width=\"40\" height=\"20\"></div></div>",
            Text = "Area $r^2$\n\ngraph TD\n",
            Rtf = $"{{\\rtf1\\ansi {{\\pard Area {{\\*\\folioblock {formula}}}\\par}}{{\\pard {{\\*\\folioblock {diagram}}}\\par}}}}",
            Images = [],
            Blocks =
            [
                new RichClipboardBlock { Token = formula, Kind = "math", Source = "$r^2$", Display = false, X = 10.5, Y = 20, Width = 30, Height = 15, PasteWidth = 20, PasteHeight = 10 },
                new RichClipboardBlock { Token = diagram, Kind = "mermaid", Source = "graph TD", Display = true, X = 0, Y = 50, Width = 60, Height = 30, PasteWidth = 40, PasteHeight = 20 },
            ],
            ViewportWidth = 800,
            ViewportHeight = 600,
        };
    }

    [Fact]
    public async Task With_a_picture_source_the_blocks_are_captured_and_put_as_pictures_and_the_page_is_released()
    {
        var pictures = new FakePictures();
        await StartAsync(pictures: pictures);
        PageSelectsBlocks();

        Assert.True(await OnUi(() => Tab.CopyRichTextAsync(Ct)));

        Assert.True(Assert.Single(_page.RichSelectionRequests).Pictures);
        BlockPictureRequest request = Assert.Single(pictures.Requests);
        Assert.Equal(800, request.ViewportWidth);
        Assert.Equal(600, request.ViewportHeight);
        Assert.Equal([new BlockPictureBox(10.5, 20, 30, 15), new BlockPictureBox(0, 50, 60, 30)], request.Blocks);
        await _page.WaitForAsync("clipboard.captureDone");
        Assert.Equal(Session.DocId, _page.LastEvent(BridgeMessages.ClipboardCaptureDone)!.DocId);

        Shell.ClipboardRichText placed = _clipboard.RichText!;
        string fragment = CfHtml.Parse(placed.CfHtml).Fragment;
        string data = $"data:image/png;base64,{Convert.ToBase64String(Png)}";
        Assert.Equal(
            $"<div><p>Area <img src=\"{data}\" alt=\"$r^2$\" width=\"20\" height=\"10\" style=\"vertical-align:middle\"></p><div><img src=\"{data}\" alt=\"graph TD\" width=\"40\" height=\"20\"></div></div>",
            fragment);
        Assert.Equal(2, CountOf(placed.Rtf!, "{\\pict\\pngblip\\picw4\\pich2"));
        Assert.Equal("Area $r^2$\r\n\r\ngraph TD\r\n", placed.Text);
    }

    [Fact]
    public async Task A_failed_capture_copies_the_blocks_as_their_source_and_still_releases_the_page()
    {
        var pictures = new FakePictures { Failure = new InvalidOperationException("The WebView has no page to capture.") };
        await StartAsync(pictures: pictures);
        PageSelectsBlocks();

        Assert.True(await OnUi(() => Tab.CopyRichTextAsync(Ct)));

        await _page.WaitForAsync("clipboard.captureDone");
        Shell.ClipboardRichText placed = _clipboard.RichText!;
        string fragment = CfHtml.Parse(placed.CfHtml).Fragment;
        Assert.Contains("<p>Area <code style=\"font-family:Consolas,'Courier New',monospace\">$r^2$</code></p>", fragment, StringComparison.Ordinal);
        Assert.Contains("<code>graph TD</code></pre>", fragment, StringComparison.Ordinal);
        Assert.DoesNotContain("pict", placed.Rtf, StringComparison.Ordinal);
        Assert.Contains("{\\f1\\fs20 graph TD}", placed.Rtf, StringComparison.Ordinal);
        Assert.Empty(_dialogs.Errors); // a block without its picture is logged, not a dialog
    }

    [Fact]
    public async Task Without_a_picture_source_the_page_is_not_asked_for_pictures()
    {
        await StartAsync();
        PageSelects();

        Assert.True(await OnUi(() => Tab.CopyRichTextAsync(Ct)));

        Assert.Null(Assert.Single(_page.RichSelectionRequests).Pictures);
        Assert.Equal(0, _page.Count("clipboard.captureDone"));
    }

    private static int CountOf(string text, string value)
    {
        int count = 0;
        for (int i = text.IndexOf(value, StringComparison.Ordinal); i >= 0; i = text.IndexOf(value, i + 1, StringComparison.Ordinal)) count++;
        return count;
    }

    /// <summary>
    /// The page's answer with offscreen (folio-5ct): the formula is visible on a light page (a rectangle, the fast path), the
    /// diagram is off screen (no rectangle, no size; the surface draws it from its source).
    /// </summary>
    private void PageSelectsBlocksOffScreen()
    {
        string formula = $"folio-block-picture-{Nonce}-0";
        string diagram = $"folio-block-picture-{Nonce}-1";
        _page.RichSelection = new ClipboardRichSelectionResult
        {
            Empty = false,
            Html = $"<div><p>Area <img src=\"{formula}\" alt=\"$r^2$\" width=\"20\" height=\"10\" style=\"vertical-align:middle\"></p><div><img src=\"{diagram}\" alt=\"graph TD\"></div></div>",
            Text = "Area $r^2$\n\ngraph TD\n",
            Rtf = $"{{\\rtf1\\ansi {{\\pard Area {{\\*\\folioblock {formula}}}\\par}}{{\\pard {{\\*\\folioblock {diagram}}}\\par}}}}",
            Images = [],
            Blocks =
            [
                new RichClipboardBlock { Token = formula, Kind = "math", Source = "$r^2$", Display = false, RenderSource = "r^2", X = 10.5, Y = 20, Width = 30, Height = 15, PasteWidth = 20, PasteHeight = 10 },
                new RichClipboardBlock { Token = diagram, Kind = "mermaid", Source = "graph TD", Display = true, RenderSource = "graph TD\n" },
            ],
            ViewportWidth = 800,
            ViewportHeight = 600,
            ContentWidth = 712,
        };
    }

    [Fact]
    public async Task With_the_capture_surface_the_page_lists_every_block_and_the_ones_not_cut_from_it_are_drawn_off_screen()
    {
        var pictures = new FakePictures();
        var surface = new FakeSurface();
        await StartAsync(pictures: pictures, surface: surface);
        PageSelectsBlocksOffScreen();

        Assert.True(await OnUi(() => Tab.CopyRichTextAsync(Ct)));

        ClipboardRichSelectionPayload asked = Assert.Single(_page.RichSelectionRequests);
        Assert.True(asked.Pictures);
        Assert.True(asked.Offscreen);
        // The visible formula is cut from the page; only the diagram goes to the surface, with what the page drew it from.
        Assert.Equal([new BlockPictureBox(10.5, 20, 30, 15)], Assert.Single(pictures.Requests).Blocks);
        (IReadOnlyList<CaptureBlockInput> inputs, double? width) = Assert.Single(surface.Requests);
        Assert.Equal([new CaptureBlockInput("mermaid", "graph TD\n", true, null)], inputs);
        Assert.Equal(712, width);
        await _page.WaitForAsync("clipboard.captureDone");

        string fragment = CfHtml.Parse(_clipboard.RichText!.CfHtml).Fragment;
        string data = $"data:image/png;base64,{Convert.ToBase64String(Png)}";
        // The surface's picture is pasted at the size the surface drew it.
        Assert.Contains($"<div><img src=\"{data}\" alt=\"graph TD\" width=\"77\" height=\"33\"></div>", fragment, StringComparison.Ordinal);
        Assert.Contains($"<img src=\"{data}\" alt=\"$r^2$\" width=\"20\" height=\"10\" style=\"vertical-align:middle\">", fragment, StringComparison.Ordinal);
        Assert.Equal(2, CountOf(_clipboard.RichText.Rtf!, "{\\pict\\pngblip"));
    }

    [Fact]
    public async Task Without_a_page_capture_every_block_goes_to_the_surface_and_a_failing_surface_leaves_the_sources()
    {
        var surface = new FakeSurface { Failure = new InvalidOperationException("The capture surface is not off screen.") };
        await StartAsync(surface: surface);
        PageSelectsBlocksOffScreen();

        Assert.True(await OnUi(() => Tab.CopyRichTextAsync(Ct)));

        ClipboardRichSelectionPayload asked = Assert.Single(_page.RichSelectionRequests);
        Assert.True(asked.Pictures);
        Assert.True(asked.Offscreen);
        (IReadOnlyList<CaptureBlockInput> inputs, _) = Assert.Single(surface.Requests);
        Assert.Equal(["r^2", "graph TD\n"], inputs.Select(i => i.Source));
        string fragment = CfHtml.Parse(_clipboard.RichText!.CfHtml).Fragment;
        Assert.Contains("<p>Area <code style=\"font-family:Consolas,'Courier New',monospace\">$r^2$</code></p>", fragment, StringComparison.Ordinal);
        Assert.Contains("<code>graph TD</code></pre>", fragment, StringComparison.Ordinal);
        Assert.Empty(_dialogs.Errors);
    }

    /// <summary>A capture surface that draws every block as <see cref="Png"/> at 77 x 33, or fails with <see cref="Failure"/>.</summary>
    private sealed class FakeSurface : IBlockRenderSurface
    {
        public List<(IReadOnlyList<CaptureBlockInput> Blocks, double? ContentWidth)> Requests { get; } = [];

        public Exception? Failure { get; init; }

        public Task<IReadOnlyList<BlockPicture?>> RenderPicturesAsync(IReadOnlyList<CaptureBlockInput> blocks, double? contentWidth, CancellationToken cancellationToken)
        {
            Requests.Add((blocks, contentWidth));
            return Failure is { } failure
                ? Task.FromException<IReadOnlyList<BlockPicture?>>(failure)
                : Task.FromResult<IReadOnlyList<BlockPicture?>>([.. blocks.Select(_ => (BlockPicture?)new BlockPicture(Png, 77, 33))]);
        }
    }

    /// <summary>A picture source that answers every box with <see cref="Png"/>, or fails with <see cref="Failure"/>.</summary>
    private sealed class FakePictures : IPreviewPictureSource
    {
        public List<BlockPictureRequest> Requests { get; } = [];

        public Exception? Failure { get; init; }

        public Task<IReadOnlyList<byte[]?>> CapturePicturesAsync(BlockPictureRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Failure is { } failure
                ? Task.FromException<IReadOnlyList<byte[]?>>(failure)
                : Task.FromResult<IReadOnlyList<byte[]?>>([.. request.Blocks.Select(_ => (byte[]?)Png)]);
        }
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
