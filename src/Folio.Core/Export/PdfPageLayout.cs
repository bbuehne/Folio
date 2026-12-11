using System.Globalization;
using Folio.Core.Settings;

namespace Folio.Core.Export;

/// <summary>
/// The page of an exported PDF in the units the browser engine takes (inches), made from <see cref="PrintSettings"/>
/// (folio-u6y.1, ADR 0610). Orientation is already applied: a landscape page has the long side as its width, so the engine is
/// always asked for a portrait-oriented sheet of that size.
/// </summary>
/// <param name="WidthInches">Sheet width.</param>
/// <param name="HeightInches">Sheet height.</param>
/// <param name="MarginInches">The margin on every side.</param>
/// <param name="Backgrounds">Whether background colours and images are printed.</param>
/// <param name="HeaderAndFooter">Whether the engine's header (title, date) and footer (page number) are printed.</param>
public sealed record PdfPageLayout(double WidthInches, double HeightInches, double MarginInches, bool Backgrounds, bool HeaderAndFooter)
{
    private const double MmPerInch = 25.4;

    /// <summary>Regions whose paper is Letter (North and Central America, a few others); everywhere else is A4.</summary>
    private static readonly HashSet<string> LetterRegions = new(StringComparer.OrdinalIgnoreCase)
    {
        "US", "CA", "MX", "CL", "CO", "VE", "PH", "GT", "CR", "PA", "DO", "SV", "HN", "NI", "PR", "BZ",
    };

    /// <summary>The sheet (portrait width, height in inches) of a concrete paper size.</summary>
    public static (double Width, double Height) Paper(PrintPageSize size) => size switch
    {
        PrintPageSize.Letter => (8.5, 11),
        PrintPageSize.A4 => (210 / MmPerInch, 297 / MmPerInch),
        PrintPageSize.Legal => (8.5, 14),
        PrintPageSize.A3 => (297 / MmPerInch, 420 / MmPerInch),
        PrintPageSize.A5 => (148 / MmPerInch, 210 / MmPerInch),
        _ => throw new ArgumentOutOfRangeException(nameof(size), size, "Auto has no size of its own; resolve it with ResolveAuto first."),
    };

    /// <summary>Letter or A4 for a region (<c>RegionInfo.TwoLetterISORegionName</c>); A4 when the region is unknown.</summary>
    public static PrintPageSize ResolveAuto(string? regionName) =>
        regionName is not null && LetterRegions.Contains(regionName) ? PrintPageSize.Letter : PrintPageSize.A4;

    /// <summary>
    /// The layout for <paramref name="settings"/>. <paramref name="regionName"/> decides <see cref="PrintPageSize.Auto"/> (default:
    /// the current Windows region). <paramref name="forceBackgrounds"/> prints backgrounds whatever the setting says (a dark
    /// document must not print its light text on white paper).
    /// </summary>
    public static PdfPageLayout From(PrintSettings settings, string? regionName = null, bool forceBackgrounds = false)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PrintPageSize size = settings.PageSize == PrintPageSize.Auto
            ? ResolveAuto(regionName ?? RegionOrNull())
            : settings.PageSize;
        (double width, double height) = Paper(size);
        if (settings.Orientation == PrintOrientation.Landscape)
        {
            (width, height) = (height, width);
        }

        int margin = Math.Clamp(settings.MarginMm, PrintSettings.MinMarginMm, PrintSettings.MaxMarginMm);
        return new PdfPageLayout(width, height, margin / MmPerInch, settings.Backgrounds || forceBackgrounds, settings.HeaderAndFooter);
    }

    private static string? RegionOrNull()
    {
        try
        {
            return RegionInfo.CurrentRegion.TwoLetterISORegionName;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
