using System.Text;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Export;
using Folio.Core.Preview;
using Xunit;

namespace Folio.Core.Tests.Export;

/// <summary>
/// Copy as Rich Text of an HTML document (folio-u6y.8, ADR 0623): the host cleans the isolated view's selection, which is
/// untrusted, so hostile markup is the main input here. Nothing that runs, fetches or styles survives; text, structure, safe
/// links and images (as tokens the host decides) do. Then <see cref="RichClipboard"/> resolves the images with the HTML view's
/// own folder rules and writes CF_HTML with exact offsets.
/// </summary>
public sealed class HtmlSelectionCleanerTests : IDisposable
{
    private const string Nonce = "0123456789abcdef0123456789abcdef";

    private static readonly byte[] Png =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R',
        0, 0, 0, 3, 0, 0, 0, 2, 8, 6, 0, 0, 0, 0xAB, 0xCD,
    ];

    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-html-selection-tests", Guid.NewGuid().ToString("N"));
    private readonly string _folder;
    private readonly string _host;
    private readonly Uri _document;

    public HtmlSelectionCleanerTests()
    {
        _folder = Path.Combine(_root, "site");
        Directory.CreateDirectory(Path.Combine(_folder, "images"));
        Directory.CreateDirectory(Path.Combine(_folder, ".private"));
        File.WriteAllBytes(Path.Combine(_folder, "images", "chart.png"), Png);
        File.WriteAllBytes(Path.Combine(_folder, ".private", "secret.png"), Png);
        File.WriteAllText(Path.Combine(_folder, "notes.txt"), "not an image");
        File.WriteAllBytes(Path.Combine(_root, "outside.png"), Png);
        _host = UserContentHost.HostFor(_folder)!;
        _document = UserContentHost.DocumentUri(Path.Combine(_folder, "index.html"))!;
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

    private ClipboardRichSelectionResult Clean(string html, bool scripts = true) => HtmlSelectionCleaner.Clean(html, _document, Nonce, scripts);

    private static string Token(int n) => $"folio-export-image-{Nonce}-{n}";

    // ---- hostile markup -----------------------------------------------------------------------------

    [Theory]
    [InlineData("<p>a<script>alert(1)</script>b</p>", "<div><p>ab</p></div>")]
    [InlineData("<p onclick=\"steal()\" onmouseover=\"x()\" id=\"p\" class=\"c\" style=\"color:red\">a</p>", "<div><p>a</p></div>")]
    [InlineData("<p>a<style>p{background:url(https://evil.example/x)}</style>b</p>", "<div><p>ab</p></div>")]
    [InlineData("<p style=\"background-image:url('https://evil.example/t.png')\">a</p>", "<div><p>a</p></div>")]
    [InlineData("<p>a<iframe src=\"https://evil.example/\">x</iframe><frame src=\"x\"><object data=\"x\">o</object><embed src=\"x\">b</p>", "<div><p>ab</p></div>")]
    [InlineData("<form action=\"https://evil.example/\"><p>a<input name=\"q\" value=\"v\"><button>go</button><select><option>o</option></select><textarea>t</textarea>b</p></form>", "<div><p>ab</p></div>")]
    [InlineData("<base href=\"https://evil.example/\"><meta http-equiv=\"refresh\" content=\"0;url=https://evil.example/\"><link rel=\"stylesheet\" href=\"https://evil.example/s.css\"><p>a</p>", "<div><p>a</p></div>")]
    [InlineData("<p>a<svg onload=\"x()\"><script>alert(1)</script><a href=\"javascript:x()\"><text>svg</text></a></svg>b</p>", "<div><p>ab</p></div>")]
    [InlineData("<p>a<template><img src=\"https://evil.example/t\"></template><audio src=\"x\"></audio><video src=\"x\"></video><canvas></canvas>b</p>", "<div><p>ab</p></div>")]
    [InlineData("<p>a<!--EndFragment--><!--StartFragment-->b</p>", "<div><p>ab</p></div>")]
    [InlineData("<p>a<span hidden>secret</span>b</p>", "<div><p>ab</p></div>")]
    [InlineData("<custom-card data-x=\"1\"><p>a</p></custom-card><font color=\"red\">b</font>", "<div><p>a</p>b</div>")]
    [InlineData("<p>x<math><mi>a</mi><mo>+</mo><mi>b</mi></math></p>", "<div><p>xa+b</p></div>")]
    public void Hostile_markup_leaves_only_text_and_structure(string html, string expected)
    {
        ClipboardRichSelectionResult result = Clean(html);
        Assert.False(result.Empty);
        Assert.Equal(expected, result.Html);
        Assert.Empty(result.Images);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData(" JavaScript:alert(1)")]
    [InlineData("java\tscript:alert(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("vbscript:x")]
    [InlineData("file:///C:/Windows/win.ini")]
    [InlineData("other.html")]
    [InlineData("#section")]
    [InlineData("https://user:pw@example.com/")]
    [InlineData("https://exa mple.com/")]
    public void Unsafe_or_meaningless_links_become_their_text(string href)
    {
        ClipboardRichSelectionResult result = Clean($"<p>see <a href=\"{href.Replace("\"", "&quot;", StringComparison.Ordinal)}\" onclick=\"x()\">this</a></p>");
        Assert.Equal("<div><p>see this</p></div>", result.Html);
        Assert.DoesNotContain("HYPERLINK", result.Rtf, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://example.com/a?b=c&d=e", "https://example.com/a?b=c&amp;d=e")]
    [InlineData("HTTP://Example.com", "http://example.com/")]
    [InlineData("mailto:someone@example.com", "mailto:someone@example.com")]
    public void Absolute_web_and_mail_links_are_kept_with_only_href_and_title(string href, string serialized)
    {
        ClipboardRichSelectionResult result = Clean($"<p><a href=\"{href}\" title=\"t\" target=\"_blank\" ping=\"https://evil.example/\" rel=\"x\">go</a></p>");
        Assert.Equal($"<div><p><a href=\"{serialized}\" title=\"t\">go</a></p></div>", result.Html);
        Assert.Contains("HYPERLINK", result.Rtf, StringComparison.Ordinal);
    }

    [Fact]
    public void Noscript_is_dropped_when_scripts_run_and_its_content_kept_when_they_do_not()
    {
        Assert.Equal("<div><p>a</p></div>", Clean("<p>a</p><noscript><p>fallback</p></noscript>", scripts: true).Html);
        Assert.Equal("<div><p>a</p><p>fallback</p></div>", Clean("<p>a</p><noscript><p>fallback</p></noscript>", scripts: false).Html);
    }

    [Fact]
    public void Task_check_boxes_become_characters()
    {
        Assert.Equal("<div><ul><li>☑ done</li><li>☐ open</li></ul></div>",
            Clean("<ul><li><input type=\"checkbox\" checked disabled> done</li><li><input type=\"CHECKBOX\"> open</li></ul>").Html);
    }

    [Fact]
    public void Nothing_but_removed_markup_is_empty()
    {
        Assert.True(Clean("<script>x</script><iframe src=\"x\"></iframe><style>p{}</style>").Empty);
        Assert.True(Clean("   ").Empty);
    }

    [Fact]
    public void A_bad_nonce_is_refused()
    {
        Assert.Throws<ArgumentException>(() => HtmlSelectionCleaner.Clean("<p>a</p>", _document, "XYZ"));
    }

    // ---- structure, styles, text and RTF ------------------------------------------------------------

    [Fact]
    public void Structure_is_kept_with_folios_inline_styles_only()
    {
        ClipboardRichSelectionResult result = Clean(
            "<h2 id=\"x\">Title</h2><table class=\"t\"><tr><th style=\"text-align:right\">H</th><td align=\"center\" colspan=\"2\" width=\"9\">c</td></tr></table>"
            + "<pre class=\"code\"><code class=\"lang-js\">let a = 1;</code></pre><blockquote style=\"color:red\"><p>q</p></blockquote>");
        Assert.Equal(
            "<div><h2>Title</h2><table style=\"border-collapse:collapse\"><tbody><tr>"
            + "<th style=\"border:1px solid #d0d7de;padding:4px 8px;font-weight:bold;text-align:right\">H</th>"
            + "<td colspan=\"2\" style=\"border:1px solid #d0d7de;padding:4px 8px;text-align:center\">c</td></tr></tbody></table>"
            + "<pre style=\"font-family:Consolas,'Courier New',monospace;font-size:10pt;background:#f6f8fa;padding:8px;white-space:pre-wrap\"><code>let a = 1;</code></pre>"
            + "<blockquote style=\"border-left:3px solid #d0d7de;margin-left:0;padding-left:12px;color:#57606a\"><p>q</p></blockquote></div>",
            result.Html);
    }

    [Fact]
    public void Plain_text_has_blocks_lists_quotes_cells_and_code()
    {
        ClipboardRichSelectionResult result = Clean(
            "<h1>Notes</h1><p>One   two\nthree</p><ol start=\"3\"><li>a</li><li>b<ul><li>c</li></ul></li></ol>"
            + "<blockquote><p>quoted</p></blockquote><table><tr><td>x</td><td>y</td></tr></table><pre>  keep\n    this</pre><hr><p>end</p>");
        Assert.Equal("Notes\n\nOne two three\n\n3. a\n4. b\n   - c\n\n> quoted\n\nx\ty\n\n  keep\n    this\n\n---\n\nend\n", result.Text);
    }

    [Fact]
    public void Rtf_escapes_everything_from_the_document()
    {
        ClipboardRichSelectionResult result = Clean("<p>{\\rtf1 \\par} ü 😀 <b>bold</b> <code>c</code></p><ul><li>item</li></ul>");
        string rtf = result.Rtf!;
        Assert.StartsWith("{\\rtf1\\ansi\\ansicpg1252\\deff0\\uc1", rtf, StringComparison.Ordinal);
        Assert.Contains("\\{\\\\rtf1 \\\\par\\} \\u252? \\u-10179?\\u-8704? {\\b bold} {\\f1 c}", rtf, StringComparison.Ordinal);
        Assert.Contains("{\\listtext \\u8226 ?\\tab}", rtf, StringComparison.Ordinal);
        Assert.True(Balanced(rtf), "the RTF groups are balanced: no text from the document opened or closed one");
    }

    /// <summary>True when the unescaped braces of <paramref name="rtf"/> nest and close to depth 0 exactly at the end.</summary>
    private static bool Balanced(string rtf)
    {
        int depth = 0;
        for (int i = 0; i < rtf.Length; i++)
        {
            if (rtf[i] == '\\')
            {
                i++; // the escaped character, whatever it is
            }
            else if (rtf[i] == '{')
            {
                depth++;
            }
            else if (rtf[i] == '}' && --depth < 0)
            {
                return false;
            }
            else if (depth == 0 && i < rtf.Length - 1)
            {
                return false;
            }
        }

        return depth == 0;
    }

    // ---- images -------------------------------------------------------------------------------------

    [Fact]
    public void Images_get_tokens_resolved_against_the_document_and_lose_srcset_and_handlers()
    {
        ClipboardRichSelectionResult result = Clean(
            "<p><img src=\"images/chart.png\" srcset=\"https://evil.example/2x.png 2x\" alt=\"chart\" width=\"40\" height=\"20\" onerror=\"x()\" loading=\"lazy\">"
            + "<picture><source srcset=\"https://evil.example/a.webp\"><img src=\"https://cdn.example/p.png\" alt=\"remote\" width=\"50%\"></picture></p>");
        Assert.Equal($"<div><p><img src=\"{Token(0)}\" alt=\"chart\" width=\"40\" height=\"20\"><img src=\"{Token(1)}\" alt=\"remote\"></p></div>", result.Html);
        Assert.Collection(
            result.Images,
            i =>
            {
                Assert.Equal(Token(0), i.Token);
                Assert.Equal($"https://{_host}/images/chart.png", i.Url);
                Assert.Equal(("chart", 40L, 20L), (i.Alt, i.Width!.Value, i.Height!.Value));
            },
            i =>
            {
                Assert.Equal("https://cdn.example/p.png", i.Url);
                Assert.Null(i.Width);
            });
        Assert.Contains($"{{\\*\\folioimage {Token(0)}}}", result.Rtf, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("javascript:x()")]
    [InlineData("file:///C:/secret.png")]
    [InlineData("data:image/svg+xml,<svg onload='x()'/>")]
    [InlineData("data:text/html;base64,PHNjcmlwdD4=")]
    public void Image_sources_that_are_not_web_urls_or_raster_data_become_alt_text(string src)
    {
        ClipboardRichSelectionResult result = Clean($"<p><img src=\"{src}\" alt=\"pic\"></p>");
        Assert.Equal("<div><p>[pic]</p></div>", result.Html);
        Assert.Empty(result.Images);
    }

    [Fact]
    public void An_inline_raster_data_image_stays_in_the_html_and_is_alt_text_in_rtf()
    {
        const string data = "data:image/png;base64,iVBORw0KGgo=";
        ClipboardRichSelectionResult result = Clean($"<p><img src=\"{data}\" alt=\"dot\"></p>");
        Assert.Equal($"<div><p><img src=\"{data}\" alt=\"dot\"></p></div>", result.Html);
        Assert.Empty(result.Images);
        Assert.Contains("[dot]", result.Rtf, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_host_resolves_images_with_the_html_views_folder_rules_and_never_fetches()
    {
        ClipboardRichSelectionResult cleaned = Clean(
            "<p><img src=\"images/chart.png\" alt=\"in\"><img src=\"../outside.png\" alt=\"out\"><img src=\".private/secret.png\" alt=\"dot\">"
            + "<img src=\"notes.txt\" alt=\"text\"><img src=\"https://cdn.example/r.png\" alt=\"remote\"><img src=\"https://doc-0000.folio.invalid/x.png\" alt=\"other host\"></p>");
        Assert.Equal(6, cleaned.Images.Count);

        RichClipboardContent blocked = await RichClipboard.BuildAsync(cleaned, new RichClipboardSources(_folder, _host, RemoteAllowed: false, UserContent: true),
            new Uri(Path.Combine(_folder, "index.html")), TestContext.Current.CancellationToken);
        string fileUrl = new Uri(Path.Combine(_folder, "images", "chart.png")).AbsoluteUri;
        Assert.Equal($"<div><p><img src=\"{fileUrl}\" alt=\"in\">[out][dot][text][remote][other host]</p></div>", blocked.Html);
        Assert.Equal((1, 1, 5), (blocked.ImagesLinked, blocked.ImagesEmbedded, blocked.ImagesMissing));
        Assert.Contains("\\pngblip", blocked.Rtf, StringComparison.Ordinal);
        Assert.DoesNotContain("folio-export-image", blocked.Rtf + blocked.Html, StringComparison.Ordinal);

        RichClipboardContent allowed = await RichClipboard.BuildAsync(cleaned, new RichClipboardSources(_folder, _host, RemoteAllowed: true, UserContent: true),
            null, TestContext.Current.CancellationToken);
        Assert.Contains("<img src=\"https://cdn.example/r.png\" alt=\"remote\">", allowed.Html, StringComparison.Ordinal);
        Assert.Contains("[remote]", allowed.Rtf, StringComparison.Ordinal); // linked in HTML, never fetched for the RTF
    }

    [Fact]
    public async Task The_cf_html_block_holds_the_clean_fragment_at_exact_byte_offsets()
    {
        ClipboardRichSelectionResult cleaned = Clean("<p onclick=\"x()\">Grüße <a href=\"https://example.com/\">link</a></p><script>bad()</script>");
        RichClipboardContent content = await RichClipboard.BuildAsync(cleaned, new RichClipboardSources(_folder, _host, false, UserContent: true),
            new Uri(Path.Combine(_folder, "index.html")), TestContext.Current.CancellationToken);
        CfHtmlDocument parsed = CfHtml.Parse(content.CfHtml);
        Assert.Equal("<div><p>Grüße <a href=\"https://example.com/\">link</a></p></div>", parsed.Fragment);
        byte[] bytes = content.CfHtml;
        Assert.Equal(CfHtml.StartMarker, Encoding.UTF8.GetString(bytes, parsed.StartFragment - CfHtml.StartMarker.Length, CfHtml.StartMarker.Length));
        Assert.Equal(CfHtml.EndMarker, Encoding.UTF8.GetString(bytes, parsed.EndFragment, CfHtml.EndMarker.Length));
        Assert.Equal(parsed.Fragment, Encoding.UTF8.GetString(bytes, parsed.StartFragment, parsed.EndFragment - parsed.StartFragment));
        Assert.Equal("Grüße link\r\n", content.Text);
    }

    // ---- the view's answer --------------------------------------------------------------------------

    [Theory]
    [InlineData("{\"kind\":\"none\"}", HtmlSelectionKind.None, "")]
    [InlineData("{\"kind\":\"tooLarge\"}", HtmlSelectionKind.TooLarge, "")]
    [InlineData("{\"kind\":\"field\",\"text\":\"a\\nb\"}", HtmlSelectionKind.Field, "a\nb")]
    [InlineData("{\"kind\":\"selection\",\"html\":\"<p>x</p>\"}", HtmlSelectionKind.Selection, "<p>x</p>")]
    [InlineData("{\"kind\":\"selection\",\"html\":\"\"}", HtmlSelectionKind.None, "")]
    [InlineData("{\"kind\":\"selection\",\"html\":42}", HtmlSelectionKind.Invalid, "")]
    [InlineData("{\"kind\":\"other\"}", HtmlSelectionKind.Invalid, "")]
    [InlineData("\"<p>x</p>\"", HtmlSelectionKind.Invalid, "")]
    [InlineData("null", HtmlSelectionKind.Invalid, "")]
    [InlineData("not json", HtmlSelectionKind.Invalid, "")]
    [InlineData("", HtmlSelectionKind.Invalid, "")]
    public void The_views_answer_is_read_as_exactly_the_scripts_shapes(string json, HtmlSelectionKind kind, string value)
    {
        HtmlSelectionRead read = HtmlSelectionRead.Parse(json);
        Assert.Equal(kind, read.Kind);
        Assert.Equal(value, read.Value);
    }

    [Fact]
    public void An_answer_over_the_limit_is_too_large()
    {
        string json = "{\"kind\":\"selection\",\"html\":\"" + new string('a', UserContentScripts.MaxSelectionChars + 1) + "\"}";
        Assert.Equal(HtmlSelectionKind.TooLarge, HtmlSelectionRead.Parse(json).Kind);
    }

    [Fact]
    public void The_selection_script_is_a_constant_that_never_copies_passwords()
    {
        string script = UserContentScripts.ReadSelection;
        Assert.StartsWith("(() => {", script, StringComparison.Ordinal);
        Assert.EndsWith("})()", script, StringComparison.Ordinal);
        Assert.Contains("'password') return { kind: 'none' }", script, StringComparison.Ordinal);
        Assert.Contains("const max = " + UserContentScripts.MaxSelectionChars.ToString(System.Globalization.CultureInfo.InvariantCulture) + ";", script, StringComparison.Ordinal);
        Assert.DoesNotContain("innerHTML =", script, StringComparison.Ordinal); // reads only
        Assert.DoesNotContain("fetch", script, StringComparison.Ordinal);
        Assert.DoesNotContain("postMessage", script, StringComparison.Ordinal);
    }
}
