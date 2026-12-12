using System.Windows;
using System.Windows.Interop;
using Folio.App.Wpf.Interop;
using Folio.Core.Session;
using Folio.ViewModels;

namespace Folio.App.Wpf.Services;

/// <summary>
/// Mirrors a window's position into <see cref="WindowViewModel.Placement"/> for session restore (ADR 0081, 0102):
/// applies a restored placement before the window is first shown, then records the normal bounds, maximized state and
/// the monitor's work area (all DIPs) whenever the window moves, resizes or changes state.
/// </summary>
internal static class WindowPlacementTracker
{
    /// <summary>Call before <see cref="Window.Show"/>: positions the window from <see cref="WindowViewModel.Placement"/> and starts tracking.</summary>
    public static void Attach(Window view, WindowViewModel window)
    {
        if (window.Placement is { Bounds.IsValid: true } placement)
        {
            Apply(view, placement);
        }

        void Record(object? sender, EventArgs e) => Capture(view, window);
        view.LocationChanged += Record;
        view.SizeChanged += Record;
        view.StateChanged += Record;
        view.ContentRendered += Record;
        view.Closed += (_, _) =>
        {
            view.LocationChanged -= Record;
            view.SizeChanged -= Record;
            view.StateChanged -= Record;
            view.ContentRendered -= Record;
        };
    }

    /// <summary>Positions <paramref name="view"/> from <paramref name="placement"/> (already fitted to the monitors) before it is first shown.</summary>
    internal static void Apply(Window view, WindowPlacement placement)
    {
        view.WindowStartupLocation = WindowStartupLocation.Manual;
        view.Left = placement.Bounds.Left;
        view.Top = placement.Bounds.Top;
        view.Width = placement.Bounds.Width;
        view.Height = placement.Bounds.Height;
        if (placement.IsMaximized)
        {
            view.WindowState = WindowState.Maximized; // maximizes on the monitor that holds the normal bounds
        }
    }

    /// <summary>Reads the window's current placement into the view model. A minimized window keeps its last placement.</summary>
    internal static void Capture(Window view, WindowViewModel window)
    {
        if (window.IsClosed || Read(view) is not { } placement)
        {
            return;
        }

        if (placement != window.Placement)
        {
            window.Placement = placement;
        }
    }

    /// <summary>
    /// The window's current placement (normal bounds, maximized state, its monitor's work area, all DIPs), or null when it
    /// is minimized, not loaded or has no valid size.
    /// </summary>
    internal static WindowPlacement? Read(Window view)
    {
        if (view.WindowState == WindowState.Minimized || !view.IsLoaded)
        {
            return null;
        }

        bool maximized = view.WindowState == WindowState.Maximized;
        Rect bounds = maximized ? view.RestoreBounds : new Rect(view.Left, view.Top, view.ActualWidth, view.ActualHeight);
        var rect = new PlacementRect(bounds.Left, bounds.Top, bounds.Width, bounds.Height);
        if (!rect.IsValid)
        {
            return null;
        }

        nint hwnd = new WindowInteropHelper(view).Handle;
        PlacementRect? workArea = hwnd == 0 ? null : MonitorInterop.GetWorkAreaOfWindow(hwnd);
        return new WindowPlacement(rect, maximized, workArea);
    }
}
