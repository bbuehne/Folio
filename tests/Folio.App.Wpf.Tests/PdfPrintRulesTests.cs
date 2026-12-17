using Folio.App.Wpf.WebHost;
using Folio.ViewModels.Shell;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The rules of the hidden print view for a compiled LaTeX PDF (folio-06s.2, ADR 0830), without a WebView2: only the PDF itself
/// is served, the engine's built-in PDF viewer may load its own files and frame but nothing else loads or navigates, the HTML
/// print document keeps its old, narrower rules, and the PDF is printed as it is (no margin, header or footer added) with a page
/// range bounded by the count the PDF view reported. The print run itself, with a real WebView2, is in DocumentPrintingTests.
/// </summary>
public sealed class PdfPrintRulesTests
{
    private const string Pdf = PrintDocumentView.PdfDocumentUri;
    private const string Html = PrintDocumentView.DocumentUri;
    private const string Viewer = "chrome-extension://mhjfbmdgcfjbbpaeojofohoefgiehjai/index.html";

    [Theory]
    [InlineData(CoreWebView2WebResourceContext.Document)]
    [InlineData(CoreWebView2WebResourceContext.Other)]
    [InlineData(CoreWebView2WebResourceContext.Fetch)]
    [InlineData(CoreWebView2WebResourceContext.XmlHttpRequest)]
    public void The_pdf_is_served_to_its_view_whichever_way_the_viewer_asks_for_it(CoreWebView2WebResourceContext context)
    {
        Assert.Equal(PrintViewRequest.Serve, PrintDocumentView.Classify("GET", Pdf, context, isPdf: true));
    }

    [Theory]
    [InlineData("POST", Pdf)]
    [InlineData("GET", Pdf + "?x=1")]
    [InlineData("GET", "https://folio-print.invalid/other.pdf")]
    [InlineData("GET", Html)] // the HTML document's address is not served by a PDF view
    [InlineData("GET", "https://example.com/tracker.png")]
    [InlineData("GET", "http://folio-print.invalid/document.pdf")]
    [InlineData("GET", "file:///C:/Windows/win.ini")]
    [InlineData("GET", "https://pdf.folio.invalid/document/1.pdf")]
    public void Everything_else_a_pdf_view_asks_for_is_refused(string method, string uri)
    {
        Assert.Equal(PrintViewRequest.Refuse, PrintDocumentView.Classify(method, uri, CoreWebView2WebResourceContext.Other, isPdf: true));
    }

    [Theory]
    [InlineData(Viewer)]
    [InlineData("edge://pdf/viewer.js")]
    public void The_engines_own_pdf_viewer_files_are_left_to_the_browser_only_in_a_pdf_view(string uri)
    {
        Assert.Equal(PrintViewRequest.EngineInternal, PrintDocumentView.Classify("GET", uri, CoreWebView2WebResourceContext.Script, isPdf: true));
        Assert.Equal(PrintViewRequest.Refuse, PrintDocumentView.Classify("GET", uri, CoreWebView2WebResourceContext.Script, isPdf: false));
    }

    [Fact]
    public void The_html_print_document_keeps_its_rules_the_document_only_as_the_top_level_document()
    {
        Assert.Equal(PrintViewRequest.Serve, PrintDocumentView.Classify("GET", Html, CoreWebView2WebResourceContext.Document, isPdf: false));
        Assert.Equal(PrintViewRequest.Refuse, PrintDocumentView.Classify("GET", Html, CoreWebView2WebResourceContext.Fetch, isPdf: false));
        Assert.Equal(PrintViewRequest.Refuse, PrintDocumentView.Classify("GET", Pdf, CoreWebView2WebResourceContext.Document, isPdf: false));
    }

    [Fact]
    public void A_pdf_view_goes_only_to_its_pdf_at_the_top_and_to_the_engine_viewer_in_a_frame()
    {
        Assert.True(PrintDocumentView.MayNavigate(Pdf, isTopLevel: true, isPdf: true));
        Assert.True(PrintDocumentView.MayNavigate(Pdf, isTopLevel: false, isPdf: true));
        Assert.True(PrintDocumentView.MayNavigate(Viewer, isTopLevel: false, isPdf: true));
        Assert.True(PrintDocumentView.MayNavigate("about:blank", isTopLevel: false, isPdf: true));

        Assert.False(PrintDocumentView.MayNavigate(Viewer, isTopLevel: true, isPdf: true));
        Assert.False(PrintDocumentView.MayNavigate("about:blank", isTopLevel: true, isPdf: true));
        Assert.False(PrintDocumentView.MayNavigate("https://example.com/", isTopLevel: false, isPdf: true));
        Assert.False(PrintDocumentView.MayNavigate("file:///C:/", isTopLevel: false, isPdf: true));
        Assert.False(PrintDocumentView.MayNavigate(Html, isTopLevel: true, isPdf: true));
    }

