using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Folio.Core.Ipc;
using static Folio.App.Wpf.Automation.CaptureNativeMethods;

namespace Folio.App.Wpf.Automation;

/// <summary>
/// Popups for automation captures (folio-r16). <c>PrintWindow</c> of a window leaves out the popup windows it owns (a tab's
/// tooltip, a menu, a combo box's list), so <see cref="Overlays"/> renders each visible popup that belongs to the captured
/// window from its own WPF root visual (alpha kept, independent of the display being on) for
/// <see cref="WindowCapture.Compose"/> to blend over the window image, and <see cref="Show"/> opens an element's tooltip the way
/// a hover would, without moving the mouse or taking the focus. UI thread only.
/// </summary>
internal static class AutomationPopups
{
    private static ToolTip? _open;

    /// <summary>
    /// Opens the tooltip of the first element of <paramref name="view"/> whose AutomationId is <paramref name="automationId"/> (and
    /// accessible name <paramref name="name"/> when given), below the element. The content is the element's own ToolTip value, so
    /// what shows is what a hover shows; only the placement differs (a hover places it at the mouse). A previously opened one is closed.
    /// </summary>
    /// <exception cref="AutomationException">No such element, or it has no tooltip.</exception>
    public static void Show(Window view, string automationId, string? name)
    {
        FrameworkElement target = Find(view, automationId, name)
            ?? throw new AutomationException(
                IpcProtocol.ErrorCodes.InvalidRequest,
                $"The window has no element with AutomationId '{automationId}'{(name is null ? string.Empty : $" and name '{name}'")}.");
        object? content = target.ToolTip is ToolTip existing ? existing.Content : target.ToolTip;
        if (content is null || content is string { Length: 0 })
        {
            throw new AutomationException(
                IpcProtocol.ErrorCodes.InvalidRequest, $"The element '{automationId}'{(name is null ? string.Empty : $" ('{name}')")} has no tooltip.");
        }

        Hide();
        _open = new ToolTip { Content = content, PlacementTarget = target, Placement = PlacementMode.Bottom, IsOpen = true };
    }

    /// <summary>Closes the tooltip <see cref="Show"/> opened, if any.</summary>
    public static void Hide()
    {
        if (_open is { } tip)
        {
            tip.IsOpen = false;
            _open = null;
        }
    }

    /// <summary>The visible popups belonging to <paramref name="view"/> as overlays, positioned relative to
    /// <paramref name="frameOnScreen"/> (the screen rectangle of the window capture, in device pixels).</summary>
    public static List<CaptureOverlay> Overlays(Window view, Int32Rect frameOnScreen)
    {
        var overlays = new List<CaptureOverlay>();
        for (nint hwnd = GetTopWindow(0); hwnd != 0; hwnd = GetWindow(hwnd, GwHwndNext))
        {
            // A WPF popup window (tooltip, menu, drop-down list) is a top-level window with no owner whose root is a PopupRoot, whose
            // logical parent is the Popup; the window it belongs to is the one holding the popup's placement target. (Owned WPF windows
            // such as Settings have a Window as root: they are captured as windows of their own, not as popups.)
            if (!IsWindowVisible(hwnd)
                || HwndSource.FromHwnd(hwnd) is not { RootVisual: FrameworkElement { ActualWidth: > 0, ActualHeight: > 0 } root }
                || LogicalTreeHelper.GetParent(root) is not Popup popup
                || PlacementTargetOf(popup) is not { } target
                || Window.GetWindow(target) != view)
            {
                continue;
            }

            if (!GetWindowRect(hwnd, out NativeRect rect))
            {
                continue;
            }

            DpiScale dpi = VisualTreeHelper.GetDpi(root);
            int width = (int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX);
            int height = (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY);
            var bitmap = new RenderTargetBitmap(width, height, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
            bitmap.Render(root);
            bitmap.Freeze();
            overlays.Add(new CaptureOverlay(bitmap, rect.Left - frameOnScreen.X, rect.Top - frameOnScreen.Y));
        }

        return overlays;
    }

    private static UIElement? PlacementTargetOf(Popup popup) =>
        popup.PlacementTarget ?? popup.Child switch
        {
            ToolTip tip => tip.PlacementTarget,
            ContextMenu menu => menu.PlacementTarget,
            _ => null,
        };

    private static FrameworkElement? Find(DependencyObject parent, string automationId, string? name)
    {
        if (parent is FrameworkElement element
            && AutomationProperties.GetAutomationId(element) == automationId
            && (name is null || AutomationProperties.GetName(element) == name))
        {
            return element;
        }

        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            if (Find(VisualTreeHelper.GetChild(parent, i), automationId, name) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
