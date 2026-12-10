using System.Windows;
using Folio.App.Wpf.Controls;
using Folio.Core.Session;
using Folio.ViewModels;

namespace Folio.App.Wpf.Services;

/// <summary>What <see cref="TabDropHandler"/> needs from the shell (the window manager; fakes in tests).</summary>
internal interface ITabDropShell
{
    /// <summary>The DPI scale (effective DPI / 96) of the monitor at <paramref name="screenPoint"/> (device pixels).</summary>
    double ScaleAt(Point screenPoint);

    /// <summary>Work areas of all monitors in DIPs, primary first (<see cref="Interop.MonitorInterop.GetWorkAreas"/>).</summary>
    IReadOnlyList<PlacementRect> WorkAreas();

    /// <summary>The normal (restored) size of <paramref name="window"/> in DIPs.</summary>
    Size WindowSize(WindowViewModel window);

    /// <summary>Brings <paramref name="window"/> forward (respecting no-activate mode, ADR 0114).</summary>
    void Activate(WindowViewModel window);

    /// <summary>Moves <paramref name="window"/> to <paramref name="placement"/> (dragging out a window's only tab).</summary>
    void MoveWindow(WindowViewModel window, WindowPlacement placement);
}

/// <summary>
/// Carries out a finished tab drag (ADR 0140) on the view models: reorder within the window, move to another window at
/// the drop index, or tear off into a new window placed so the tab is under the pointer. Everything goes through
/// <see cref="AppViewModel"/> and <see cref="WindowViewModel"/>, so drags behave exactly like the keyboard and menu
/// commands (dirty state, read-only, view mode and view state stay on the tab; the editor is recreated in the target
/// window from Core, ADR 0130; a window left empty closes without a prompt, ADR 0063).
/// </summary>
internal sealed class TabDropHandler(AppViewModel app, ITabDropShell shell)
{
    /// <summary>Applies <paramref name="drop"/>, dragged from <paramref name="source"/>. Returns the window the tab is in afterwards.</summary>
    public WindowViewModel Execute(WindowViewModel source, TabDragCompletedEventArgs drop)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(drop);
        DocumentTabViewModel tab = drop.Tab;
        if (source.IsClosed || !source.Tabs.Contains(tab))
        {
            return source; // The tab closed or moved while the mouse was down (an agent, a second launch).
        }

        TabDragDecision decision = drop.Decision;
        switch (decision.Action)
        {
            case TabDragAction.Reorder:
                source.MoveTab(tab, Math.Clamp(decision.Index, 0, source.Tabs.Count - 1));
                source.ActiveTab = tab;
                return source;

            case TabDragAction.MoveToWindow when decision.Target?.Owner is WindowViewModel target && !target.IsClosed && app.Windows.Contains(target):
                app.MoveTabToWindow(tab, target, decision.Index);
                shell.Activate(target);
                return target;

            case TabDragAction.TearOff:
                WindowPlacement placement = TearOffPlacement(
                    decision.ScreenPoint, shell.ScaleAt(decision.ScreenPoint), drop.GrabOffset, shell.WindowSize(source), shell.WorkAreas());
                if (app.DetachTab(tab, placement) is { } window)
                {
                    shell.Activate(window);
                    return window;
                }

                // The window's only tab: tearing it off would swap one window for an identical one, so the window moves.
                shell.MoveWindow(source, placement);
                return source;

            default:
                return source;
        }
    }

    /// <summary>
    /// Where a torn-off window goes: its top-left is the drop point (converted to DIPs with the scale of the monitor it
    /// is on) minus the grab offset, at the source window's size, then fitted onto a monitor.
    /// </summary>
    public static WindowPlacement TearOffPlacement(Point dropPoint, double scale, Vector grabOffset, Size size, IReadOnlyList<PlacementRect> workAreas)
    {
        double s = scale > 0 && double.IsFinite(scale) ? scale : 1.0;
        var bounds = new PlacementRect((dropPoint.X / s) - grabOffset.X, (dropPoint.Y / s) - grabOffset.Y, size.Width, size.Height);
        return new WindowPlacement(bounds, IsMaximized: false).FitTo(workAreas);
    }
}
