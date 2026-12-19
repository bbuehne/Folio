using System.IO;
using System.Windows.Controls;
using Folio.Core.Export;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// <see cref="IDocumentPrinter"/> on a hidden WebView2 (folio-u6y.1, ADR 0610, 0611): Export to PDF and Print show the
/// self-contained export document in a <see cref="PrintDocumentView"/> of the user-content environment instead of the live
/// editor page, so the output contains only the rendered document. One job at a time.
/// </summary>
internal sealed class WebViewDocumentPrinter(UserContentWebEnvironment environment, ILogger log) : IDocumentPrinter
{
    /// <summary>How long the document may take to load into the print engine (images and fonts are inline, so seconds at most).</summary>
    internal static readonly TimeSpan LoadTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// How long printing a live view may take (folio-o6j, ADR 0849): its page runs scripts, and one that blocks in
    /// <c>beforeprint</c> fails the job instead of holding it.
    /// </summary>
    internal static readonly TimeSpan LivePrintTimeout = TimeSpan.FromSeconds(120);

    /// <summary>
    /// The bound this printer puts on printing a live view: <see cref="LivePrintTimeout"/>; shorter only in tests (folio-eeb), so
    /// a page that blocks in <c>beforeprint</c> can be shown to fail the job without waiting two minutes.
    /// </summary>
    internal TimeSpan LiveTimeout { get; init; } = LivePrintTimeout;

    /// <summary>The largest PDF a live view may produce (a scripted page can make itself as long as it likes).</summary>
    internal const long MaxLivePdfBytes = 256L * 1024 * 1024;

    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// The live view a request asks to print, or null to print its <see cref="PrintDocumentRequest.Html"/> in the print view.
    /// </summary>
    /// <exception cref="InvalidOperationException">The request names a page this printer cannot print.</exception>
    internal static ILivePrintTarget? LiveTargetOf(PrintDocumentRequest request) => request.LivePage switch
    {
        null => null,
        ILivePrintTarget target => target,
        _ => throw new InvalidOperationException("The page to print is not one this window shows."),
    };

    /// <summary>
    /// Copies the engine's PDF stream, at most <paramref name="cap"/> bytes; null when it is longer (the rest is not read).
    /// </summary>
    internal static async Task<byte[]?> ReadCappedAsync(Stream stream, long cap, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var copy = new MemoryStream();
        byte[] buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (copy.Length + read > cap)
            {
                return null;
            }

            copy.Write(buffer, 0, read);
        }

