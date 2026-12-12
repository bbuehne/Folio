using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static Folio.App.Wpf.Automation.CaptureNativeMethods;

namespace Folio.App.Wpf.Automation;

/// <summary>A surface image to paint over the window capture, at <see cref="X"/>,<see cref="Y"/> device pixels from
/// the capture's top-left corner.</summary>
internal sealed record CaptureOverlay(BitmapSource Image, int X, int Y);

/// <summary>
/// Captures a Folio window to pixels (ADR 0111): <c>PrintWindow(PW_RENDERFULLCONTENT)</c> of the whole window (works
/// while the window is covered, renders WPF's and WebView2's DirectComposition content), cropped to what is really
/// Folio's: the DWM extended frame bounds (no invisible resize borders) and, on the left, right and bottom, the client
/// area (Windows 11 draws its thin window border itself, and PrintWindow leaves that border pure black).
/// UI thread only; the process is per-monitor-v2 DPI aware, so every rectangle here is in device pixels.
/// </summary>
internal static class WindowCapture
{
    /// <summary>Captures <paramref name="window"/> (title bar included) as a frozen <see cref="PixelFormats.Bgr32"/> bitmap.</summary>
    /// <param name="captureOnScreen">Where the returned image's top-left pixel is on screen, and its size.</param>
    /// <exception cref="Win32Exception">A Win32 call failed.</exception>
    public static BitmapSource CaptureFrame(Window window, out Int32Rect captureOnScreen)
    {
        ArgumentNullException.ThrowIfNull(window);
        nint hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == 0)
        {
            throw new InvalidOperationException("The window has no handle yet.");
        }

