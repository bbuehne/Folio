using Folio.Core.Export;
using Folio.ViewModels.Shell;
using Foundation;
using Microsoft.Extensions.Logging;
using ObjCRuntime;
using UIKit;
using WebKit;

namespace Folio.App.Maui.WebHost;

/// <summary>A page on screen that is printed as it is (ADR 0849): the rendered view of an HTML file whose scripts run.</summary>
internal interface IShownPage : IPrintablePage
{
    /// <summary>Its web view, or null while there is none.</summary>
    WKWebView? Web { get; }

    /// <summary>Where the reader is in the page, and back there afterwards.</summary>
    Task<Func<Task>> KeepPlaceAsync();
}

/// <summary>
/// Export to PDF and Print on the Mac (ADR 0892). The exported document is laid out in a <see cref="PrintWebView"/> that is never shown; a
/// page with scripts in the view the user sees. One job at a time. Main thread.
/// </summary>
internal sealed class MacDocumentPrinter(UserContentWeb web, Func<UIWindow?> window, ILogger log) : IDocumentPrinter
{
    private static readonly TimeSpan LoadLimit = TimeSpan.FromSeconds(60);

    /// <summary>How long Folio may stand still while a page is laid out. A document runs no script, so only its size can take time.</summary>
    private static readonly TimeSpan DocumentLimit = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan ShownPageLimit = TimeSpan.FromSeconds(10);

    /// <summary>As on Windows: a page with scripts can make itself as long as it likes.</summary>
    private const long MaxShownPageBytes = 256L * 1024 * 1024;

    private static readonly Selector[] Emptied = [new("setPrintPageRenderer:"), new("setPrintingItem:"), new("setDelegate:")];

    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _panelOpen;

    public async Task<PdfRenderResult> RenderPdfAsync(PrintDocumentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_panelOpen) return new PdfRenderResult(null, "The print panel is open. Close it, then export again.");
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            return new PdfRenderResult(await MakePdfAsync(request, cancellationToken).ConfigureAwait(true), null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "A PDF export failed");
            return new PdfRenderResult(null, Describe(ex));
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<PrintResult> PrintAsync(PrintDocumentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunPanelAsync(request.Title, async () =>
        {
            if (request.LivePage is not null)
            {
                // The panel lays pages out again and again while it is open. A page that runs could hold Folio each time, so it is a PDF first.
                byte[] shown = await MakePdfAsync(request, cancellationToken).ConfigureAwait(true);
                return await ShowPanelAsync(request.Title, request.Layout.WidthInches > request.Layout.HeightInches, panel => panel.PrintingItem = NSData.FromArray(shown)).ConfigureAwait(true);
            }

            using PrintWebView page = await PrintWebView.OpenAsync(web, request.Html, request.Layout.Backgrounds, request.PreferLightColorScheme, LoadLimit, cancellationToken).ConfigureAwait(true);
            using var pages = new PrintPages(page.View.ViewPrintFormatter, PrintSheet.From(request.Layout), ColorOf(request), request.Title);
            return await ShowPanelAsync(request.Title, landscape: false, panel => panel.PrintPageRenderer = pages).ConfigureAwait(true);
        }, cancellationToken);
    }

