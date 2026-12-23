using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Folio.ViewModels.Connections;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The "A program asks to open a file" bar (ADR 0881), built like <see cref="ScreenshotPermissionBar"/>. DataContext:
/// <see cref="OpenRequestPromptViewModel"/>, or null (collapsed). Visible while a question or notice is there and this window is the one to
/// show it in (<see cref="IsTargetWindow"/>). It is announced through a UI Automation live region, never moves keyboard focus and never
/// activates its window. Escape inside the bar is No, or closes the notice.
/// </summary>
public partial class OpenRequestBar : UserControl
{
    /// <summary>True when this bar's window is the one that asks (set by the window).</summary>
    public static readonly DependencyProperty IsTargetWindowProperty = DependencyProperty.Register(
        nameof(IsTargetWindow), typeof(bool), typeof(OpenRequestBar), new PropertyMetadata(false, (d, _) => ((OpenRequestBar)d).Update()));

    public OpenRequestBar()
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

    /// <summary>Whether the bar shows: there is something to show and this window is the one that asks. Window-free, for tests.</summary>
    internal static bool ShouldShow(OpenRequestPromptViewModel? model, bool isTargetWindow) =>
        isTargetWindow && model is { IsShown: true };

    protected override AutomationPeer OnCreateAutomationPeer() => new BarPeer(this);

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is OpenRequestPromptViewModel old)
        {
            old.PropertyChanged -= OnModelChanged;
        }

        if (e.NewValue is OpenRequestPromptViewModel current)
        {
            current.PropertyChanged += OnModelChanged;
        }

        Update();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The model announces a new question or notice as "everything changed".
        if (string.IsNullOrEmpty(e.PropertyName))
        {
            Update();
        }
    }

    protected override void OnKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e is { Handled: false, Key: System.Windows.Input.Key.Escape } && DataContext is OpenRequestPromptViewModel { IsShown: true } model)
        {
            (model.HasQuestion ? model.NoCommand : model.CloseNoticeCommand).Execute(null);
            e.Handled = true;
        }
    }

    private void Update()
    {
        bool show = ShouldShow(DataContext as OpenRequestPromptViewModel, IsTargetWindow);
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
    private sealed class BarPeer(OpenRequestBar owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => nameof(OpenRequestBar);

        protected override bool IsControlElementCore() => true;
    }
}
