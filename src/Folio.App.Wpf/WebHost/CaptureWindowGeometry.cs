namespace Folio.App.Wpf.WebHost;

/// <summary>A rectangle in virtual-screen device pixels (left, top, right, bottom exclusive).</summary>
internal readonly record struct ScreenRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;

    public int Height => Bottom - Top;

    public bool Intersects(ScreenRect other) => Left < other.Right && other.Left < Right && Top < other.Bottom && other.Top < Bottom;
}

/// <summary>
/// Where and how the capture surface's window lives (folio-5ct, ADR 0621 second amendment), as plain numbers so they are tested
/// without a window: a top-level popup that is never activated and never listed (tool window, no-activate), shown without
/// activation, and placed entirely off every monitor, left of the virtual screen. WebView2 does not render into a hidden window
/// or a controller with <c>IsVisible</c> false ("the WebView is transparent and is not rendered", CoreWebView2Controller.IsVisible,
/// Microsoft Learn), so the window is shown, but where no monitor can show it.
/// </summary>
internal static class CaptureWindowGeometry
{
    /// <summary><c>WS_POPUP | WS_CLIPCHILDREN</c>: no caption, no border, no system menu; created without <c>WS_VISIBLE</c>.</summary>
    public const int Style = unchecked((int)0x80000000) | 0x02000000;

    /// <summary>
    /// <c>WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT</c>: not in the taskbar or Alt+Tab, never activated (not even
    /// by a click), and mouse input passes through it.
    /// </summary>
    public const int ExStyle = 0x00000080 | 0x08000000 | 0x00000020;

    /// <summary><c>WS_EX_APPWINDOW</c>, which would put the window in the taskbar; never set.</summary>
    public const int AppWindowExStyle = 0x00040000;

    /// <summary><c>WS_VISIBLE</c>.</summary>
    public const int VisibleStyle = 0x10000000;

    /// <summary><c>SW_SHOWNOACTIVATE</c>: shown in its place without activating it or changing the active window.</summary>
    public const int ShowCommand = 4;

    /// <summary><c>SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER</c>: every move and resize keeps activation and z-order.</summary>
    public const uint MoveFlags = 0x0004 | 0x0010 | 0x0200;

    /// <summary>The gap kept between the window and the nearest monitor, device pixels.</summary>
    public const int Gap = 2000;

    /// <summary>The largest side of the window, device pixels (a picture's own cap, <see cref="Folio.Core.Export.BlockPictureLimits.MaxEdge"/>).</summary>
    public const int MaxSide = Folio.Core.Export.BlockPictureLimits.MaxEdge;

    /// <summary>The smallest side, device pixels.</summary>
    public const int MinSide = 64;

    /// <summary>Win32 coordinates must stay within 16 bits.</summary>
    private const int CoordinateLimit = 30000;

    /// <summary>True when <paramref name="style"/> and <paramref name="exStyle"/> describe a window that is never activated and never listed.</summary>
    public static bool IsNeverActivated(int style, int exStyle) =>
        (exStyle & 0x08000000) != 0 && (exStyle & 0x00000080) != 0 && (exStyle & AppWindowExStyle) == 0 && (style & 0x00C00000) == 0;

    /// <summary>The window size in device pixels for a viewport of <paramref name="cssWidth"/> x <paramref name="cssHeight"/> at <paramref name="scale"/>.</summary>
    public static (int Width, int Height) Size(double cssWidth, double cssHeight, double scale)
    {
        double s = double.IsFinite(scale) && scale > 0 ? scale : 1;
        static int Side(double css, double s) => double.IsFinite(css) ? (int)Math.Clamp(Math.Ceiling(css * s), MinSide, MaxSide) : MinSide;
        return (Side(cssWidth, s), Side(cssHeight, s));
    }

    /// <summary>
    /// The window's rectangle for a <paramref name="width"/> x <paramref name="height"/> window: <see cref="Gap"/> left of the
    /// virtual screen <paramref name="virtualScreen"/> (the union of every monitor), at its top. Null when that would leave the
    /// coordinate range (a virtual screen reaching far to the left), or would still touch a monitor of <paramref name="monitors"/>.
    /// </summary>
    public static ScreenRect? Place(ScreenRect virtualScreen, IReadOnlyList<ScreenRect> monitors, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        if (width <= 0 || height <= 0) return null;
        int left = virtualScreen.Left - Gap - width;
        var rect = new ScreenRect(left, virtualScreen.Top, left + width, virtualScreen.Top + height);
        if (rect.Left < -CoordinateLimit || rect.Top < -CoordinateLimit || rect.Bottom > CoordinateLimit) return null;
        return IsOffScreen(rect, monitors) ? rect : null;
    }

    /// <summary>True when <paramref name="rect"/> touches none of <paramref name="monitors"/>.</summary>
    public static bool IsOffScreen(ScreenRect rect, IReadOnlyList<ScreenRect> monitors)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        return monitors.All(m => !m.Intersects(rect));
    }
}
