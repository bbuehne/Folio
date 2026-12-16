using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Folio.ViewModels.Latex;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The LaTeX error panel (folio-7kw.4, ADR 0203). DataContext: <see cref="LatexPreviewSession"/>. Enter on a row, or a click on it,
/// runs <see cref="LatexPreviewSession.JumpCommand"/>; rows with no file on disk do nothing. The count heading is a polite live region.
/// </summary>
public partial class LatexErrorPanel : UserControl
{
    /// <summary>Theme brushes the panel uses (checked in every Fluent theme by the tests).</summary>
    internal static readonly string[] ThemeResourceKeys =
    [
        "CardBackgroundFillColorDefaultBrush", "CardStrokeColorDefaultBrush", "TextFillColorSecondaryBrush",
        "SystemFillColorCautionBrush", "SystemFillColorCriticalBrush",
    ];

    public LatexErrorPanel()
    {
        InitializeComponent();
        SetBinding(VisibilityProperty, new Binding(nameof(LatexPreviewSession.HasDiagnostics))
        {
            Converter = new VisibleWhenConverter(),
            FallbackValue = Visibility.Collapsed,
            TargetNullValue = Visibility.Collapsed,
        });
        List.PreviewKeyDown += OnListKeyDown;
        List.Open = _ => OpenSelected();
        List.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler(OnListClick), handledEventsToo: true);
        Summary.TargetUpdated += (_, _) =>
        {
            UIElementAutomationPeer.CreatePeerForElement(Summary)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            Announced?.Invoke(this, Summary.Text);
        };
    }

    /// <summary>Raised when the count is announced (tests observe it).</summary>
    internal event EventHandler<string>? Announced;

    /// <summary>The list (tests and automation).</summary>
    internal ListBox Items => List;

    /// <summary>Opens the selected row's file at its line (what Enter does). Returns false when the row cannot open.</summary>
    internal bool OpenSelected()
    {
        if (List.SelectedItem is not LatexDiagnosticItem { CanJump: true } item || DataContext is not LatexPreviewSession session)
        {
            return false;
        }

        session.JumpCommand.Execute(item);
        return true;
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && OpenSelected())
        {
            e.Handled = true;
        }
    }

    private void OnListClick(object sender, MouseButtonEventArgs e)
    {
        // Only a click on a row (not the scroll bar or the empty area below the rows).
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(List, source) is ListBoxItem row)
        {
            List.SelectedItem = row.DataContext;
            OpenSelected();
        }
    }
}
