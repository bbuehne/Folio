using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Folio.Snap;

/// <summary>What <see cref="ChromeCheck.Inspect"/> found.</summary>
/// <param name="IsBlank">True when the WPF chrome band is (almost) a single flat fill, i.e. the capture has no WPF chrome.</param>
/// <param name="DistinctColours">Different colours in the inspected band (capped at the threshold, so it is a lower bound once reached).</param>
/// <param name="Description">One line for the log and the failure message.</param>
internal sealed record ChromeVerdict(bool IsBlank, int DistinctColours, string Description);

/// <summary>
/// Detects a window capture that shows no WPF chrome (folio-b21: a capture once came back with the menu, toolbar, tabs, sidebar
/// and status bar white and black blocks where the window was, while only the WebView2 content was drawn). Folio.Snap uses it
/// to fail instead of saving such an image.
/// <para>The test looks at the band under the title bar, where the menu bar and the Raw/Rendered/Split toolbar are: real chrome
/// there is text, icons and buttons, hundreds of distinct colours (the smallest of the 62 committed screenshots, a window with
/// no document, has 612), while a missing render is one or two flat colours. The band starts below the title bar (about 34 DIP;
/// the title bar is drawn by the system and survives a failed WPF render, so it would hide the problem) and ends at the
/// toolbar's bottom (100 DIP) or half the image height. It is not a test of the page content: that is waited for through
/// render-complete.</para>
/// <para>Limits: it can only say "this band is flat", not "this band is right"; a capture whose chrome is drawn wrongly but
/// not flat passes. The incident could not be reproduced (folio-b21), so the check is verified on synthetic bitmaps and on the
/// committed screenshots, not on a real blank capture.</para>
/// </summary>
internal static class ChromeCheck
{
    /// <summary>Fewer distinct colours than this in the band means no chrome. Real chrome: 612 or more.</summary>
    public const int MinDistinctColours = 40;

    /// <summary>Top of the band in DIPs (below the title bar).</summary>
    public const double BandTopDip = 34;

    /// <summary>Bottom of the band in DIPs (the toolbar's lower edge).</summary>
    public const double BandBottomDip = 100;

