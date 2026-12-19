using Folio.Core.Bridge.Protocol;
using Folio.Core.Export;
using Xunit;

namespace Folio.Core.Tests.Export;

/// <summary>
/// Copy as Rich Text pictures of formulas, diagrams, charts and maps (folio-u6y.6, ADR 0621 amendment), host side without any
/// capture: the arithmetic that maps a block's CSS-pixel box onto a capture's device pixels and the caps
/// (<see cref="BlockPictureLimits"/>), and what <see cref="RichClipboard.BuildAsync(ClipboardRichSelectionResult, RichClipboardSources, Uri?, IReadOnlyList{byte[]?}?, CancellationToken)"/>
/// makes of fake pictures: a <c>data:</c> URL image with the source as alt text in the HTML, a <c>\pngblip</c> picture in
/// the RTF, the source in the text; the source as code wherever a picture is missing, broken or over a cap.
/// </summary>
public sealed class BlockPicturesTests
{
    private const string Nonce = "0123456789abcdef0123456789abcdef";

    private static readonly RichClipboardSources NoFolder = new(null, null, RemoteAllowed: false);

    private static string Token(int n) => $"folio-block-picture-{Nonce}-{n}";

    /// <summary>A PNG header for a <paramref name="width"/> x <paramref name="height"/> image, padded to <paramref name="length"/> bytes.</summary>
    private static byte[] FakePng(int width = 30, int height = 12, int length = 40)
    {
        byte[] png = new byte[Math.Max(length, 33)];
        byte[] head =
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R',
            (byte)(width >> 24), (byte)(width >> 16), (byte)(width >> 8), (byte)width,
            (byte)(height >> 24), (byte)(height >> 16), (byte)(height >> 8), (byte)height, 8, 6, 0, 0, 0,
        ];
        head.CopyTo(png, 0);
        return png;
    }

    /// <summary>The page's answer for "Area $\pi r^2$ and" + a Mermaid diagram, both offered as pictures.</summary>
    private static ClipboardRichSelectionResult Selection(int blocks = 2) => new()
    {
        Empty = false,
        Html = $"<div><p>Area <img src=\"{Token(0)}\" alt=\"$\\pi r^2$\" width=\"38\" height=\"19\" style=\"vertical-align:middle\"> and</p>"
            + (blocks > 1 ? $"<div><img src=\"{Token(1)}\" alt=\"flowchart LR\n  A --&gt; B\" width=\"200\" height=\"80\"></div>" : string.Empty) + "</div>",
        Text = "Area $\\pi r^2$ and\n\nflowchart LR\n  A --> B\n",
        Rtf = $"{{\\rtf1\\ansi {{\\pard Area {{\\*\\folioblock {Token(0)}}} and\\par}}"
            + (blocks > 1 ? $"{{\\pard {{\\*\\folioblock {Token(1)}}}\\par}}" : string.Empty) + "}",
        Images = [],
        Blocks =
        [
            new RichClipboardBlock { Token = Token(0), Kind = "math", Source = "$\\pi r^2$", Display = false, X = 10, Y = 20, Width = 57, Height = 28.5, PasteWidth = 38, PasteHeight = 19 },
            .. blocks > 1
                ? new[] { new RichClipboardBlock { Token = Token(1), Kind = "mermaid", Source = "flowchart LR\n  A --> B", Display = true, X = 0, Y = 60, Width = 300, Height = 120, PasteWidth = 200, PasteHeight = 80 } }
                : [],
        ],
        ViewportWidth = 1000,
        ViewportHeight = 600,
    };

    [Theory]
    [InlineData(1000, 600, 1000, 600, 1.0)]
    [InlineData(1500, 900, 1000, 600, 1.5)] // 150 % display scale
    [InlineData(2250, 1350, 1000, 600, 2.25)] // 150 % display and 150 % WebView zoom
    [InlineData(1501, 899, 1000.4, 599.7, 1.5)] // rounding of a fractional viewport
    public void Device_scale_is_the_capture_over_the_viewport(int imageWidth, int imageHeight, double viewportWidth, double viewportHeight, double expected)
    {
        double? scale = BlockPictureLimits.DeviceScale(imageWidth, imageHeight, viewportWidth, viewportHeight);
        Assert.NotNull(scale);
        Assert.Equal(expected, scale.Value, 2);
    }

    [Theory]
    [InlineData(1000, 800, 1000, 600)] // the window grew taller between measure and capture
    [InlineData(0, 600, 1000, 600)]
    [InlineData(1000, 600, 0, 600)]
    [InlineData(100, 60, 1000, 600)] // scale 0.1
    [InlineData(1000, 600, double.NaN, 600)]
    public void A_capture_that_does_not_match_the_viewport_has_no_scale(int imageWidth, int imageHeight, double viewportWidth, double viewportHeight) =>
        Assert.Null(BlockPictureLimits.DeviceScale(imageWidth, imageHeight, viewportWidth, viewportHeight));

    [Fact]
    public void Crop_rounds_outwards_so_nothing_of_the_block_is_cut()
    {
        PixelRect? rect = BlockPictureLimits.Crop(new BlockPictureBox(10.2, 20.7, 57, 28.5), 1.5, 1500, 900);
        // left floor(15.3)=15, top floor(31.05)=31, right ceil(100.8)=101, bottom ceil(73.8)=74.
        Assert.Equal(new PixelRect(15, 31, 86, 43), rect);
    }

    [Fact]
    public void Crop_clamps_a_box_within_a_pixel_of_the_edge_and_refuses_one_outside()
    {
        Assert.Equal(new PixelRect(0, 0, 100, 50), BlockPictureLimits.Crop(new BlockPictureBox(-0.4, -0.4, 100.8, 50.4), 1, 100, 50));
        Assert.Null(BlockPictureLimits.Crop(new BlockPictureBox(-5, 0, 50, 50), 1, 100, 50));
        Assert.Null(BlockPictureLimits.Crop(new BlockPictureBox(60, 0, 50, 50), 1, 100, 50));
        Assert.Null(BlockPictureLimits.Crop(new BlockPictureBox(0, 40, 50, 20), 1, 100, 50));
        Assert.Null(BlockPictureLimits.Crop(new BlockPictureBox(0, 0, 0, 20), 1, 100, 50));
        Assert.Null(BlockPictureLimits.Crop(new BlockPictureBox(double.NaN, 0, 10, 20), 1, 100, 50));
        Assert.Null(BlockPictureLimits.Crop(new BlockPictureBox(0, 0, 10, 20), 0, 100, 50));
    }

    [Fact]
    public void Fit_keeps_a_small_picture_and_scales_a_large_one_to_the_edge_and_pixel_caps()
    {
        Assert.Equal((300, 120), BlockPictureLimits.Fit(300, 120));
        Assert.Equal((BlockPictureLimits.MaxEdge, 1024), BlockPictureLimits.Fit(8192, 2048));
        (int w, int h) = BlockPictureLimits.Fit(4000, 4000);
        Assert.True((long)w * h <= BlockPictureLimits.MaxPixels);
        Assert.Equal(w, h);
    }

    [Fact]
    public void Shrink_scales_by_the_byte_ratio_and_gives_up_below_the_smallest_edge()
    {
        Assert.Null(BlockPictureLimits.Shrink(1000, 500, BlockPictureLimits.MaxPngBytes));
        (int Width, int Height)? smaller = BlockPictureLimits.Shrink(1000, 500, BlockPictureLimits.MaxPngBytes * 4L);
        Assert.Equal((450, 225), smaller);
        Assert.Null(BlockPictureLimits.Shrink(40, 20, BlockPictureLimits.MaxPngBytes * 4L));
    }

    [Fact]
    public async Task Pictures_go_in_the_HTML_as_data_URLs_and_in_the_RTF_as_pngblip_with_the_source_in_the_text()
    {
        byte[] formula = FakePng(57, 29);
        byte[] diagram = FakePng(300, 120);
        RichClipboardContent content = await RichClipboard.BuildAsync(Selection(), NoFolder, null, [formula, diagram], TestContext.Current.CancellationToken);

        Assert.Equal(2, content.BlocksPictured);
        Assert.Equal(0, content.BlocksAsSource);
        Assert.Contains(
            $"<img src=\"data:image/png;base64,{Convert.ToBase64String(formula)}\" alt=\"$\\pi r^2$\" width=\"38\" height=\"19\" style=\"vertical-align:middle\">",
            content.Html, StringComparison.Ordinal);
        Assert.Contains(
            $"<div><img src=\"data:image/png;base64,{Convert.ToBase64String(diagram)}\" alt=\"flowchart LR\n  A --&gt; B\" width=\"200\" height=\"80\"></div>",
            content.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("folio-block-picture", content.Html, StringComparison.Ordinal);

        Assert.NotNull(content.Rtf);
        Assert.Contains("{\\pict\\pngblip\\picw57\\pich29\\picwgoal570\\pichgoal285\n", content.Rtf, StringComparison.Ordinal);
        Assert.Contains("{\\pict\\pngblip\\picw300\\pich120\\picwgoal3000\\pichgoal1200\n", content.Rtf, StringComparison.Ordinal);
        Assert.Contains(Convert.ToHexString(diagram)[..64], content.Rtf, StringComparison.Ordinal);
        Assert.DoesNotContain("folioblock", content.Rtf, StringComparison.Ordinal);

        Assert.Equal("Area $\\pi r^2$ and\r\n\r\nflowchart LR\r\n  A --> B\r\n", content.Text);
        Assert.Contains("data:image/png;base64,", System.Text.Encoding.UTF8.GetString(content.CfHtml), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_picture_drawn_on_the_capture_surface_is_pasted_at_its_own_size_and_one_without_any_size_at_its_pixels()
    {
        // folio-5ct: off-screen blocks come from the page without a size; the surface's picture brings one (or none).
        ClipboardRichSelectionResult selection = Selection();
        selection = selection with { Blocks = [.. selection.Blocks!.Select(b => b with { X = null, Y = null, Width = null, Height = null, PasteWidth = null, PasteHeight = null })] };
        byte[] formula = FakePng(57, 29);
        byte[] diagram = FakePng(300, 120);
        RichClipboardContent content = await RichClipboard.BuildAsync(
            selection, NoFolder, null, [new BlockPicture(formula, 40, 20), new BlockPicture(diagram)], TestContext.Current.CancellationToken);

        Assert.Equal(2, content.BlocksPictured);
        Assert.Contains($"alt=\"$\\pi r^2$\" width=\"40\" height=\"20\" style=\"vertical-align:middle\">", content.Html, StringComparison.Ordinal);
        Assert.Contains($"<div><img src=\"data:image/png;base64,{Convert.ToBase64String(diagram)}\" alt=\"flowchart LR\n  A --&gt; B\"></div>", content.Html, StringComparison.Ordinal);
        Assert.Contains("{\\pict\\pngblip\\picw57\\pich29\\picwgoal600\\pichgoal300\n", content.Rtf, StringComparison.Ordinal);
        Assert.Contains("{\\pict\\pngblip\\picw300\\pich120", content.Rtf, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_block_without_a_picture_keeps_its_source_as_code_in_both_forms()
    {
        RichClipboardContent content = await RichClipboard.BuildAsync(Selection(), NoFolder, null, [FakePng(), null], TestContext.Current.CancellationToken);

        Assert.Equal(1, content.BlocksPictured);
        Assert.Equal(1, content.BlocksAsSource);
        Assert.Contains(
            "<div><pre style=\"font-family:Consolas,'Courier New',monospace;font-size:10pt;background:#f6f8fa;padding:8px;white-space:pre-wrap\"><code>flowchart LR\n  A --&gt; B</code></pre></div>",
            content.Html, StringComparison.Ordinal);
        Assert.Contains("{\\pard {\\f1\\fs20 flowchart LR\\line   A --> B}\\par}", content.Rtf, StringComparison.Ordinal);
        Assert.Contains(content.Problems, p => p.StartsWith("mermaid: copied as its source (not captured", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Without_pictures_every_block_is_its_source_and_inline_math_stays_inline_code()
    {
        RichClipboardContent content = await RichClipboard.BuildAsync(Selection(1), NoFolder, null, TestContext.Current.CancellationToken);

        Assert.Equal(0, content.BlocksPictured);
        Assert.Equal(1, content.BlocksAsSource);
        Assert.Contains("<p>Area <code style=\"font-family:Consolas,'Courier New',monospace\">$\\pi r^2$</code> and</p>", content.Html, StringComparison.Ordinal);
        Assert.Contains("{\\pard Area {\\f1\\fs20 $\\\\pi r^2$} and\\par}", content.Rtf, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_capture_that_is_not_a_PNG_or_over_the_cap_is_left_out()
    {
        byte[] notPng = [.. "GIF89a"u8, .. new byte[40]];
        byte[] huge = FakePng(length: BlockPictureLimits.MaxPngBytes + 1);
        RichClipboardContent content = await RichClipboard.BuildAsync(Selection(), NoFolder, null, [notPng, huge], TestContext.Current.CancellationToken);

        Assert.Equal(0, content.BlocksPictured);
        Assert.Equal(2, content.BlocksAsSource);
        Assert.DoesNotContain("data:", content.Html, StringComparison.Ordinal);
        Assert.Contains(content.Problems, p => p.Contains("not a PNG", StringComparison.Ordinal));
        Assert.Contains(content.Problems, p => p.Contains("over the size limit", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_copy_total_cap_leaves_later_pictures_out()
    {
        int each = BlockPictureLimits.MaxPngBytes;
        int count = (int)(BlockPictureLimits.MaxTotalPngBytes / each) + 1;
        var html = new System.Text.StringBuilder("<div>");
        var rtf = new System.Text.StringBuilder("{\\rtf1 ");
        var blocks = new List<RichClipboardBlock>();
        for (int i = 0; i < count; i++)
        {
            html.Append($"<div><img src=\"{Token(i)}\" alt=\"x\"></div>");
            rtf.Append($"{{\\*\\folioblock {Token(i)}}}");
            blocks.Add(new RichClipboardBlock { Token = Token(i), Kind = "vega", Source = "{}", Display = true, X = 0, Y = 0, Width = 10, Height = 10, PasteWidth = 10, PasteHeight = 10 });
        }

        var selection = new ClipboardRichSelectionResult
        {
            Empty = false, Html = html.Append("</div>").ToString(), Text = "{}", Rtf = rtf.Append('}').ToString(), Images = [], Blocks = blocks,
        };
        byte[][] pictures = [.. Enumerable.Range(0, count).Select(_ => FakePng(length: each))];
        RichClipboardContent content = await RichClipboard.BuildAsync(selection, NoFolder, null, pictures, TestContext.Current.CancellationToken);

        Assert.Equal(count - 1, content.BlocksPictured);
        Assert.Equal(1, content.BlocksAsSource);
        Assert.Contains(content.Problems, p => p.Contains("picture size limit was reached", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_malformed_repeated_or_unlisted_picture_token_never_reaches_the_clipboard()
    {
        string bad = "folio-block-picture-XYZ-0";
        string unlisted = Token(7);
        var selection = new ClipboardRichSelectionResult
        {
            Empty = false,
            Html = $"<div><img src=\"{bad}\" alt=\"a\"><img src=\"{Token(0)}\" alt=\"b\"><img src=\"{Token(0)}\" alt=\"b\"><img src=\"{unlisted}\" alt=\"c\"></div>",
            Text = "a b b c",
            Rtf = $"{{\\rtf1 {{\\*\\folioblock {bad}}}{{\\*\\folioblock {Token(0)}}}{{\\*\\folioblock {unlisted}}}}}",
            Images = [],
            Blocks =
            [
                new RichClipboardBlock { Token = bad, Kind = "math", Source = "a", Display = false, X = 0, Y = 0, Width = 1, Height = 1, PasteWidth = 1, PasteHeight = 1 },
                new RichClipboardBlock { Token = Token(0), Kind = "math", Source = "b", Display = false, X = 0, Y = 0, Width = 1, Height = 1, PasteWidth = 1, PasteHeight = 1 },
            ],
        };
        RichClipboardContent content = await RichClipboard.BuildAsync(selection, NoFolder, null, [FakePng(), FakePng()], TestContext.Current.CancellationToken);

        Assert.Equal(0, content.BlocksPictured);
        Assert.Equal("<div>[a][b][b][c]</div>", content.Html);
        Assert.Equal("{\\rtf1 }", content.Rtf);
        Assert.Equal(2, content.Problems.Count(p => p.Contains("picture reference was not valid", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_source_with_markup_and_RTF_controls_is_escaped_in_both_fallbacks()
    {
        var selection = new ClipboardRichSelectionResult
        {
            Empty = false,
            Html = $"<div><div><img src=\"{Token(0)}\" alt=\"x\"></div></div>",
            Text = "x",
            Rtf = $"{{\\rtf1 {{\\*\\folioblock {Token(0)}}}}}",
            Images = [],
            Blocks =
            [
                new RichClipboardBlock { Token = Token(0), Kind = "mermaid", Source = "<b>&\"</b>\n{\\par}\tü", Display = true, X = 0, Y = 0, Width = 1, Height = 1, PasteWidth = 1, PasteHeight = 1 },
            ],
        };
        RichClipboardContent content = await RichClipboard.BuildAsync(selection, NoFolder, null, (byte[]?[])[null], TestContext.Current.CancellationToken);

        Assert.Contains("<code>&lt;b&gt;&amp;\"&lt;/b&gt;\n{\\par}\tü</code>", content.Html, StringComparison.Ordinal);
        Assert.Equal("{\\rtf1 {\\f1\\fs20 <b>&\"</b>\\line \\{\\\\par\\}    \\u252?}}", content.Rtf);
    }
}
