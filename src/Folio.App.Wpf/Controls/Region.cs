using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// A <see cref="Border"/> that appears in the UI Automation tree as a Pane, so a named area of the window (the editor
/// host, the status bar, the empty-window message) can be found by screen readers and UI tests. A plain Border or
/// Panel has no automation peer and is invisible to UIA.
/// <para>A region with a <c>AutomationProperties.LiveSetting</c> is announced when <see cref="AnnounceWhen"/> turns true (WPF
/// raises no live-region event by itself), e.g. the Inbox's "Send as a correction?" step (folio-ltg.14).</para>
/// </summary>
public sealed class Region : Border
{
    /// <summary>When this turns true, the region raises a UI Automation live-region change, so screen readers read its name.</summary>
    public static readonly DependencyProperty AnnounceWhenProperty = DependencyProperty.Register(
        nameof(AnnounceWhen), typeof(bool), typeof(Region), new PropertyMetadata(false, OnAnnounceWhenChanged));

    /// <summary>When this turns true, the region raises a UI Automation live-region change.</summary>
    public bool AnnounceWhen
    {
        get => (bool)GetValue(AnnounceWhenProperty);
        set => SetValue(AnnounceWhenProperty, value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionAutomationPeer(this);

    private static void OnAnnounceWhenChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true || !AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            return;
        }

        // After layout, so the region is shown (and its name bound) when the screen reader reads it.
        var region = (Region)d;
        region.Dispatcher.BeginInvoke(
            DispatcherPriority.Background,
            () => UIElementAutomationPeer.CreatePeerForElement(region)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged));
    }

    private sealed class RegionAutomationPeer(Region owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => nameof(Region);

        protected override bool IsControlElementCore() => true;
    }
}
