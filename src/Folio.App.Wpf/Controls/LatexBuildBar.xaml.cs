using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Folio.ViewModels.Latex;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The bars above a LaTeX tab's PDF view (folio-7kw.4, ADR 0203). DataContext: <see cref="LatexPreviewSession"/>. A change of state
/// (asked, downloading, failed, compiling, compiled) is announced through a polite UI Automation live region; download percent and
/// package counts are not (the progress bar's value and the text are there to read).
/// </summary>
public partial class LatexBuildBar : UserControl
{
    /// <summary>Theme brushes the bars use (checked in every Fluent theme by the tests).</summary>
    internal static readonly string[] ThemeResourceKeys =
    [
        "CardBackgroundFillColorDefaultBrush", "CardStrokeColorDefaultBrush", "SystemFillColorCautionBackgroundBrush", "TextFillColorSecondaryBrush",
    ];

    private LatexPreviewSession? _session;

    public LatexBuildBar()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    /// <summary>Raised when the bar asks UI Automation to read a state change (tests observe it).</summary>
    internal event EventHandler<string>? Announced;

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_session is not null)
        {
            _session.PropertyChanged -= OnSessionPropertyChanged;
        }

        _session = e.NewValue as LatexPreviewSession;
        if (_session is not null)
        {
            _session.PropertyChanged += OnSessionPropertyChanged;
        }
    }

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LatexPreviewSession.Status) || _session is not { } session)
        {
            return;
        }

        // The element whose text names the new state.
        string id = session.Status switch
        {
            LatexViewStatus.NeedsConsent => "LatexConsentText",
            LatexViewStatus.EngineFailed => "LatexEngineFailedText",
            LatexViewStatus.Declined => "LatexDeclinedText",
            LatexViewStatus.DownloadingEngine => "LatexDownloadText",
            _ => "LatexStatusText",
        };
        Dispatcher.BeginInvoke(() =>
        {
            if (FindByAutomationId(this, id) is { } element)
            {
                UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
                Announced?.Invoke(this, id);
            }
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    private static UIElement? FindByAutomationId(DependencyObject root, string id)
    {
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject node)
            {
                continue;
            }

            if (node is UIElement element && System.Windows.Automation.AutomationProperties.GetAutomationId(element) == id)
            {
                return element;
            }

            if (FindByAutomationId(node, id) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
