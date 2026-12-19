using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Folio.Core.Export;
using Folio.ViewModels;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Printing a scripted page from the real isolated view (folio-eeb, ADR 0849): the view settles
/// (<see cref="HtmlPreviewSession.PrepareLivePrintAsync"/>) and the real <see cref="WebViewDocumentPrinter"/> prints the view's own
/// <c>CoreWebView2</c>, as File &gt; Export &gt; PDF does for a scripted page in the Rendered view. What is checked is what a
/// browser's print gives: the page's print stylesheet paginates it, what its script drew is in the PDF, its <c>beforeprint</c>
/// runs with the light colour scheme the host set, and afterwards the scheme, the scroll position and later prints are as before.
/// The page files are written by the tests into the temp folder (no fixture is involved).
/// </summary>
public sealed partial class HtmlPreviewTests
{
    /// <summary>A5 (the settings decide the paper, also over a page's own <c>@page</c> size, ADR 0613), no header or footer.</summary>
    private static readonly PdfPageLayout A5Layout = new(148 / 25.4, 210 / 25.4, 0.4, Backgrounds: true, HeaderAndFooter: false);

    /// <summary>
    /// A page whose static HTML shows nothing: its script writes three sections (three A5 pages in print, each far taller than the
    /// view on screen), draws a canvas, and on <c>beforeprint</c> writes which colour scheme it is laid out for, into the page
    /// (so it is printed) and into a data attribute (so the host can read it afterwards).
    /// </summary>
    private const string ScriptedPrintPage = """
        <!DOCTYPE html><html><head><meta charset="utf-8"><title>Scripted print</title>
        <style>
          body { font: 20px Arial, sans-serif; margin: 0 }
          section { min-height: 1400px }
          @media print { section { min-height: 0; break-after: page } section:last-child { break-after: auto } }
          @page { margin: 10mm }
        </style></head><body><div id="out"></div>
        <script>
          const out = document.getElementById('out');
          for (let i = 1; i <= 3; i++) {
            const s = document.createElement('section'); s.id = 's' + i;
            const p = document.createElement('p'); p.textContent = 'SCRIPTDRAWNPAGE' + i;
            s.appendChild(p); out.appendChild(s);
          }
          const c = document.createElement('canvas'); c.width = 240; c.height = 80;
          document.getElementById('s1').appendChild(c);
          const g = c.getContext('2d');
          g.fillStyle = 'rgb(12, 34, 56)'; g.fillRect(0, 0, 240, 80);
          const scheme = document.createElement('p'); scheme.id = 'scheme';
          document.getElementById('s3').appendChild(scheme);
          window.__beforeprint = 0; window.__afterprint = 0; window.__log = [];
          addEventListener('scroll', () => { window.__log.push('scroll ' + Math.round(scrollY)); });
          addEventListener('beforeprint', () => {
            window.__beforeprint++; window.__log.push('beforeprint at ' + Math.round(scrollY));
            const light = matchMedia('(prefers-color-scheme: light)').matches;
            document.documentElement.dataset.printScheme = light ? 'light' : 'dark';
            scheme.textContent = light ? 'SCHEMELIGHT' : 'SCHEMEDARK';
          });
          addEventListener('afterprint', () => { window.__afterprint++; window.__log.push('afterprint at ' + Math.round(scrollY)); });
          document.documentElement.dataset.drawn = 'yes';
        </script></body></html>
        """;

    private WebViewDocumentPrinter NewPrinter(TimeSpan? liveTimeout = null) =>
        new(_userContent, NullLogger.Instance) { LiveTimeout = liveTimeout ?? WebViewDocumentPrinter.LivePrintTimeout };

    private static HtmlPreviewSession SessionOf(DocumentTabViewModel tab) =>
        tab.HtmlView ?? throw new InvalidOperationException("The HTML tab has no HTML view session.");

