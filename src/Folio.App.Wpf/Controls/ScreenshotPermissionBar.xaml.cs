using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Folio.ViewModels.Connections;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The "A Claude session asks to see screenshots" bar (ADR 0715 amendment, folio-2wu), built like
/// <see cref="SessionPermissionBar"/>. DataContext: <see cref="ScreenshotPermissionPromptViewModel"/>, or null (collapsed). Visible
/// while a session waits and this window is the one to ask in (<see cref="IsTargetWindow"/>, the most recently active window). Each
/// new request is announced through a UI Automation live region; the bar never moves keyboard focus and never activates its window.
/// </summary>
public partial class ScreenshotPermissionBar : UserControl
{
    /// <summary>True when this bar's window is the one that asks (set by the window).</summary>
    public static readonly DependencyProperty IsTargetWindowProperty = DependencyProperty.Register(
        nameof(IsTargetWindow), typeof(bool), typeof(ScreenshotPermissionBar), new PropertyMetadata(false, (d, _) => ((ScreenshotPermissionBar)d).Update()));

    public ScreenshotPermissionBar()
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
    internal static bool ShouldShow(ScreenshotPermissionPromptViewModel? model, bool isTargetWindow) =>
        isTargetWindow && model is { HasRequest: true };

    protected override AutomationPeer OnCreateAutomationPeer() => new BarPeer(this);

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is ScreenshotPermissionPromptViewModel old)
        {
            old.PropertyChanged -= OnModelChanged;
        }

        if (e.NewValue is ScreenshotPermissionPromptViewModel current)
        {
            current.PropertyChanged += OnModelChanged;
        }

        Update();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ScreenshotPermissionPromptViewModel.HasRequest) or nameof(ScreenshotPermissionPromptViewModel.AnnouncementText))
        {
            Update();
        }
    }

    private void Update()
    {
        bool show = ShouldShow(DataContext as ScreenshotPermissionPromptViewModel, IsTargetWindow);
        Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show || !AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            return;
        }

        Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Background,
            () => UIElementAutomationPeer.FromElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged));
    }

    /// <summary>A named pane, so screen readers and UI tests find it.</summary>
    private sealed class BarPeer(ScreenshotPermissionBar owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => nameof(ScreenshotPermissionBar);

        protected override bool IsControlElementCore() => true;
    }
}
