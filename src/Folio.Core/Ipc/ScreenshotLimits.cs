namespace Folio.Core.Ipc;

/// <summary>
/// The size cap of the MCP <c>screenshot</c> tool (ADR 0715 amendment): what leaves the machine is at most
/// <see cref="MaxEdge"/> pixels on its long side, at most <see cref="MaxPixels"/> pixels in all, and a PNG of at most
/// <see cref="MaxPngBytes"/> bytes (which, base64-encoded, fits one pipe frame of <see cref="IpcProtocol.MaxMessageBytes"/>).
/// A larger capture is scaled down, keeping its aspect ratio; it is never scaled up. Pure arithmetic; the shell does the pixels.
/// </summary>
public static class ScreenshotLimits
{
    /// <summary>Longest side of the image sent, in pixels.</summary>
    public const int MaxEdge = 1568;

    /// <summary>Most pixels in the image sent (about 1.15 megapixels).</summary>
    public const long MaxPixels = 1_150_000;

    /// <summary>Largest PNG sent, in bytes. Base64 makes it about 933 KB, inside the 1 MiB pipe frame with the tab description.</summary>
    public const int MaxPngBytes = 700_000;

    /// <summary>The long side below which a PNG that is still too large is not shrunk further (the capture fails instead).</summary>
    public const int MinEdge = 320;

    /// <summary>How many times a PNG over <see cref="MaxPngBytes"/> is scaled down again before the capture fails.</summary>
    public const int MaxShrinkSteps = 4;

    /// <summary>
    /// The size to send a <paramref name="width"/> x <paramref name="height"/> capture at: the same when it is within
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
    /// The next smaller size for an image of <paramref name="width"/> x <paramref name="height"/> whose PNG was
    /// <paramref name="pngBytes"/> bytes, more than <see cref="MaxPngBytes"/>: scaled by the square root of the byte ratio with a
    /// 10 % margin (PNG size grows roughly with the pixel count). Null when the PNG fits already, or when the result's long side
    /// would be below <see cref="MinEdge"/> (an image that small would not show the page usefully: the capture fails instead).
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

    private static (int Width, int Height) Scaled(int width, int height, double scale) =>
        (Math.Max(1, (int)Math.Floor(width * scale)), Math.Max(1, (int)Math.Floor(height * scale)));
}
