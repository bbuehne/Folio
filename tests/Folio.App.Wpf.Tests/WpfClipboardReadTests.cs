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
/// held open by another thread for less than the budget is waited for, and one held past it fails with
/// <see cref="ClipboardUnavailableException"/> (busy, HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED)) instead of reading as empty.
/// These tests replace the user's clipboard while they run; plain text on it is put back afterwards. They need an interactive
/// desktop session; run them by hand (not run by the agent that wrote them).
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

    /// <summary>Opens the clipboard on another thread, keeps it open for <paramref name="hold"/>, then closes it.</summary>
    private static (Task Released, ManualResetEventSlim Opened) HoldClipboard(TimeSpan hold)
    {
        var opened = new ManualResetEventSlim();
        Task released = Task.Factory.StartNew(() =>
        {
            for (int i = 0; !OpenClipboard(0); i++)
            {
                if (i == 100)
                {
                    throw new InvalidOperationException("The test could not open the clipboard to hold it.");
                }

                Thread.Sleep(10);
            }

            try
            {
                opened.Set();
                Thread.Sleep(hold);
            }
            finally
            {
                CloseClipboard();
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        return (released, opened);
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
            (Task released, ManualResetEventSlim opened) = HoldClipboard(TimeSpan.FromMilliseconds(120));
            Assert.True(opened.Wait(TimeSpan.FromSeconds(5)));

            Assert.Equal("after the hold", clipboard.GetTextAsync().GetAwaiter().GetResult());
            released.GetAwaiter().GetResult();
        });
    }

    [Fact]
    public void A_clipboard_held_past_the_budget_is_reported_busy_not_empty()
    {
        WithClipboardRestored(() =>
        {
            var clipboard = new WpfClipboard();
            clipboard.SetTextAsync("held").GetAwaiter().GetResult();
            (Task released, ManualResetEventSlim opened) = HoldClipboard(TimeSpan.FromMilliseconds(1500));
            Assert.True(opened.Wait(TimeSpan.FromSeconds(5)));

            var stopwatch = Stopwatch.StartNew();
            ClipboardUnavailableException text = Assert.Throws<ClipboardUnavailableException>(() => clipboard.GetTextAsync().GetAwaiter().GetResult());
            TimeSpan waited = stopwatch.Elapsed;
            ClipboardUnavailableException image = Assert.Throws<ClipboardUnavailableException>(() => clipboard.GetImageAsync().GetAwaiter().GetResult());

            Assert.True(text.Busy);
            Assert.Equal(ClipboardRetry.AccessDenied, text.HResult);
            Assert.True(text.Attempts > 1);
            Assert.InRange(waited, ClipboardRetryOptions.Default.Budget - TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(1200));
            Assert.True(image.Busy);
            released.GetAwaiter().GetResult();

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

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(IntPtr owner);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();
}
