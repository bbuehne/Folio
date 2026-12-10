using System.Runtime.InteropServices;
using Folio.Core.Session;

namespace Folio.App.Wpf.Interop;

/// <summary>
/// Monitor work areas in device-independent pixels (ADR 0081, 0102). Each monitor's rectangle is divided by that
/// monitor's own scale (effective DPI / 96), which matches how a per-monitor-v2 WPF window reports its position while
/// it is on that monitor. Shell-only.
/// </summary>
internal static unsafe partial class MonitorInterop
{
    private const uint MonitorDefaultToNearest = 2;
    private const uint MonitorInfoPrimary = 1;
    private const int MdtEffectiveDpi = 0;

    /// <summary>The work areas of all monitors, primary first, in DIPs. Empty if Windows reports none.</summary>
    public static IReadOnlyList<PlacementRect> GetWorkAreas()
    {
        var monitors = new List<nint>();
        GCHandle handle = GCHandle.Alloc(monitors);
        try
        {
            EnumDisplayMonitors(0, null, &OnMonitor, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        var primary = new List<PlacementRect>(1);
        var others = new List<PlacementRect>(monitors.Count);
        foreach (nint monitor in monitors)
        {
            if (TryGetWorkArea(monitor, out PlacementRect area, out bool isPrimary))
            {
                (isPrimary ? primary : others).Add(area);
            }
        }

        return [.. primary, .. others];
    }

    /// <summary>The work areas of all monitors in device pixels (virtual-screen coordinates), in enumeration order.</summary>
    public static IReadOnlyList<PlacementRect> GetWorkAreasInDevicePixels()
    {
        var monitors = new List<nint>();
        GCHandle handle = GCHandle.Alloc(monitors);
        try
        {
            EnumDisplayMonitors(0, null, &OnMonitor, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        var areas = new List<PlacementRect>(monitors.Count);
        foreach (nint monitor in monitors)
        {
            var info = new MonitorInfo { Size = (uint)sizeof(MonitorInfo) };
            if (GetMonitorInfoW(monitor, ref info))
            {
                Rect work = info.Work;
                var area = new PlacementRect(work.Left, work.Top, work.Right - work.Left, work.Bottom - work.Top);
                if (area.IsValid)
                {
                    areas.Add(area);
                }
            }
        }

        return areas;
    }

    /// <summary>The work area (DIPs) of the monitor that holds most of <paramref name="hwnd"/>, or null.</summary>
    public static PlacementRect? GetWorkAreaOfWindow(nint hwnd)
    {
        nint monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        return monitor != 0 && TryGetWorkArea(monitor, out PlacementRect area, out _) ? area : null;
    }

    /// <summary>The scale (effective DPI / 96) of the monitor nearest to a screen point in device pixels; 1 if unknown.</summary>
    public static double GetScaleAt(double x, double y)
    {
        nint monitor = MonitorFromPoint(new PointStruct { X = (int)Math.Round(x), Y = (int)Math.Round(y) }, MonitorDefaultToNearest);
        return monitor != 0 && GetDpiForMonitor(monitor, MdtEffectiveDpi, out uint dpiX, out _) == 0 && dpiX > 0 ? dpiX / 96.0 : 1.0;
    }

    private static bool TryGetWorkArea(nint monitor, out PlacementRect area, out bool isPrimary)
    {
        var info = new MonitorInfo { Size = (uint)sizeof(MonitorInfo) };
        if (!GetMonitorInfoW(monitor, ref info))
        {
            area = default;
            isPrimary = false;
            return false;
        }

        double scale = GetDpiForMonitor(monitor, MdtEffectiveDpi, out uint dpiX, out _) == 0 && dpiX > 0 ? dpiX / 96.0 : 1.0;
        Rect work = info.Work;
        area = new PlacementRect(work.Left / scale, work.Top / scale, (work.Right - work.Left) / scale, (work.Bottom - work.Top) / scale);
        isPrimary = (info.Flags & MonitorInfoPrimary) != 0;
        return area.IsValid;
    }

    [UnmanagedCallersOnly]
    private static int OnMonitor(nint monitor, nint hdc, Rect* clip, nint data)
    {
        if (GCHandle.FromIntPtr(data).Target is List<nint> list)
        {
            list.Add(monitor);
        }

        return 1; // continue enumeration
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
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
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumDisplayMonitors(nint hdc, Rect* clip, delegate* unmanaged<nint, nint, Rect*, nint, int> callback, nint data);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromWindow(nint hwnd, uint flags);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromPoint(PointStruct point, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct PointStruct
    {
        public int X;
        public int Y;
    }

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(nint monitor, int dpiType, out uint dpiX, out uint dpiY);
}
