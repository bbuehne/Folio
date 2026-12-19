namespace Folio.Core.Export;

/// <summary>One block to cut out of a capture of the page: its rectangle in CSS pixels of the page's viewport.</summary>
/// <param name="X">Left edge.</param>
/// <param name="Y">Top edge.</param>
/// <param name="Width">Width.</param>
/// <param name="Height">Height.</param>
public sealed record BlockPictureBox(double X, double Y, double Width, double Height);

/// <summary>
/// What the shell captures for Copy as Rich Text pictures (folio-u6y.6): the page's viewport size in CSS pixels when the
/// blocks were measured, and each block's box. The shell captures the page once and cuts every box out of it.
/// </summary>
/// <param name="ViewportWidth">The page's <c>innerWidth</c>.</param>
/// <param name="ViewportHeight">The page's <c>innerHeight</c>.</param>
/// <param name="Blocks">The boxes, in the order of the page's <c>blocks</c>.</param>
public sealed record BlockPictureRequest(double ViewportWidth, double ViewportHeight, IReadOnlyList<BlockPictureBox> Blocks);

/// <summary>A rectangle of a capture, in device pixels.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height);

/// <summary>
/// The arithmetic and caps of Copy as Rich Text pictures (folio-u6y.6, ADR 0621 amendment): how a block's CSS-pixel box maps
/// onto the capture's device pixels (whatever the display scale and content zoom, the capture's own size over the viewport's
/// is the scale), and how large one picture and all the pictures of a copy may be. A picture over the caps is scaled down,
/// never up; one that still does not fit is left out and the block keeps its source. Pure; the shell does the pixels.
/// </summary>
public static class BlockPictureLimits
{
    /// <summary>The most blocks one copy captures; later ones keep their source.</summary>
    public const int MaxBlocks = 64;

    /// <summary>Longest side of one picture, in pixels.</summary>
    public const int MaxEdge = 4096;

    /// <summary>Most pixels in one picture (8 megapixels).</summary>
    public const long MaxPixels = 8_000_000;

    /// <summary>Largest PNG of one picture, in bytes.</summary>
    public const int MaxPngBytes = 2_000_000;

    /// <summary>
    /// Most PNG bytes of all pictures of one copy. The clipboard holds each picture twice (base64 in the HTML, about 4/3 of
    /// it; hex in the RTF, twice it), so this keeps the pictures' share of a copy near 20 MB.
    /// </summary>
    public const long MaxTotalPngBytes = 6_000_000;

    /// <summary>How many times a picture over <see cref="MaxPngBytes"/> is scaled down again before it is left out.</summary>
    public const int MaxShrinkSteps = 3;

    /// <summary>The long side below which a picture still over <see cref="MaxPngBytes"/> is not shrunk further.</summary>
    public const int MinEdge = 32;

    /// <summary>How far the horizontal and vertical scales of a capture may differ before it is taken for another size of page.</summary>
    public const double ScaleTolerance = 0.03;

    /// <summary>
    /// Device pixels per CSS pixel of a <paramref name="imageWidth"/> x <paramref name="imageHeight"/> capture of a page whose
    /// viewport is <paramref name="viewportWidth"/> x <paramref name="viewportHeight"/> CSS pixels. Null when the two do not
    /// match (the horizontal and vertical scales differ by more than <see cref="ScaleTolerance"/>, or the scale is outside
    /// 0.25 to 8): the window changed size between the measure and the capture, so no box can be trusted.
    /// </summary>
    public static double? DeviceScale(int imageWidth, int imageHeight, double viewportWidth, double viewportHeight)
    {
        if (imageWidth <= 0 || imageHeight <= 0 || !(viewportWidth >= 1) || !(viewportHeight >= 1)
            || !double.IsFinite(viewportWidth) || !double.IsFinite(viewportHeight))
        {
            return null;
        }

        double sx = imageWidth / viewportWidth;
        double sy = imageHeight / viewportHeight;
        double scale = (sx + sy) / 2;
        if (Math.Abs(sx - sy) > ScaleTolerance * scale || scale < 0.25 || scale > 8)
        {
            return null;
        }

        return sx;
    }