        if (!GetWindowRect(hwnd, out NativeRect windowRect))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "GetWindowRect failed.");
        }

        // Without DWM data (should not happen on Windows 10/11) fall back to the full window rectangle.
        NativeRect frame = DwmGetWindowAttribute(hwnd, DwmwaExtendedFrameBounds, out NativeRect bounds, Marshal.SizeOf<NativeRect>()) == 0
            ? bounds
            : windowRect;

        if (!GetClientRect(hwnd, out NativeRect clientLocal))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "GetClientRect failed.");
        }

        var origin = new NativePoint();
        if (!ClientToScreen(hwnd, ref origin))
        {
            throw new Win32Exception("ClientToScreen failed.");
        }

        var client = new NativeRect
        {
            Left = origin.X,
            Top = origin.Y,
            Right = origin.X + clientLocal.Width,
            Bottom = origin.Y + clientLocal.Height,
        };

        Int32Rect crop = VisibleCrop(windowRect, frame, client);
        captureOnScreen = new Int32Rect(windowRect.Left + crop.X, windowRect.Top + crop.Y, crop.Width, crop.Height);

        nint screenDc = GetDC(0);
        if (screenDc == 0)
        {
            throw new Win32Exception("GetDC failed.");
        }

        nint memoryDc = 0;
        nint bitmap = 0;
        try
        {
            memoryDc = CreateCompatibleDC(screenDc);
            bitmap = CreateCompatibleBitmap(screenDc, windowRect.Width, windowRect.Height);
            if (memoryDc == 0 || bitmap == 0)
            {
                throw new Win32Exception("Creating the capture bitmap failed.");
            }

            nint previous = SelectObject(memoryDc, bitmap);
            bool printed = PrintWindow(hwnd, memoryDc, PwRenderFullContent);
            int printError = Marshal.GetLastPInvokeError();
            SelectObject(memoryDc, previous);
            if (!printed)
            {
                throw new Win32Exception(printError, "PrintWindow failed.");
            }

            BitmapSource source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, crop, BitmapSizeOptions.FromEmptyOptions());
            // The DDB's alpha byte is meaningless; Bgr32 drops it so the PNG is opaque.
            var copy = new WriteableBitmap(new FormatConvertedBitmap(source, PixelFormats.Bgr32, null, 0));
            copy.Freeze();
            return copy;
        }
        finally
        {
            if (bitmap != 0)
            {
                DeleteObject(bitmap);
            }

            if (memoryDc != 0)
            {
                DeleteDC(memoryDc);
            }

            ReleaseDC(0, screenDc);
        }
    }

    /// <summary>
    /// The crop of a PrintWindow image (which starts at <paramref name="windowRect"/>'s top-left corner): the top edge of
    /// <paramref name="frame"/> (the title bar is kept), the left, right and bottom edges of <paramref name="client"/>,
    /// each limited to the frame. All three rectangles are in screen device pixels. Degenerate input gives the frame.
    /// </summary>
    internal static Int32Rect VisibleCrop(NativeRect windowRect, NativeRect frame, NativeRect client)
    {
        int left = Math.Max(frame.Left, client.Left);
        int right = Math.Min(frame.Right, client.Right);
        int top = frame.Top;
        int bottom = Math.Min(frame.Bottom, client.Bottom);
        if (right <= left || bottom <= top)
        {
            (left, top, right, bottom) = (frame.Left, frame.Top, frame.Right, frame.Bottom);
        }

        int x0 = Math.Clamp(left - windowRect.Left, 0, windowRect.Width);
        int y0 = Math.Clamp(top - windowRect.Top, 0, windowRect.Height);
        int x1 = Math.Clamp(right - windowRect.Left, x0, windowRect.Width);
        int y1 = Math.Clamp(bottom - windowRect.Top, y0, windowRect.Height);
        if (x1 <= x0 || y1 <= y0)
        {
            return new Int32Rect(0, 0, windowRect.Width, windowRect.Height);
        }

        return new Int32Rect(x0, y0, x1 - x0, y1 - y0);
    }

    /// <summary>Paints <paramref name="overlays"/> over <paramref name="frame"/> pixel for pixel (no scaling), clipped
    /// to the frame. Returns a new frozen Bgr32 bitmap.</summary>
    public static BitmapSource Compose(BitmapSource frame, IReadOnlyList<CaptureOverlay> overlays)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(overlays);
        var target = new WriteableBitmap(frame.Format == PixelFormats.Bgr32 ? frame : new FormatConvertedBitmap(frame, PixelFormats.Bgr32, null, 0));
        foreach (CaptureOverlay overlay in overlays)
        {
            // A premultiplied-alpha overlay (a popup with a soft edge or shadow) is blended over what is there; an opaque one replaces it.
            bool blend = overlay.Image.Format == PixelFormats.Pbgra32;
            BitmapSource image = blend || overlay.Image.Format == PixelFormats.Bgr32
                ? overlay.Image
                : new FormatConvertedBitmap(overlay.Image, PixelFormats.Bgr32, null, 0);
            int x0 = Math.Max(overlay.X, 0);
            int y0 = Math.Max(overlay.Y, 0);
            int x1 = Math.Min(overlay.X + image.PixelWidth, target.PixelWidth);
            int y1 = Math.Min(overlay.Y + image.PixelHeight, target.PixelHeight);
            if (x1 <= x0 || y1 <= y0)
            {
                continue;
            }

            var source = new Int32Rect(x0 - overlay.X, y0 - overlay.Y, x1 - x0, y1 - y0);
            int stride = source.Width * 4;
            byte[] pixels = new byte[stride * source.Height];
            image.CopyPixels(source, pixels, stride, 0);
            if (blend)
            {
                byte[] below = new byte[pixels.Length];
                target.CopyPixels(new Int32Rect(x0, y0, source.Width, source.Height), below, stride, 0);
                BlendOver(pixels, below);
            }

            target.WritePixels(new Int32Rect(x0, y0, source.Width, source.Height), pixels, stride, 0);
        }

        target.Freeze();
        return target;
    }

    /// <summary>Source-over for premultiplied BGRA <paramref name="over"/> on opaque <paramref name="below"/>; the result replaces
    /// <paramref name="over"/> and is opaque.</summary>
    internal static void BlendOver(byte[] over, byte[] below)
    {
        for (int i = 0; i < over.Length; i += 4)
        {
            int inverse = 255 - over[i + 3];
            for (int c = 0; c < 3; c++)
            {
                over[i + c] = (byte)Math.Min(255, over[i + c] + ((below[i + c] * inverse) + 127) / 255);
            }

            over[i + 3] = 255;
        }
    }

    /// <summary>True when both bitmaps have the same size, format and identical pixels.</summary>
    public static bool SamePixels(BitmapSource a, BitmapSource b)
    {
        if (a.PixelWidth != b.PixelWidth || a.PixelHeight != b.PixelHeight || a.Format != b.Format)
        {
            return false;
        }

        return Pixels(a).AsSpan().SequenceEqual(Pixels(b));
    }

    /// <summary>Writes <paramref name="image"/> as a 24-bit PNG (no alpha), via a temp file and a rename.</summary>
    public static void SavePng(BitmapSource image, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0)));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        using (FileStream stream = File.Create(temp))
        {
            encoder.Save(stream);
        }

        File.Move(temp, path, overwrite: true);
    }

    private static byte[] Pixels(BitmapSource image)
    {
        int stride = ((image.PixelWidth * image.Format.BitsPerPixel) + 7) / 8;
        byte[] pixels = new byte[stride * image.PixelHeight];
        image.CopyPixels(pixels, stride, 0);
        return pixels;
    }
}

