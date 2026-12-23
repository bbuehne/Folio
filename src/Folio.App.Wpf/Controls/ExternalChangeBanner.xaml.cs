using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using Folio.ViewModels.ExternalChanges;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The "changed on disk" info bar (SPEC 5.4, ADR 0360). DataContext: the shown tab's <see cref="ExternalChangeViewModel"/>.
/// Shown while it has a notice or the tab is on hold (ADR 0872). What is new is announced to screen readers through a UI Automation
/// live region, when the view model says so (<see cref="ExternalChangeViewModel.AnnouncementDue"/>); the bar never moves keyboard focus.
/// </summary>
public partial class ExternalChangeBanner : UserControl
{
    /// <summary>The Fluent theme brushes the banner uses (checked against light, dark and high contrast in tests and at startup).</summary>
    internal static readonly string[] ThemeResourceKeys =
    [
        "SystemFillColorAttentionBrush",
        "SystemFillColorAttentionBackgroundBrush",
        "SystemFillColorCautionBrush",
        "SystemFillColorCautionBackgroundBrush",
        "SystemFillColorCriticalBrush",
        "SystemFillColorCriticalBackgroundBrush",
        "TextFillColorSecondaryBrush",
    ];

    public ExternalChangeBanner()
    {
        InitializeComponent();
        SetBinding(VisibilityProperty, new Binding(nameof(ExternalChangeViewModel.ShowsBar)) { Converter = new VisibleWhenConverter() });
        DataContextChanged += OnDataContextChanged;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new BannerPeer(this);

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is ExternalChangeViewModel old)
        {
            old.AnnouncementDue -= OnAnnouncementDue;
        }

        if (e.NewValue is ExternalChangeViewModel current)
        {
            current.AnnouncementDue += OnAnnouncementDue;
        }
    }

    private void OnAnnouncementDue(object? sender, EventArgs e)
    {
        if (DataContext is not ExternalChangeViewModel { ShowsBar: true } || !AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            return;
        }

        // After the bindings have updated Visibility, Name and the texts.
        Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Background,
            () => UIElementAutomationPeer.FromElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged));
    }

    /// <summary>The bar is a named pane (a UserControl is otherwise a nameless "custom" element) so screen readers and UI tests find it.</summary>
    private sealed class BannerPeer(ExternalChangeBanner owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => nameof(ExternalChangeBanner);

        protected override bool IsControlElementCore() => true;
    }
}
