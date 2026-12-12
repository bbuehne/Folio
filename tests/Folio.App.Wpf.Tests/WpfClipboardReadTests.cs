using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Folio.App.Wpf.Services;
using Folio.Core.Clipboard;
using Folio.ViewModels.Shell;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// <see cref="WpfClipboard"/> reads against the REAL clipboard (folio-9om, ADR 0812): text and images round trip, a clipboard
/// held open by another window for less than the budget is waited for, and one held past it fails with
/// <see cref="ClipboardUnavailableException"/> (busy, HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED)) instead of reading as empty.
/// These tests replace the user's clipboard while they run; plain text on it is put back afterwards. They need an interactive
/// desktop session (no visible window).
/// </summary>
public sealed class WpfClipboardReadTests
{
    private static void WithClipboardRestored(Action action) => Sta.Run(() =>
    {
        string? previous = null;
        try
        {
            previous = new WpfClipboard().GetTextAsync().GetAwaiter().GetResult();
        }
        catch (ClipboardUnavailableException)
        {
        }

        try
        {
            action();
        }
        finally
        {
            if (previous is not null)
            {
                Clipboard.SetDataObject(previous, copy: true);
            }
        }
    });

    /// <summary>
    /// Holds the clipboard open from another thread the way another program does: through its own window (a message-only
    /// window), not <c>OpenClipboard(NULL)</c>. Measured on Windows 11 (2026-12-12, folio-9om): a holder that opened with a
    /// NULL owner does NOT stop another <c>OpenClipboard(NULL)</c>, in the same process or another one, so the first version
    /// of these tests held nothing (CI: no exception in 9 ms); a holder with a window makes every other open fail with
    /// ERROR_ACCESS_DENIED, from this process or another, which is what Folio meets when clipboard history holds it.
    /// </summary>
    private sealed class ClipboardHolder : IDisposable
    {
        private readonly ManualResetEventSlim _opened = new();
        private readonly Stopwatch _clock;
        private readonly Thread _thread;
        private Exception? _failure;

        public ClipboardHolder(TimeSpan hold, Stopwatch clock)
        {
            _clock = clock;
            _thread = new Thread(() => Run(hold)) { IsBackground = true, Name = "clipboard holder" };
            _thread.Start();
            if (!_opened.Wait(TimeSpan.FromSeconds(5)) || _failure is not null)
            {
                throw new InvalidOperationException("The test could not open the clipboard to hold it.", _failure);
            }
        }

        /// <summary>When (on the shared clock) the holder began closing the clipboard; nobody else could open it before.</summary>
        public TimeSpan ClosingAt { get; private set; } = TimeSpan.MaxValue;

        private void Run(TimeSpan hold)
        {
            nint window = CreateWindowExW(0, "STATIC", string.Empty, 0, 0, 0, 0, 0, HwndMessage, 0, 0, 0);
            try
            {
                if (window == 0)
                {
                    throw new InvalidOperationException($"CreateWindowEx failed: {Marshal.GetLastPInvokeError()}");
                }

                bool open = false;
                for (int i = 0; i < 100 && !(open = OpenClipboard(window)); i++)
                {
                    Thread.Sleep(10);
                }

                if (!open)
                {
                    throw new InvalidOperationException($"OpenClipboard failed: {Marshal.GetLastPInvokeError()}");
                }

                _opened.Set();
                Thread.Sleep(hold);
                ClosingAt = _clock.Elapsed;
                CloseClipboard();
            }
            catch (Exception e)
            {
                _failure = e;
                _opened.Set();
            }
            finally
            {
                if (window != 0)
                {
                    DestroyWindow(window);
                }
            }
        }

        /// <summary>Waits for the holder to release the clipboard and rethrows its failure.</summary>
        public void Dispose()
        {
            _thread.Join(TimeSpan.FromSeconds(10));
            _opened.Dispose();
            if (_failure is not null)
            {
                throw new InvalidOperationException("The clipboard holder failed.", _failure);
            }
        }
    }

    /// <summary>Precondition: an <c>OpenClipboard(NULL)</c>, as Folio's reader does it, really fails now.</summary>
    private static void AssertClipboardIsHeld()
    {
        if (OpenClipboard(0))
        {
            CloseClipboard();
            Assert.Fail("The clipboard was meant to be held by the test's holder, but this thread could open it.");
        }

        Assert.Equal(5, Marshal.GetLastPInvokeError()); // ERROR_ACCESS_DENIED
    }
    [Fact]
    public void Text_written_is_read_back()
    {
        WithClipboardRestored(() =>
        {
            var clipboard = new WpfClipboard();
            clipboard.SetTextAsync("folio-9om ü ✓").GetAwaiter().GetResult();

            Assert.Equal("folio-9om ü ✓", clipboard.GetTextAsync().GetAwaiter().GetResult());
        });
    }

