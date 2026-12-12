using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using Folio.ViewModels.Session;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The notice after a crash or an editor restart (ADR 0800). DataContext: <see cref="RecoveryNoticeViewModel"/>, or null
/// (collapsed). A new notice is announced through a UI Automation live region; the bar never moves keyboard focus.
/// </summary>
public partial class RecoveryBanner : UserControl
{
    public RecoveryBanner()
    {
        InitializeComponent();
        SetBinding(VisibilityProperty, new Binding(nameof(RecoveryNoticeViewModel.IsNoticeVisible))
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
        if (e.OldValue is RecoveryNoticeViewModel old)
        {
            old.PropertyChanged -= OnModelChanged;
        }

        if (e.NewValue is RecoveryNoticeViewModel current)
        {
            current.PropertyChanged += OnModelChanged;
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(RecoveryNoticeViewModel.Kind)
            || DataContext is not RecoveryNoticeViewModel { IsNoticeVisible: true }
            || !AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            return;
        }

        Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Background,
            () => UIElementAutomationPeer.FromElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged));
    }

    /// <summary>A named pane, so screen readers and UI tests find it.</summary>
    private sealed class BannerPeer(RecoveryBanner owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => nameof(RecoveryBanner);

        protected override bool IsControlElementCore() => true;
    }
}
