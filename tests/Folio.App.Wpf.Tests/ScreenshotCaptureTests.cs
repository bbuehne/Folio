using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Display;
using Folio.Core.Ipc;
using Folio.ViewModels.Connections;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The shell's side of the MCP <c>screenshot</c> tool (ADR 0715 amendment, folio-2wu), without a window and without capturing the
/// screen: the question bar shows only in the window that asks while a session waits; the tab's surfaces are put together where they
/// are; the image is scaled down to the cap and the PNG kept under the byte cap. Every image here is made in memory.
/// </summary>
public sealed class ScreenshotCaptureTests
{
    private const string Session = "0123456789abcdef0123456789abcdef";

    [Fact]
    public void The_bar_shows_only_in_the_window_that_asks_and_only_while_a_session_waits()
    {
        var consent = new ScreenshotConsent();
        using var prompt = new ScreenshotPermissionPromptViewModel(consent, new InlineDispatcher());

        Assert.False(ScreenshotPermissionBar.ShouldShow(null, isTargetWindow: true));
        Assert.False(ScreenshotPermissionBar.ShouldShow(prompt, isTargetWindow: true)); // nothing waits

        using var gone = new CancellationTokenSource();
        Task<ScreenshotConsentAnswer> asked = consent.RequestAsync(Session, "test", gone.Token);
        Assert.True(ScreenshotPermissionBar.ShouldShow(prompt, isTargetWindow: true));
        Assert.False(ScreenshotPermissionBar.ShouldShow(prompt, isTargetWindow: false)); // another window

        gone.Cancel();
        Assert.False(ScreenshotPermissionBar.ShouldShow(prompt, isTargetWindow: true));
        _ = asked.ContinueWith(_ => { }, TaskScheduler.Default);
    }

    [Fact]
    public void Compose_PutsTheSurfacesWhereTheyAre_WithTheGapBetween()
    {
        Sta.Run(() =>
        {
            BitmapSource editor = Solid(4, 3, Colors.Red);
            BitmapSource html = Solid(3, 3, Colors.Blue);

            BitmapSource composed = TabScreenshot.Compose([new ScreenshotPart(editor, 10, 20), new ScreenshotPart(html, 15, 20)]);

            Assert.Equal((8, 3), (composed.PixelWidth, composed.PixelHeight));
            Assert.Equal(Colors.Red, PixelAt(composed, 0, 0));
            Assert.Equal(Colors.Red, PixelAt(composed, 3, 2));
            Assert.Equal(Color.FromRgb(0x80, 0x80, 0x80), PixelAt(composed, 4, 1)); // the splitter gap
            Assert.Equal(Colors.Blue, PixelAt(composed, 5, 0));
            Assert.Equal(Colors.Blue, PixelAt(composed, 7, 2));
        });
    }

    [Fact]
    public void Compose_ASinglePart_IsThePartItself()
    {
        Sta.Run(() =>
        {
            BitmapSource page = Solid(5, 5, Colors.Green);
            Assert.Same(page, TabScreenshot.Compose([new ScreenshotPart(page, 30, 40)]));
            Assert.Throws<ArgumentException>(() => TabScreenshot.Compose([]));
        });
    }

    [Fact]
    public void Encode_KeepsASmallPage_AsItIs()
    {
        Sta.Run(() =>
        {
            EncodedScreenshot shot = TabScreenshot.Encode(Solid(800, 600, Colors.White));

            Assert.Equal((800, 600, 800, 600), (shot.Width, shot.Height, shot.CapturedWidth, shot.CapturedHeight));
            BitmapSource decoded = TabScreenshot.Decode(shot.Png);
            Assert.Equal((800, 600), (decoded.PixelWidth, decoded.PixelHeight));
            Assert.Equal(Colors.White, PixelAt(new FormatConvertedBitmap(decoded, PixelFormats.Bgr32, null, 0), 400, 300));
        });
    }

    [Fact]
    public void Encode_ScalesALargePage_DownToTheCap()
    {
        Sta.Run(() =>
        {
            EncodedScreenshot shot = TabScreenshot.Encode(Solid(3136, 800, Colors.White));

            Assert.Equal((3136, 800), (shot.CapturedWidth, shot.CapturedHeight));
            Assert.Equal(ScreenshotLimits.Fit(3136, 800), (shot.Width, shot.Height));
            Assert.True(shot.Png.Length <= ScreenshotLimits.MaxPngBytes);
            BitmapSource decoded = TabScreenshot.Decode(shot.Png);
            Assert.Equal((shot.Width, shot.Height), (decoded.PixelWidth, decoded.PixelHeight));
        });
    }

    [Fact]
    public void Encode_ShrinksAPageWhosePngIsTooLarge_UntilItFits()
    {
        Sta.Run(() =>
        {
            // Noise does not compress: at the fitted size its PNG is far above the byte cap.
            (int width, int height) = ScreenshotLimits.Fit(1568, 700);
            EncodedScreenshot shot = TabScreenshot.Encode(Noise(1568, 700));

            Assert.True(shot.Png.Length <= ScreenshotLimits.MaxPngBytes, $"{shot.Png.Length} bytes");
            Assert.True(shot.Width < width && shot.Height < height);
            Assert.True(Math.Max(shot.Width, shot.Height) >= ScreenshotLimits.MinEdge);
            Assert.Equal((1568, 700), (shot.CapturedWidth, shot.CapturedHeight));
        });
    }

    private static BitmapSource Solid(int width, int height, Color color)
    {
        byte[] pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = color.B;
            pixels[i + 1] = color.G;
            pixels[i + 2] = color.R;
        }

        BitmapSource bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static BitmapSource Noise(int width, int height)
    {
        var random = new Random(42);
        byte[] pixels = new byte[width * height * 4];
        random.NextBytes(pixels);
        BitmapSource bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static Color PixelAt(BitmapSource image, int x, int y)
    {
        byte[] pixel = new byte[4];
        image.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return Color.FromRgb(pixel[2], pixel[1], pixel[0]);
    }
}
