using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Folio.App.Wpf.Services;
using Folio.Core.Clipboard;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The CF_DIB fallback of <see cref="WpfClipboard.GetImageAsync"/> (folio-9om, ADR 0812) without the clipboard: a DIB block
/// (a .bmp file without its 14-byte file header, which is what CF_DIB holds) comes back as a PNG with the same pixels.
/// Pure: no window, no clipboard.
/// </summary>
public sealed class ClipboardDibToPngTests
{
    /// <summary>A .bmp file for a <paramref name="width"/> x <paramref name="height"/> image in <paramref name="format"/>.</summary>
    private static byte[] BmpOf(int width, int height, PixelFormat format, BitmapPalette? palette = null)
    {
        int stride = ((width * format.BitsPerPixel) + 7) / 8;
        var pixels = new byte[stride * height];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)(i * 37);
        }

        BitmapSource bitmap = BitmapSource.Create(width, height, 96, 96, format, palette, pixels, stride);
        var encoder = new BmpBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static byte[] Pixels(BitmapSource source)
    {
        var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[converted.PixelWidth * converted.PixelHeight * 4];
        converted.CopyPixels(pixels, converted.PixelWidth * 4, 0);
        return pixels;
    }

    private static BitmapSource Decode(BitmapDecoder decoder) => decoder.Frames[0];

    private static void AssertSamePicture(byte[] bmp, byte[] png)
    {
        Assert.True(PngBlock.HasSignature(png));
        BitmapSource expected = Decode(new BmpBitmapDecoder(new MemoryStream(bmp), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad));
        BitmapSource actual = Decode(new PngBitmapDecoder(new MemoryStream(png), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad));
        Assert.Equal((expected.PixelWidth, expected.PixelHeight), (actual.PixelWidth, actual.PixelHeight));
        Assert.Equal(Pixels(expected), Pixels(actual));
    }

    [Fact]
    public void A_24_bit_dib_becomes_a_png_with_the_same_pixels()
    {
        Sta.Run(() =>
        {
            byte[] bmp = BmpOf(5, 3, PixelFormats.Bgr24);

            AssertSamePicture(bmp, WpfClipboard.DibToPng(bmp[14..]));
        });
    }

    [Fact]
    public void A_32_bit_dib_becomes_a_png_with_the_same_pixels()
    {
        Sta.Run(() =>
        {
            byte[] bmp = BmpOf(4, 2, PixelFormats.Bgr32);

            AssertSamePicture(bmp, WpfClipboard.DibToPng(bmp[14..]));
        });
    }

    [Fact]
    public void An_8_bit_palette_dib_becomes_a_png_with_the_same_pixels()
    {
        Sta.Run(() =>
        {
            byte[] bmp = BmpOf(4, 4, PixelFormats.Indexed8, BitmapPalettes.Halftone256);

            AssertSamePicture(bmp, WpfClipboard.DibToPng(bmp[14..]));
        });
    }

    [Fact]
    public void A_block_that_is_not_a_dib_is_refused()
    {
        Sta.Run(() => Assert.Throws<InvalidDataException>(() => WpfClipboard.DibToPng([1, 2, 3, 4, 5])));
    }
}
