using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using Folio.ViewModels.Updates;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The update download bar (folio-4x5.7, ADR 0826). DataContext: <see cref="UpdateDownloadViewModel"/>, or null (collapsed).
/// Each state change is announced through a polite UI Automation live region, from the active window only, so a user with
/// several windows hears it once. Progress itself is the progress bar's RangeValue; it is not announced.
/// </summary>
public partial class UpdateDownloadBar : UserControl
{
    /// <summary>Theme brushes the bar uses (checked in every Fluent theme by the tests).</summary>
    internal static readonly string[] ThemeResourceKeys =
    [
        "CardBackgroundFillColorDefaultBrush", "CardStrokeColorDefaultBrush", "AccentTextFillColorPrimaryBrush", "TextFillColorSecondaryBrush",
    ];

    public UpdateDownloadBar()
    {
        InitializeComponent();
        SetBinding(VisibilityProperty, new Binding(nameof(UpdateDownloadViewModel.IsVisible))
        {
            Converter = new VisibleWhenConverter(),
            FallbackValue = Visibility.Collapsed,
            TargetNullValue = Visibility.Collapsed,
        });
        DataContextChanged += OnDataContextChanged;
    }

    /// <summary>Raised when the bar asks UI Automation to read its message (tests observe it; listeners or not).</summary>
    internal event EventHandler? Announced;

    protected override AutomationPeer OnCreateAutomationPeer() => new BarPeer(this);

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is UpdateDownloadViewModel old)
        {
            old.PropertyChanged -= OnModelChanged;
        }

        if (e.NewValue is UpdateDownloadViewModel current)
        {
            current.PropertyChanged += OnModelChanged;
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(UpdateDownloadViewModel.State)
            || DataContext is not UpdateDownloadViewModel { IsVisible: true }
            || Window.GetWindow(this) is { IsActive: false })
        {
            return;
        }

        // After layout, so the pane is in the automation tree with its new name when the event is read.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
        {
            Announced?.Invoke(this, EventArgs.Empty);
            if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            {
                UIElementAutomationPeer.FromElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        });
    }

    /// <summary>A named pane, so screen readers and UI tests find it.</summary>
    private sealed class BarPeer(UpdateDownloadBar owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => nameof(UpdateDownloadBar);

        protected override bool IsControlElementCore() => true;
    }
}
