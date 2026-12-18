using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Threading;
using Folio.ViewModels.Activity;
using Folio.ViewModels.Focus;

namespace Folio.App.Wpf;

/// <summary>
/// The window's side of the Activity panel and follow mode (folio-d64.3.2, ADR 0835): closing the panel, giving it the keyboard when
/// View, Activity opens it, and telling a screen reader which file follow mode switched to. Nothing here activates the window.
/// </summary>
public partial class MainWindow
{
    private void WireActivity()
    {
        ActivityPane.CloseRequested += OnActivityCloseRequested;
        Model.Window.ActivityPanelFocusRequested += OnActivityPanelFocusRequested;
        Model.Window.ActivityFeed.Follow.Announced += OnFollowAnnounced;
    }

    private void UnwireActivity()
    {
        ActivityPane.CloseRequested -= OnActivityCloseRequested;
        Model.Window.ActivityPanelFocusRequested -= OnActivityPanelFocusRequested;
        Model.Window.ActivityFeed.Follow.Announced -= OnFollowAnnounced;
    }

    private void OnActivityCloseRequested(object? sender, EventArgs e)
    {
        bool hadKeyboard = ActivityPane.IsKeyboardFocusWithin;
        Model.Window.IsActivityPanelOpen = false;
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

    /// <summary>View, Activity opened the panel: its list gets the keyboard once the panel is laid out.</summary>
    private void OnActivityPanelFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => ActivityPane.FocusList());

    /// <summary>
    /// Follow mode switched to a file ("Following: switched to a.md"): a polite UI Automation notification on the window, so a screen
    /// reader says it without the window being brought forward or focus moving. The panel's own line shows the same text.
    /// </summary>
    private void OnFollowAnnounced(object? sender, string text)
    {
        if (UIElementAutomationPeer.CreatePeerForElement(this) is { } peer)
        {
            peer.RaiseNotificationEvent(
                AutomationNotificationKind.Other,
                AutomationNotificationProcessing.MostRecent,
                text,
                "FolioFollowChanges");
        }
    }
}
