using System.Globalization;
using CoreGraphics;
using Folio.Core.Export;
using Foundation;
using Microsoft.Extensions.Logging;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.WebHost;

/// <summary>
/// Lays a web view out on sheets (ADR 0892): WebKit draws the text, this adds the margins, the colour of a dark sheet, and the header and
/// footer. The paper is the one of the print panel, which asks for the pages itself.
/// </summary>
internal class PrintPages : UIPrintPageRenderer
{
    private readonly PrintSheet _sheet;
    private readonly SheetColor? _color;
    private readonly string _date = DateTime.Now.ToString("d", CultureInfo.CurrentCulture);

    /// <param name="text">What WebKit draws.</param>
    /// <param name="sheet">Margins, header and footer.</param>
    /// <param name="color">What the sheet is painted with before the text; null leaves the paper as it is.</param>
    /// <param name="title">The document's name, for the header.</param>
    public PrintPages(UIPrintFormatter text, PrintSheet sheet, SheetColor? color, string title)
    {
        _sheet = sheet;
        _color = color;
        Title = title;
        var margin = (nfloat)sheet.Margin;
        text.PerPageContentInsets = new UIEdgeInsets(margin, margin, margin, margin); // from the edge of the paper
        AddPrintFormatter(text, 0);
    }

    protected string Title { get; }

    /// <remarks>The print panel calls this away from the main thread, so nothing here may need it.</remarks>
    public override void DrawPage(nint index, CGRect inRect)
    {
        CGRect paper = PaperRect;
        if (_color is { } color)
        {
            ColorOf(color).SetFill();
            UIGraphics.RectFill(paper);
        }

        base.DrawPage(index, inRect);
        if (!_sheet.HeaderAndFooter) return;
        var margin = (nfloat)_sheet.Margin;
        nfloat width = paper.Width - (2 * margin);
        if (width < 60) return;
        UIFont font = UIFont.SystemFontOfSize(9)!;
        UIColor ink = _color is { IsDark: true } ? UIColor.FromWhiteAlpha(0.85f, 1) : UIColor.FromWhiteAlpha(0.2f, 1);
        nfloat top = (margin - font.LineHeight) / 2;
        nfloat dateWidth = (nfloat)Math.Ceiling(((NSString)_date).GetSizeUsingAttributes(new UIStringAttributes { Font = font }).Width);
        Draw(Title, new CGRect(margin, top, width - dateWidth - 12, font.LineHeight), UITextAlignment.Left);
        Draw(_date, new CGRect(margin + width - dateWidth, top, dateWidth, font.LineHeight), UITextAlignment.Right);
        Draw(PrintSheet.PageNumber((int)index, (int)NumberOfPages), new CGRect(margin, paper.Height - margin + top, width, font.LineHeight), UITextAlignment.Center);

        void Draw(string text, CGRect place, UITextAlignment alignment)
        {
            using var style = new NSMutableParagraphStyle { Alignment = alignment, LineBreakMode = UILineBreakMode.TailTruncation };
            using var line = new NSString(text);
            line.DrawString(place, new UIStringAttributes { Font = font, ForegroundColor = ink, ParagraphStyle = style });
        }
    }

    private static UIColor ColorOf(SheetColor color) => UIColor.FromRGB((nfloat)color.Red, (nfloat)color.Green, (nfloat)color.Blue);
}

/// <summary>The pages of an exported PDF, on the sheet of the settings. Main thread.</summary>
internal sealed class PdfPages(UIPrintFormatter text, PrintSheet sheet, SheetColor? color, string title) : PrintPages(text, sheet, color, title)
{
    private static readonly Selector PrintedDocument = new("_printedDocument");

    private readonly UIPrintFormatter _text = text;
    private readonly CGRect _paper = new(0, 0, sheet.Width, sheet.Height);

    public override CGRect PaperRect => _paper;

    public override CGRect PrintableRect => _paper;