    /// <summary>
    /// Inspects a 32-bit-per-pixel image (blue, green, red, any fourth byte; the fourth byte is ignored).
    /// </summary>
    /// <param name="pixels">Rows of <paramref name="width"/> * 4 bytes, top row first.</param>
    /// <param name="scale">Device pixels per DIP (1.5 at 150 % display scaling); an estimate is fine.</param>
    public static ChromeVerdict Inspect(ReadOnlySpan<byte> pixels, int width, int height, double scale)
    {
        if (width <= 0 || height <= 0 || pixels.Length < (long)width * height * 4)
        {
            throw new ArgumentException("The pixel buffer does not match the image size.", nameof(pixels));
        }

        if (!(scale > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale must be positive.");
        }

        int top = (int)Math.Round(BandTopDip * scale);
        int bottom = Math.Min((int)Math.Round(BandBottomDip * scale), height / 2);
        if (bottom - top < 8)
        {
            // A window too small to have the band (or a bad scale): nothing sensible to judge, so no verdict against it.
            return new ChromeVerdict(false, 0, $"image {width}x{height} is too small for the chrome band; not checked");
        }

        var seen = new HashSet<uint>();
        for (int y = top; y < bottom && seen.Count < MinDistinctColours; y++)
        {
            ReadOnlySpan<byte> row = pixels.Slice(y * width * 4, width * 4);
            for (int x = 0; x < width && seen.Count < MinDistinctColours; x++)
            {
                seen.Add((uint)(row[x * 4] | (row[x * 4 + 1] << 8) | (row[x * 4 + 2] << 16)));
            }
        }

        bool blank = seen.Count < MinDistinctColours;
        return new ChromeVerdict(
            blank,
            seen.Count,
            blank
                ? $"the menu and toolbar band (rows {top} to {bottom} of {height}) has only {seen.Count} distinct colours; real chrome has at least {MinDistinctColours}"
                : $"the menu and toolbar band (rows {top} to {bottom} of {height}) has at least {MinDistinctColours} distinct colours");
    }

    /// <summary>Loads a PNG and inspects it. <paramref name="scale"/> as in <see cref="Inspect"/>.</summary>
    public static ChromeVerdict InspectFile(string pngPath, double scale)
    {
        (byte[] pixels, int width, int height) = Decode(pngPath);
        return Inspect(pixels, width, height, scale);
    }

    /// <summary>
    /// Inspects the image of an owned window or dialog (Settings, Quick Open, Welcome, Tab Color, the restore notice) below its title
    /// bar (folio-77u, folio-fwz). These windows have no menu bar band, so the test is everything under the title bar: real content
    /// (text, icons, borders) has hundreds of distinct colours, a failed capture one or two. The title bar is left out because the
    /// system draws it and it survives a failed WPF render: its caption text and buttons alone can have
    /// <see cref="MinDistinctColours"/> colours, so a whole-image count let a white capture with only a title bar through
    /// (folio-fwz, 2026-12-16, displays asleep). Same threshold as <see cref="Inspect"/>.
    /// </summary>
    /// <param name="pixels">As in <see cref="Inspect"/>.</param>
    /// <param name="scale">Device pixels per DIP of the window (1.5 at 150 %), or null when it is not known: then the top third of the
    /// image is left out instead, which covers the title bar of any window at least three title bars tall.</param>
    public static ChromeVerdict InspectBelowTitleBar(ReadOnlySpan<byte> pixels, int width, int height, double? scale)
    {
        if (width <= 0 || height <= 0 || pixels.Length < (long)width * height * 4)
        {
            throw new ArgumentException("The pixel buffer does not match the image size.", nameof(pixels));
        }

        if (scale is { } s && !(s > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale must be positive.");
        }

        // Never more than half the image: a small window still has its lower half judged.
        int top = Math.Min(scale is { } known ? (int)Math.Round(BandTopDip * known) : height / 3, height / 2);
        var seen = new HashSet<uint>();
        for (int y = top; y < height && seen.Count < MinDistinctColours; y++)
        {
            ReadOnlySpan<byte> row = pixels.Slice(y * width * 4, width * 4);
            for (int x = 0; x < width && seen.Count < MinDistinctColours; x++)
            {
                seen.Add((uint)(row[x * 4] | (row[x * 4 + 1] << 8) | (row[x * 4 + 2] << 16)));
            }
        }

        bool blank = seen.Count < MinDistinctColours;
        string region = $"the {width}x{height} image below its title bar (rows {top} to {height})";
        return new ChromeVerdict(
            blank,
            seen.Count,
            blank
                ? $"{region} has only {seen.Count} distinct colours; real content has at least {MinDistinctColours}"
                : $"{region} has at least {MinDistinctColours} distinct colours");
    }

    /// <summary>Loads a PNG and inspects it as <see cref="InspectBelowTitleBar"/>.</summary>
    public static ChromeVerdict InspectBelowTitleBarFile(string pngPath, double? scale)
    {
        (byte[] pixels, int width, int height) = Decode(pngPath);
        return InspectBelowTitleBar(pixels, width, height, scale);
    }

    private static (byte[] Pixels, int Width, int Height) Decode(string pngPath)
    {
        var decoder = new PngBitmapDecoder(new Uri(Path.GetFullPath(pngPath)), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        BitmapSource frame = new FormatConvertedBitmap(decoder.Frames[0], PixelFormats.Bgra32, null, 0);
        int width = frame.PixelWidth;
        int height = frame.PixelHeight;
        byte[] pixels = new byte[width * height * 4];
        frame.CopyPixels(pixels, width * 4, 0);
        return (pixels, width, height);
    }
}
