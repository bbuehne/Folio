using System.Printing;
using System.Windows.Controls;
using Folio.Core.Export;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// What the user chose in the system print dialog, in the terms of WebView2's <c>PrintAsync</c> (folio-u6y.1, ADR 0611). Made
/// from the dialog's print ticket by <see cref="FromDialog"/> (pure, tested without a printer) and applied to a
/// <see cref="CoreWebView2PrintSettings"/> by <see cref="Apply"/>.
/// </summary>
/// <param name="PrinterName">The print queue's full name.</param>
/// <param name="Copies">1 to 999.</param>
/// <param name="Collate">Collated, uncollated or the printer's default.</param>
/// <param name="Duplex">One or two sided, or the printer's default.</param>
/// <param name="ColorMode">Colour, grayscale or the printer's default.</param>
/// <param name="Landscape">True when the user chose landscape.</param>
/// <param name="PaperWidthInches">The paper's width (portrait), or null for the printer's default paper.</param>
/// <param name="PaperHeightInches">The paper's height (portrait), or null for the printer's default paper.</param>
/// <param name="PageRanges">WebView2's range text (<c>"2-4"</c>, <c>"3"</c>), empty for every page.</param>
internal sealed record PrintJobChoices(
    string PrinterName,
    int Copies,
    CoreWebView2PrintCollation Collate,
    CoreWebView2PrintDuplex Duplex,
    CoreWebView2PrintColorMode ColorMode,
    bool Landscape,
    double? PaperWidthInches,
    double? PaperHeightInches,
    string PageRanges)
{
    /// <summary>WPF device-independent units per inch (the unit of <see cref="PageMediaSize"/>).</summary>
    private const double UnitsPerInch = 96;

    /// <summary>
    /// The copy count the engine accepts (1 to 999). A dialog ticket cannot hold a count below 1
    /// (<see cref="PrintTicket.CopyCount"/> refuses it), so the lower bound is defence only.
    /// </summary>
    /// <param name="copies">The ticket's count, or null when it has none.</param>
    public static int ClampCopies(int? copies) => Math.Clamp(copies ?? 1, 1, 999);

    /// <summary>
    /// The paper size in inches from device-independent units, or (null, null) for the printer's
    /// default paper when either side is missing or not positive: a size is only usable as a pair.
    /// </summary>
    /// <param name="widthDip">The media width in device-independent units, if any.</param>
    /// <param name="heightDip">The media height in device-independent units, if any.</param>
    public static (double? Width, double? Height) PaperInches(double? widthDip, double? heightDip) =>
        widthDip is { } w and > 0 && heightDip is { } h and > 0 ? (w / UnitsPerInch, h / UnitsPerInch) : (null, null);

    /// <summary>The settings for a confirmed print dialog.</summary>
    /// <param name="printerName">The chosen queue's full name.</param>
    /// <param name="ticket">The ticket the dialog filled in.</param>
    /// <param name="selection">Whether the user chose all pages or a range.</param>
    /// <param name="range">The range, used when <paramref name="selection"/> is <see cref="PageRangeSelection.UserPages"/>.</param>
    public static PrintJobChoices FromDialog(string printerName, PrintTicket ticket, PageRangeSelection selection, PageRange range)
    {
        ArgumentException.ThrowIfNullOrEmpty(printerName);
        ArgumentNullException.ThrowIfNull(ticket);
        PageMediaSize? media = ticket.PageMediaSize;
        (double? width, double? height) = PaperInches(media?.Width, media?.Height);

        return new PrintJobChoices(
            printerName,
            ClampCopies(ticket.CopyCount),
            ticket.Collation switch
            {
                Collation.Collated => CoreWebView2PrintCollation.Collated,
                Collation.Uncollated => CoreWebView2PrintCollation.Uncollated,
                _ => CoreWebView2PrintCollation.Default,
            },
            ticket.Duplexing switch
            {
                Duplexing.OneSided => CoreWebView2PrintDuplex.OneSided,
                Duplexing.TwoSidedLongEdge => CoreWebView2PrintDuplex.TwoSidedLongEdge,
                Duplexing.TwoSidedShortEdge => CoreWebView2PrintDuplex.TwoSidedShortEdge,
                _ => CoreWebView2PrintDuplex.Default,
            },
            ticket.OutputColor switch
            {
                OutputColor.Color => CoreWebView2PrintColorMode.Color,
                OutputColor.Grayscale or OutputColor.Monochrome => CoreWebView2PrintColorMode.Grayscale,
                _ => CoreWebView2PrintColorMode.Default,
            },
            ticket.PageOrientation is PageOrientation.Landscape or PageOrientation.ReverseLandscape,
            width,
            height,
            selection == PageRangeSelection.UserPages ? RangeText(range) : string.Empty);
    }

    /// <summary>WebView2's page range text for one range: <c>"3"</c> for a single page, <c>"2-4"</c> otherwise.</summary>
    public static string RangeText(PageRange range)
    {
        int from = Math.Max(1, Math.Min(range.PageFrom, range.PageTo));
        int to = Math.Max(1, Math.Max(range.PageFrom, range.PageTo));
        return from == to ? from.ToString(System.Globalization.CultureInfo.InvariantCulture) : $"{from.ToString(System.Globalization.CultureInfo.InvariantCulture)}-{to.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
    }

    /// <summary>
    /// Puts the dialog's choices and the document's margins, backgrounds and header and footer onto
    /// <paramref name="target"/> (made by <c>CoreWebView2Environment.CreatePrintSettings</c>).
    /// </summary>
    public void Apply(CoreWebView2PrintSettings target, PdfPageLayout layout, string title)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(layout);
        target.PrinterName = PrinterName;
        target.Copies = Copies;
        target.Collation = Collate;
        target.Duplex = Duplex;
        target.ColorMode = ColorMode;
        target.Orientation = Landscape ? CoreWebView2PrintOrientation.Landscape : CoreWebView2PrintOrientation.Portrait;
        if (PaperWidthInches is { } width && PaperHeightInches is { } height)
        {
            target.MediaSize = CoreWebView2PrintMediaSize.Custom;
            target.PageWidth = width;
            target.PageHeight = height;
        }

        target.PageRanges = PageRanges;
        target.MarginTop = target.MarginBottom = target.MarginLeft = target.MarginRight = layout.MarginInches;
        target.ShouldPrintBackgrounds = layout.Backgrounds;
        target.ShouldPrintHeaderAndFooter = layout.HeaderAndFooter;
        target.HeaderTitle = title;
        target.FooterUri = string.Empty; // the default is the document's address, which is not a real one
    }
}
