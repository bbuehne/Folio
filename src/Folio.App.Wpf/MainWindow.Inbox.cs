using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Folio.ViewModels.Focus;
using Folio.ViewModels.Notifications;

namespace Folio.App.Wpf;

/// <summary>
/// The window's side of the Inbox (folio-ltg.9, ADR 0844): closing the panel, giving it the keyboard when View, Inbox opens it, and
/// the quiet count on the window's taskbar button (a small overlay badge; owner answer q4). Nothing here activates, restores or
/// flashes the window, and nothing plays a sound.
/// </summary>
public partial class MainWindow
{
    private InboxNotifications? _inboxNotifications;

    private void WireInbox()
    {
        InboxPane.CloseRequested += OnInboxCloseRequested;
        Model.Window.InboxPanelFocusRequested += OnInboxPanelFocusRequested;
        Model.Window.InboxItemFocusRequested += OnInboxItemFocusRequested;
        _inboxNotifications = Model.App.InboxNotifications;
        if (_inboxNotifications is not null)
        {
            _inboxNotifications.PropertyChanged += OnInboxNotificationsChanged;
            UpdateTaskbarBadge();
        }

        Model.App.PropertyChanged += OnAppPropertyChangedForPrompt;
        UpdateSessionPermissionTarget();
    }

    private void OnAppPropertyChangedForPrompt(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Folio.ViewModels.AppViewModel.MostRecentWindow) or nameof(Folio.ViewModels.AppViewModel.SessionPermission)
            or nameof(Folio.ViewModels.AppViewModel.ScreenshotPermission) or nameof(Folio.ViewModels.AppViewModel.OpenRequests))
        {
            UpdateSessionPermissionTarget();
        }
    }

    /// <summary>The "session asks to connect" bar (ADR 0844 amendment) and the "session asks to see screenshots" bar (ADR 0715
    /// amendment) show in the most recently active window only.</summary>
    private void UpdateSessionPermissionTarget()
    {
        bool target = ReferenceEquals(Model.App.MostRecentWindow, Model.Window);
        SessionPermissionNotice.IsTargetWindow = target;
        ScreenshotPermissionNotice.IsTargetWindow = target;
        OpenRequestNotice.IsTargetWindow = target;
    }

    private void UnwireInbox()
    {
        InboxPane.CloseRequested -= OnInboxCloseRequested;
        Model.Window.InboxPanelFocusRequested -= OnInboxPanelFocusRequested;
        Model.Window.InboxItemFocusRequested -= OnInboxItemFocusRequested;
        Model.App.PropertyChanged -= OnAppPropertyChangedForPrompt;
        if (_inboxNotifications is not null)
        {
            _inboxNotifications.PropertyChanged -= OnInboxNotificationsChanged;
            _inboxNotifications = null;
        }
    }

    private void OnInboxCloseRequested(object? sender, EventArgs e)
    {
        bool hadKeyboard = InboxPane.IsKeyboardFocusWithin;
        Model.Window.IsInboxPanelOpen = false;
        if (hadKeyboard)
        {
            // The panel took the keyboard with it: give it back to the document (the tab strip or, with no tab, the tree).
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (!FocusRegionNow(FocusRegion.TabStrip, Model.Window.ActiveTab, null, htmlView: false))
                {
                    FocusTree();
                }
            });
        }
    }

    /// <summary>View, Inbox opened the panel: its first answer box gets the keyboard once the panel is laid out.</summary>
    private void OnInboxPanelFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => InboxPane.FocusPanel());

    /// <summary>A toast click asked for one item (folio-ltg.10): its answer box gets the keyboard once the panel is laid out, or the
    /// panel's first one when the item is no longer shown.</summary>
    private void OnInboxItemFocusRequested(object? sender, Folio.ViewModels.InboxItemFocusRequestedEventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => InboxPane.FocusItem(e.Item));

    private void OnInboxNotificationsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(InboxNotifications.Count))
        {
            UpdateTaskbarBadge();
        }
    }

    /// <summary>The overlay on this window's taskbar button: the count of items that wait, or none.</summary>
    private void UpdateTaskbarBadge()
    {
        if (_inboxNotifications is not { } notifications)
        {
            return;
        }

        if (notifications.Count <= 0)
        {
            if (TaskbarItemInfo is { } info)
            {
                info.Overlay = null;
                info.Description = string.Empty;
            }

            return;
        }

        TaskbarItemInfo ??= new TaskbarItemInfo();
        TaskbarItemInfo.Overlay = DrawBadge(notifications.Count, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        TaskbarItemInfo.Description = notifications.AccessibleText;
    }

    /// <summary>A 16 by 16 badge: the count (9+ above nine) in white on the accent colour.</summary>
    internal static ImageSource DrawBadge(int count, double pixelsPerDip)
    {
        string text = count > 9 ? "9+" : count.ToString(CultureInfo.InvariantCulture);
        Color accent = SystemParameters.WindowGlassColor;
        var background = new SolidColorBrush(accent.A == 0 ? Color.FromRgb(0x00, 0x5F, 0xB8) : Color.FromRgb(accent.R, accent.G, accent.B));
        background.Freeze();
        var label = new FormattedText(
            text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"), text.Length > 1 ? 9 : 11,
            Brushes.White, pixelsPerDip);
        var group = new DrawingGroup();
        using (DrawingContext dc = group.Open())
        {
            dc.DrawEllipse(background, new Pen(Brushes.White, 1), new Point(8, 8), 7.5, 7.5);
            dc.DrawText(label, new Point(8 - (label.Width / 2), 8 - (label.Height / 2)));
        }

        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }
}