    public Task<PrintResult> PrintPdfAsync(PdfPrintRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!PdfExportFile.LooksLikePdf(request.Pdf)) return Task.FromResult(new PrintResult(PrintStatus.Failed, "The compiled file is not a PDF."));
        return RunPanelAsync(request.Title, () => ShowPanelAsync(request.Title, landscape: false, panel => panel.PrintingItem = NSData.FromArray(request.Pdf)), cancellationToken);
    }

    private async Task<byte[]> MakePdfAsync(PrintDocumentRequest request, CancellationToken cancellationToken)
    {
        byte[]? pdf;
        if (request.LivePage is { } live)
        {
            if (live is not IShownPage { Web: { } shown } page) throw new InvalidOperationException("The page to print is not shown any more.");
            WKPreferences preferences = shown.Configuration.Preferences;
            bool before = preferences.ShouldPrintBackgrounds;
            Func<Task> back = await page.KeepPlaceAsync().ConfigureAwait(true);
            preferences.ShouldPrintBackgrounds = request.Layout.Backgrounds;
            try
            {
                pdf = await LayOutAsync(shown, null, request, ShownPageLimit, MaxShownPageBytes, mustWatch: true, cancellationToken).ConfigureAwait(true);
            }
            finally
            {
                preferences.ShouldPrintBackgrounds = before;
                await back().ConfigureAwait(true);
            }

            if (pdf is null) throw new InvalidOperationException($"The PDF would be larger than {MaxShownPageBytes / (1024 * 1024)} MB.");
        }
        else
        {
            using PrintWebView page = await PrintWebView.OpenAsync(web, request.Html, request.Layout.Backgrounds, request.PreferLightColorScheme, LoadLimit, cancellationToken).ConfigureAwait(true);
            pdf = await LayOutAsync(page.View, ColorOf(request), request, DocumentLimit, long.MaxValue, mustWatch: false, cancellationToken).ConfigureAwait(true);
        }

        return PdfExportFile.LooksLikePdf(pdf) ? pdf! : throw new InvalidOperationException("WebKit did not give a PDF.");
    }

    private async Task<byte[]?> LayOutAsync(WKWebView view, SheetColor? color, PrintDocumentRequest request, TimeSpan limit, long cap, bool mustWatch, CancellationToken cancellationToken)
    {
        using PageWatchdog? watchdog = PageWatchdog.Start(view, limit, log);
        if (watchdog is null && mustWatch) throw new InvalidOperationException("Folio cannot print a page with running scripts on this macOS. Turn its scripts off to print it.");
        using var pages = new PdfPages(view.ViewPrintFormatter, PrintSheet.From(request.Layout), color, request.Title);
        try
        {
            return await pages.ToPdfAsync(cap, watchdog, log, cancellationToken).ConfigureAwait(true);
        }
        catch (InvalidOperationException) when (watchdog?.Ended == true)
        {
            throw new TimeoutException($"The page did not get ready for paper within {limit.TotalSeconds:0} seconds.");
        }
    }

    /// <summary>One panel at a time: Print while one is open does nothing.</summary>
    private async Task<PrintResult> RunPanelAsync(string title, Func<Task<PrintResult>> job, CancellationToken cancellationToken)
    {
        if (_panelOpen) return new PrintResult(PrintStatus.Cancelled);
        _panelOpen = true;
        try
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(true);
            try
            {
                return await job().ConfigureAwait(true);
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "A print job failed");
            return new PrintResult(PrintStatus.Failed, Describe(ex));
        }
        finally
        {
            _panelOpen = false;
        }
    }

    private async Task<PrintResult> ShowPanelAsync(string title, bool landscape, Action<UIPrintInteractionController> fill)
    {
        if (!UIPrintInteractionController.PrintingAvailable) return new PrintResult(PrintStatus.Failed, "This Mac cannot print now.");
        UIPrintInteractionController panel = UIPrintInteractionController.SharedPrintController;
        using UIPrintInfo info = UIPrintInfo.PrintInfo;
        info.JobName = title;
        info.OutputType = UIPrintInfoOutputType.General;
        info.Orientation = landscape ? UIPrintInfoOrientation.Landscape : UIPrintInfoOrientation.Portrait;
        using var place = new PanelPlace(window);
        var answer = new TaskCompletionSource<PrintResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        panel.PrintInfo = info;
        panel.Delegate = place;
        fill(panel);
        // The panel asks for its pages on a thread of its own, as UIKit allows. The check of a debug build takes that for a mistake.
        bool check = UIApplication.CheckForIllegalCrossThreadCalls;
        UIApplication.CheckForIllegalCrossThreadCalls = false;
        try
        {
            bool shown = panel.Present(true, (_, completed, error) => answer.TrySetResult(
                error is not null ? new PrintResult(PrintStatus.Failed, error.LocalizedDescription) : new PrintResult(completed ? PrintStatus.Printed : PrintStatus.Cancelled)));
            return shown ? await answer.Task.ConfigureAwait(true) : new PrintResult(PrintStatus.Failed, "The Mac did not show its print panel.");
        }
        finally
        {
            UIApplication.CheckForIllegalCrossThreadCalls = check;
            // The panel is one object for the life of the app. It must not keep the document; the bindings do not take null here.
            foreach (Selector property in Emptied) Messages.SendPointer(panel.Handle, property.Handle, 0);
        }
    }

    /// <summary>What the whole sheet of a dark document is painted with, its margins too (ADR 0811).</summary>
    private static SheetColor? ColorOf(PrintDocumentRequest request) => request.Layout.Backgrounds ? ExportedTheme.SheetColor(request.Html) : null;

    private static string Describe(Exception ex) => ex is TimeoutException or InvalidOperationException ? ex.Message : $"The print engine failed: {ex.Message}";

    /// <summary>The panel belongs to the window in use.</summary>
    private sealed class PanelPlace(Func<UIWindow?> window) : UIPrintInteractionControllerDelegate
    {
        public override UIViewController GetViewController(UIPrintInteractionController printInteractionController) => window()?.RootViewController!;
    }
}
