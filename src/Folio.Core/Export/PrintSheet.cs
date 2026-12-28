using System.Globalization;

namespace Folio.Core.Export;

/// <summary>One colour, each part from 0 to 1.</summary>
public readonly record struct SheetColor(double Red, double Green, double Blue)
{
    /// <summary>Text on this colour has to be light.</summary>
    public bool IsDark => (0.2126 * Red) + (0.7152 * Green) + (0.0722 * Blue) < 0.5;
}

/// <summary>
/// The sheet of a print job for a shell that lays pages out itself (Folio for Mac, ADR 0892): sizes in points, from the
/// <see cref="PdfPageLayout"/> the settings give. The header and footer stand in the margin.
/// </summary>
/// <param name="Width">Sheet width.</param>
/// <param name="Height">Sheet height.</param>
/// <param name="Margin">The space the text keeps from every edge.</param>
/// <param name="HeaderAndFooter">Whether title, date and page number are drawn.</param>
public sealed record PrintSheet(double Width, double Height, double Margin, bool HeaderAndFooter)
{
    /// <summary>Points in an inch.</summary>
    public const double PointsPerInch = 72;

    /// <summary>The least margin that has room for a header and footer.</summary>
    public const double HeaderMargin = 30;

    /// <summary>The sheet of <paramref name="layout"/>; a narrow margin grows to hold the header and footer.</summary>
    public static PrintSheet From(PdfPageLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        double margin = layout.MarginInches * PointsPerInch;
        return new PrintSheet(
            layout.WidthInches * PointsPerInch,
            layout.HeightInches * PointsPerInch,
            layout.HeaderAndFooter ? Math.Max(margin, HeaderMargin) : margin,
            layout.HeaderAndFooter);
    }

    /// <summary>The footer of page <paramref name="index"/> (from 0).</summary>
    public static string PageNumber(int index, int count) => string.Create(CultureInfo.InvariantCulture, $"{index + 1} / {count}");

    /// <summary>
    /// Whether a link of the document may be a link of the PDF: web and mail addresses. Any other would name Folio's own address of the
    /// document, a file of this computer, or a script.
    /// </summary>
    public static bool IsPdfLink(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) && uri.Scheme is ("http" or "https" or "mailto");
}