    /// <summary>
    /// The pages as a PDF, or null when they are more than <paramref name="cap"/> bytes. Between pages the main thread gets to do other work.
    /// </summary>
    public async Task<byte[]?> ToPdfAsync(long cap, PageWatchdog? watchdog, ILogger log, CancellationToken cancellationToken)
    {
        var count = (int)NumberOfPages;
        if (count == 0) throw new InvalidOperationException("WebKit laid out no page.");
        using var data = new NSMutableData();
        using var consumer = new CGDataConsumer(data);
        CGRect paper = PaperRect;
        using var pdf = new CGContextPDF(consumer, paper, new CGPDFInfo { Title = Title, Creator = "Folio" });
        PrepareForDrawingPages(new NSRange(0, count));
        CGPDFDocument? source = null;
        for (int i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            pdf.BeginPage((CGPDFPageInfo?)null);
            pdf.SaveState();
            pdf.TranslateCTM(0, paper.Height); // UIKit draws from the top down
            pdf.ScaleCTM(1, -1);
            UIGraphics.PushContext(pdf);
            try
            {
                DrawPage(i, paper);
            }
            finally
            {
                UIGraphics.PopContext();
                pdf.RestoreState();
            }

            if (watchdog?.Ended == true) throw new InvalidOperationException("The page was ended.");
            watchdog?.Restart();
            if (i == 0) source = SourceDocument(log); // WebKit has it once it drew a page
            if (source is not null) AddLinks(pdf, source, i, count);
            pdf.EndPage();
            if ((long)data.Length > cap) return null;
            if (i % 8 == 7) await Task.Delay(1, cancellationToken).ConfigureAwait(true);
        }

        pdf.Close();
        return (long)data.Length > cap ? null : data.ToArray();
    }

    /// <summary>
    /// The PDF WebKit made for these pages. It has the document's links, and drawing its pages loses them. Reading it is not public API; on a
    /// macOS without it the PDF has no links.
    /// </summary>
    private CGPDFDocument? SourceDocument(ILogger log)
    {
        nint handle = _text.RespondsToSelector(PrintedDocument) ? Messages.Send(_text.Handle, PrintedDocument.Handle) : 0;
        if (handle == 0) log.LogWarning("The PDF has no links: this macOS does not give them");
        return handle == 0 ? null : ObjCRuntime.Runtime.GetINativeObject<CGPDFDocument>(handle, owns: false);
    }

    /// <summary>Copies the links of page <paramref name="index"/>, and the places in it that links of any page go to.</summary>
    private void AddLinks(CGContextPDF pdf, CGPDFDocument source, int index, int count)
    {
        if (index >= source.Pages || source.GetPage(index + 1) is not { } page) return;
        CGRect box = page.GetBoxRect(CGPDFBox.Media);
        CGRect target = _text.RectangleForPage(index);
        if (box.Width <= 0 || target.Width <= 0) return;
        nfloat scale = target.Width / box.Width;
        nfloat paper = PaperRect.Height;
        pdf.AddDestination(PlaceName(index), new CGPoint(0, paper));
        if (!page.Dictionary.GetArray("Annots", out CGPDFArray? links) || links is null) return;
        for (nint i = 0; i < links.Count; i++)
        {
            if (!links.GetDictionary(i, out CGPDFDictionary? link) || link is null || !link.GetArray("Rect", out CGPDFArray? edges) || edges is null) continue;
            if (!edges.GetFloat(0, out nfloat left) || !edges.GetFloat(1, out nfloat bottom) || !edges.GetFloat(2, out nfloat right) || !edges.GetFloat(3, out nfloat top)) continue;
            // PDF counts from the bottom, UIKit's place of the page from the top.
            var place = new CGRect(
                target.X + ((left - box.X) * scale),
                paper - target.Y - ((box.Bottom - bottom) * scale),
                (right - left) * scale,
                (top - bottom) * scale);
            if (link.GetDictionary("A", out CGPDFDictionary? action) && action is not null)
            {
                if (action.GetString("URI", out string? address) && PrintSheet.IsPdfLink(address) && NSUrl.FromString(address!) is { } url) pdf.SetUrl(url, place);
            }
            else if (link.GetArray("Dest", out CGPDFArray? goal) && goal is not null && goal.GetDictionary(0, out CGPDFDictionary? wanted) && wanted is not null
                && PageOf(source, wanted, count) is { } found)
            {
                pdf.SetDestination(PlaceName(found), place);
            }
        }
    }

    private static string PlaceName(int page) => "page" + page.ToString(CultureInfo.InvariantCulture);

    private static int? PageOf(CGPDFDocument source, CGPDFDictionary wanted, int count)
    {
        for (int i = 0; i < Math.Min(count, source.Pages); i++)
        {
            if (source.GetPage(i + 1)?.Dictionary.Handle == wanted.Handle) return i;
        }

        return null;
    }
}
