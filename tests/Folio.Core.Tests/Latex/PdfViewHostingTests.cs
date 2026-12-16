using Folio.Core.Latex;
using Folio.Core.Tests.Documents;
using Xunit;

namespace Folio.Core.Tests.Latex;

/// <summary>
/// What the PDF view's host serves (folio-7kw.4, ADR 0203): the page's own folder (known file types only, never outside it), the PDF
/// of a revision, and nothing else; headers with the page and worker policies.
/// </summary>
public sealed class PdfViewHostingTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private string Folder => PdfViewHosting.FolderIn(Path.Combine(_temp.Path, "web"));

    [Theory]
    [InlineData("https://pdf.folio.invalid/pdf-viewer.html", "pdf-viewer.html", "text/html; charset=utf-8")]
    [InlineData("https://pdf.folio.invalid/assets/pdf-viewer-abc.js", "assets/pdf-viewer-abc.js", "text/javascript; charset=utf-8")]
    [InlineData("https://pdf.folio.invalid/assets/pdf.worker.min-x.mjs", "assets/pdf.worker.min-x.mjs", "text/javascript; charset=utf-8")]
    [InlineData("https://pdf.folio.invalid/pdfjs/wasm/openjpeg.wasm", "pdfjs/wasm/openjpeg.wasm", "application/wasm")]
    [InlineData("https://PDF.folio.invalid/assets/a.css?v=1#x", "assets/a.css", "text/css; charset=utf-8")]
    public void Page_files_are_served_from_the_page_folder(string uri, string relative, string type)
    {
        PdfViewRequest request = PdfViewHosting.Classify(uri, "GET", Folder);
        Assert.Equal(PdfViewRequestKind.PageFile, request.Kind);
        Assert.Equal(Path.Combine(Path.GetFullPath(Folder), relative.Replace('/', Path.DirectorySeparatorChar)), request.FilePath);
        Assert.Equal(type, request.ContentType);
    }

    [Fact]
    public void The_document_path_names_a_revision()
    {
        PdfViewRequest request = PdfViewHosting.Classify("https://pdf.folio.invalid/document/7.pdf", "HEAD", Folder);
        Assert.Equal(new PdfViewRequest(PdfViewRequestKind.Document, ContentType: "application/pdf", Revision: 7), request);
    }

    [Theory]
    [InlineData("https://app.folio.invalid/editor.html", "GET")] // the app pages' origin: never from the PDF view
    [InlineData("https://abc.folio-user.invalid/x.html", "GET")]
    [InlineData("http://pdf.folio.invalid/pdf-viewer.html", "GET")]
    [InlineData("https://pdf.folio.invalid:8443/pdf-viewer.html", "GET")]
    [InlineData("https://user@pdf.folio.invalid/pdf-viewer.html", "GET")]
    [InlineData("https://example.com/x.pdf", "GET")]
    [InlineData("file:///C:/Windows/win.ini", "GET")]
    [InlineData("https://pdf.folio.invalid/pdf-viewer.html", "POST")]
    [InlineData("https://pdf.folio.invalid/", "GET")]
    [InlineData("https://pdf.folio.invalid/../editor.html", "GET")] // normalised by Uri to /editor.html: not in the folder
    [InlineData("https://pdf.folio.invalid/%2e%2e/editor.html", "GET")]
    [InlineData("https://pdf.folio.invalid/..%5Ceditor.html", "GET")]
    [InlineData("https://pdf.folio.invalid/assets/%70df.js", "GET")]
    [InlineData("https://pdf.folio.invalid/licenses/pdfjs-dist/LICENSE.txt", "GET")] // not a served type
    [InlineData("https://pdf.folio.invalid/pdfjs/wasm/LICENSE_QCMS", "GET")]
    [InlineData("https://pdf.folio.invalid/C:/Windows/win.ini", "GET")]
    [InlineData("https://pdf.folio.invalid/document/1.pdf/../x.js", "GET")]
    [InlineData("https://pdf.folio.invalid/document/abc.pdf", "GET")]
    public void Everything_else_is_refused(string uri, string method)
    {
        PdfViewRequest request = PdfViewHosting.Classify(uri, method, Folder);
        if (request.Kind == PdfViewRequestKind.PageFile)
        {
            // Uri unescapes and removes dot segments first (/../editor.html is /editor.html, %70 is p): such a URL names a file of
            // pdfview\ (none of these exist). Whatever the URL, a page file is inside the page's folder, never the app's web root.
            Assert.StartsWith(Path.GetFullPath(Folder) + Path.DirectorySeparatorChar, request.FilePath, StringComparison.OrdinalIgnoreCase);
            return;
        }

        Assert.Equal(PdfViewRequestKind.Refused, request.Kind);
        Assert.NotNull(request.Reason);
    }

    [Fact]
    public void Headers_carry_the_page_policy_and_the_worker_gets_wasm_only()
    {
        string page = PdfViewHosting.HeadersFor(PdfViewHosting.Classify("https://pdf.folio.invalid/pdf-viewer.html", "GET", Folder));
        Assert.Contains("Content-Security-Policy: " + PdfViewHosting.PageContentSecurityPolicy, page);
        Assert.DoesNotContain("unsafe-eval", PdfViewHosting.PageContentSecurityPolicy);
        Assert.Contains("X-Content-Type-Options: nosniff", page);
        Assert.Contains("Cache-Control: no-store", page);

        string worker = PdfViewHosting.HeadersFor(PdfViewHosting.Classify("https://pdf.folio.invalid/assets/pdf.worker.min-x.mjs", "GET", Folder));
        Assert.Contains("Content-Security-Policy: " + PdfViewHosting.WorkerContentSecurityPolicy, worker);
        Assert.Contains("'wasm-unsafe-eval'", PdfViewHosting.WorkerContentSecurityPolicy);
        Assert.DoesNotContain("'unsafe-eval'", PdfViewHosting.WorkerContentSecurityPolicy);
    }

    [Fact]
    public void The_page_policy_is_the_one_the_page_carries_itself()
    {
        // pdf-viewer.html has the same policy in a meta tag, for when it is served without the header (Playwright).
        string html = File.ReadAllText(Path.Combine(TestFiles.RepoRoot, "src", "Folio.Web", "pdf-viewer.html"));
        Assert.Contains($"content=\"{PdfViewHosting.PageContentSecurityPolicy}\"", html.ReplaceLineEndings(" ").Replace("      content", "content", StringComparison.Ordinal));
    }

    [Fact]
    public void Page_files_are_read_whole_and_missing_or_refused_ones_are_null()
    {
        Directory.CreateDirectory(Path.Combine(Folder, "assets"));
        File.WriteAllText(Path.Combine(Folder, "assets", "a.js"), "export {};");
        PdfViewRequest file = PdfViewHosting.Classify("https://pdf.folio.invalid/assets/a.js", "GET", Folder);
        Assert.Equal("export {};"u8.ToArray(), PdfViewHosting.ReadPageFile(file));
        Assert.Null(PdfViewHosting.ReadPageFile(PdfViewHosting.Classify("https://pdf.folio.invalid/assets/missing.js", "GET", Folder)));
        Assert.Null(PdfViewHosting.ReadPageFile(PdfViewHosting.Classify("https://pdf.folio.invalid/document/1.pdf", "GET", Folder)));
        Assert.Null(PdfViewHosting.ReadPageFile(PdfViewRequest.Refuse("test")));
    }
}