    /// <summary>The profile's colour scheme dark, so the light emulation the print sets (and its removal) can be seen.</summary>
    private static Task SetProfileDarkAsync(HtmlPreviewView html, bool dark) => html.InvokeAsync(core =>
    {
        core.Profile.PreferredColorScheme = dark ? CoreWebView2PreferredColorScheme.Dark : CoreWebView2PreferredColorScheme.Auto;
        return true;
    });

    private string WritePage(string name, string html)
    {
        string path = Path.Combine(_docs, name);
        File.WriteAllText(path, html);
        return path;
    }

    /// <summary>Settles the view and prints it to PDF through the printer, as Export to PDF does, then releases the view.</summary>
    private static async Task<(LivePrint Live, PdfRenderResult Result)> PrintLiveAsync(DocumentTabViewModel tab, WebViewDocumentPrinter printer, string title)
    {
        LivePrint live = await SessionOf(tab).PrepareLivePrintAsync(preferLight: true, TestContext.Current.CancellationToken);
        Assert.True(live.Page is not null, "the view must be printable as shown; it " + live.Reason);
        try
        {
            PdfRenderResult result = await printer.RenderPdfAsync(
                new PrintDocumentRequest(string.Empty, title, A5Layout, PreferLightColorScheme: true) { LivePage = live.Page }, TestContext.Current.CancellationToken);
            return (live, result);
        }
        finally
        {
            await live.Release();
        }
    }

    [Fact]
    public Task A_scripted_page_prints_from_the_view_with_its_print_stylesheet_and_drawn_content_in_the_light_scheme_and_keeps_its_place() => _ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        (DocumentTabViewModel tab, _, HtmlPreviewView html) = await OpenRenderedAsync(shell, WritePage("scripted.html", ScriptedPrintPage));
        await UntilPageAsync(html, "document.documentElement.dataset.drawn === 'yes'", "the page's script to draw");
        await SetProfileDarkAsync(html, dark: true);
        await UntilPageAsync(html, "matchMedia('(prefers-color-scheme: dark)').matches", "the profile's dark scheme to reach the page");

        await EvalAsync(html, "window.scrollTo(0, 1500)");
        await UntilPageAsync(html, "window.scrollY >= 1000", "the page to scroll", ScrollState);
        double before = (await EvalAsync(html, "window.scrollY")).GetDouble();
        double zoom = await html.ReadZoomFactorAsync();

        (LivePrint live, PdfRenderResult result) = await PrintLiveAsync(tab, NewPrinter(), "scripted.html");

        Assert.Same(html, live.Page); // the view itself, not a copy
        Assert.False(live.StillChanging, "the page draws once and must settle");
        Assert.Null(result.Error);
        byte[] pdf = result.Pdf!;
        Assert.True(PdfExportFile.LooksLikePdf(pdf));

        // Pagination by the page's own print stylesheet: three sections, three sheets of the settings' A5.
        Assert.Equal(3, PdfText.Pages(pdf));
        (double width, double height) = PdfText.MediaBox(pdf);
        Assert.Equal(419.53, width, 0.5);
        Assert.Equal(595.28, height, 0.5);

        // What the script drew is printed: its text (none of it is in the HTML source) and its canvas.
        string text = PdfText.Text(pdf);
        Output?.WriteLine("PDF text candidates: " + text.Replace("\uFFFD", "", StringComparison.Ordinal));
        Assert.Contains("SCRIPTDRAWNPAGE1", text, StringComparison.Ordinal);
        Assert.Contains("SCRIPTDRAWNPAGE2", text, StringComparison.Ordinal);
        Assert.Contains("SCRIPTDRAWNPAGE3", text, StringComparison.Ordinal);
        // The canvas is printed as an image (or, by another engine version, as vector fills): either way its colour is there.
        bool canvasAsVector = DocumentPrintingTests.FillColours(pdf).Contains((12, 34, 56));
        IReadOnlyList<(string Dictionary, bool HasColour)> images = PdfText.Images(pdf, 12, 34, 56);
        Output?.WriteLine($"canvas: vector fill {canvasAsVector}; images: " + string.Join(" | ", images.Select(i => $"{i.HasColour} {i.Dictionary}")));
        Assert.True(canvasAsVector || images.Any(i => i.HasColour), "the canvas the script filled must be in the PDF with its colour");

