using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using Folio.ViewModels.Integration;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The "Make Folio the default" info bar (ADR 0735). DataContext: <see cref="DefaultAppViewModel"/>, or null where there is
/// none (then collapsed). A new notice is announced through a UI Automation live region; the bar never moves keyboard focus.
/// </summary>
public partial class DefaultAppBanner : UserControl
{
    public DefaultAppBanner()
    {
        InitializeComponent();
        SetBinding(VisibilityProperty, new Binding(nameof(DefaultAppViewModel.IsNoticeVisible))
        {
            Converter = new VisibleWhenConverter(),
            FallbackValue = Visibility.Collapsed,
            TargetNullValue = Visibility.Collapsed,
        });
        DataContextChanged += OnDataContextChanged;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new BannerPeer(this);

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is DefaultAppViewModel old)
        {
            old.PropertyChanged -= OnModelChanged;
        }

        if (e.NewValue is DefaultAppViewModel current)
        {
            current.PropertyChanged += OnModelChanged;
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(DefaultAppViewModel.NoticeState)
            || DataContext is not DefaultAppViewModel { IsNoticeVisible: true }
            || !AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            return;
        }

        Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Background,
            () => UIElementAutomationPeer.FromElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged));
    }

    /// <summary>A named pane, so screen readers and UI tests find it.</summary>
    private sealed class BannerPeer(DefaultAppBanner owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => nameof(DefaultAppBanner);

        protected override bool IsControlElementCore() => true;
    }
}
