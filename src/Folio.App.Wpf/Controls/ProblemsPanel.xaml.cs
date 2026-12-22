using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using Folio.ViewModels.Links;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The Problems panel of a window (folio-d64.10, ADR 0845): a thin view over the window's <see cref="ProblemsPanelViewModel"/>, with a
/// Problems tab (broken links across the open folder) and a Backlinks tab (files linking to the current one). Enter or a double click
/// on a row opens the file at the link; Escape closes the panel.
/// </summary>
public partial class ProblemsPanel : UserControl
{
    /// <summary>Theme brushes the panel uses beyond the window's own (checked at startup, see <see cref="App.ReportMissingThemeResources"/>).</summary>
    internal static readonly string[] ThemeResourceKeys =
    [
        "DividerStrokeColorDefaultBrush",
        "TextFillColorTertiaryBrush",
        "SystemFillColorCriticalBrush",
    ];

    public ProblemsPanel()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        ProblemList.KeyDown += OnListKeyDown;
        BacklinkList.KeyDown += OnListKeyDown;
        ProblemList.MouseDoubleClick += OnListDoubleClick;
        BacklinkList.MouseDoubleClick += OnListDoubleClick;
        PreviewKeyDown += OnPreviewKeyDown;
        _ = new ListFocusKeeper(ProblemList);
        _ = new ListFocusKeeper(BacklinkList);
    }

    /// <summary>The user closed the panel (its Close button or Escape); the window closes it.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>
    /// The keyboard goes to the shown section's list (its selected row, else its first), or the section's tab when the list is empty.
    /// False while hidden (Focus Next Region, ADR 0821).
    /// </summary>
    internal bool FocusList()
    {
        if (!IsVisible)
        {
            return false;
        }

        UpdateLayout();
        bool backlinks = BacklinksTab.IsSelected;
        ListBox list = backlinks ? BacklinkList : ProblemList;
        if (list.IsVisible && list.Items.Count > 0)
        {
            int index = Math.Max(list.SelectedIndex, 0);
            list.ScrollIntoView(list.Items[index]);
            list.UpdateLayout();
            if (list.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem row)
            {
                if (list.SelectedIndex < 0)
                {
                    row.IsSelected = true;
                }

                return row.Focus();
            }

            return list.Focus();
        }

        return (backlinks ? BacklinksTab : ProblemsTab).Focus();
    }

    /// <summary>The panel is a named Pane in UI Automation (screen readers, UI tests), like the window's other regions.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new PanePeer(this);

    private sealed class PanePeer(ProblemsPanel owner) : UserControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => nameof(ProblemsPanel);
    }

    private static void Open(object? item)
    {
        switch (item)
        {
            case ProblemRowViewModel problem:
                problem.OpenCommand.Execute(null);
                break;
            case BacklinkRowViewModel backlink:
                backlink.OpenCommand.Execute(null);
                break;
        }
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Return && Keyboard.Modifiers == ModifierKeys.None && sender is ListBox { SelectedItem: { } item })
        {
            Open(item);
            e.Handled = true;
        }
    }

    private void OnListDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBox { SelectedItem: { } item } && e.OriginalSource is DependencyObject)
        {
            Open(item);
            e.Handled = true;
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None && !e.Handled)
        {
            CloseRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        }
    }
}
