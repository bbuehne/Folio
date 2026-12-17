using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Folio.ViewModels.History;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The History panel of a tab (local history, ADR 0833 panel addendum): a thin view over the tab's
/// <see cref="HistoryPanelViewModel"/>. The list's selection goes to the view model, which shows one version or compares two in
/// the editor page; Enter compares the selected version with the current text; Escape closes the panel.
/// </summary>
public partial class HistoryPanel : UserControl
{
    private HistoryPanelViewModel? _model;

    /// <summary>Theme brushes the panel uses beyond the window's own (checked at startup, see <see cref="App.ReportMissingThemeResources"/>).</summary>
    internal static readonly string[] ThemeResourceKeys =
    [
        "SystemFillColorCautionBackgroundBrush",
        "DividerStrokeColorDefaultBrush",
    ];

    public HistoryPanel()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => _model?.Close();
        CompareCurrentButton.Click += (_, _) => _ = _model?.CompareWithCurrentAsync();
        ComparePreviousButton.Click += (_, _) => _ = _model?.CompareWithPreviousAsync();
        RestoreButton.Click += (_, _) => _ = _model?.RestoreAsync();
        ClearButton.Click += (_, _) => _ = _model?.ClearFileHistoryAsync();
        VersionList.SelectionChanged += OnSelectionChanged;
        VersionList.KeyDown += OnListKeyDown;
        PreviewKeyDown += OnPreviewKeyDown;
        DataContextChanged += OnDataContextChanged;
    }

    /// <summary>Gives the version list the keyboard (its selected row, else its first), or the Close button when it is empty.
    /// False while the panel is not shown (Focus Next/Previous Region, ADR 0821).</summary>
    internal bool FocusList()
    {
        if (!IsVisible)
        {
            return false;
        }

        if (VersionList.IsVisible && VersionList.Items.Count > 0)
        {
            int index = Math.Max(VersionList.SelectedIndex, 0);
            VersionList.ScrollIntoView(VersionList.Items[index]);
            VersionList.UpdateLayout();
            if (VersionList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem row)
            {
                return row.Focus();
            }

            return VersionList.Focus();
        }

        return CloseButton.Focus();
    }

    /// <summary>The panel is a named Pane in UI Automation (screen readers, UI tests), like the window's other regions.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new PanePeer(this);

    private sealed class PanePeer(HistoryPanel owner) : UserControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => nameof(HistoryPanel);
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_model is not null)
        {
            _model.FocusRequested -= OnFocusRequested;
        }

        _model = e.NewValue as HistoryPanelViewModel;
        if (_model is not null)
        {
            _model.FocusRequested += OnFocusRequested;
        }
    }

    /// <summary>View, Local History opened the panel: the list gets the keyboard once the panel is laid out.</summary>
    private void OnFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => FocusList());

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_model is null)
        {
            return;
        }

        var selected = VersionList.SelectedItems.OfType<HistoryItemViewModel>().ToList();
        if (selected.Count > 0)
        {
            _ = _model.SetSelectionAsync(selected);
        }
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && _model is not null)
        {
            _ = _model.CompareWithCurrentAsync();
            e.Handled = true;
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None && _model is not null)
        {
            _model.Close();
            e.Handled = true;
        }
    }
}