        return copy.ToArray();
    }

    public async Task<PdfRenderResult> RenderPdfAsync(PrintDocumentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            byte[]? pdf = LiveTargetOf(request) is { } live
                ? await live.PrintAsync(async core =>
                {
                    // The view prints itself as it is (ADR 0849): its colour scheme was set and its page settled by the view model.
                    CoreWebView2PrintSettings settings = core.Environment.CreatePrintSettings();
                    ApplyPageLayout(settings, request);
                    using Stream stream = await core.PrintToPdfStreamAsync(settings).ConfigureAwait(true);
                    return await ReadCappedAsync(stream, MaxLivePdfBytes, cancellationToken).ConfigureAwait(true);
                }).WaitAsync(LiveTimeout, cancellationToken).ConfigureAwait(true)
                : await PrintDocumentView.RunAsync(environment, request.Html, ColorSchemeOf(request), LoadTimeout, async view =>
                {
                    CoreWebView2PrintSettings settings = view.Environment.CreatePrintSettings();
                    ApplyPageLayout(settings, request);
                    using Stream stream = await view.Core.PrintToPdfStreamAsync(settings).ConfigureAwait(true);
                    using var copy = new MemoryStream();
                    await stream.CopyToAsync(copy, cancellationToken).ConfigureAwait(true);
                    return (byte[]?)copy.ToArray();
                }, cancellationToken).ConfigureAwait(true);
            if (pdf is null)
            {
                log.LogWarning("The PDF of {Title} is larger than {Cap} bytes", request.Title, MaxLivePdfBytes);
                return new PdfRenderResult(null, $"The PDF would be larger than {MaxLivePdfBytes / (1024 * 1024)} MB.");
            }

            if (!PdfExportFile.LooksLikePdf(pdf))
            {
                log.LogWarning("The print engine returned {Length} bytes that are not a PDF for {Title}", pdf.Length, request.Title);
                return new PdfRenderResult(null, "The print engine did not produce a PDF.");
            }

            return new PdfRenderResult(pdf, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "PDF export of {Title} failed", request.Title);
            return new PdfRenderResult(null, Describe(ex));
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<PrintResult> PrintAsync(PrintDocumentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            // The system dialog (on the UI thread, which is where this runs) comes first: its answer decides the printer, the
            // paper, the copies and the pages; the document is laid out for them afterwards.
            var dialog = new PrintDialog { UserPageRangeEnabled = true, MinPage = 1, MaxPage = 9999, PageRangeSelection = PageRangeSelection.AllPages };
            if (dialog.ShowDialog() != true || dialog.PrintQueue is null)
            {
                return new PrintResult(PrintStatus.Cancelled);
            }

            PrintJobChoices job = PrintJobChoices.FromDialog(dialog.PrintQueue.FullName, dialog.PrintTicket, dialog.PageRangeSelection, dialog.PageRange);
            CoreWebView2PrintStatus status = LiveTargetOf(request) is { } live
                ? await live.PrintAsync(async core =>
                {
                    CoreWebView2PrintSettings settings = core.Environment.CreatePrintSettings();
                    job.Apply(settings, request.Layout, request.Title);
                    return await core.PrintAsync(settings).ConfigureAwait(true);
                }).WaitAsync(LiveTimeout, cancellationToken).ConfigureAwait(true)
                : await PrintDocumentView.RunAsync(environment, request.Html, ColorSchemeOf(request), LoadTimeout, async view =>
                {
                    CoreWebView2PrintSettings settings = view.Environment.CreatePrintSettings();
                    job.Apply(settings, request.Layout, request.Title);
                    return await view.Core.PrintAsync(settings).ConfigureAwait(true);
                }, cancellationToken).ConfigureAwait(true);
            return status switch
            {
                CoreWebView2PrintStatus.Succeeded => new PrintResult(PrintStatus.Printed),
                CoreWebView2PrintStatus.PrinterUnavailable => new PrintResult(PrintStatus.Failed, $"The printer \"{job.PrinterName}\" is not available (it may be offline or in an error state)."),
                _ => new PrintResult(PrintStatus.Failed, "The print engine could not print the document."),
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Printing {Title} failed", request.Title);
            return new PrintResult(PrintStatus.Failed, Describe(ex));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// How a finished PDF is printed (folio-06s.2, ADR 0830): its own pages as they are, so no margin, header or footer is added,
    /// and backgrounds (anything the PDF draws) are kept. The size fields are not used: the paper is the dialog's choice.
    /// </summary>
    internal static readonly PdfPageLayout PdfAsIs = new(0, 0, 0, Backgrounds: true, HeaderAndFooter: false);

    /// <summary>The dialog's page range: 1 to the page count when it is known, else up to 9999 (the engine prints what exists).</summary>
    internal static int MaxPageOf(PdfPrintRequest request) => request.PageCount is int pages and > 0 ? Math.Min(pages, 9999) : 9999;

    public async Task<PrintResult> PrintPdfAsync(PdfPrintRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!PdfExportFile.LooksLikePdf(request.Pdf))
        {
            return new PrintResult(PrintStatus.Failed, "The compiled file is not a PDF.");
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            // The system dialog first (never print without it), as for every document: its answer decides the printer, the
            // paper, the copies and the pages.
            var dialog = new PrintDialog { UserPageRangeEnabled = true, MinPage = 1, MaxPage = (uint)MaxPageOf(request), PageRangeSelection = PageRangeSelection.AllPages };
            if (dialog.ShowDialog() != true || dialog.PrintQueue is null)
            {
                return new PrintResult(PrintStatus.Cancelled);
            }

            PrintJobChoices job = PrintJobChoices.FromDialog(dialog.PrintQueue.FullName, dialog.PrintTicket, dialog.PageRangeSelection, dialog.PageRange);
            CoreWebView2PrintStatus status = await PrintDocumentView.RunPdfAsync(environment, request.Pdf, LoadTimeout, async view =>
            {
                CoreWebView2PrintSettings settings = view.Environment.CreatePrintSettings();
                job.Apply(settings, PdfAsIs, request.Title);
                // Only once the viewer has laid out every page (folio-l3a): before that, a print can go out with one page.
                int pages = await PrintDocumentView.WaitForPdfLayoutAsync(
                    () => PrintDocumentView.LaidOutPagesAsync(view, LoadTimeout, cancellationToken), request.PageCount, LoadTimeout, cancellationToken).ConfigureAwait(true);
                log.LogDebug("The PDF of {Title} is laid out ({Pages} pages); printing", request.Title, pages);
                return await PrintDocumentView.WhileViewerStartsAsync(
                    () => view.Core.PrintAsync(settings),
                    LoadTimeout,
                    attempt => log.LogDebug("The PDF viewer of {Title} was not ready to print (attempt {Attempt}); asking again", request.Title, attempt),
                    cancellationToken).ConfigureAwait(true);
            }, cancellationToken).ConfigureAwait(true);
            return status switch
            {
                CoreWebView2PrintStatus.Succeeded => new PrintResult(PrintStatus.Printed),
                CoreWebView2PrintStatus.PrinterUnavailable => new PrintResult(PrintStatus.Failed, $"The printer \"{job.PrinterName}\" is not available (it may be offline or in an error state)."),
                _ => new PrintResult(PrintStatus.Failed, "The print engine could not print the PDF."),
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Printing the PDF of {Title} failed", request.Title);
            return new PrintResult(PrintStatus.Failed, Describe(ex));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The page of a PDF: the sheet and margins of the layout (portrait-oriented, orientation already applied).</summary>
    internal static void ApplyPageLayout(CoreWebView2PrintSettings settings, PrintDocumentRequest request)
    {
        PdfPageLayout layout = request.Layout;
        settings.Orientation = CoreWebView2PrintOrientation.Portrait;
        settings.PageWidth = layout.WidthInches;
        settings.PageHeight = layout.HeightInches;
        settings.MarginTop = settings.MarginBottom = settings.MarginLeft = settings.MarginRight = layout.MarginInches;
        settings.ShouldPrintBackgrounds = layout.Backgrounds;
        settings.ShouldPrintHeaderAndFooter = layout.HeaderAndFooter;
        settings.HeaderTitle = request.Title;
        settings.FooterUri = string.Empty; // the default is the document's address, which is not a real one
    }

    /// <summary>The <c>prefers-color-scheme</c> the document is laid out for: light for <c>print.theme</c> light (ADR 0614), else the system's.</summary>
    internal static PrintColorScheme ColorSchemeOf(PrintDocumentRequest request) =>
        request.PreferLightColorScheme ? PrintColorScheme.Light : PrintColorScheme.System;

    private static string Describe(Exception ex) => ex switch
    {
        TimeoutException t => t.Message,
        WebView2RuntimeNotFoundException => "The WebView2 runtime is not installed, so the document cannot be laid out.",
        _ => $"The print engine failed: {ex.Message}",
    };
}
