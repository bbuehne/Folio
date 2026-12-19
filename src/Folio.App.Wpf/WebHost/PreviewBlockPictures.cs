using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Folio.Core.Export;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// Cuts Copy as Rich Text pictures (folio-u6y.6, ADR 0621 amendment) out of one WebView2 capture of the editor page: each
/// block's box, given in CSS pixels of the page's viewport, is scaled by the capture's own size over the viewport's (so the
/// display scale and the content zoom need no knowing), rounded outwards, cut, scaled down to
/// <see cref="BlockPictureLimits.Fit"/>, and encoded as an opaque PNG, scaled down again while it is over
/// <see cref="BlockPictureLimits.MaxPngBytes"/>. A box outside the capture, or one that will not fit the cap, is null. When the
/// capture's size does not match the viewport (the window changed size in between) every box is null. Window-free and
/// thread-agnostic: everything it makes is frozen.
/// </summary>
internal static class PreviewBlockPictures
{
    /// <summary>One PNG per box of <paramref name="request"/>, or null for a box that cannot be cut.</summary>
    /// <exception cref="NotSupportedException">The capture is not an image WPF can decode.</exception>
    public static IReadOnlyList<byte[]?> Cut(byte[] capturePng, BlockPictureRequest request)
    {
        ArgumentNullException.ThrowIfNull(capturePng);
        ArgumentNullException.ThrowIfNull(request);
        BitmapSource capture = Decode(capturePng);
        var result = new byte[]?[request.Blocks.Count];
        if (BlockPictureLimits.DeviceScale(capture.PixelWidth, capture.PixelHeight, request.ViewportWidth, request.ViewportHeight) is not { } scale)
        {
            return result;
        }

        for (int i = 0; i < result.Length; i++)
        {
            if (BlockPictureLimits.Crop(request.Blocks[i], scale, capture.PixelWidth, capture.PixelHeight) is { } rect)
            {
                result[i] = Encode(capture, rect);
            }
        }

        return result;
    }

    /// <summary>
    /// The picture of <paramref name="shot"/> in a capture of the capture surface (folio-5ct): null when the capture does not
    /// match the viewport, does not show the marker of the shot's step at the page's top left (an earlier frame, a surface that
    /// does not draw), or the box is not wholly in it.
    /// </summary>
    /// <exception cref="NotSupportedException">The capture is not an image WPF can decode.</exception>
    public static byte[]? CutShot(byte[] capturePng, CaptureShot shot)
    {
        ArgumentNullException.ThrowIfNull(capturePng);
        ArgumentNullException.ThrowIfNull(shot);
        BitmapSource capture = Decode(capturePng);
        if (BlockPictureLimits.DeviceScale(capture.PixelWidth, capture.PixelHeight, shot.ViewportWidth, shot.ViewportHeight) is not { } scale)
        {
            return null;
        }

        // The middle of the marker square, in device pixels.
        int at = (int)Math.Floor(CaptureMarker.Size / 2 * scale);
        if (at >= capture.PixelWidth || at >= capture.PixelHeight || !MarkerMatches(capture, at, shot.Step))
        {
            return null;
        }

        return BlockPictureLimits.Crop(shot.Box, scale, capture.PixelWidth, capture.PixelHeight) is { } rect ? Encode(capture, rect) : null;
    }

    private static bool MarkerMatches(BitmapSource capture, int at, long step)
    {
        var pixel = new FormatConvertedBitmap(new CroppedBitmap(capture, new Int32Rect(at, at, 1, 1)), PixelFormats.Bgra32, null, 0);
        byte[] bgra = new byte[4];
        pixel.CopyPixels(bgra, 4, 0);
        return CaptureMarker.Matches(bgra[2], bgra[1], bgra[0], step);
    }

    /// <summary>
    /// <paramref name="rect"/> of <paramref name="capture"/> as a PNG within the caps, or null when it stays over
    /// <see cref="BlockPictureLimits.MaxPngBytes"/> at the smallest size tried.
    /// </summary>
    public static byte[]? Encode(BitmapSource capture, PixelRect rect)
    {
        ArgumentNullException.ThrowIfNull(capture);
        var cut = new CroppedBitmap(capture, new Int32Rect(rect.X, rect.Y, rect.Width, rect.Height));
        cut.Freeze();
        (int width, int height) = BlockPictureLimits.Fit(rect.Width, rect.Height);
        for (int step = 0; ; step++)
        {
            byte[] png = EncodePng(Resize(cut, width, height));
            if (png.Length <= BlockPictureLimits.MaxPngBytes)
            {
                return png;
            }

            if (step >= BlockPictureLimits.MaxShrinkSteps || BlockPictureLimits.Shrink(width, height, png.Length) is not { } smaller)
            {
                return null;
            }

            (width, height) = smaller;
        }
    }

    private static BitmapSource Decode(byte[] png)
    {
        using var stream = new MemoryStream(png, writable: false);
        BitmapFrame frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        frame.Freeze();
        return frame;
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
        // A page is opaque; the alpha byte of a WebView2 capture carries nothing but makes the PNG larger.
        BitmapSource opaque = image.Format == PixelFormats.Bgr32 || image.Format == PixelFormats.Bgr24
            ? image
            : new FormatConvertedBitmap(image, PixelFormats.Bgr32, null, 0);
        if (!opaque.IsFrozen)
        {
            opaque.Freeze();
        }

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(opaque));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
