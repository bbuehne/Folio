using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Folio.App.Wpf.WebHost;
using Folio.Core.Export;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Copy as Rich Text pictures (folio-u6y.6, ADR 0621 amendment), the shell's pixels without WebView2: a fake capture (a PNG
/// made here) is cut into the boxes the page reported in CSS pixels, scaled by the capture's size over the viewport's (a
/// 200 % display here), each cut is an opaque PNG of exactly the block's pixels, and the caps scale a large cut down. No window,
/// no capture, no clipboard.
/// </summary>
public sealed class PreviewBlockPicturesTests
{
    private static readonly Color Page = Colors.White;
    private static readonly Color Block = Color.FromRgb(0xC0, 0x20, 0x30);

    /// <summary>A <paramref name="width"/> x <paramref name="height"/> capture, white with a block-coloured rectangle, as a PNG with alpha (as WebView2 gives).</summary>
    private static byte[] Capture(int width, int height, (int X, int Y, int Width, int Height) block)
    {
        int stride = width * 4;
        byte[] pixels = new byte[stride * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                bool inside = x >= block.X && x < block.X + block.Width && y >= block.Y && y < block.Y + block.Height;
                Color c = inside ? Block : Page;
                int at = (y * stride) + (x * 4);
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = (c.B, c.G, c.R, 0xFF);
            }
        }

