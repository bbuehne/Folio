using Folio.Core.Latex;
using Folio.Core.Tests.Documents;
using Xunit;

namespace Folio.Core.Tests.Latex;

/// <summary>The PDF view's address in WebKit (ADR 0894): the same rules, under a scheme of Folio's own.</summary>
public sealed class PdfViewWebKitTests
{
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "web", "pdfview");

    [Fact]
    public void The_page_and_a_document_are_what_they_are_on_Windows()
    {
        Assert.Equal(PdfViewHosting.PageUrl, PdfViewWebKit.ToLogical(PdfViewWebKit.PageUrl));
        Assert.Equal(PdfViewRequestKind.PageFile, PdfViewHosting.Classify(PdfViewWebKit.ToLogical(PdfViewWebKit.PageUrl)!, "GET", Folder).Kind);
        Assert.Equal(7, PdfViewHosting.Classify(PdfViewWebKit.ToLogical("folio-pdf://pdf.folio.invalid/document/7.pdf")!, "GET", Folder).Revision);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://pdf.folio.invalid/pdf-viewer.html")] // written in a PDF: not the page's own
    [InlineData("folio-app://app/editor.html")]
    [InlineData("file:///etc/passwd")]
    public void An_address_of_another_scheme_is_none_of_the_view(string? address) => Assert.Null(PdfViewWebKit.ToLogical(address));

    [Theory]
    [InlineData("folio-pdf://app/editor.html")]
    [InlineData("folio-pdf://pdf.folio.invalid.example.com/pdf-viewer.html")]
    [InlineData("folio-pdf://pdf.folio.invalid:81/pdf-viewer.html")]
    public void Another_host_is_refused(string address) =>
        Assert.Equal(PdfViewRequestKind.Refused, PdfViewHosting.Classify(PdfViewWebKit.ToLogical(address)!, "GET", Folder).Kind);

    [Theory]
    [InlineData("folio-pdf", "pdf.folio.invalid", 0, true, true)]
    [InlineData("folio-pdf", "pdf.folio.invalid", 0, false, false)]
    [InlineData("folio-pdf", "pdf.folio.invalid", 81, true, false)]
    [InlineData("folio-pdf", "app", 0, true, false)]
    [InlineData("https", "pdf.folio.invalid", 0, true, false)]
    [InlineData("folio-user", "pdf.folio.invalid", 0, true, false)]
    [InlineData(null, null, 0, true, false)]
    public void Only_the_page_itself_is_heard(string? scheme, string? host, long port, bool mainFrame, bool heard) =>
        Assert.Equal(heard, PdfViewWebKit.IsPage(scheme, host, port, mainFrame));

    [Fact]
    public void The_page_uses_the_same_names()
    {
        string host = File.ReadAllText(Path.Combine(TestFiles.RepoRoot, "src", "Folio.Web", "src", "pdfview", "host.ts"));
        Assert.Contains($"WEBKIT_HANDLER = '{PdfViewWebKit.Handler}'", host);
        Assert.Contains("WEBKIT_RECEIVE = '" + PdfViewWebKit.Receive["window.".Length..].Split('(')[0] + "'", host);
    }
}
