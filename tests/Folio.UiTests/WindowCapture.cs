using System.Drawing;
using System.Runtime.InteropServices;
using FlaUI.Core.AutomationElements;

namespace Folio.UiTests;

/// <summary>
/// Captures what Folio drew, without depending on Folio being the top window. A screen capture shows whatever is on
/// top; a test process cannot reliably make Folio the foreground window while someone uses the desktop.
/// </summary>
internal static partial class WindowCapture
{
    private const uint PwRenderFullContent = 2;

    // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2. The test process is not DPI aware, so without it GetWindowRect returns
    // coordinates scaled to 96 DPI while PrintWindow draws Folio (PerMonitorV2) at its physical size: at 150 % the
    // bitmap held only the top-left two thirds of the window. UIA bounding rectangles are physical pixels already.
    private static readonly nint PerMonitorAwareV2 = -4;

    /// <summary>
    /// Renders <paramref name="element"/>'s area of <paramref name="window"/> with PrintWindow (PW_RENDERFULLCONTENT),
    /// which draws the window itself even when other windows cover it.
    /// </summary>
    public static Bitmap Capture(Window window, AutomationElement element)
    {
        nint hwnd = window.Properties.NativeWindowHandle.Value;
        nint previous = SetThreadDpiAwarenessContext(PerMonitorAwareV2);
        try
        {
            return CaptureCore(hwnd, element);
        }
        finally
        {
            if (previous != 0) SetThreadDpiAwarenessContext(previous);
        }
    }

    private static Bitmap CaptureCore(nint hwnd, AutomationElement element)
    {
        if (!GetWindowRect(hwnd, out NativeRect windowRect))
        {
            throw new InvalidOperationException("GetWindowRect failed.");
        }

        using var full = new Bitmap(windowRect.Right - windowRect.Left, windowRect.Bottom - windowRect.Top);
        using (Graphics graphics = Graphics.FromImage(full))
        {
            nint hdc = graphics.GetHdc();
            try
            {
                if (!PrintWindow(hwnd, hdc, PwRenderFullContent))
                {
                    throw new InvalidOperationException("PrintWindow failed.");
                }
            }
            finally
            {
                graphics.ReleaseHdc(hdc);
            }
        }

        Rectangle bounds = element.BoundingRectangle;
        var crop = Rectangle.Intersect(
            new Rectangle(bounds.X - windowRect.Left, bounds.Y - windowRect.Top, bounds.Width, bounds.Height),
            new Rectangle(0, 0, full.Width, full.Height));
        return full.Clone(crop, full.PixelFormat);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint hwnd, out NativeRect rect);

    [LibraryImport("user32.dll")]
    private static partial nint SetThreadDpiAwarenessContext(nint context);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PrintWindow(nint hwnd, nint hdc, uint flags);
}
