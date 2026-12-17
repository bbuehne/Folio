using System.Printing;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Folio.Core.Export;
using Folio.Core.Settings;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The hidden print view and the printer behind Export to PDF and Print, with a real WebView2 (folio-u6y.1, ADR 0610, 0611):
/// the PDF has the paper, orientation and pages the layout asks for; the document's data: images load; the view is locked
/// down (no script runs, no request leaves, no navigation away, only the document is served); a failed job frees the printer
/// for the next one. Printing to a real printer is not tested (no printer is assumed); the system dialog is not driven.
/// </summary>
public sealed class DocumentPrintingTests : IDisposable
{
    private static readonly TimeSpan LoadTimeout = TimeSpan.FromSeconds(60);

    // A 1x1 transparent PNG.
    private const string TinyPng = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4z8DwHwAFAAH/q842iQAAAABJRU5ErkJggg==";

    private readonly WpfUiThread _ui;
    private readonly TestEnvironment _env = new();
    private readonly UserContentWebEnvironment _userContent;

    public DocumentPrintingTests(WpfUiThread ui)
    {
        _ui = ui;
        _userContent = new UserContentWebEnvironment(_env.Paths);
    }

    private UserContentWebEnvironment Content => _userContent;

    public void Dispose()
    {
        _userContent.Dispose();
        _env.Dispose();
    }

    private static string Document(int paragraphs, string head = "", string body = "") =>
        "<!DOCTYPE html><html data-folio-theme=\"light\"><head><meta charset=\"utf-8\"><title>Test</title>"
        + "<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src data:; font-src data:; style-src 'unsafe-inline'\">"
        + $"<style>body{{font:16px sans-serif}}</style>{head}</head><body><h1>Test</h1>{body}"
        + string.Concat(Enumerable.Range(0, paragraphs).Select(i => $"<p>Paragraph {i} lorem ipsum dolor sit amet consectetur adipiscing elit.</p>"))
        + "</body></html>";

    private static int Pages(byte[] pdf) => Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Type\s*/Page(?![s\w])").Count;

    private static (double Width, double Height) MediaBox(byte[] pdf)
    {
        Match match = Regex.Match(Encoding.Latin1.GetString(pdf), @"/MediaBox\s*\[\s*0\s+0\s+([\d.]+)\s+([\d.]+)\s*\]");
        Assert.True(match.Success, "the PDF has no MediaBox");
        return (double.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), double.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
    }

    private WebViewDocumentPrinter NewPrinter() => new(Content, NullLogger.Instance);

    private static PrintDocumentRequest Request(string html, PrintSettings? settings = null, string title = "notes.md") =>
        new(html, title, PdfPageLayout.From(settings ?? new PrintSettings(), regionName: "US"));

    // ---- the printer: Export to PDF ----

    [Fact]
    public Task A_letter_document_becomes_a_multi_page_pdf_on_letter_paper() => _ui.RunAsync(async () =>
    {
        PdfRenderResult result = await NewPrinter().RenderPdfAsync(Request(Document(150), new PrintSettings { PageSize = PrintPageSize.Letter }), TestContext.Current.CancellationToken);

        Assert.Null(result.Error);
        byte[] pdf = result.Pdf!;
        Assert.True(PdfExportFile.LooksLikePdf(pdf));
        Assert.True(Pages(pdf) >= 2, $"expected several pages, found {Pages(pdf)}");
        (double width, double height) = MediaBox(pdf);
        Assert.Equal(612, width, 1);
        Assert.Equal(792, height, 1);
    });

