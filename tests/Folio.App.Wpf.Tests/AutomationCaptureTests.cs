using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Folio.App.Wpf.Automation;
using Folio.App.Wpf.Tests.Infrastructure;
using Xunit;
using static Folio.App.Wpf.Automation.CaptureNativeMethods;

namespace Folio.App.Wpf.Tests;

/// <summary>The pure parts of the automation capture (ADR 0111) and the surface registry (ADR 0112).</summary>
public sealed class AutomationCaptureTests
{
    private static NativeRect Rect(int left, int top, int right, int bottom) => new() { Left = left, Top = top, Right = right, Bottom = bottom };

    [Fact]
    public void VisibleCrop_DropsInvisibleResizeBordersAndTheBlackDwmBorder_KeepsTheTitleBar()
    {
        // Measured at 150 %: the window rectangle has 11 px invisible borders left/right/bottom, the client area a
        // further 2 px border below the title bar (45 px).
        NativeRect window = Rect(100, 50, 1100, 850);
        NativeRect frame = Rect(111, 50, 1089, 839);
        NativeRect client = Rect(113, 95, 1087, 837);

        Int32Rect crop = WindowCapture.VisibleCrop(window, frame, client);

        Assert.Equal(new Int32Rect(13, 0, 974, 787), crop);
    }

    [Fact]
    public void VisibleCrop_DegenerateClient_FallsBackToTheFrame()
    {
        NativeRect window = Rect(0, 0, 100, 100);
        NativeRect frame = Rect(5, 0, 95, 95);

        Assert.Equal(new Int32Rect(5, 0, 90, 95), WindowCapture.VisibleCrop(window, frame, Rect(0, 0, 0, 0)));
    }

    [Fact]
    public void VisibleCrop_IsClampedToTheImage()
    {
        NativeRect window = Rect(0, 0, 100, 100);

        Assert.Equal(new Int32Rect(0, 0, 100, 100), WindowCapture.VisibleCrop(window, Rect(-10, -10, 200, 200), Rect(-10, -10, 200, 200)));
    }

    [Fact]
    public void Compose_PaintsOverlaysPixelExactAndClipsThem()
    {
        Sta.Run(() =>
        {
            BitmapSource frame = Solid(10, 8, Colors.White);
            BitmapSource red = Solid(4, 3, Colors.Red);
            BitmapSource blue = Solid(4, 4, Colors.Blue);

            BitmapSource composed = WindowCapture.Compose(frame, [new CaptureOverlay(red, 2, 1), new CaptureOverlay(blue, 8, 6)]);

            Assert.Equal((10, 8), (composed.PixelWidth, composed.PixelHeight));
            Assert.Equal(Colors.White, PixelAt(composed, 1, 1));
            Assert.Equal(Colors.Red, PixelAt(composed, 2, 1));
            Assert.Equal(Colors.Red, PixelAt(composed, 5, 3));
            Assert.Equal(Colors.White, PixelAt(composed, 6, 3));
            Assert.Equal(Colors.White, PixelAt(composed, 5, 4));
            Assert.Equal(Colors.Blue, PixelAt(composed, 9, 7)); // clipped at the right/bottom edge
            Assert.Equal(Colors.White, PixelAt(frame, 2, 1)); // the frame itself is untouched
        });
    }

    [Fact]
    public void Compose_BlendsAPremultipliedAlphaOverlayOverTheFrame()
    {
        Sta.Run(() =>
        {
            BitmapSource frame = Solid(4, 1, Colors.White);
            // Premultiplied BGRA: pixel 0 opaque blue, pixel 1 half-transparent black (alpha 128), pixel 2 fully transparent.
            byte[] pixels = [255, 0, 0, 255, 0, 0, 0, 128, 0, 0, 0, 0];
            BitmapSource overlay = BitmapSource.Create(3, 1, 96, 96, PixelFormats.Pbgra32, null, pixels, 12);

            BitmapSource composed = WindowCapture.Compose(frame, [new CaptureOverlay(overlay, 0, 0)]);

            Assert.Equal(Colors.Blue, PixelAt(composed, 0, 0));
            Color half = PixelAt(composed, 1, 0);
            Assert.InRange(half.R, 126, 128); // white under 50 % black
            Assert.Equal(Colors.White, PixelAt(composed, 2, 0)); // transparent: the frame shows through
            Assert.Equal(Colors.White, PixelAt(composed, 3, 0)); // outside the overlay
        });
    }

    [Fact]
    public void SamePixels_ComparesSizeAndContent()
    {
        Sta.Run(() =>
        {
            Assert.True(WindowCapture.SamePixels(Solid(3, 3, Colors.Gray), Solid(3, 3, Colors.Gray)));
            Assert.False(WindowCapture.SamePixels(Solid(3, 3, Colors.Gray), Solid(3, 3, Colors.Black)));
            Assert.False(WindowCapture.SamePixels(Solid(3, 3, Colors.Gray), Solid(3, 4, Colors.Gray)));
        });
    }

    [Fact]
    public void Surfaces_AreListedPerWindowWhileVisibleAndRegistered()
    {
        Sta.Run(() =>
        {
            // Shown (IsVisible needs it) but never activated and off-screen, so it takes no input focus (ADR 0072).
            var window = TestWindows.MakeNonActivating(new Window { Width = 100, Height = 100 });
            var other = new Window();
            var element = new Border();
            window.Content = element;
            window.Show();
            try
            {
                var surface = new FakeSurface(element);
                IDisposable registration = AutomationSurfaces.Register(window, surface);

                Assert.Same(surface, Assert.Single(AutomationSurfaces.VisibleIn(window)));
                Assert.Empty(AutomationSurfaces.VisibleIn(other));

                element.Visibility = Visibility.Collapsed;
                Assert.Empty(AutomationSurfaces.VisibleIn(window));
                element.Visibility = Visibility.Visible;

                registration.Dispose();
                registration.Dispose();
                Assert.Empty(AutomationSurfaces.VisibleIn(window));
            }
            finally
            {
                window.Close();
            }
        });
    }

    private static BitmapSource Solid(int width, int height, Color color)
    {
        var bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgr32, null);
        byte[] pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = color.B;
            pixels[i + 1] = color.G;
            pixels[i + 2] = color.R;
        }

        bitmap.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * 4, 0);
        bitmap.Freeze();
        return bitmap;
    }

    private static Color PixelAt(BitmapSource image, int x, int y)
    {
        byte[] pixel = new byte[4];
        image.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return Color.FromRgb(pixel[2], pixel[1], pixel[0]);
    }

    private sealed class FakeSurface(FrameworkElement element) : IAutomationSurface
    {
        public FrameworkElement Element => element;

        public Task WaitForRenderCompleteAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<BitmapSource?> CaptureAsync(CancellationToken cancellationToken) => Task.FromResult<BitmapSource?>(null);
    }
}
