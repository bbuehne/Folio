using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Folio.App.Wpf.Automation;
using Folio.Core.Ipc;

namespace Folio.App.Wpf.Display;

/// <summary>One captured web surface of a tab, placed in device pixels relative to the tab's window.</summary>
internal sealed record ScreenshotPart(BitmapSource Image, int X, int Y);

/// <summary>An encoded screenshot within <see cref="ScreenshotLimits"/>.</summary>
internal sealed record EncodedScreenshot(byte[] Png, int Width, int Height, int CapturedWidth, int CapturedHeight);

/// <summary>
/// The pixels of the MCP <c>screenshot</c> tool (ADR 0715 amendment): the tab's own web surfaces, each captured with WebView2's
/// <c>CapturePreviewAsync</c> (never the screen, never another window), put side by side where they are in the window, then scaled
/// down to <see cref="ScreenshotLimits"/> and encoded as PNG. Window-free and thread-agnostic for frozen input.
/// </summary>
internal static class TabScreenshot
{
    /// <summary>Fill of the gaps between surfaces (the splitter between editor and isolated view): mid grey, readable in both themes.</summary>
    private static readonly Color Gap = Color.FromRgb(0x80, 0x80, 0x80);

    /// <summary>Decodes a WebView2 PNG capture into a frozen bitmap.</summary>
    public static BitmapSource Decode(byte[] png)
    {
        ArgumentNullException.ThrowIfNull(png);
        using var stream = new MemoryStream(png, writable: false);
        BitmapFrame frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        frame.Freeze();
        return frame;
    }

    /// <summary>
    /// One image of <paramref name="parts"/>: the smallest rectangle around them, each painted at its place (a single part is returned
    /// as it is). Gaps are <see cref="Gap"/>.
    /// </summary>
    /// <exception cref="ArgumentException">No parts.</exception>
    public static BitmapSource Compose(IReadOnlyList<ScreenshotPart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (parts.Count == 0)
        {
            throw new ArgumentException("There is nothing to capture.", nameof(parts));
        }

        if (parts.Count == 1)
        {
            return parts[0].Image;
        }

        int left = parts.Min(p => p.X);
        int top = parts.Min(p => p.Y);
        int right = parts.Max(p => p.X + p.Image.PixelWidth);
        int bottom = parts.Max(p => p.Y + p.Image.PixelHeight);
        int width = Math.Max(1, right - left);
        int height = Math.Max(1, bottom - top);
        int stride = width * 4;
        byte[] fill = new byte[stride * height];
        for (int i = 0; i < fill.Length; i += 4)
        {
            fill[i] = Gap.B;
            fill[i + 1] = Gap.G;
            fill[i + 2] = Gap.R;
            fill[i + 3] = 0xFF;
        }

        BitmapSource canvas = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, fill, stride);
        BitmapSource composed = WindowCapture.Compose(canvas, [.. parts.Select(p => new CaptureOverlay(Opaque(p.Image), p.X - left, p.Y - top))]);
        return composed;
    }

    /// <summary>
    /// <paramref name="image"/> as a PNG within <see cref="ScreenshotLimits"/>: scaled down to <see cref="ScreenshotLimits.Fit"/>, then
    /// again while the PNG is above <see cref="ScreenshotLimits.MaxPngBytes"/> (at most <see cref="ScreenshotLimits.MaxShrinkSteps"/>
    /// times). Never scaled up.
    /// </summary>
    /// <exception cref="InvalidOperationException">The PNG stays above the byte cap even at the smallest size tried.</exception>
    public static EncodedScreenshot Encode(BitmapSource image)
    {
        ArgumentNullException.ThrowIfNull(image);
        int capturedWidth = image.PixelWidth;
        int capturedHeight = image.PixelHeight;
        (int width, int height) = ScreenshotLimits.Fit(capturedWidth, capturedHeight);
        for (int step = 0; ; step++)
        {
            BitmapSource sized = Resize(image, width, height);
            byte[] png = EncodePng(sized);
            if (png.Length <= ScreenshotLimits.MaxPngBytes)
            {
                return new EncodedScreenshot(png, sized.PixelWidth, sized.PixelHeight, capturedWidth, capturedHeight);
            }

            if (step >= ScreenshotLimits.MaxShrinkSteps || ScreenshotLimits.Shrink(sized.PixelWidth, sized.PixelHeight, png.Length) is not { } smaller)
            {
                throw new InvalidOperationException(
                    $"The page does not fit the {ScreenshotLimits.MaxPngBytes / 1000} KB screenshot cap even at {sized.PixelWidth}x{sized.PixelHeight} pixels.");
            }

            (width, height) = smaller;
        }
    }

    private static BitmapSource Resize(BitmapSource image, int width, int height)
    {
        if (width == image.PixelWidth && height == image.PixelHeight)
        {
            return image;
        }

        var scaled = new TransformedBitmap(image, new ScaleTransform((double)width / image.PixelWidth, (double)height / image.PixelHeight));
        scaled.Freeze();
        return scaled;
    }

    private static byte[] EncodePng(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(Opaque(image)));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    /// <summary>The image without its alpha channel (a page is opaque; WebView2 captures carry an alpha byte).</summary>
    private static BitmapSource Opaque(BitmapSource image)
    {
        if (image.Format == PixelFormats.Bgr32 || image.Format == PixelFormats.Bgr24)
        {
            return image;
        }

        var converted = new FormatConvertedBitmap(image, PixelFormats.Bgr32, null, 0);
        converted.Freeze();
        return converted;
    }
}