    [Fact]
    public Task Landscape_a4_with_a_wider_margin_is_a_landscape_a4_pdf_that_needs_more_pages_than_portrait() => _ui.RunAsync(async () =>
    {
        WebViewDocumentPrinter printer = NewPrinter();
        string html = Document(100);

        PdfRenderResult portrait = await printer.RenderPdfAsync(Request(html, new PrintSettings { PageSize = PrintPageSize.A4, MarginMm = 10 }), TestContext.Current.CancellationToken);
        PdfRenderResult landscape = await printer.RenderPdfAsync(
            Request(html, new PrintSettings { PageSize = PrintPageSize.A4, Orientation = PrintOrientation.Landscape, MarginMm = 40 }), TestContext.Current.CancellationToken);

        (double pw, double ph) = MediaBox(portrait.Pdf!);
        (double lw, double lh) = MediaBox(landscape.Pdf!);
        // A4 is 595.28 x 841.89 pt; the engine rounds the box to whole points in one orientation but
        // not the other (841.92 seen in landscape), so the sides are checked to half a point.
        Assert.Equal(595.28, pw, 0.5);
        Assert.Equal(841.89, ph, 0.5);
        Assert.Equal(841.89, lw, 0.5);
        Assert.Equal(595.28, lh, 0.5);
        Assert.True(Pages(landscape.Pdf!) > Pages(portrait.Pdf!), $"a wider margin on a shorter page needs more pages (portrait {Pages(portrait.Pdf!)}, landscape {Pages(landscape.Pdf!)})");
    });

    [Fact]
    public Task The_printer_serves_one_job_at_a_time_and_a_failed_job_does_not_block_the_next() => _ui.RunAsync(async () =>
    {
        WebViewDocumentPrinter printer = NewPrinter();
        var broken = new PrintDocumentRequest(Document(1), "x", new PdfPageLayout(0, 0, 0, false, false)); // the engine refuses a page of no size

        PdfRenderResult failed = await printer.RenderPdfAsync(broken, TestContext.Current.CancellationToken);
        PdfRenderResult first = await printer.RenderPdfAsync(Request(Document(1)), TestContext.Current.CancellationToken);
        Task<PdfRenderResult> a = printer.RenderPdfAsync(Request(Document(1)), TestContext.Current.CancellationToken);
        Task<PdfRenderResult> b = printer.RenderPdfAsync(Request(Document(1)), TestContext.Current.CancellationToken);
        PdfRenderResult[] both = await Task.WhenAll(a, b);

        Assert.Null(failed.Pdf);
        Assert.False(string.IsNullOrWhiteSpace(failed.Error));
        Assert.NotNull(first.Pdf);
        Assert.All(both, r => Assert.True(PdfExportFile.LooksLikePdf(r.Pdf!)));
    });