        // beforeprint ran once, laid out light (the profile is dark): the host's emulation held during the print.
        Assert.Contains("SCHEMELIGHT", text, StringComparison.Ordinal);
        Assert.DoesNotContain("SCHEMEDARK", text, StringComparison.Ordinal);
        Assert.Equal("light", await EvalStringAsync(html, "document.documentElement.dataset.printScheme"));
        Assert.Equal(1, (await EvalAsync(html, "window.__beforeprint")).GetInt32());
        await UntilPageAsync(html, "window.__afterprint === 1", "afterprint", "JSON.stringify({ after: window.__afterprint })");

        // Afterwards: the emulation is gone (the profile's dark applies again), the zoom is as it was, and the reader is where
        // they were. The engine leaves the page at the top after laying it out for paper (seen: "afterprint at 0"); the view puts
        // it back (folio-eeb), so the page's log ends with a scroll back to the place.
        Assert.Equal(JsonValueKind.True, (await EvalAsync(html, "matchMedia('(prefers-color-scheme: dark)').matches")).ValueKind);
        Assert.Equal(zoom, await html.ReadZoomFactorAsync());
        await UntilPageAsync(html, $"Math.abs(window.scrollY - {before.ToString(System.Globalization.CultureInfo.InvariantCulture)}) <= 1",
            "the view to be back where the reader was", "JSON.stringify({ scrollY: window.scrollY, log: window.__log })", LoadHistory);
        Output?.WriteLine("page: " + await EvalStringAsync(html, "JSON.stringify(window.__log)") + "; host: " + LoadHistory());
        Assert.Contains(_activity.Items, a => a.Kind == HtmlViewActivityKind.PrintPrepared && a.Detail?.Contains("restored", StringComparison.Ordinal) == true);
        await SetProfileDarkAsync(html, dark: false);
    });

    [Fact]
    public Task The_pages_own_print_call_is_blocked_by_its_sandbox_and_the_hosts_print_is_not() => _ui.RunAsync(async () =>
    {
        // The view's CSP sandbox leaves out allow-modals (ADR 0400): the page's window.print() must do nothing, while the print the
        // host starts on the same view (PrintToPdfStreamAsync) runs the page's beforeprint and gives a PDF.
        await using Shell shell = await StartAsync();
        (DocumentTabViewModel tab, _, HtmlPreviewView html) = await OpenRenderedAsync(shell, WritePage("sandboxed.html", ScriptedPrintPage));
        await UntilPageAsync(html, "document.documentElement.dataset.drawn === 'yes'", "the page's script to draw");

        string? pagePrint = await EvalStringAsync(html, "(() => { try { window.print(); return 'returned'; } catch (e) { return 'threw:' + e.name; } })()");
        await EvalAsync(html, "new Promise(r => setTimeout(() => r(1), 300))"); // a page round trip after the call
        Output?.WriteLine("page window.print(): " + pagePrint);
        Assert.Equal(0, (await EvalAsync(html, "window.__beforeprint")).GetInt32());

        (_, PdfRenderResult result) = await PrintLiveAsync(tab, NewPrinter(), "sandboxed.html");

        Assert.Null(result.Error);
        Assert.True(PdfExportFile.LooksLikePdf(result.Pdf!));
        Assert.Equal(1, (await EvalAsync(html, "window.__beforeprint")).GetInt32());
    });

    [Fact]
    public Task A_page_that_blocks_in_beforeprint_fails_the_job_within_the_timeout_and_later_prints_work() => _ui.RunAsync(async () =>
    {
        // The first beforeprint spins for 8 s; the printer's bound is 2 s here (120 s in the app, the same code path).
        const string busy = """
            <!DOCTYPE html><html><head><meta charset="utf-8"><title>Busy</title></head><body>
            <script>
              const p = document.createElement('p'); p.textContent = 'BUSYPAGEPRINTED'; document.body.appendChild(p);
              window.__beforeprint = 0;
              addEventListener('beforeprint', () => {
                window.__beforeprint++;
                if (window.__beforeprint === 1) { const t = Date.now(); while (Date.now() - t < 8000) { } window.__spunUntil = Date.now(); }
              });
              document.documentElement.dataset.drawn = 'yes';
            </script></body></html>
            """;
        TimeSpan bound = TimeSpan.FromSeconds(2);
        WebViewDocumentPrinter printer = NewPrinter(bound);
        await using Shell shell = await StartAsync();
        (DocumentTabViewModel tab, _, HtmlPreviewView html) = await OpenRenderedAsync(shell, WritePage("busy.html", busy));
        await UntilPageAsync(html, "document.documentElement.dataset.drawn === 'yes'", "the page's script to run");
        await SetProfileDarkAsync(html, dark: true);
        await UntilPageAsync(html, "matchMedia('(prefers-color-scheme: dark)').matches", "the profile's dark scheme to reach the page");

        var clock = Stopwatch.StartNew();
        LivePrint live = await SessionOf(tab).PrepareLivePrintAsync(preferLight: true, TestContext.Current.CancellationToken);
        Assert.True(live.Page is not null, "the view must be printable as shown; it " + live.Reason);
        TimeSpan settled = clock.Elapsed;
        PdfRenderResult failed = await printer.RenderPdfAsync(
            new PrintDocumentRequest(string.Empty, "busy.html", A5Layout, PreferLightColorScheme: true) { LivePage = live.Page }, TestContext.Current.CancellationToken);
        TimeSpan printing = clock.Elapsed - settled;
        await live.Release();
        Output?.WriteLine($"settled in {settled.TotalMilliseconds:0} ms; the print returned after {printing.TotalMilliseconds:0} ms: {failed.Error}");

        Assert.Null(failed.Pdf);
        Assert.False(string.IsNullOrEmpty(failed.Error));
        Assert.True(printing >= bound - TimeSpan.FromMilliseconds(100), $"the job failed before its bound ({printing})");
        Assert.True(printing < TimeSpan.FromSeconds(6), $"the job must fail at its bound, not when the page lets go ({printing})");

        // The printer is free at once: another document prints (in the print view) while the page is still spinning.
        PdfRenderResult other = await printer.RenderPdfAsync(
            new PrintDocumentRequest("<!DOCTYPE html><html><body><p>Other</p></body></html>", "other.html", A5Layout), TestContext.Current.CancellationToken);
        Assert.Null(other.Error);
        Assert.True(PdfExportFile.LooksLikePdf(other.Pdf!));
        Output?.WriteLine($"another document printed {(clock.Elapsed - settled).TotalMilliseconds:0} ms after the busy print started");

        // Once the page lets go, the same view prints again, and the light scheme set for the failed print is gone.
        await UntilPageAsync(html, "window.__spunUntil > 0", "the page's beforeprint to finish spinning");
        Assert.Equal(JsonValueKind.True, (await EvalAsync(html, "matchMedia('(prefers-color-scheme: dark)').matches")).ValueKind);
        (_, PdfRenderResult again) = await PrintLiveAsync(tab, printer, "busy.html");
        Assert.Null(again.Error);
        Assert.Contains("BUSYPAGEPRINTED", PdfText.Text(again.Pdf!), StringComparison.Ordinal);
        Assert.Equal(2, (await EvalAsync(html, "window.__beforeprint")).GetInt32());
        await SetProfileDarkAsync(html, dark: false);
    });
}