        return Png(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride));
    }

    private static byte[] Png(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static BitmapSource Decode(byte[] png) =>
        new PngBitmapDecoder(new MemoryStream(png), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];

    private static HashSet<Color> Colours(BitmapSource image)
    {
        var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        byte[] pixels = new byte[converted.PixelWidth * converted.PixelHeight * 4];
        converted.CopyPixels(pixels, converted.PixelWidth * 4, 0);
        var colours = new HashSet<Color>();
        for (int i = 0; i < pixels.Length; i += 4)
        {
            colours.Add(Color.FromArgb(pixels[i + 3], pixels[i + 2], pixels[i + 1], pixels[i]));
        }

        return colours;
    }

    /// <summary>A capture of the capture surface: <see cref="Capture"/> with the marker square of <paramref name="step"/> at the top left.</summary>
    private static byte[] SurfaceCapture(int width, int height, (int X, int Y, int Width, int Height) block, long step, int markerPixels)
    {
        BitmapSource page = Decode(Capture(width, height, block));
        var converted = new FormatConvertedBitmap(page, PixelFormats.Bgra32, null, 0);
        int stride = width * 4;
        byte[] pixels = new byte[stride * height];
        converted.CopyPixels(pixels, stride, 0);
        (byte r, byte g, byte b) = CaptureMarker.ColorOf(step);
        for (int y = 0; y < markerPixels; y++)
        {
            for (int x = 0; x < markerPixels; x++)
            {
                int at = (y * stride) + (x * 4);
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = (b, g, r, 0xFF);
            }
        }

        return Png(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride));
    }

    [Fact]
    public void A_surface_capture_showing_the_step_marker_is_cut_and_any_other_frame_gives_nothing()
    {
        Sta.Run(() =>
        {
            // folio-5ct: a 100 x 50 CSS-pixel surface captured at 150 %; the marker is 8 CSS pixels, so 12 device pixels.
            byte[] capture = SurfaceCapture(150, 75, (30, 21, 45, 24), step: 6, markerPixels: 12);
            var shot = new CaptureShot(new BlockPictureBox(20, 14, 30, 16), 100, 50, Step: 6);

            byte[]? picture = PreviewBlockPictures.CutShot(capture, shot);

            Assert.NotNull(picture);
            BitmapSource cut = Decode(picture);
            Assert.Equal((45, 24), (cut.PixelWidth, cut.PixelHeight));
            Assert.Equal([Block], Colours(cut).Select(c => Color.FromRgb(c.R, c.G, c.B)).Distinct());

            // An earlier frame (the marker of the step before), a blank surface, and a capture of another size: no picture.
            Assert.Null(PreviewBlockPictures.CutShot(capture, shot with { Step = 7 }));
            Assert.Null(PreviewBlockPictures.CutShot(Capture(150, 75, (30, 21, 45, 24)), shot));
            Assert.Null(PreviewBlockPictures.CutShot(capture, shot with { ViewportWidth = 140 }));
            // A box not wholly in the capture.
            Assert.Null(PreviewBlockPictures.CutShot(capture, shot with { Box = new BlockPictureBox(90, 14, 30, 16) }));
        });
    }

    [Fact]
    public void Each_box_is_cut_at_the_capture_scale_as_an_opaque_png_of_just_the_block()
    {
        Sta.Run(() =>
        {
            // A 100 x 50 CSS-pixel viewport captured at 200 %: the block at CSS (15, 10) 30 x 15 is device (30, 20) 60 x 30.
            byte[] capture = Capture(200, 100, (30, 20, 60, 30));
            var request = new BlockPictureRequest(100, 50, [new BlockPictureBox(15, 10, 30, 15), new BlockPictureBox(80, 40, 30, 15)]);

            IReadOnlyList<byte[]?> pictures = PreviewBlockPictures.Cut(capture, request);

            Assert.Equal(2, pictures.Count);
            BitmapSource cut = Decode(pictures[0]!);
            Assert.True(BlockPictureLimits.IsPng(pictures[0]));
            Assert.Equal((60, 30), (cut.PixelWidth, cut.PixelHeight));
            Assert.True(cut.Format == PixelFormats.Bgr32 || cut.Format == PixelFormats.Bgr24, $"not opaque: {cut.Format}");
            Assert.Equal(Block, Assert.Single(Colours(cut)));
            Assert.Null(pictures[1]); // reaches past the capture's right and bottom edges
        });
    }

    [Fact]
    public void A_capture_of_another_size_than_the_viewport_gives_no_pictures()
    {
        Sta.Run(() =>
        {
            // The window grew taller between the page's measure and the capture: no box can be trusted.
            byte[] capture = Capture(200, 160, (30, 20, 60, 30));
            IReadOnlyList<byte[]?> pictures = PreviewBlockPictures.Cut(capture, new BlockPictureRequest(100, 50, [new BlockPictureBox(15, 10, 30, 15)]));

            Assert.Null(Assert.Single(pictures));
        });
    }

    [Fact]
    public void A_cut_over_the_edge_cap_is_scaled_down_keeping_its_shape()
    {
        Sta.Run(() =>
        {
            int width = BlockPictureLimits.MaxEdge + 904; // 5000
            byte[] capture = Capture(width, 20, (0, 0, width, 20));
            IReadOnlyList<byte[]?> pictures = PreviewBlockPictures.Cut(capture, new BlockPictureRequest(width, 20, [new BlockPictureBox(0, 0, width, 20)]));

            BitmapSource cut = Decode(Assert.Single(pictures)!);
            Assert.Equal(BlockPictureLimits.MaxEdge, cut.PixelWidth);
            Assert.Equal(16, cut.PixelHeight); // 20 * 4096 / 5000, rounded down
        });
    }

    [Fact]
    public void A_cut_whose_png_is_over_the_byte_cap_is_scaled_down_until_it_fits()
    {
        Sta.Run(() =>
        {
            // Noise does not compress: 1600 x 1600 opaque noise is about 7.7 MB as PNG.
            const int Side = 1600;
            byte[] pixels = new byte[Side * Side * 4];
            new Random(42).NextBytes(pixels);
            for (int i = 3; i < pixels.Length; i += 4)
            {
                pixels[i] = 0xFF;
            }

            BitmapSource noise = BitmapSource.Create(Side, Side, 96, 96, PixelFormats.Bgra32, null, pixels, Side * 4);
            noise.Freeze();

            byte[]? png = PreviewBlockPictures.Encode(noise, new PixelRect(0, 0, Side, Side));

            Assert.NotNull(png);
            Assert.True(png.Length <= BlockPictureLimits.MaxPngBytes, $"{png.Length} bytes");
            BitmapSource cut = Decode(png);
            Assert.True(cut.PixelWidth < Side);
            Assert.Equal(cut.PixelWidth, cut.PixelHeight);
        });
    }
}
