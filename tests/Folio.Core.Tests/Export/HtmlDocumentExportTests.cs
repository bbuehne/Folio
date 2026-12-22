using System.Diagnostics;
using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Folio.Core.Export;
using Folio.Core.Net;
using Folio.Core.Tests.Documents;
using Xunit;

namespace Folio.Core.Tests.Export;

/// <summary>
/// The HTML document export (folio-u6y.5, ADR 0630) on real temp folders: what the view loads is embedded, under the view's own
/// folder rules (dot names, traversal, junctions and other hosts refused) and its remote policy (blocked: nothing fetched;
/// allowed: only public addresses, only through the fetcher); the script policy follows "Disable scripts" (removed, or kept in a
/// sandboxed frame); the file is UTF-8 with a closed CSP; the source is never written.
/// </summary>
public sealed class HtmlDocumentExportTests : IDisposable
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 7, 7, 7];
    private static readonly byte[] OutsidePng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0xEE, 0xEE, 0xEE, 0xEE];
    private readonly TempDirectory _temp = new();
    private readonly string _folder;
    private readonly List<string> _fetched = [];

    public HtmlDocumentExportTests()
    {
        _folder = Path.Combine(_temp.Path, "site");
        Directory.CreateDirectory(Path.Combine(_folder, "images"));
        Directory.CreateDirectory(Path.Combine(_folder, "css"));
        Directory.CreateDirectory(Path.Combine(_folder, ".git"));
        File.WriteAllBytes(Path.Combine(_folder, "images", "a.png"), Png);
        File.WriteAllBytes(Path.Combine(_folder, ".git", "secret.png"), OutsidePng);
        File.WriteAllBytes(Path.Combine(_temp.Path, "outside.png"), OutsidePng);
        File.WriteAllText(Path.Combine(_temp.Path, "outside.css"), "p { color: red; }");
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        string link = Path.Combine(_folder, "link-out");
        if (Directory.Exists(link))
        {
            Directory.Delete(link); // a junction is removed as a link first
        }

        _temp.Dispose();
    }

    private string Doc => Path.Combine(_folder, "page.html");

    private static string B64(byte[] bytes) => Convert.ToBase64String(bytes);

    private HtmlDocumentExportOptions Options(bool scripts = false, bool remote = false, Func<string, RemoteFetchResponse>? answer = null) => new()
    {
        ScriptsEnabled = scripts,
        RemoteAllowed = remote,
        FetchRemote = (request, _) =>
        {
            _fetched.Add(request.Url);
            Assert.Equal("GET", request.Method);
            return Task.FromResult(answer?.Invoke(request.Url) ?? Answer(404, null, null));
        },
    };

    private static RemoteFetchResponse Answer(int status, string? type, byte[]? body) =>
        new(RemoteFetchOutcome.Fetched, status, "x", type is null ? [] : [new("Content-Type", type)], body, null);

    private Task<HtmlDocumentExportResult> ExportAsync(string html, HtmlDocumentExportOptions? options = null, string? path = null) =>
        HtmlDocumentExport.AssembleAsync(html, path ?? Doc, options ?? Options(), Ct);

    private static IHtmlDocument Parse(string html, bool scripting = false) =>
        new HtmlParser(new HtmlParserOptions { IsScripting = scripting }).ParseDocument(html);

    /// <summary>The page inside the sandboxed frame of a scripts-kept export.</summary>
    private static IHtmlDocument Inner(string html)
    {
        IElement frame = Assert.Single(Parse(html).QuerySelectorAll("iframe"));
        return Parse(frame.GetAttribute("srcdoc")!, scripting: true);
    }

    private static string DecodeDataUrl(string dataUrl)
    {
        int comma = dataUrl.IndexOf(',', StringComparison.Ordinal);
        return Encoding.UTF8.GetString(Convert.FromBase64String(dataUrl[(comma + 1)..]));
    }

    // ---- the fixture and the offline browser proof ----

    /// <summary>
    /// The files the Playwright offline proof loads (<c>src/Folio.Web/tests/e2e/html-export/</c>) are exactly what the
    /// assembler makes of <c>fixtures/html/export-site</c> now, so the browser test checks the real output. Set
    /// <c>FOLIO_UPDATE_EXPORT_GOLDEN=1</c> to rewrite them after an intended change (then review the diff).
    /// </summary>
    [Theory]
    [InlineData(false, "export-site.scripts-off.html")]
    [InlineData(true, "export-site.scripts-on.html")]
    public async Task The_fixture_export_is_the_file_the_offline_browser_test_loads(bool scripts, string golden)
    {
        string site = CopyFixtureSite();
        string index = Path.Combine(site, "index.html");
        byte[] before = File.ReadAllBytes(index);

        HtmlDocumentExportResult result = await HtmlDocumentExport.AssembleAsync(
            Encoding.UTF8.GetString(before), index, Options(scripts), Ct);

        string goldenPath = Path.Combine(TestFiles.RepoRoot, "src", "Folio.Web", "tests", "e2e", "html-export", golden);
        byte[] bytes = new UTF8Encoding(false).GetBytes(result.Html);
        if (Environment.GetEnvironmentVariable("FOLIO_UPDATE_EXPORT_GOLDEN") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(goldenPath)!);
            File.WriteAllBytes(goldenPath, bytes);
        }

        Assert.True(File.Exists(goldenPath), $"{goldenPath} is missing: run with FOLIO_UPDATE_EXPORT_GOLDEN=1");
        Assert.Equal(Encoding.UTF8.GetString(File.ReadAllBytes(goldenPath)), result.Html);

        // What the fixture holds: css/site.css (importing base.css), the font, two images, a script; the frame, the remote
        // image (remote content off), ../outside.png and .hidden/secret.png are left out.
        Assert.Empty(_fetched);
        Assert.Equal(1, result.RemoteBlocked);
        Assert.Equal(scripts, result.ScriptsKept);
        Assert.Equal(scripts ? 0 : 2, result.ScriptsRemoved);
        Assert.Contains(result.Problems, p => p.StartsWith("<iframe> index.html:", StringComparison.Ordinal));
        Assert.Contains(result.Problems, p => p.Contains("/outside.png: file not found", StringComparison.Ordinal));
        Assert.Contains(result.Problems, p => p.Contains("/.hidden/secret.png: refused", StringComparison.Ordinal));
        Assert.Equal(3, result.Missing);
        Assert.Equal(before, File.ReadAllBytes(index)); // the source is untouched
    }

    private string CopyFixtureSite()
    {
        string source = TestFiles.Fixture("html", "export-site");
        string target = Path.Combine(_temp.Path, "export-site");
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }

        return target;
    }

    // ---- inlining ----

    [Fact]
    public async Task A_relative_stylesheet_is_inlined_with_its_imports_fonts_and_images()
    {
        File.WriteAllText(Path.Combine(_folder, "css", "site.css"),
            "@import url(\"base.css\") screen;\n@font-face { font-family: F; src: url('../fonts/f.woff2') format(\"woff2\"); }\n"
            + ".b { background: url(../images/a.png) no-repeat; }\n/* url(../images/a.png) in a comment */\n.s::after { content: \"url(x.png)\"; }\n");
        File.WriteAllText(Path.Combine(_folder, "css", "base.css"), "h1 { color: rgb(1, 2, 3); }");
        Directory.CreateDirectory(Path.Combine(_folder, "fonts"));
        byte[] font = [0x77, 0x4F, 0x46, 0x32, 1, 2, 3];
        File.WriteAllBytes(Path.Combine(_folder, "fonts", "f.woff2"), font);

        HtmlDocumentExportResult result = await ExportAsync("<!DOCTYPE html><html><head><link rel=\"stylesheet\" href=\"css/site.css\" media=\"all\"></head><body><h1>x</h1></body></html>");

        IHtmlDocument doc = Parse(result.Html);
        Assert.Empty(doc.QuerySelectorAll("link"));
        IElement style = Assert.Single(doc.QuerySelectorAll("style"));
        Assert.Equal("all", style.GetAttribute("media"));
        string css = style.TextContent;
        Assert.Contains($"url(\"data:font/woff2;base64,{B64(font)}\") format(\"woff2\")", css, StringComparison.Ordinal);
        Assert.Contains($"url(\"data:image/png;base64,{B64(Png)}\") no-repeat", css, StringComparison.Ordinal);
        Assert.Contains("/* url(../images/a.png) in a comment */", css, StringComparison.Ordinal); // comments untouched
        Assert.Contains("content: \"url(x.png)\"", css, StringComparison.Ordinal);                 // strings untouched
        string import = css[(css.IndexOf("@import url(\"", StringComparison.Ordinal) + "@import url(\"".Length)..];
        Assert.StartsWith("data:text/css;charset=utf-8;base64,", import, StringComparison.Ordinal);
        Assert.Contains("\") screen;", import, StringComparison.Ordinal); // the media condition keeps its meaning
        Assert.Equal("h1 { color: rgb(1, 2, 3); }", DecodeDataUrl(import[..import.IndexOf('"', StringComparison.Ordinal)]));
        Assert.Equal(0, result.Missing);
        Assert.Equal(4, result.Embedded); // site.css, base.css, the font, the image
    }

    [Fact]
    public async Task Images_srcset_style_attributes_style_elements_media_and_svg_images_become_data_urls()
    {
        File.WriteAllText(Path.Combine(_folder, "images", "b.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
        string html = "<!DOCTYPE html><html><head><style>.x { background-image: url(images/a.png); }</style>"
            + "<link rel=\"icon\" href=\"images/b.svg\"></head><body>"
            + "<img id=\"i\" src=\"images/a.png\" srcset=\"images/a.png 1x, images/missing.png 2x\">"
            + "<picture><source srcset=\"images/b.svg\" type=\"image/svg+xml\"></picture>"
            + "<div id=\"d\" style=\"background: url('images/a.png')\"></div>"
            + "<video id=\"v\" poster=\"images/a.png\"></video>"
            + "<table background=\"images/a.png\"><tr><td>t</td></tr></table>"
            + "<svg><image id=\"s1\" href=\"images/a.png\"/><image id=\"s2\" xlink:href=\"images/b.svg\"/><use href=\"#s1\"/><use id=\"u\" href=\"images/b.svg#x\"/></svg>"
            + "<img id=\"data\" src=\"data:image/gif;base64,R0lGODlhAQABAAAAACw=\"></body></html>";

        HtmlDocumentExportResult result = await ExportAsync(html);

        IHtmlDocument doc = Parse(result.Html);
        string png = $"data:image/png;base64,{B64(Png)}";
        Assert.Equal(png, doc.GetElementById("i")!.GetAttribute("src"));
        Assert.Equal($"{png} 1x", doc.GetElementById("i")!.GetAttribute("srcset")); // the missing 2x candidate is dropped
        Assert.StartsWith("data:image/svg+xml;base64,", doc.QuerySelector("source")!.GetAttribute("srcset"), StringComparison.Ordinal);
        Assert.StartsWith("data:image/svg+xml;base64,", doc.QuerySelector("link[rel=icon]")!.GetAttribute("href"), StringComparison.Ordinal);
        Assert.Contains($"url(\"{png}\")", doc.GetElementById("d")!.GetAttribute("style"), StringComparison.Ordinal);
        Assert.Contains($"url(\"{png}\")", doc.QuerySelector("style")!.TextContent, StringComparison.Ordinal);
        Assert.Equal(png, doc.GetElementById("v")!.GetAttribute("poster"));
        Assert.Equal(png, doc.QuerySelector("table")!.GetAttribute("background"));
        Assert.Equal(png, doc.GetElementById("s1")!.GetAttribute("href"));
        Assert.StartsWith("data:image/svg+xml;base64,", doc.GetElementById("s2")!.GetAttribute("http://www.w3.org/1999/xlink", "href"), StringComparison.Ordinal);
        Assert.Equal("#s1", doc.QuerySelectorAll("use")[0].GetAttribute("href")); // in-document references stay
        Assert.Null(doc.GetElementById("u")!.GetAttribute("href"));                // references to other files are left out
        Assert.Equal("data:image/gif;base64,R0lGODlhAQABAAAAACw=", doc.GetElementById("data")!.GetAttribute("src"));
        Assert.Contains(result.Problems, p => p.EndsWith("/images/missing.png: file not found", StringComparison.Ordinal));
        Assert.Contains(result.Problems, p => p.StartsWith("images/b.svg#x: SVG references to other files", StringComparison.Ordinal));
        Assert.Equal(2, result.Missing);
    }

    // ---- folder rules ----

    [Theory]
    [InlineData("../outside.png")]
    [InlineData("..\\outside.png")]
    [InlineData("%2e%2e/outside.png")]
    [InlineData("images/../../outside.png")]
    [InlineData(".git/secret.png")]
    [InlineData("%2egit/secret.png")]
    [InlineData("images/../.git/secret.png")]
    public async Task Traversal_and_dot_names_never_reach_files_outside_the_view_scope(string reference)
    {
        HtmlDocumentExportResult result = await ExportAsync($"<p><img id=\"x\" src=\"{reference}\"><span style=\"background:url({reference})\"></span></p>");

        Assert.DoesNotContain(B64(OutsidePng), result.Html, StringComparison.Ordinal);
        Assert.Null(Parse(result.Html).GetElementById("x")!.GetAttribute("src"));
        Assert.Contains(ExportCss.EmptyUrl, result.Html, StringComparison.Ordinal);
        Assert.Equal(0, result.Embedded);
        Assert.Equal(2, result.Missing);
        Assert.NotEmpty(result.Problems);
    }

    [Theory]
    [InlineData("file:///C:/Windows/win.ini")]
    [InlineData("https://0123456789abcdef.folio-user.invalid/outside.png")]
    [InlineData("https://app.folio.invalid/editor.html")]
    [InlineData("ftp://example.com/a.png")]
    public async Task Other_schemes_and_hosts_are_refused(string reference)
    {
        HtmlDocumentExportResult result = await ExportAsync($"<img id=\"x\" src=\"{reference}\">", Options(remote: true));

        Assert.Null(Parse(result.Html).GetElementById("x")!.GetAttribute("src"));
        Assert.Empty(_fetched);
        Assert.Equal(1, result.Missing);
    }

    [Fact]
    public async Task A_stylesheet_outside_the_folder_is_not_inlined()
    {
        HtmlDocumentExportResult result = await ExportAsync("<link rel=\"stylesheet\" href=\"../outside.css\"><style>@import \"../outside.css\";</style>");

        Assert.DoesNotContain("color: red", result.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes("p { color: red; }")), result.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("@import", result.Html, StringComparison.Ordinal); // a failed import is dropped whole
        Assert.Empty(Parse(result.Html).QuerySelectorAll("link"));
    }

    [Fact]
    public async Task Files_behind_a_junction_are_refused()
    {
        string elsewhere = Path.Combine(_temp.Path, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        File.WriteAllBytes(Path.Combine(elsewhere, "p.png"), OutsidePng);
        string link = Path.Combine(_folder, "link-out");
        using (Process process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{elsewhere}\"")
        { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true })!)
        {
            await process.WaitForExitAsync(Ct);
        }

        if (!File.Exists(Path.Combine(link, "p.png")))
        {
            Assert.Skip("mklink /J is not available here");
        }

        HtmlDocumentExportResult result = await ExportAsync("<img src=\"link-out/p.png\">");

        Assert.DoesNotContain(B64(OutsidePng), result.Html, StringComparison.Ordinal);
        Assert.Contains(result.Problems, p => p.Contains("symbolic link or junction", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_stylesheet_or_script_must_have_the_type_the_view_would_apply()
    {
        File.WriteAllText(Path.Combine(_folder, "style.txt"), "p { color: red; }");
        File.WriteAllText(Path.Combine(_folder, "code.txt"), "alert(1)");

        HtmlDocumentExportResult result = await ExportAsync(
            "<link rel=\"stylesheet\" href=\"style.txt\"><script src=\"code.txt\"></script><p>x</p>", Options(scripts: true));

        IHtmlDocument inner = Inner(result.Html);
        Assert.Empty(inner.QuerySelectorAll("link"));
        Assert.Empty(inner.QuerySelectorAll("script")); // a script whose file is refused is removed, not left to run its text
        Assert.Contains(result.Problems, p => p.EndsWith("/style.txt: not a stylesheet file", StringComparison.Ordinal));
        Assert.Contains(result.Problems, p => p.EndsWith("/code.txt: not a script file", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("<img src='notes.txt'>")]
    [InlineData("<img srcset='notes.txt 2x'>")]
    [InlineData("<img src='data.json'>")]
    [InlineData("<img src='unknown.key'>")]
    [InlineData("<img src='noextension'>")]
    [InlineData("<img src='clip.mp4'>")]
    [InlineData("<picture><source src='notes.txt' srcset='notes.txt'><img></picture>")]
    [InlineData("<video src='notes.txt' poster='notes.txt'></video>")]
    [InlineData("<video poster='clip.mp4'></video>")]
    [InlineData("<video><source src='notes.txt'></video>")]
    [InlineData("<video><track src='notes.txt'></video>")]
    [InlineData("<audio src='notes.txt'></audio>")]
    [InlineData("<audio src='images/a.png'></audio>")]
    [InlineData("<input type=image src='notes.txt'>")]
    [InlineData("<table background='notes.txt'><tr background='notes.txt'><td background='notes.txt'>x</table>")]
    [InlineData("<link rel=icon href='notes.txt'>")]
    [InlineData("<svg><image href='notes.txt'/></svg>")]
    [InlineData("<svg><image xlink:href='notes.txt'/></svg>")]
    [InlineData("<p style='background:url(notes.txt)'>x</p>")]
    [InlineData("<style>@font-face{font-family:f;src:url(notes.txt)} p{background:url(clip.mp4)}</style>")]
    public async Task A_file_whose_type_does_not_fit_the_element_is_left_out_and_reported(string html)
    {
        const string marker = "text that is not a picture";
        foreach (string name in new[] { "notes.txt", "data.json", "unknown.key", "noextension", "clip.mp4" })
        {
            File.WriteAllText(Path.Combine(_folder, name), marker);
        }

        HtmlDocumentExportResult result = await ExportAsync(html);

        Assert.Equal(0, result.Embedded);
        Assert.True(result.Missing > 0);
        Assert.All(result.Problems, p => Assert.Contains(": not a", p, StringComparison.Ordinal));
        Assert.DoesNotContain(B64(System.Text.Encoding.UTF8.GetBytes(marker))[..20], result.Html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<img src='f.svg'>", "image/svg+xml")]
    [InlineData("<img src='f.jfif'>", "image/jpeg")]
    [InlineData("<picture><source srcset='f.avif'><img></picture>", "image/avif")]
    [InlineData("<video src='f.mp4'></video>", "video/mp4")]
    [InlineData("<video src='f.MOV'></video>", "video/quicktime")]
    [InlineData("<video src='f.ogg'></video>", "audio/ogg")]
    [InlineData("<audio src='f.webm'></audio>", "video/webm")]
    [InlineData("<audio><source src='f.m4a'></audio>", "audio/mp4")]
    [InlineData("<audio><source src='f.flac'></audio>", "audio/flac")]
    [InlineData("<video><track src='f.vtt'></video>", "text/vtt")]
    [InlineData("<link rel=icon href='f.ico'>", "image/x-icon")]
    [InlineData("<style>@font-face{font-family:f;src:url(f.woff2)}</style>", "font/woff2")]
    [InlineData("<style>p{cursor:url(f.cur),auto}</style>", "image/x-icon")]
    public async Task A_file_whose_type_fits_the_element_is_embedded(string html, string type)
    {
        string name = System.Text.RegularExpressions.Regex.Match(html, @"f\.\w+").Value;
        File.WriteAllBytes(Path.Combine(_folder, name), Png);

        HtmlDocumentExportResult result = await ExportAsync(html);

        Assert.Empty(result.Problems);
        Assert.Equal(1, result.Embedded);
        Assert.Contains($"data:{type};base64,{B64(Png)}", result.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_remote_file_must_fit_too_and_a_font_sent_without_a_type_goes_by_its_name()
    {
        HtmlDocumentExportResult result = await ExportAsync(
            "<img src='https://example.com/a.png'><img src='https://example.com/page'><style>@font-face{font-family:f;src:url(https://example.com/f.woff2)}</style>",
            Options(remote: true, answer: url => url.EndsWith("page", StringComparison.Ordinal) ? Answer(200, "text/html", Png)
                : url.EndsWith("woff2", StringComparison.Ordinal) ? Answer(200, "application/octet-stream", Png)
                : Answer(200, "image/png", Png)));

        Assert.Equal(2, result.Embedded);
        Assert.Contains("data:font/woff2;base64,", result.Html, StringComparison.Ordinal);
        Assert.Contains("text/html", Assert.Single(result.Problems), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_base_on_the_documents_own_host_is_followed_and_any_other_is_ignored()
    {
        HtmlDocumentExportResult inFolder = await ExportAsync("<head><base href=\"images/\"></head><body><img id=\"x\" src=\"a.png\"></body>");
        HtmlDocumentExportResult elsewhere = await ExportAsync("<head><base href=\"https://example.com/images/\"></head><body><img id=\"x\" src=\"images/a.png\"></body>");

        Assert.Equal($"data:image/png;base64,{B64(Png)}", Parse(inFolder.Html).GetElementById("x")!.GetAttribute("src"));
        Assert.Equal($"data:image/png;base64,{B64(Png)}", Parse(elsewhere.Html).GetElementById("x")!.GetAttribute("src"));
        Assert.Empty(Parse(inFolder.Html).QuerySelectorAll("base"));
        Assert.Empty(Parse(elsewhere.Html).QuerySelectorAll("base"));
        Assert.Empty(_fetched);
    }

    [Fact]
    public async Task Stylesheet_import_cycles_end()
    {
        File.WriteAllText(Path.Combine(_folder, "css", "a.css"), "@import \"b.css\";\n.a { color: blue; }");
        File.WriteAllText(Path.Combine(_folder, "css", "b.css"), "@import \"a.css\";\n.b { color: green; }");

        HtmlDocumentExportResult result = await ExportAsync("<link rel=\"stylesheet\" href=\"css/a.css\">");

        Assert.Contains(".a { color: blue; }", result.Html, StringComparison.Ordinal);
        Assert.Contains(result.Problems, p => p.EndsWith("/css/a.css: the stylesheet imports itself", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_untitled_document_embeds_nothing_local_and_says_why()
    {
        HtmlDocumentExportResult result = await HtmlDocumentExport.AssembleAsync("<img id=\"x\" src=\"images/a.png\">", null, Options(), Ct);

        Assert.Null(Parse(result.Html).GetElementById("x")!.GetAttribute("src"));
        Assert.Contains(result.Problems, p => p.EndsWith("the document is not saved in a folder", StringComparison.Ordinal));
    }

    // ---- remote content ----

    [Fact]
    public async Task Remote_files_are_not_fetched_while_remote_content_is_blocked_and_are_not_reported_as_missing()
    {
        HtmlDocumentExportResult result = await ExportAsync(
            "<img id=\"x\" src=\"https://images.example.com/a.png\"><link rel=\"stylesheet\" href=\"https://cdn.example.com/s.css\">", Options(remote: false));

        Assert.Empty(_fetched);
        Assert.Equal(2, result.RemoteBlocked);
        Assert.Equal(0, result.Missing);
        Assert.Empty(result.Problems);
        Assert.DoesNotContain("example.com", result.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Allowed_remote_files_come_only_through_the_host_fetcher_and_their_urls_resolve_against_the_remote_file()
    {
        byte[] remotePng = [0x89, 0x50, 0x4E, 0x47, 5, 5];
        HtmlDocumentExportResult result = await ExportAsync(
            "<link rel=\"stylesheet\" href=\"https://cdn.example.com/css/s.css\"><img id=\"x\" src=\"https://images.example.com/a.png\">",
            Options(remote: true, answer: url => url switch
            {
                "https://cdn.example.com/css/s.css" => Answer(200, "text/css; charset=utf-8", Encoding.UTF8.GetBytes(".r { background: url(../img/r.png); }")),
                "https://cdn.example.com/img/r.png" => Answer(200, "image/png", remotePng),
                "https://images.example.com/a.png" => Answer(200, "image/png", remotePng),
                _ => Answer(404, null, null),
            }));

        Assert.Equal(["https://cdn.example.com/css/s.css", "https://cdn.example.com/img/r.png", "https://images.example.com/a.png"], _fetched);
        Assert.Contains($".r {{ background: url(\"data:image/png;base64,{B64(remotePng)}\"); }}", result.Html, StringComparison.Ordinal);
        Assert.Equal($"data:image/png;base64,{B64(remotePng)}", Parse(result.Html).GetElementById("x")!.GetAttribute("src"));
        Assert.Equal(0, result.Missing);
    }

    [Theory]
    [InlineData("http://127.0.0.1/a.png")]
    [InlineData("http://localhost/a.png")]
    [InlineData("http://192.168.1.1/a.png")]
    [InlineData("http://[::1]/a.png")]
    [InlineData("http://router/a.png")]
    [InlineData("http://user@example.com/a.png")]
    public async Task Private_and_local_addresses_never_reach_the_fetcher_even_when_remote_content_is_allowed(string url)
    {
        HtmlDocumentExportResult result = await ExportAsync($"<img id=\"x\" src=\"{url}\">", Options(remote: true));

        Assert.Empty(_fetched);
        Assert.Null(Parse(result.Html).GetElementById("x")!.GetAttribute("src"));
        Assert.Equal(1, result.Missing);
    }

    [Fact]
    public async Task Remote_failures_and_wrong_types_are_reported_and_left_out()
    {
        HtmlDocumentExportResult result = await ExportAsync(
            "<img id=\"x\" src=\"https://example.com/gone.png\"><link rel=\"stylesheet\" href=\"https://example.com/s.css\">",
            Options(remote: true, answer: url => url.EndsWith(".css", StringComparison.Ordinal)
                ? Answer(200, "text/html", Encoding.UTF8.GetBytes("<html>"))
                : Answer(404, null, null)));

        Assert.Contains("https://example.com/gone.png: the server answered 404", result.Problems);
        Assert.Contains("https://example.com/s.css: the server sent text/html, which is not a stylesheet", result.Problems);
        Assert.Empty(Parse(result.Html).QuerySelectorAll("link"));
    }

    // ---- scripts ----

    [Fact]
    public async Task With_scripts_off_no_script_handler_or_javascript_url_is_written_and_noscript_shows()
    {
        File.WriteAllText(Path.Combine(_folder, "app.js"), "document.title = 'ran';");
        string html = "<!DOCTYPE html><html><head><script src=\"app.js\"></script></head><body onload=\"x()\">"
            + "<p id=\"p\" onclick=\"y()\" onmouseover=\"z()\">text</p><a id=\"a\" href=\" java&#09;script:alert(1)\">a</a>"
            + "<noscript><p id=\"ns\">No scripts here.</p></noscript><svg><script>alert(2)</script><a id=\"sa\" xlink:href=\"javascript:alert(3)\">s</a></svg>"
            + "<script>alert(4)</script></body></html>";

        HtmlDocumentExportResult result = await ExportAsync(html, Options(scripts: false));

        IHtmlDocument doc = Parse(result.Html);
        Assert.Empty(doc.QuerySelectorAll("script"));
        Assert.Empty(doc.QuerySelectorAll("noscript"));
        Assert.Equal("No scripts here.", doc.GetElementById("ns")!.TextContent); // shown, as the view shows it with scripts off
        Assert.DoesNotContain(" on", string.Concat(doc.All.SelectMany(e => e.Attributes).Select(a => " " + a.Name)), StringComparison.Ordinal);
        Assert.Null(doc.GetElementById("a")!.GetAttribute("href"));
        Assert.DoesNotContain("javascript", result.Html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("alert", result.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(B64(Encoding.UTF8.GetBytes("document.title = 'ran';")), result.Html, StringComparison.Ordinal);
        Assert.Empty(doc.QuerySelectorAll("iframe"));
        Assert.Contains("script-src 'none'", doc.QuerySelector("meta[http-equiv=Content-Security-Policy]")!.GetAttribute("content"), StringComparison.Ordinal);
        Assert.Equal(3, result.ScriptsRemoved);
        Assert.False(result.ScriptsKept);
    }

    [Fact]
    public async Task With_scripts_on_the_page_keeps_its_scripts_inside_a_sandboxed_frame_with_no_network()
    {
        File.WriteAllText(Path.Combine(_folder, "app.js"), "document.title = 'ran';");
        string html = "<!DOCTYPE html><html lang=\"fr\"><head><title>T &amp; \"q\"</title><script src=\"app.js\" defer></script></head><body>"
            + "<p id=\"p\" onclick=\"y()\">text</p><a id=\"ext\" href=\"https://example.com/\" target=\"_blank\">e</a><a id=\"frag\" href=\"#p\">f</a>"
            + "<a id=\"js\" href=\"javascript:alert(1)\">j</a><noscript><p>off</p></noscript><script>window.inline = 1;</script></body></html>";

        HtmlDocumentExportResult result = await ExportAsync(html, Options(scripts: true));

        IHtmlDocument outer = Parse(result.Html);
        Assert.Empty(outer.QuerySelectorAll("script"));
        Assert.Equal("fr", outer.DocumentElement.GetAttribute("lang"));
        Assert.Equal("T & \"q\"", outer.Title);
        IElement frame = Assert.Single(outer.QuerySelectorAll("iframe"));
        Assert.Equal("allow-scripts allow-top-navigation-by-user-activation", frame.GetAttribute("sandbox")); // no same-origin, popups, modals, forms
        string csp = outer.QuerySelector("meta[http-equiv=Content-Security-Policy]")!.GetAttribute("content")!;
        Assert.Contains("connect-src 'none'", csp, StringComparison.Ordinal);
        Assert.Contains("default-src 'none'", csp, StringComparison.Ordinal);

        IHtmlDocument inner = Inner(result.Html);
        IElement external = inner.QuerySelector("script[defer]")!;
        Assert.Equal($"data:text/javascript;charset=utf-8;base64,{B64(Encoding.UTF8.GetBytes("document.title = 'ran';"))}", external.GetAttribute("src"));
        Assert.Equal("window.inline = 1;", inner.QuerySelectorAll("script")[1].TextContent);
        Assert.Equal("y()", inner.GetElementById("p")!.GetAttribute("onclick"));
        Assert.Equal("_top", inner.GetElementById("ext")!.GetAttribute("target"));
        Assert.Null(inner.GetElementById("frag")!.GetAttribute("target"));
        Assert.Null(inner.GetElementById("js")!.GetAttribute("href"));
        Assert.Equal("<p>off</p>", inner.QuerySelector("noscript")!.TextContent); // raw text, as a scripting browser reads it
        Assert.Equal(csp, inner.QuerySelector("meta[http-equiv=Content-Security-Policy]")!.GetAttribute("content"));
        Assert.True(result.ScriptsKept);
        Assert.Equal(0, result.ScriptsRemoved);
    }

    [Fact]
    public async Task Frames_objects_and_embeds_are_left_out_and_reported()
    {
        HtmlDocumentExportResult result = await ExportAsync(
            "<iframe src=\"other.html\"></iframe><iframe srcdoc=\"&lt;script&gt;alert(1)&lt;/script&gt;\"></iframe><object data=\"a.pdf\"></object><embed src=\"a.swf\"><p>kept</p>",
            Options(scripts: true));

        IHtmlDocument inner = Inner(result.Html);
        Assert.Empty(inner.QuerySelectorAll("iframe, object, embed"));
        Assert.Equal("kept", inner.QuerySelector("p")!.TextContent);
        Assert.Equal(4, result.Missing);
        Assert.Contains("<iframe> other.html: frames and embedded objects are not included", result.Problems);
        Assert.Contains("<object> a.pdf: frames and embedded objects are not included", result.Problems);
    }

    [Fact]
    public async Task Meta_refresh_the_pages_own_csp_and_charset_are_replaced_by_the_exports_head()
    {
        HtmlDocumentExportResult result = await ExportAsync(
            "<html><head><meta http-equiv=\"refresh\" content=\"0;url=https://example.com/\"><meta http-equiv=\"Content-Security-Policy\" content=\"img-src 'self'\">"
            + "<meta charset=\"windows-1252\"><meta name=\"description\" content=\"d\"><link rel=\"preconnect\" href=\"https://example.com\"></head><body>x</body></html>");

        IHtmlDocument doc = Parse(result.Html);
        IElement[] metas = [.. doc.Head!.Children];
        Assert.Equal("utf-8", metas[0].GetAttribute("charset"));
        Assert.Equal(HtmlDocumentExport.ContentSecurityPolicy(false), metas[1].GetAttribute("content"));
        Assert.Equal("no-referrer", metas[2].GetAttribute("content"));
        Assert.Single(doc.QuerySelectorAll("meta[http-equiv]"));
        Assert.Single(doc.QuerySelectorAll("meta[charset]"));
        Assert.NotNull(doc.QuerySelector("meta[name=description]"));
        Assert.Empty(doc.QuerySelectorAll("link"));
    }

    // ---- encoding and the source ----

    [Fact]
    public async Task The_file_is_utf8_from_the_buffer_and_the_source_is_never_written()
    {
        // The source on disk is windows-1252 ("café" as E9); the buffer (what the view shows, ADR 0402) has an unsaved edit.
        byte[] disk = [.. Encoding.ASCII.GetBytes("<meta charset=\"windows-1252\"><p>caf"), 0xE9, .. Encoding.ASCII.GetBytes("</p>")];
        File.WriteAllBytes(Doc, disk);
        File.SetAttributes(Doc, FileAttributes.ReadOnly);
        DateTime written = File.GetLastWriteTimeUtc(Doc);
        string buffer = "<meta charset=\"windows-1252\"><p>café 日本語 😀</p><p>unsaved edit</p>";

        HtmlDocumentExportResult result = await ExportAsync(buffer);
        string target = Path.Combine(_temp.Path, "out.html");
        HtmlExportFile.Write(target, result.Html, Doc);

        byte[] file = File.ReadAllBytes(target);
        Assert.False(file.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })); // no byte order mark
        string text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(file);
        Assert.Contains("<p>café 日本語 😀</p><p>unsaved edit</p>", text, StringComparison.Ordinal);
        Assert.Contains("<meta charset=\"utf-8\">", text, StringComparison.Ordinal);
        Assert.DoesNotContain("windows-1252", text, StringComparison.Ordinal);
        Assert.Equal(disk, File.ReadAllBytes(Doc));
        Assert.Equal(written, File.GetLastWriteTimeUtc(Doc));
        File.SetAttributes(Doc, FileAttributes.Normal);
        Assert.Throws<ArgumentException>(() => HtmlExportFile.Write(Doc, result.Html, Doc)); // never over the source
    }
}
