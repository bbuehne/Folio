using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Folio.ViewModels.Connections;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The "A Claude session asks to connect" bar (ADR 0844 amendment, folio-ltg.13). DataContext:
/// <see cref="SessionPermissionPromptViewModel"/>, or null (collapsed). Visible while a session waits and this window is the one
/// to ask in (<see cref="IsTargetWindow"/>, the most recently active window). Each new request is announced through a UI Automation
/// live region; the bar never moves keyboard focus and never activates its window.
/// </summary>
public partial class SessionPermissionBar : UserControl
{
    /// <summary>True when this bar's window is the one that asks (set by the window).</summary>
    public static readonly DependencyProperty IsTargetWindowProperty = DependencyProperty.Register(
        nameof(IsTargetWindow), typeof(bool), typeof(SessionPermissionBar), new PropertyMetadata(false, (d, _) => ((SessionPermissionBar)d).Update(announce: true)));

    public SessionPermissionBar()
    {
        InitializeComponent();
        Visibility = Visibility.Collapsed;
        DataContextChanged += OnDataContextChanged;
    }

    /// <summary>True when this bar's window is the one that asks.</summary>
    public bool IsTargetWindow
    {
        get => (bool)GetValue(IsTargetWindowProperty);
        set => SetValue(IsTargetWindowProperty, value);
    }

    /// <summary>Whether the bar shows: a session waits and this window is the one that asks. Window-free, for tests.</summary>
    internal static bool ShouldShow(SessionPermissionPromptViewModel? model, bool isTargetWindow) =>
        isTargetWindow && model is { HasRequest: true };

    protected override AutomationPeer OnCreateAutomationPeer() => new BarPeer(this);

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is SessionPermissionPromptViewModel old)
        {
            old.PropertyChanged -= OnModelChanged;
        }

        if (e.NewValue is SessionPermissionPromptViewModel current)
        {
            current.PropertyChanged += OnModelChanged;
        }

        Update(announce: true);
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SessionPermissionPromptViewModel.HasRequest) or nameof(SessionPermissionPromptViewModel.AnnouncementText))
        {
            Update(announce: true);
        }
    }

    private void Update(bool announce)
    {
        bool show = ShouldShow(DataContext as SessionPermissionPromptViewModel, IsTargetWindow);
        Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show || !announce || !AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            return;
        }

        Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Background,
            () => UIElementAutomationPeer.FromElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged));
    }

    /// <summary>A named pane, so screen readers and UI tests find it.</summary>
    private sealed class BarPeer(SessionPermissionBar owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => nameof(SessionPermissionBar);

        protected override bool IsControlElementCore() => true;
    }
}
