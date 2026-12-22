using System.Runtime.CompilerServices;
using System.Text;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Export;
using Folio.Core.Preview;
using Folio.Core.Tests.Watching;
using Xunit;

namespace Folio.Core.Tests.Export;

/// <summary>
/// The host's half of Copy as Rich Text (folio-u6y.3, ADR 0622) on a real temp folder: folder images become <c>file:</c>
/// URLs in the HTML and PNG/JPEG pictures in the RTF, remote images stay URLs only when allowed, everything else becomes its
/// alt text, no token survives in any form, and the CF_HTML block wraps the resolved fragment.
/// </summary>
public sealed class RichClipboardTests : IDisposable
{
    private const string Nonce = "0123456789abcdef0123456789abcdef";

    /// <summary>A 3x2 PNG header (signature + IHDR); the bytes after it do not matter to the size reader.</summary>
    private static readonly byte[] Png =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R',
        0, 0, 0, 3, 0, 0, 0, 2, 8, 6, 0, 0, 0, 0xAB, 0xCD,
    ];

    /// <summary>A JPEG with an APP0 segment, then SOF0 for 640x480.</summary>
    private static readonly byte[] Jpeg =
    [
        0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 1, 2, 0xFF, 0xC0, 0, 17, 8, 0x01, 0xE0, 0x02, 0x80, 3, 1, 2, 3, 4, 5, 6, 7, 8, 9, 0xFF, 0xD9,
    ];

    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-rich-clipboard-tests", Guid.NewGuid().ToString("N"));
    private readonly string _folder;
    private readonly string _host;

    public RichClipboardTests()
    {
        _folder = Path.Combine(_root, "doc ü");
        Directory.CreateDirectory(Path.Combine(_folder, "images"));
        File.WriteAllBytes(Path.Combine(_folder, "images", "a b.png"), Png);
        File.WriteAllBytes(Path.Combine(_folder, "images", "photo.jpg"), Jpeg);
        File.WriteAllText(Path.Combine(_folder, "images", "logo.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
        File.WriteAllBytes(Path.Combine(_root, "outside.png"), Png);
        _host = DocumentFolderHost.HostFor(_folder)!;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static string Token(int n) => $"folio-export-image-{Nonce}-{n}";

    private string Local(string path) => $"https://{_host}/{path}";

    private RichClipboardSources Sources(bool remote = false) => new(_folder, _host, remote);

    /// <summary>A page answer with one image per URL, as the page writes it (alt before src, as the DOM serializes it).</summary>
    private static ClipboardRichSelectionResult Selection(params (string Url, string Alt, long? Width, long? Height)[] images)
    {
        var html = new StringBuilder("<div><h2>Über</h2><p>");
        var rtf = new StringBuilder("{\\rtf1\\ansi\\deff0 ");
        var list = new List<RichClipboardImage>();
        for (int n = 0; n < images.Length; n++)
        {
            html.Append(CultureInfo($"<img alt=\"{images[n].Alt}\" src=\"{Token(n)}\" width=\"10\">"));
            rtf.Append(CultureInfo($"{{\\*\\folioimage {Token(n)}}} "));
            list.Add(new RichClipboardImage { Token = Token(n), Url = images[n].Url, Alt = images[n].Alt, Width = images[n].Width, Height = images[n].Height });
        }

        html.Append("</p></div>");
        rtf.Append("\\par}");
        return new ClipboardRichSelectionResult { Empty = false, Html = html.ToString(), Text = "Über\n\nline\r\nnext\rend\n", Rtf = rtf.ToString(), Images = list };
    }

    private static string CultureInfo(FormattableString value) => FormattableString.Invariant(value);

    /// <summary>
    /// A file deleted while a reader still holds its (delete-sharing) handle stays "delete pending" until that handle closes, and
    /// refuses a new file of the same name until then (Windows semantics, not a refused delete). Only this step waits for it.
    /// </summary>
    private static void RecreateAfterDelete(string image, byte[] content)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.WriteAllBytes(image, content);
                return;
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException && attempt < 500)
            {
                Thread.Sleep(10);
            }
        }
    }

    /// <summary>
    /// ADR 0813 amendment (folio-kmr): while the image is read in a loop, a writer that writes it in place, renames a new file
    /// over it, and deletes and recreates it is never refused (the read opens with FileShare.ReadWrite | Delete and closes before
    /// it returns). A refused in-place write or delete throws on the writer task at once.
    /// </summary>
    /// <remarks>
    /// The rename-over cannot be strict: Windows refuses a replace while ANY handle is open, whatever its sharing (AgentWrites),
    /// so it is retried for 5 s, and a handle a read leaked would exhaust that. It races exactly one read, as an agent's save
    /// races the one read Folio makes of a changed file: the reader does not start another read until the rename is done.
    /// It used to race the back-to-back loop itself (folio-s67): a read was in progress all the time, a Folio handle was open
    /// 39% of the time alone (the first open after each write takes 3-9 ms here for the on-access virus scan) and 88-95% inside
    /// the Core suite, so whether the rename found a gap in 5 s depended on the runner; a 0.9.6 release run found none.
    /// (Under that load one read also held the file up to 1.35 s, fixed in SharedFile.ReadUpToAsync, ADR 0832.)
    /// </remarks>
    [Fact]
    public async Task During_reads_writers_and_deleters_are_never_refused()
    {
        string image = Path.Combine(_folder, "images", "big.png");
        byte[] big = Png.Concat(new byte[4 * 1024 * 1024]).ToArray();
        await File.WriteAllBytesAsync(image, big, TestContext.Current.CancellationToken);
        using var stop = new CancellationTokenSource();
        var renaming = new StrongBox<TaskCompletionSource?>(); // set while the writer's rename-over runs

        Task writer = Task.Run(() =>
        {
            for (int i = 0; i < 150 && !stop.IsCancellationRequested; i++)
            {
                string temp = image + ".tmp";
                File.WriteAllBytes(image, big);          // an in-place write: strict, the read must share Write
                File.WriteAllBytes(temp, big);
                var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                Volatile.Write(ref renaming.Value, done);
                try
                {
                    AgentWrites.ReplaceByRename(temp, image); // races the read in progress, if any; retried (5 s) while its handle is open
                }
                finally
                {
                    Volatile.Write(ref renaming.Value, null);
                    done.SetResult();
                }

                File.Delete(image);                      // and a delete: strict, the read must share Delete
                RecreateAfterDelete(image, big);
            }
        }, CancellationToken.None);

        try
        {
            while (!writer.IsCompleted)
            {
                if (Volatile.Read(ref renaming.Value) is { } rename)
                {
                    await rename.Task;
                }

                await ReadOnceAsync(image);
            }
        }
        finally
        {
            await stop.CancelAsync();
        }

        await writer; // rethrows a refused write or delete
    }

    private async Task ReadOnceAsync(string image)
    {
        RichClipboardContent content = await RichClipboard.BuildAsync(Selection((Local("images/big.png"), "big", null, null)), Sources(), null, TestContext.Current.CancellationToken);
        Assert.Equal(1, content.ImagesLinked + content.ImagesMissing); // read, or gone for the moment; never an exception
    }

    [Fact]
    public async Task Folder_images_are_file_urls_in_the_html_and_pictures_in_the_rtf()
    {
        ClipboardRichSelectionResult selection = Selection((Local("images/a%20b.png"), "png", 320, 200), (Local("images/photo.jpg"), "jpg", null, null));

        RichClipboardContent content = await RichClipboard.BuildAsync(selection, Sources(), null, TestContext.Current.CancellationToken);

        string pngUrl = new Uri(Path.Combine(_folder, "images", "a b.png")).AbsoluteUri;
        Assert.Contains($"<img alt=\"png\" src=\"{pngUrl}\" width=\"10\">", content.Html, StringComparison.Ordinal);
        Assert.Contains(new Uri(Path.Combine(_folder, "images", "photo.jpg")).AbsoluteUri, content.Html, StringComparison.Ordinal);
        Assert.StartsWith("file:///", pngUrl, StringComparison.Ordinal);
        Assert.Contains("%C3%BC", pngUrl, StringComparison.Ordinal); // the folder's ü, percent-encoded
        Assert.Contains($"{{\\pict\\pngblip\\picw3\\pich2\\picwgoal4800\\pichgoal3000\n{Convert.ToHexString(Png)}\n}}", content.Rtf, StringComparison.Ordinal);
        Assert.Contains("{\\pict\\jpegblip\\picw640\\pich480\\picwgoal9360\\pichgoal7020\n", content.Rtf, StringComparison.Ordinal);
        Assert.Equal((2, 2, 0), (content.ImagesLinked, content.ImagesEmbedded, content.ImagesMissing));
        Assert.DoesNotContain("folio-export-image-", content.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("folioimage", content.Rtf, StringComparison.Ordinal);
        Assert.Equal("Über\r\n\r\nline\r\nnext\r\nend\r\n", content.Text);
        Assert.Equal(content.Html, CfHtml.Parse(content.CfHtml).Fragment);
    }

    [Fact]
    public async Task An_svg_folder_image_is_linked_in_the_html_and_its_alt_text_in_the_rtf()
    {
        RichClipboardContent content = await RichClipboard.BuildAsync(Selection((Local("images/logo.svg"), "Logo {1}", null, null)), Sources(), null, TestContext.Current.CancellationToken);

        Assert.Contains("logo.svg", content.Html, StringComparison.Ordinal);
        Assert.Contains("[Logo \\{1\\}]", content.Rtf, StringComparison.Ordinal);
        Assert.Equal((1, 0), (content.ImagesLinked, content.ImagesEmbedded));
        Assert.Single(content.Problems);
    }

    [Fact]
    public async Task Images_the_preview_does_not_show_become_their_alt_text_everywhere()
    {
        ClipboardRichSelectionResult selection = Selection(
            (Local("../outside.png"), "climb", null, null),
            (Local("images/missing.png"), "gone", null, null),
            ("https://images.example.test/r.png", "remote <b>", null, null),
            ($"https://doc-ffffffffffffffff.folio.invalid/x.png", "other doc", null, null),
            ("file:///C:/Windows/win.ini", "file", null, null));

        RichClipboardContent content = await RichClipboard.BuildAsync(selection, Sources(remote: false), null, TestContext.Current.CancellationToken);

        Assert.Equal("<div><h2>Über</h2><p>[climb][gone][remote &lt;b&gt;][other doc][file]</p></div>", content.Html);
        Assert.Equal(5, content.ImagesMissing);
        Assert.Equal(5, content.Problems.Count);
        Assert.DoesNotContain("folioimage", content.Rtf, StringComparison.Ordinal);
        Assert.Contains("[remote <b>]", content.Rtf, StringComparison.Ordinal);
        Assert.DoesNotContain("pict", content.Rtf, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remote_images_stay_urls_only_when_remote_content_is_allowed_and_are_never_fetched()
    {
        ClipboardRichSelectionResult selection = Selection(("https://images.example.test/r.png?a=1&b=2", "r", null, null));

        RichClipboardContent allowed = await RichClipboard.BuildAsync(selection, Sources(remote: true), null, TestContext.Current.CancellationToken);
        RichClipboardContent blocked = await RichClipboard.BuildAsync(selection, Sources(remote: false), null, TestContext.Current.CancellationToken);

        Assert.Contains("src=\"https://images.example.test/r.png?a=1&amp;b=2\"", allowed.Html, StringComparison.Ordinal);
        Assert.Contains("[r]", allowed.Rtf, StringComparison.Ordinal);
        Assert.Equal((1, 0, 0), (allowed.ImagesLinked, allowed.ImagesEmbedded, allowed.ImagesMissing));
        Assert.DoesNotContain("images.example.test", blocked.Html, StringComparison.Ordinal);
        Assert.Equal(1, blocked.ImagesMissing);
    }

    [Fact]
    public async Task Malformed_repeated_unlisted_or_hidden_tokens_never_survive()
    {
        string other = $"folio-export-image-{Nonce}-9";
        var selection = new ClipboardRichSelectionResult
        {
            Empty = false,
            Html = $"<div><p title=\"src=&quot;{Token(0)}&quot;\">t</p><img alt=\"a > b\" src=\"{Token(0)}\"><img src=\"{Token(0)}\"><img alt=\"x\" src=\"{other}\"></div>",
            Text = "t",
            Rtf = $"{{\\rtf1 {{\\*\\folioimage {Token(0)}}}{{\\*\\folioimage {other}}}\\par}}",
            Images =
            [
                new RichClipboardImage { Token = Token(0), Url = Local("images/a%20b.png"), Alt = "a > b" },
                new RichClipboardImage { Token = "not-a-token", Url = Local("images/a%20b.png"), Alt = "z" },
            ],
        };

        RichClipboardContent content = await RichClipboard.BuildAsync(selection, Sources(), null, TestContext.Current.CancellationToken);

        // Token 0 is twice in an src, so it is refused; the unlisted token goes too. Text that only looks like a token stays text.
        Assert.Equal($"<div><p title=\"src=&quot;{Token(0)}&quot;\">t</p>[a &gt; b][x]</div>", content.Html);
        Assert.Equal("{\\rtf1 \\par}", content.Rtf);
        Assert.Equal(2, content.ImagesMissing);
    }

    [Fact]
    public async Task Rtf_that_is_not_an_rtf_document_is_left_off_and_an_empty_selection_is_refused()
    {
        ClipboardRichSelectionResult selection = Selection() with { Rtf = "<p>not rtf</p>" };
        RichClipboardContent content = await RichClipboard.BuildAsync(selection, Sources(), null, TestContext.Current.CancellationToken);
        Assert.Null(content.Rtf);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            RichClipboard.BuildAsync(new ClipboardRichSelectionResult { Empty = true, Html = "", Text = "", Rtf = "", Images = [] }, Sources(), null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_picture_budget_leaves_later_pictures_as_alt_text_but_keeps_their_links()
    {
        string big = Path.Combine(_folder, "images", "big.png");
        byte[] bytes = new byte[RichClipboard.MaxRtfImageBytes - 10];
        Png.CopyTo(bytes, 0);
        await File.WriteAllBytesAsync(big, bytes, TestContext.Current.CancellationToken);

        RichClipboardContent content = await RichClipboard.BuildAsync(
            Selection((Local("images/big.png"), "big", null, null), (Local("images/a%20b.png"), "small", null, null)), Sources(), null, TestContext.Current.CancellationToken);

        Assert.Equal((2, 1), (content.ImagesLinked, content.ImagesEmbedded));
        Assert.Contains("[small]", content.Rtf, StringComparison.Ordinal);
        Assert.Contains("picture size limit", content.Problems.Single(), StringComparison.Ordinal);
    }

    /// <summary>folio-927.11: RTF has no way to write a picture once and show it twice, so each use counts.</summary>
    [Fact]
    public async Task The_picture_budget_counts_every_use_of_a_picture()
    {
        byte[] bytes = new byte[(RichClipboard.MaxRtfImageBytes / 2) - 1000];
        Png.CopyTo(bytes, 0);
        await File.WriteAllBytesAsync(Path.Combine(_folder, "images", "big.png"), bytes, TestContext.Current.CancellationToken);
        var big = (Local("images/big.png"), "big", (long?)null, (long?)null);

        RichClipboardContent content = await RichClipboard.BuildAsync(
            Selection(big, big, big, big, (Local("images/a%20b.png"), "small", null, null)), Sources(), null, TestContext.Current.CancellationToken);

        Assert.Equal((5, 3), (content.ImagesLinked, content.ImagesEmbedded)); // two uses of the big one, and the small one still fits
        Assert.Equal(2, content.Rtf!.Split("[big]").Length - 1);
        Assert.Equal(2, content.Problems.Count);
        Assert.All(content.Problems, p => Assert.Contains("picture size limit", p, StringComparison.Ordinal));
    }

    /// <summary>A file that puts nothing into the RTF takes nothing from the budget.</summary>
    [Fact]
    public async Task A_picture_the_rtf_cannot_show_does_not_use_the_budget()
    {
        byte[] bytes = new byte[RichClipboard.MaxRtfImageBytes - 10];
        "GIF89a"u8.CopyTo(bytes);
        await File.WriteAllBytesAsync(Path.Combine(_folder, "images", "big.gif"), bytes, TestContext.Current.CancellationToken);

        RichClipboardContent content = await RichClipboard.BuildAsync(
            Selection((Local("images/big.gif"), "big", null, null), (Local("images/a%20b.png"), "small", null, null)), Sources(), null, TestContext.Current.CancellationToken);

        Assert.Equal(1, content.ImagesEmbedded);
        Assert.Contains("not a PNG or JPEG", content.Problems.Single(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_page_writers_committed_sample_resolves_into_every_form()
    {
        // tests/bridge-contract/clipboard/rich-selection.json is kept equal to the page writer's output by Vitest.
        string json = await File.ReadAllTextAsync(
            Path.Combine(Folio.Core.Tests.Bridge.BridgeFixtures.ContractDir, "clipboard", "rich-selection.json"), TestContext.Current.CancellationToken);
        ClipboardRichSelectionResult sample = System.Text.Json.JsonSerializer.Deserialize(json, BridgeJsonContext.Default.ClipboardRichSelectionResult)!;
        string host = new Uri(sample.Images.Single().Url).Host;
        File.Copy(Path.Combine(_folder, "images", "a b.png"), Path.Combine(_folder, "images", "chart.png"));

        RichClipboardContent content = await RichClipboard.BuildAsync(sample, new RichClipboardSources(_folder, host, false), null, TestContext.Current.CancellationToken);

        Assert.Equal((1, 1, 0), (content.ImagesLinked, content.ImagesEmbedded, content.ImagesMissing));
        CfHtmlDocument parsed = CfHtml.Parse(content.CfHtml);
        Assert.StartsWith("<div><h1>Rich copy ü</h1>", parsed.Fragment, StringComparison.Ordinal);
        Assert.Contains(new Uri(Path.Combine(_folder, "images", "chart.png")).AbsoluteUri, parsed.Fragment, StringComparison.Ordinal);
        Assert.StartsWith("{\\rtf1", content.Rtf, StringComparison.Ordinal);
        Assert.Contains("{\\pict\\pngblip\\picw3\\pich2", content.Rtf, StringComparison.Ordinal);
        Assert.DoesNotContain("folio", content.Rtf, StringComparison.Ordinal);
        Assert.All(content.Rtf!, c => Assert.True(c < 0x80, "the RTF is ASCII (\\uN? for the rest)"));
        Assert.Contains("\r\n- one\r\n  - nested\r\n", content.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(100, 50, null, null, 1500, 750)]
    [InlineData(100, 50, 40L, 20L, 600, 300)]
    [InlineData(2000, 1000, null, null, 9360, 4680)]
    [InlineData(10, 5000, null, null, 65, 32767)]
    public void Picture_sizes_follow_the_preview_and_stay_within_the_page(int width, int height, long? drawnWidth, long? drawnHeight, int goalWidth, int goalHeight)
    {
        byte[] png = (byte[])Png.Clone();
        png[16] = (byte)(width >> 24);
        png[17] = (byte)(width >> 16);
        png[18] = (byte)(width >> 8);
        png[19] = (byte)width;
        png[20] = (byte)(height >> 24);
        png[21] = (byte)(height >> 16);
        png[22] = (byte)(height >> 8);
        png[23] = (byte)height;

        string? group = RichClipboard.Picture(png, drawnWidth, drawnHeight);

        Assert.NotNull(group);
        Assert.StartsWith(FormattableString.Invariant($"{{\\pict\\pngblip\\picw{width}\\pich{height}\\picwgoal{goalWidth}\\pichgoal{goalHeight}\n"), group, StringComparison.Ordinal);
    }

    [Fact]
    public void Other_formats_and_truncated_images_have_no_picture()
    {
        Assert.Null(RichClipboard.Picture("GIF89a......"u8));
        Assert.Null(RichClipboard.Picture(Png.AsSpan(0, 20)));
        Assert.Null(RichClipboard.Picture(Jpeg.AsSpan(0, 8)));
    }

    [Fact]
    public void Rtf_escaping_matches_the_page_writer()
    {
        // The same cases as escapeRtf in src/Folio.Web/tests/unit/clipboard/richCopy.test.ts.
        Assert.Equal("a\\\\b\\{c\\}d", RichClipboard.EscapeRtf("a\\b{c}d"));
        Assert.Equal("\\u233?\\u-10179?\\u-8704?", RichClipboard.EscapeRtf("é😀\u0001"));
    }
}