    /// <summary>
    /// The device pixels of <paramref name="box"/> in a capture at <paramref name="scale"/>: edges rounded outwards so nothing
    /// of the block is cut. Null when the box is empty, not finite, or reaches more than one pixel outside the capture (the
    /// block was not wholly in it); a box within one pixel of an edge is clamped to it.
    /// </summary>
    public static PixelRect? Crop(BlockPictureBox box, double scale, int imageWidth, int imageHeight)
    {
        ArgumentNullException.ThrowIfNull(box);
        if (!double.IsFinite(box.X) || !double.IsFinite(box.Y) || !double.IsFinite(box.Width) || !double.IsFinite(box.Height)
            || !double.IsFinite(scale) || scale <= 0 || box.Width <= 0 || box.Height <= 0)
        {
            return null;
        }

        double left = Math.Floor(box.X * scale);
        double top = Math.Floor(box.Y * scale);
        double right = Math.Ceiling((box.X + box.Width) * scale);
        double bottom = Math.Ceiling((box.Y + box.Height) * scale);
        if (left < -1 || top < -1 || right > imageWidth + 1 || bottom > imageHeight + 1)
        {
            return null;
        }

        int x = (int)Math.Max(0, left);
        int y = (int)Math.Max(0, top);
        int width = (int)Math.Min(imageWidth, right) - x;
        int height = (int)Math.Min(imageHeight, bottom) - y;
        return width > 0 && height > 0 ? new PixelRect(x, y, width, height) : null;
    }

    /// <summary>
    /// The size to encode a <paramref name="width"/> x <paramref name="height"/> cut at: the same when within
    /// <see cref="MaxEdge"/> and <see cref="MaxPixels"/>, else scaled down to fit both (aspect ratio kept, each side at least 1).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A side is not positive.</exception>
    public static (int Width, int Height) Fit(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        double scale = 1.0;
        int longSide = Math.Max(width, height);
        if (longSide > MaxEdge)
        {
            scale = (double)MaxEdge / longSide;
        }

        double pixels = (double)width * height * scale * scale;
        if (pixels > MaxPixels)
        {
            scale *= Math.Sqrt(MaxPixels / pixels);
        }

        return scale >= 1.0 ? (width, height) : Scaled(width, height, scale);
    }

    /// <summary>
    /// The next smaller size for a picture of <paramref name="width"/> x <paramref name="height"/> whose PNG was
    /// <paramref name="pngBytes"/> bytes: scaled by the square root of the byte ratio with a 10 % margin. Null when the PNG fits
    /// already, or when the result's long side would be below <see cref="MinEdge"/>.
    /// </summary>
    public static (int Width, int Height)? Shrink(int width, int height, long pngBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (pngBytes <= MaxPngBytes)
        {
            return null;
        }

        double scale = Math.Sqrt((double)MaxPngBytes / pngBytes) * 0.9;
        (int w, int h) = Scaled(width, height, scale);
        return Math.Max(w, h) < MinEdge ? null : (w, h);
    }

    /// <summary>True when <paramref name="bytes"/> start like a PNG (signature and an <c>IHDR</c> chunk).</summary>
    public static bool IsPng(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 24 && bytes[..8].SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) && bytes[12..16].SequenceEqual("IHDR"u8);

    private static (int Width, int Height) Scaled(int width, int height, double scale) =>
        (Math.Max(1, (int)Math.Floor(width * scale)), Math.Max(1, (int)Math.Floor(height * scale)));
}

/// <summary>
/// The picture of one Copy as Rich Text block: a PNG within <see cref="BlockPictureLimits"/>, and the size to paste it at in CSS
/// pixels at 100 % zoom when the picture has its own (folio-5ct: a block drawn on the capture surface; the page gave no size).
/// Null sizes take the page's.
/// </summary>
/// <param name="Png">The PNG bytes.</param>
/// <param name="PasteWidth">The width to paste at, or null.</param>
/// <param name="PasteHeight">The height to paste at, or null.</param>
public sealed record BlockPicture(byte[] Png, long? PasteWidth = null, long? PasteHeight = null);
