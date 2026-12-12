using System.Runtime.InteropServices;
using FlaUI.Core.AutomationElements;

namespace Folio.Snap;

/// <summary>
/// Resizes a Folio window through UI Automation by a size in Folio's DIPs, correct on a scaled monitor (folio-npm, folio-77u).
/// One source for Folio.Snap (<c>resizeWindow</c> step) and the UI tests, which compile this file into Folio.UiTests (a UI test
/// project cannot reference the Snap assembly: it only guarantees it is built).
/// <para>The test process is not DPI aware. When a DPI-unaware client calls TransformPattern.Resize on a PerMonitorV2
/// window on a 150% monitor, the request is clamped to the window's minimum track size read in device pixels but applied
/// as 96-DPI logical pixels: the minimum is scaled twice. Measured on the owner's machine (all monitors 150%): the main
/// window (MinWidth 480 DIP) asked for 300 wide ended 1080 device px (720 DIP) wide from an unaware thread and 720 device
/// px (480 DIP) from a per-monitor aware one; SetWindowPos from either clamps correctly to 720 device px. So the settings
/// window (MinWidth 560 DIP) could not be made narrower than 840 DIP by an unaware Resize, above the 720 DIP narrow
/// breakpoint. A person dragging the border gets the real minimum.</para>
/// <para>This helper makes the call per-monitor DPI aware (thread context only) and passes device pixels for the window's own
/// DPI, so the minimum is clamped once. Bounding rectangles read elsewhere in the tests stay in the process's own 96-DPI
/// space.</para>
/// </summary>
internal static partial class WindowSizing
{
    private const nint PerMonitorAwareV2 = -4; // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2

    /// <summary>Resizes <paramref name="window"/> to <paramref name="width"/> x <paramref name="height"/> DIPs.</summary>
    public static void ResizeInDips(Window window, double width, double height)
    {
        nint hwnd = window.Properties.NativeWindowHandle.Value;
        uint dpi = GetDpiForWindow(hwnd);
        if (dpi == 0)
        {
            throw new InvalidOperationException($"GetDpiForWindow failed for window 0x{hwnd:X}.");
        }

        nint previous = SetThreadDpiAwarenessContext(PerMonitorAwareV2);
        try
        {
            window.Patterns.Transform.Pattern.Resize(ToDevicePixels(width, dpi), ToDevicePixels(height, dpi));
        }
        finally
        {
            if (previous != 0) SetThreadDpiAwarenessContext(previous);
        }
    }

    /// <summary><paramref name="dips"/> DIPs in device pixels at <paramref name="dpi"/> (96 is 100%).</summary>
    internal static double ToDevicePixels(double dips, uint dpi) => Math.Round(dips * dpi / 96.0);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    private static partial nint SetThreadDpiAwarenessContext(nint context);
}
