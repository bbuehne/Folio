using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Folio.Core.CommandLine;
using Folio.Core.Session;

namespace Folio.Snap;

/// <summary>
/// The render probe of the display check (folio-8gx.14, ADR 0827): a 40 x 40 WPF window of one known colour, shown without
/// activation in the corner of the test monitor's work area (FOLIO_TEST_MONITOR, as Folio's test windows are), captured with
/// <c>PrintWindow(PW_RENDERFULLCONTENT)</c> as Folio.Snap and the UI tests capture Folio, until the colour shows or the time is up.
/// It uses the same path that fails while the displays sleep (a fresh WPF window drawn through DirectX and read back through the
/// compositor), which a GDI window would not: GDI paints through WM_PRINT even with the display off.
/// <para>It never activates or focuses the window (ShowActivated false, not in the taskbar, not topmost), never sends input, and
/// never moves the mouse. It is on screen for about a tenth of a second when the display is on.</para>
/// </summary>
internal static unsafe partial class RenderProbe
{
    private const int Size = 40;
    private const byte Blue = 0x7C;
    private const byte Green = 0xB5;
    private const byte Red = 0x23;
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    /// <summary>Runs the probe on its own STA thread. Never throws: a failure is <see cref="ProbeResult.Failed"/>.</summary>
    public static ProbeReading Run(TimeSpan timeout)
    {
        ProbeReading? reading = null;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                reading = RunOnThisThread(timeout);
            }
            catch (Exception ex)
            {
                // Any failure of the probe itself (WPF, Win32) is reported, never thrown: the decision treats it as "could not run".
                error = ex;
            }
        })
        {
            IsBackground = true,
            Name = "Folio.Snap render probe",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(timeout + TimeSpan.FromSeconds(15)))
        {
            return new ProbeReading(ProbeResult.Failed, "the probe thread did not finish");
        }

        return error is not null
            ? new ProbeReading(ProbeResult.Failed, $"{error.GetType().Name}: {error.Message}")
            : reading ?? new ProbeReading(ProbeResult.Failed, "no result");
    }

    private static ProbeReading RunOnThisThread(TimeSpan timeout)
    {
        var brush = new SolidColorBrush(Color.FromRgb(Red, Green, Blue));
        brush.Freeze();
        var window = new Window
        {
            Title = "Folio display probe",
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            ShowActivated = false,
            Focusable = false,
            Topmost = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Width = Size,
            Height = Size,
            Background = brush,
            Content = new Border { Background = brush },
        };

        bool contentRendered = false;
        window.ContentRendered += (_, _) => contentRendered = true;
        var frame = new DispatcherFrame();
        var stopwatch = Stopwatch.StartNew();
        double best = 0;
        string lastCentre = "no capture";
        ProbeReading? reading = null;
        nint hwnd = 0;
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = Poll };
        timer.Tick += (_, _) =>
        {
            (double share, string centre) = CaptureShare(hwnd);
            lastCentre = centre;
            best = Math.Max(best, share);
            if (share >= DisplayCheck.DrawnShare)
            {
                reading = new ProbeReading(ProbeResult.Rendered, $"{share:P0} of the capture in the probe colour after {stopwatch.ElapsedMilliseconds} ms");
            }
            else if (stopwatch.Elapsed >= timeout)
            {
                reading = new ProbeReading(
                    ProbeResult.NotRendered,
                    $"after {timeout.TotalSeconds:0.#} s at most {best:P0} of the capture was the probe colour (needs {DisplayCheck.DrawnShare:P0}); " +
                    $"WPF ContentRendered {(contentRendered ? "fired" : "never fired")}; the last capture's centre was {lastCentre}");
            }

            if (reading is not null)
            {
                frame.Continue = false;
            }
        };

        try
        {
            // Placed in device coordinates before it is ever shown (folio-gat): GetMonitorInfo and SetWindowPos use the same
            // coordinates for this thread, whatever its DPI awareness, so no DIP conversion can put the probe off screen. Placed
            // again after Show, in case the move to another monitor's DPI resized it.
            hwnd = new WindowInteropHelper(window).EnsureHandle();
            PlaceInCorner(hwnd);
            window.Show();
            PlaceInCorner(hwnd);
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
        finally
        {
            timer.Stop();
            window.Close();
            Dispatcher.CurrentDispatcher.InvokeShutdown();
        }

        return reading!;
    }

    /// <summary>The gap between the probe and the corner of the work area, in device pixels.</summary>
    internal const int CornerMargin = 8;

    /// <summary>
    /// Moves the probe to the bottom-right corner of the test monitor's work area (FOLIO_TEST_MONITOR, else the right-most), in
    /// device coordinates (folio-gat). The old placement passed GetMonitorInfo's pixels to WPF's Left and Top, which are DIPs: on a
    /// 150% monitor the probe landed 1.5 times too far right and down, off every screen, and was never drawn.
    /// </summary>
    private static void PlaceInCorner(nint hwnd)
    {
        if (GetWindowRect(hwnd, out NativeRect rect) == 0)
        {
            return;
        }

        var monitors = new List<PlacementRect>();
        GCHandle handle = GCHandle.Alloc(monitors);
        try
        {
            _ = EnumDisplayMonitors(0, 0, &OnMonitor, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        string choice = Environment.GetEnvironmentVariable(TestMonitor.EnvironmentVariable) ?? TestMonitor.HarnessDefault;
        if (ChooseArea(choice, monitors) is not { } area)
        {
            return;
        }

        (int x, int y) = CornerFor(area, rect.Right - rect.Left, rect.Bottom - rect.Top);
        _ = SetWindowPos(hwnd, 0, x, y, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
    }

    /// <summary>The test monitor's work area named by <paramref name="choice"/>, else the primary monitor's (the one at the origin), else none.</summary>
    internal static PlacementRect? ChooseArea(string? choice, IReadOnlyList<PlacementRect> monitors) =>
        TestMonitor.Choose(choice, monitors)
        ?? monitors.Cast<PlacementRect?>().FirstOrDefault(m => m!.Value.Left <= 0 && m.Value.Top <= 0 && m.Value.Left + m.Value.Width > 0 && m.Value.Top + m.Value.Height > 0);

    /// <summary>
    /// Top-left of a <paramref name="width"/> x <paramref name="height"/> window in the bottom-right corner of <paramref name="area"/>,
    /// <see cref="CornerMargin"/> in. All in one coordinate space (device pixels here); never left of or above the area.
    /// </summary>
    internal static (int X, int Y) CornerFor(PlacementRect area, int width, int height)
    {
        double x = Math.Max(area.Left, area.Left + area.Width - width - CornerMargin);
        double y = Math.Max(area.Top, area.Top + area.Height - height - CornerMargin);
        return ((int)Math.Round(x), (int)Math.Round(y));
    }

    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;

    [LibraryImport("user32.dll")]
    private static partial int SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int cx, int cy, uint flags);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnMonitor(nint monitor, nint dc, nint rect, nint context)
    {
        var info = new MonitorInfo { Size = (uint)sizeof(MonitorInfo) };
        if (GetMonitorInfoW(monitor, &info) != 0)
        {
            var list = (List<PlacementRect>)GCHandle.FromIntPtr(context).Target!;
            NativeRect w = info.Work;
            list.Add(new PlacementRect(w.Left, w.Top, w.Right - w.Left, w.Bottom - w.Top));
        }

        return 1;
    }

    /// <summary>The share of the probe colour in a PrintWindow capture of <paramref name="hwnd"/> (0 when the capture fails) and
    /// the colour at its centre, for the message.</summary>
    private static (double Share, string Centre) CaptureShare(nint hwnd)
    {
        if (hwnd == 0 || GetWindowRect(hwnd, out NativeRect rect) == 0)
        {
            return (0, "no window rectangle");
        }

        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0)
        {
            return (0, $"an empty window rectangle {width}x{height}");
        }

        nint dc = CreateCompatibleDC(0);
        if (dc == 0)
        {
            return (0, "CreateCompatibleDC failed");
        }

        try
        {
            var header = new BitmapInfoHeader
            {
                Size = (uint)sizeof(BitmapInfoHeader),
                Width = width,
                Height = -height, // top-down
                Planes = 1,
                BitCount = 32,
            };
            nint bitmap = CreateDIBSection(dc, &header, 0, out void* bits, 0, 0);
            if (bitmap == 0)
            {
                return (0, "CreateDIBSection failed");
            }

            try
            {
                nint previous = SelectObject(dc, bitmap);
                bool printed = PrintWindow(hwnd, dc, 2 /* PW_RENDERFULLCONTENT */) != 0;
                _ = SelectObject(dc, previous);
                if (!printed)
                {
                    return (0, "PrintWindow failed");
                }

                var pixels = new ReadOnlySpan<byte>(bits, width * height * 4);
                int c = ((height / 2 * width) + (width / 2)) * 4;
                return (
                    DisplayCheck.ColourShare(pixels, width, height, Blue, Green, Red),
                    $"#{pixels[c + 2]:X2}{pixels[c + 1]:X2}{pixels[c]:X2} in a {width}x{height} capture at ({rect.Left}, {rect.Top})");
            }
            finally
            {
                _ = DeleteObject(bitmap);
            }
        }
        finally
        {
            _ = DeleteDC(dc);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public uint Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;
    }

    [LibraryImport("user32.dll")]
    private static partial int EnumDisplayMonitors(nint hdc, nint clip, delegate* unmanaged[Stdcall]<nint, nint, nint, nint, int> callback, nint data);

    [LibraryImport("user32.dll")]
    private static partial int GetMonitorInfoW(nint monitor, MonitorInfo* info);

    [LibraryImport("user32.dll")]
    private static partial int GetWindowRect(nint hwnd, out NativeRect rect);

    [LibraryImport("user32.dll")]
    private static partial int PrintWindow(nint hwnd, nint hdc, uint flags);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleDC(nint hdc);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateDIBSection(nint hdc, BitmapInfoHeader* info, uint usage, out void* bits, nint section, uint offset);

    [LibraryImport("gdi32.dll")]
    private static partial nint SelectObject(nint hdc, nint obj);

    [LibraryImport("gdi32.dll")]
    private static partial int DeleteObject(nint obj);

    [LibraryImport("gdi32.dll")]
    private static partial int DeleteDC(nint hdc);
}