    [Fact]
    public async Task A_cancelled_job_throws_cancellation_and_leaves_the_printer_usable()
    {
        await _ui.RunAsync(async () =>
        {
            WebViewDocumentPrinter printer = NewPrinter();
            using var cancelled = new CancellationTokenSource();
            await cancelled.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => printer.RenderPdfAsync(Request(Document(1)), cancelled.Token));

            PdfRenderResult next = await printer.RenderPdfAsync(Request(Document(1)), TestContext.Current.CancellationToken);
            Assert.NotNull(next.Pdf);
        });
    }

    [Fact]
    public Task ApplyPageLayout_puts_the_sheet_margins_backgrounds_and_header_on_the_engine_settings() => _ui.RunAsync(async () =>
    {
        var layout = new PdfPageLayout(11.5, 8.25, 0.4, Backgrounds: true, HeaderAndFooter: true);
        var request = new PrintDocumentRequest(Document(1), "notes.md", layout);

        await PrintDocumentView.RunAsync(Content, request.Html, LoadTimeout, view =>
        {
            CoreWebView2PrintSettings settings = view.Environment.CreatePrintSettings();
            WebViewDocumentPrinter.ApplyPageLayout(settings, request);

            Assert.Equal(CoreWebView2PrintOrientation.Portrait, settings.Orientation);
            Assert.Equal(11.5, settings.PageWidth);
            Assert.Equal(8.25, settings.PageHeight);
            Assert.Equal([0.4, 0.4, 0.4, 0.4], [settings.MarginTop, settings.MarginBottom, settings.MarginLeft, settings.MarginRight]);
            Assert.True(settings.ShouldPrintBackgrounds);
            Assert.True(settings.ShouldPrintHeaderAndFooter);
            Assert.Equal("notes.md", settings.HeaderTitle);
            Assert.Equal(string.Empty, settings.FooterUri); // never the view's made-up address
            return Task.FromResult(0);
        }, TestContext.Current.CancellationToken);
    });

    // ---- a compiled LaTeX PDF (folio-06s.2, ADR 0830) ----

    /// <summary>A small valid PDF of <paramref name="pages"/> US Letter pages, each with one line of Helvetica text, with a correct xref.</summary>
    private static byte[] SmallPdf(int pages)
    {
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Count {pages} /Kids [{string.Join(' ', Enumerable.Range(0, pages).Select(i => $"{4 + (2 * i)} 0 R"))}] >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        };
        for (int i = 0; i < pages; i++)
        {
            string text = $"BT /F1 24 Tf 72 700 Td (Page {i + 1}) Tj ET";
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 3 0 R >> >> /Contents {5 + (2 * i)} 0 R >>");
            objects.Add($"<< /Length {text.Length} >>\nstream\n{text}\nendstream");
        }

        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (int i = 0; i < objects.Count; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        int xref = pdf.Length;
        pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets) pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        pdf.Append(System.Globalization.CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(pdf.ToString());
    }

    [Fact]
    public Task A_compiled_pdf_loads_into_the_locked_down_view_with_scripts_off_and_the_engine_can_lay_out_its_pages() => _ui.RunAsync(async () =>
    {
        // Print itself needs a printer and the system dialog; laying the loaded PDF out through the engine's print path (to a PDF)
        // is the closest headless check that the engine's PDF viewer loaded the file in this view and can print its pages.
        (byte[] laidOut, IReadOnlyList<string> refused, string uri) = await PrintDocumentView.RunPdfAsync(Content, SmallPdf(3), LoadTimeout, async view =>
        {
            Assert.False(view.Core.Settings.IsScriptEnabled);
            Assert.False(view.Core.Settings.IsWebMessageEnabled);
            // The same wait as Print: until the viewer has laid out all 3 pages (folio-l3a; a print before that had 1 page on CI).
            int pages = await PrintDocumentView.WaitForPdfLayoutAsync(
                () => PrintDocumentView.LaidOutPagesAsync(view, LoadTimeout, TestContext.Current.CancellationToken), 3, LoadTimeout, TestContext.Current.CancellationToken).ConfigureAwait(true);
            Assert.Equal(3, pages);
            CoreWebView2PrintSettings settings = view.Environment.CreatePrintSettings();
            settings.ShouldPrintHeaderAndFooter = false;
            using Stream stream = await PrintDocumentView.WhileViewerStartsAsync(
                () => view.Core.PrintToPdfStreamAsync(settings), LoadTimeout, null, TestContext.Current.CancellationToken).ConfigureAwait(true);
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy, TestContext.Current.CancellationToken).ConfigureAwait(true);
            return (copy.ToArray(), (IReadOnlyList<string>)view.RefusedRequests.ToList(), view.Core.Source);
        }, TestContext.Current.CancellationToken);

        Assert.Equal(PrintDocumentView.PdfDocumentUri, uri);
        Assert.DoesNotContain(PrintDocumentView.PdfDocumentUri, refused);
        Assert.True(PdfExportFile.LooksLikePdf(laidOut));
        Assert.True(Pages(laidOut) >= 3, $"expected the 3 pages of the PDF, found {Pages(laidOut)}");
    });

    [Fact]
    public async Task Printing_bytes_that_are_not_a_pdf_fails_before_any_dialog()
    {
        PrintResult result = await NewPrinter().PrintPdfAsync(new PdfPrintRequest("<html></html>"u8.ToArray(), "main.tex", 1), TestContext.Current.CancellationToken);

        Assert.Equal(PrintStatus.Failed, result.Status);
        Assert.Equal("The compiled file is not a PDF.", result.Error);
    }

    // ---- the printer: Print (the dialog's choices on the engine's settings) ----

    [Fact]
    public Task PrintJobChoices_Apply_puts_the_dialogs_choices_and_the_documents_layout_on_the_engine_settings() => _ui.RunAsync(async () =>
    {
        var ticket = new PrintTicket
        {
            CopyCount = 2,
            Collation = Collation.Collated,
            Duplexing = Duplexing.TwoSidedShortEdge,
            OutputColor = OutputColor.Color,
            PageOrientation = PageOrientation.Landscape,
            PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA4, 210 / 25.4 * 96, 297 / 25.4 * 96),
        };
        PrintJobChoices job = PrintJobChoices.FromDialog("Office Printer", ticket, PageRangeSelection.UserPages, new PageRange(2, 3));
        var layout = new PdfPageLayout(8.5, 11, 0.5, Backgrounds: false, HeaderAndFooter: true);

        await PrintDocumentView.RunAsync(Content, Document(1), LoadTimeout, view =>
        {
            CoreWebView2PrintSettings settings = view.Environment.CreatePrintSettings();
            job.Apply(settings, layout, "notes.md");

            Assert.Equal("Office Printer", settings.PrinterName);
            Assert.Equal(2, settings.Copies);
            Assert.Equal(CoreWebView2PrintCollation.Collated, settings.Collation);
            Assert.Equal(CoreWebView2PrintDuplex.TwoSidedShortEdge, settings.Duplex);
            Assert.Equal(CoreWebView2PrintColorMode.Color, settings.ColorMode);
            Assert.Equal(CoreWebView2PrintOrientation.Landscape, settings.Orientation);
            Assert.Equal(CoreWebView2PrintMediaSize.Custom, settings.MediaSize);
            Assert.Equal(210 / 25.4, settings.PageWidth, 3);
            Assert.Equal(297 / 25.4, settings.PageHeight, 3);
            Assert.Equal("2-3", settings.PageRanges);
            Assert.Equal([0.5, 0.5, 0.5, 0.5], [settings.MarginTop, settings.MarginBottom, settings.MarginLeft, settings.MarginRight]);
            Assert.False(settings.ShouldPrintBackgrounds);
            Assert.True(settings.ShouldPrintHeaderAndFooter);
            Assert.Equal("notes.md", settings.HeaderTitle);
            Assert.Equal(string.Empty, settings.FooterUri);
            return Task.FromResult(0);
        }, TestContext.Current.CancellationToken);
    });

    // ---- HTML documents (folio-hgo, ADR 0613): Core's export of the page with scripts off, in the same view ----

    private static string RepoRoot()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "Folio.slnx"))) return d.FullName;
        }

        throw new InvalidOperationException("Folio.slnx not found above the test assembly.");
    }

    /// <summary>A copy of fixtures/html/export-site in the test's own folder (the originals are never touched).</summary>
    private string CopyExportSite()
    {
        string source = Path.Combine(RepoRoot(), "fixtures", "html", "export-site");
        string target = Path.Combine(_env.Root, "site");
        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }

        return Path.Combine(target, "index.html");
    }

    private static async Task<string> EvaluateAsync(PrintDocumentView view, string expression)
    {
        string answer = await view.Core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", JsonSerializer.Serialize(new { expression, returnByValue = true }));
        return JsonDocument.Parse(answer).RootElement.GetProperty("result").GetProperty("value").ToString();
    }

    [Fact]
    public Task An_html_documents_scripts_off_export_lays_out_in_the_view_with_its_files_and_without_a_request() => _ui.RunAsync(async () =>
    {
        string index = CopyExportSite();
        HtmlDocumentExportResult export = await HtmlDocumentExport.AssembleAsync(
            await File.ReadAllTextAsync(index, TestContext.Current.CancellationToken), index, new HtmlDocumentExportOptions { ScriptsEnabled = false }, TestContext.Current.CancellationToken);

        (string state, IReadOnlyList<string> refused) = await PrintDocumentView.RunAsync(Content, export.Html, LoadTimeout, async view =>
        {
            string probe = await EvaluateAsync(view, "[document.getElementById('photo').naturalWidth, document.getElementById('vector').naturalWidth,"
                + " document.fonts.check('16px FixtureFont'), getComputedStyle(document.getElementById('title')).color,"
                + " document.getElementById('noscript-note') !== null, document.getElementById('script-output').textContent, document.scripts.length].join('|')");
            using Stream pdf = await view.Core.PrintToPdfStreamAsync(view.Environment.CreatePrintSettings());
            return (probe, (IReadOnlyList<string>)view.RefusedRequests.ToList());
        }, TestContext.Current.CancellationToken);

        // The images decode, the fixture font is in, base.css (imported by site.css) colours the title, noscript content shows,
        // no script is in the page and none ran.
        Assert.Equal("64|32|true|rgb(10, 120, 60)|true|Script did not run.|0", state);
        // Everything is inline: nothing but (perhaps) the engine's own favicon probe is asked of the network. The remote image
        // was left out by the document's policy (remote content blocked) before the view saw the page.
        Assert.All(refused, r => Assert.EndsWith("/favicon.ico", r, StringComparison.Ordinal));
        Assert.Equal(1, export.RemoteBlocked);
    });

    [Fact]
    public Task An_html_document_becomes_a_pdf_with_its_own_page_breaks_on_the_paper_of_the_settings() => _ui.RunAsync(async () =>
    {
        string folder = Path.Combine(_env.Root, "breaks");
        Directory.CreateDirectory(folder);
        string index = Path.Combine(folder, "page.html");
        await File.WriteAllTextAsync(Path.Combine(folder, "print.css"), "@media print { section { break-after: page; } }", TestContext.Current.CancellationToken);
        string text = "<!DOCTYPE html><html><head><link rel=\"stylesheet\" href=\"print.css\"></head><body>"
            + "<section><h1>One</h1></section><section><h1>Two</h1></section><section><h1>Three</h1></section>"
            + "<script>document.body.append(document.createElement('section'))</script></body></html>";
        HtmlDocumentExportResult export = await HtmlDocumentExport.AssembleAsync(text, index, new HtmlDocumentExportOptions { ScriptsEnabled = false }, TestContext.Current.CancellationToken);

        PdfRenderResult result = await NewPrinter().RenderPdfAsync(
            Request(export.Html, new PrintSettings { PageSize = PrintPageSize.A5 }, "page.html"), TestContext.Current.CancellationToken);

        Assert.Null(result.Error);
        Assert.Equal(3, Pages(result.Pdf!)); // the page's own print stylesheet (embedded from its folder) breaks after each section
        (double width, double height) = MediaBox(result.Pdf!);
        Assert.Equal(419.53, width, 0.5); // A5: 148 x 210 mm
        Assert.Equal(595.28, height, 0.5);
    });

    [Fact]
    public Task A_pages_own_at_page_size_keeps_the_paper_of_the_settings_but_its_orientation_turns_the_sheet() => _ui.RunAsync(async () =>
    {
        // Observed engine behaviour, pinned so a runtime update that changes it is noticed (ADR 0613): the paper size of the
        // settings wins over the page's @page size, but a landscape @page turns the sheet.
        var letter = new PrintSettings { PageSize = PrintPageSize.Letter };
        PdfRenderResult a3 = await NewPrinter().RenderPdfAsync(Request(Document(1, head: "<style>@page { size: A3; margin: 0 }</style>"), letter), TestContext.Current.CancellationToken);
        PdfRenderResult landscape = await NewPrinter().RenderPdfAsync(Request(Document(1, head: "<style>@page { size: A3 landscape }</style>"), letter), TestContext.Current.CancellationToken);

        (double width, double height) = MediaBox(a3.Pdf!);
        Assert.Equal(612, width, 1); // Letter portrait
        Assert.Equal(792, height, 1);
        (width, height) = MediaBox(landscape.Pdf!);
        Assert.Equal(792, width, 1); // Letter, turned
        Assert.Equal(612, height, 1);
    });

    // ---- print.theme (folio-pq3, ADR 0614) ----

    /// <summary>The fill colours (0 to 255 per channel) that the PDF's page content paints with the <c>rg</c> operator.</summary>
    internal static IReadOnlyList<(int R, int G, int B)> FillColours(byte[] pdf)
    {
        var colours = new List<(int, int, int)>();
        string raw = Encoding.Latin1.GetString(pdf);
        foreach (Match stream in Regex.Matches(raw, @"stream\r?\n"))
        {
            int start = stream.Index + stream.Length;
            int end = raw.IndexOf("endstream", start, StringComparison.Ordinal);
            if (end < 0) continue;
            string content;
            try
            {
                using var input = new MemoryStream(pdf, start, end - start);
                using var inflate = new System.IO.Compression.ZLibStream(input, System.IO.Compression.CompressionMode.Decompress);
                using var reader = new StreamReader(inflate, Encoding.Latin1);
                content = reader.ReadToEnd();
            }
            catch (InvalidDataException)
            {
                continue; // not a Flate stream (an image, a font)
            }

            foreach (Match op in Regex.Matches(content, @"(?<![\w.])([\d.]+)\s+([\d.]+)\s+([\d.]+)\s+rg\b"))
            {
                int Channel(int i) => (int)Math.Round(double.Parse(op.Groups[i].Value, System.Globalization.CultureInfo.InvariantCulture) * 255);
                colours.Add((Channel(1), Channel(2), Channel(3)));
            }
        }

        return colours;
    }

    private const string SchemePage = "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><style>"
        + "html{background:#ffffff;color:#000000}"
        + "@media (prefers-color-scheme: dark){html{background:#1e1e1e;color:#d4d4d4}}"
        + "</style></head><body><p>Text that reads in both schemes.</p></body></html>";

    [Theory]
    [InlineData(false, "rgb(255, 255, 255)")]
    [InlineData(true, "rgb(30, 30, 30)")]
    public Task The_view_lays_the_document_out_for_the_requested_color_scheme_on_screen_and_in_the_pdf(bool dark, string expected) => _ui.RunAsync(async () =>
    {
        // Light and dark are both asked for explicitly, so the result does not depend on this machine's own preference.
        PrintColorScheme scheme = dark ? PrintColorScheme.Dark : PrintColorScheme.Light;
        (string background, byte[] pdf) = await PrintDocumentView.RunAsync(Content, SchemePage, scheme, LoadTimeout, async view =>
        {
            string value = await EvaluateAsync(view, "getComputedStyle(document.documentElement).backgroundColor");
            CoreWebView2PrintSettings settings = view.Environment.CreatePrintSettings();
            settings.ShouldPrintBackgrounds = true;
            using Stream stream = await view.Core.PrintToPdfStreamAsync(settings);
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            return (value, copy.ToArray());
        }, TestContext.Current.CancellationToken);

        Assert.Equal(expected, background);
        // The emulation also holds while the engine prints: the dark page's colour is painted only for the dark scheme.
        bool darkFill = FillColours(pdf).Contains((30, 30, 30));
        Assert.Equal(dark, darkFill);
    });

    [Fact]
    public Task The_printer_asks_the_view_for_light_only_when_the_request_prefers_it() => _ui.RunAsync(async () =>
    {
        Assert.Equal(PrintColorScheme.Light, WebViewDocumentPrinter.ColorSchemeOf(Request(SchemePage) with { PreferLightColorScheme = true }));
        Assert.Equal(PrintColorScheme.System, WebViewDocumentPrinter.ColorSchemeOf(Request(SchemePage)));

        // Through the printer: a page whose dark variant the system may prefer prints its light one.
        PdfRenderResult light = await NewPrinter().RenderPdfAsync(Request(SchemePage) with { PreferLightColorScheme = true }, TestContext.Current.CancellationToken);
        Assert.DoesNotContain((30, 30, 30), FillColours(light.Pdf!));
    });

    [Fact]
    public Task The_pdf_colour_reader_sees_a_dark_export_page_and_not_a_light_one() => _ui.RunAsync(async () =>
    {
        // The checker the FlaUI light-print test relies on: a dark Folio export (its sheet painted #1e1e1e, ADR 0610) has the
        // dark fill; the same document light has none.
        const string css = "<style>html[data-folio-theme='dark']{background:#1e1e1e;color:#d4d4d4}body{margin:0}</style>";
        string dark = Document(3, head: css).Replace("data-folio-theme=\"light\"", "data-folio-theme=\"dark\"", StringComparison.Ordinal);
        string light = Document(3, head: css);

        PdfRenderResult darkPdf = await NewPrinter().RenderPdfAsync(Request(dark), TestContext.Current.CancellationToken);
        PdfRenderResult lightPdf = await NewPrinter().RenderPdfAsync(Request(light), TestContext.Current.CancellationToken);

        Assert.Contains((30, 30, 30), FillColours(darkPdf.Pdf!));
        Assert.DoesNotContain((30, 30, 30), FillColours(lightPdf.Pdf!));
    });

    // ---- the hidden view ----

    [Fact]
    public Task The_documents_data_images_load_in_the_hidden_view() => _ui.RunAsync(async () =>
    {
        string html = Document(1, body: $"<img id=\"i\" src=\"data:image/png;base64,{TinyPng}\">");

        string result = await PrintDocumentView.RunAsync(Content, html, LoadTimeout, async view =>
        {
            string answer = await view.Core.CallDevToolsProtocolMethodAsync(
                "Runtime.evaluate", """{"expression":"document.getElementById('i').naturalWidth + ',' + document.title","returnByValue":true}""");
            return JsonDocument.Parse(answer).RootElement.GetProperty("result").GetProperty("value").GetString()!;
        }, TestContext.Current.CancellationToken);

        Assert.Equal("1,Test", result);
    });

    [Fact]
    public Task The_view_runs_no_script_of_the_documents_and_lets_no_request_leave() => _ui.RunAsync(async () =>
    {
        // No CSP here on purpose: the view's own refusals must hold even for a document that did not bring a policy.
        const string html = "<!DOCTYPE html><html><body>"
            + "<script>new Image().src='https://script-ran.example.test/x.png'</script>"
            + "<img src='https://remote.example.test/i.png'><link rel='stylesheet' href='https://remote.example.test/a.css'>"
            + "<p onclick=\"this.title='x'\">text</p></body></html>";

        IReadOnlyList<string> refused = await PrintDocumentView.RunAsync(Content, html, LoadTimeout, async view =>
        {
            // Requests the page makes after load (the favicon is the engine's own) are in by the time the PDF is made.
            using Stream pdf = await view.Core.PrintToPdfStreamAsync(view.Environment.CreatePrintSettings());
            return view.RefusedRequests.ToList();
        }, TestContext.Current.CancellationToken);

        Assert.Contains("https://remote.example.test/i.png", refused);
        Assert.Contains("https://remote.example.test/a.css", refused);
        Assert.DoesNotContain(refused, r => r.Contains("script-ran", StringComparison.Ordinal));
    });

    [Fact]
    public Task The_view_cannot_be_navigated_away_from_the_document() => _ui.RunAsync(async () =>
    {
        const string html = "<!DOCTYPE html><html><head><meta http-equiv=\"refresh\" content=\"0;url=https://away.example.test/\"></head><body><p>stay</p></body></html>";

        (string url, string text) = await PrintDocumentView.RunAsync(Content, html, LoadTimeout, async view =>
        {
            await Task.Delay(300, TestContext.Current.CancellationToken); // the refresh fires after load; give it its chance
            string answer = await view.Core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", """{"expression":"document.body.innerText","returnByValue":true}""");
            return (view.Core.Source, JsonDocument.Parse(answer).RootElement.GetProperty("result").GetProperty("value").GetString()!);
        }, TestContext.Current.CancellationToken);

        // The view still shows the document. The engine may ask for the new address before the navigation is cancelled (it does,
        // today: the probe saw it in the refused list); such a request is answered 403, so nothing of that site reaches the view.
        Assert.Equal(PrintDocumentView.DocumentUri, url);
        Assert.Equal("stay", text);
    });

    [Fact]
    public Task A_view_is_gone_after_its_run_and_the_next_one_starts_clean() => _ui.RunAsync(async () =>
    {
        PrintDocumentView? kept = null;
        await PrintDocumentView.RunAsync(Content, Document(1), LoadTimeout, view =>
        {
            kept = view;
            return Task.FromResult(0);
        }, TestContext.Current.CancellationToken);

        Assert.Throws<InvalidOperationException>(() => kept!.Core);

        string title = await PrintDocumentView.RunAsync(Content, Document(1), LoadTimeout, view => Task.FromResult(view.Core.DocumentTitle), TestContext.Current.CancellationToken);
        Assert.Equal("Test", title);
    });

    [Fact]
    public Task A_run_that_is_already_cancelled_never_calls_the_work() => _ui.RunAsync(async () =>
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        bool called = false;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PrintDocumentView.RunAsync(Content, Document(1), LoadTimeout, _ =>
        {
            called = true;
            return Task.FromResult(0);
        }, cancelled.Token));

        Assert.False(called);
    });
}
