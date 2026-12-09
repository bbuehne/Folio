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

    /// <summary>Reads the window's current placement into the view model. A minimized window keeps its last placement.</summary>
    internal static void Capture(Window view, WindowViewModel window)
    {
        if (window.IsClosed || view.WindowState == WindowState.Minimized || !view.IsLoaded)
        {
            return;
        }

        bool maximized = view.WindowState == WindowState.Maximized;
        Rect bounds = maximized ? view.RestoreBounds : new Rect(view.Left, view.Top, view.ActualWidth, view.ActualHeight);
        var rect = new PlacementRect(bounds.Left, bounds.Top, bounds.Width, bounds.Height);
        if (!rect.IsValid)
        {
            return;
        }

        nint hwnd = new WindowInteropHelper(view).Handle;
        PlacementRect? workArea = hwnd == 0 ? null : MonitorInterop.GetWorkAreaOfWindow(hwnd);
        var placement = new WindowPlacement(rect, maximized, workArea);
        if (placement != window.Placement)
        {
            window.Placement = placement;
        }
    }
}