    [Fact]
    public void An_html_print_view_still_goes_nowhere_but_its_document()
    {
        Assert.True(PrintDocumentView.MayNavigate(Html, isTopLevel: true, isPdf: false));
        Assert.True(PrintDocumentView.MayNavigate(Html, isTopLevel: false, isPdf: false));
        Assert.False(PrintDocumentView.MayNavigate(Viewer, isTopLevel: false, isPdf: false));
        Assert.False(PrintDocumentView.MayNavigate("about:blank", isTopLevel: false, isPdf: false));
    }

    [Fact]
    public void A_pdf_is_printed_as_it_is()
    {
        Assert.Equal(0, WebViewDocumentPrinter.PdfAsIs.MarginInches);
        Assert.True(WebViewDocumentPrinter.PdfAsIs.Backgrounds);
        Assert.False(WebViewDocumentPrinter.PdfAsIs.HeaderAndFooter);
    }

    [Theory]
    [InlineData(null, 9999)]
    [InlineData(0, 9999)]
    [InlineData(12, 12)]
    [InlineData(1, 1)]
    [InlineData(20000, 9999)]
    public void The_dialogs_page_range_ends_at_the_reported_page_count(int? pages, int expected)
    {
        Assert.Equal(expected, WebViewDocumentPrinter.MaxPageOf(new PdfPrintRequest([0x25], "main.tex", pages)));
    }

    private static System.Runtime.InteropServices.COMException NotReady() => new("viewer not attached", PrintDocumentView.ViewerNotReady);

    [Fact]
    public async Task A_request_made_before_the_pdf_viewer_attached_is_asked_again_until_it_works()
    {
        int calls = 0;
        var retries = new List<int>();
        int result = await PrintDocumentView.WhileViewerStartsAsync(
            () => ++calls < 3 ? Task.FromException<int>(NotReady()) : Task.FromResult(42),
            TimeSpan.FromSeconds(10), retries.Add, TestContext.Current.CancellationToken);
        Assert.Equal(42, result);
        Assert.Equal(3, calls);
        Assert.Equal([1, 2], retries);
    }

    [Fact]
    public async Task The_viewer_wait_gives_up_at_its_limit_with_the_engines_error()
    {
        int calls = 0;
        var ex = await Assert.ThrowsAsync<System.Runtime.InteropServices.COMException>(() => PrintDocumentView.WhileViewerStartsAsync(
            () => { calls++; return Task.FromException<int>(NotReady()); }, TimeSpan.FromMilliseconds(300), null, TestContext.Current.CancellationToken));
        Assert.Equal(PrintDocumentView.ViewerNotReady, ex.HResult);
        Assert.InRange(calls, 2, 6);
    }

    [Fact]
    public async Task Any_other_failure_is_never_asked_again_so_a_print_never_runs_twice()
    {
        int calls = 0;
        await Assert.ThrowsAsync<System.Runtime.InteropServices.COMException>(() => PrintDocumentView.WhileViewerStartsAsync(
            () => { calls++; return Task.FromException<int>(new System.Runtime.InteropServices.COMException("printer", unchecked((int)0x80004005))); },
            TimeSpan.FromSeconds(10), null, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<InvalidOperationException>(() => PrintDocumentView.WhileViewerStartsAsync(
            () => { calls++; return Task.FromException<int>(new InvalidOperationException()); }, TimeSpan.FromSeconds(10), null, TestContext.Current.CancellationToken));
        Assert.Equal(2, calls);
    }

    private static Func<Task<int>> Counts(params int[] pages)
    {
        int i = 0;
        return () => Task.FromResult(pages[Math.Min(i++, pages.Length - 1)]);
    }

    [Fact]
    public async Task Print_waits_until_the_viewer_laid_out_the_known_page_count()
    {
        // CI 49964680452: an early print had 1 page of 3 (folio-l3a).
        int pages = await PrintDocumentView.WaitForPdfLayoutAsync(Counts(0, 1, 1, 3), 3, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken, TimeSpan.FromMilliseconds(1));
        Assert.Equal(3, pages);
    }

    [Fact]
    public async Task Print_never_goes_out_with_too_few_pages_it_times_out_instead()
    {
        var ex = await Assert.ThrowsAsync<TimeoutException>(() => PrintDocumentView.WaitForPdfLayoutAsync(
            Counts(1), 3, TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken, TimeSpan.FromMilliseconds(5)));
        Assert.Contains("1 of the PDF's 3 pages", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_no_known_page_count_print_waits_for_a_settled_non_zero_count()
    {
        int pages = await PrintDocumentView.WaitForPdfLayoutAsync(Counts(0, 1, 2, 2, 2), null, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken, TimeSpan.FromMilliseconds(1));
        Assert.Equal(2, pages);
        await Assert.ThrowsAsync<TimeoutException>(() => PrintDocumentView.WaitForPdfLayoutAsync(
            Counts(0), null, TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken, TimeSpan.FromMilliseconds(5)));
    }

    [Fact]
    public void Engine_pdf_pages_are_counted_without_the_pages_tree()
    {
        byte[] pdf = System.Text.Encoding.Latin1.GetBytes("<< /Type /Pages /Kids [3 0 R 4 0 R] >> << /Type /Page >> <</Type/Page/Parent 2 0 R>>");
        Assert.Equal(2, PrintDocumentView.CountEnginePdfPages(pdf));
    }
}