    [Fact]
    public void A_png_on_the_clipboard_is_read_with_its_own_bytes()
    {
        WithClipboardRestored(() =>
        {
            byte[] png = SolidPng(6, 4);
            var data = new DataObject();
            data.SetData("PNG", new MemoryStream(png), autoConvert: false);
            Clipboard.SetDataObject(data, copy: true);

            ClipboardImage? image = new WpfClipboard().GetImageAsync().GetAwaiter().GetResult();

            Assert.NotNull(image);
            Assert.Equal(".png", image.Extension);
            Assert.Equal(png, image.Bytes); // padding of the global block cut after IEND
        });
    }

    [Fact]
    public void A_bitmap_without_png_is_read_as_a_png_of_the_same_size()
    {
        WithClipboardRestored(() =>
        {
            BitmapSource bitmap = BitmapSource.Create(7, 5, 96, 96, PixelFormats.Bgr32, null, new byte[7 * 5 * 4], 7 * 4);
            Clipboard.SetImage(bitmap); // CF_BITMAP / CF_DIB, no "PNG"

            ClipboardImage? image = new WpfClipboard().GetImageAsync().GetAwaiter().GetResult();

            Assert.NotNull(image);
            var decoder = new PngBitmapDecoder(new MemoryStream(image.Bytes), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Assert.Equal((7, 5), (decoder.Frames[0].PixelWidth, decoder.Frames[0].PixelHeight));
        });
    }

    [Fact]
    public void Text_only_is_no_image_and_an_image_only_is_no_text()
    {
        WithClipboardRestored(() =>
        {
            var clipboard = new WpfClipboard();
            clipboard.SetTextAsync("just text").GetAwaiter().GetResult();
            Assert.Null(clipboard.GetImageAsync().GetAwaiter().GetResult());

            Clipboard.SetImage(BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgr32, null, new byte[16], 8));
            Assert.Null(clipboard.GetTextAsync().GetAwaiter().GetResult());
        });
    }

    [Fact]
    public void A_clipboard_held_briefly_is_waited_for_and_read()
    {
        WithClipboardRestored(() =>
        {
            var clipboard = new WpfClipboard();
            clipboard.SetTextAsync("after the hold").GetAwaiter().GetResult();
            Stopwatch clock = Stopwatch.StartNew();
            string? text;
            TimeSpan readAt;
            ClipboardHolder holder = new(TimeSpan.FromMilliseconds(150), clock);
            using (holder)
            {
                AssertClipboardIsHeld();
                text = clipboard.GetTextAsync().GetAwaiter().GetResult();
                readAt = clock.Elapsed;
            }

            Assert.Equal("after the hold", text);
            // The read can only have succeeded after the holder let go: proof that it waited rather than raced past.
            Assert.True(readAt >= holder.ClosingAt, $"read at {readAt.TotalMilliseconds} ms, the holder closed at {holder.ClosingAt.TotalMilliseconds} ms");
        });
    }

    [Fact]
    public void A_clipboard_held_past_the_budget_is_reported_busy_not_empty()
    {
        WithClipboardRestored(() =>
        {
            var clipboard = new WpfClipboard();
            clipboard.SetTextAsync("held").GetAwaiter().GetResult();
            Stopwatch clock = Stopwatch.StartNew();
            ClipboardUnavailableException text;
            ClipboardUnavailableException image;
            TimeSpan waited;
            TimeSpan failedAt;
            ClipboardHolder holder = new(TimeSpan.FromMilliseconds(2000), clock);
            using (holder)
            {
                AssertClipboardIsHeld();
                var stopwatch = Stopwatch.StartNew();
                text = Assert.Throws<ClipboardUnavailableException>(() => clipboard.GetTextAsync().GetAwaiter().GetResult());
                waited = stopwatch.Elapsed;
                image = Assert.Throws<ClipboardUnavailableException>(() => clipboard.GetImageAsync().GetAwaiter().GetResult());
                failedAt = clock.Elapsed;
            }

            Assert.True(failedAt < holder.ClosingAt, $"both reads should have failed while the clipboard was held (failed at {failedAt.TotalMilliseconds} ms, closed at {holder.ClosingAt.TotalMilliseconds} ms)");
            Assert.True(text.Busy);
            Assert.Equal(ClipboardRetry.AccessDenied, text.HResult);
            Assert.True(text.Attempts > 1);
            Assert.InRange(waited, ClipboardRetryOptions.Default.Budget - TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(1200));
            Assert.True(image.Busy);

            Assert.Equal("held", clipboard.GetTextAsync().GetAwaiter().GetResult());
        });
    }
    private static byte[] SolidPng(int width, int height)
    {
        byte[] pixels = Enumerable.Repeat((byte)0x40, width * height * 4).ToArray();
        BitmapSource bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private const nint HwndMessage = -3;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(nint owner);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(int exStyle, string className, string windowName, int style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint window);
}
