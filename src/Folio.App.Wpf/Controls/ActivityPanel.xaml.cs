using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Folio.ViewModels.Activity;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The Activity panel of a window (ADR 0835): a thin view over the window's <see cref="ActivityFeedViewModel"/>. Enter on a row opens
/// the file or goes to its tab, Ctrl+Enter shows its changes, Escape clears the filter and then closes the panel, Down in the filter
/// moves to the list. While the panel is shown its relative times ("12 s ago") are recomputed every <see cref="RefreshInterval"/>.
/// </summary>
public partial class ActivityPanel : UserControl
{
    /// <summary>How often the shown rows' relative times are recomputed.</summary>
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(15);

    private readonly DispatcherTimer _refresh;
    private ActivityFeedViewModel? _model;

    /// <summary>Theme brushes the panel uses beyond the window's own (checked at startup, see <see cref="App.ReportMissingThemeResources"/>).</summary>
    internal static readonly string[] ThemeResourceKeys =
    [
        "DividerStrokeColorDefaultBrush",
        "TextFillColorTertiaryBrush",
    ];

    public ActivityPanel()
    {
        InitializeComponent();
        _refresh = new DispatcherTimer(RefreshInterval, DispatcherPriority.Background, (_, _) => _model?.RefreshTimes(), Dispatcher) { IsEnabled = false };
        CloseButton.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        FileList.KeyDown += OnListKeyDown;
        FileList.MouseDoubleClick += OnListDoubleClick;
        FilterBox.PreviewKeyDown += OnFilterKeyDown;
        PreviewKeyDown += OnPreviewKeyDown;
        DataContextChanged += (_, e) => _model = e.NewValue as ActivityFeedViewModel;
        IsVisibleChanged += OnIsVisibleChanged;
    }

    /// <summary>The user closed the panel (its Close button or Escape); the window closes it.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>The keyboard goes to the list (its selected row, else its first), or the filter box when there is no row. False while hidden (Focus Next Region, ADR 0821).</summary>
    internal bool FocusList()
    {
        if (!IsVisible)
        {
            return false;
        }

        if (FileList.IsVisible && FileList.Items.Count > 0)
        {
            int index = Math.Max(FileList.SelectedIndex, 0);
            FileList.ScrollIntoView(FileList.Items[index]);
            FileList.UpdateLayout();
            if (FileList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem row)
            {
                if (FileList.SelectedIndex < 0)
                {
                    row.IsSelected = true;
                }

                return row.Focus();
            }

            return FileList.Focus();
        }

        return FilterBox.Focus();
    }

    /// <summary>The panel is a named Pane in UI Automation (screen readers, UI tests), like the window's other regions.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new PanePeer(this);

    private sealed class PanePeer(ActivityPanel owner) : UserControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => nameof(ActivityPanel);
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        _refresh.IsEnabled = IsVisible;
        if (IsVisible)
        {
            _model?.RefreshTimes();
        }
    }

    private ActivityRowViewModel? SelectedRow => FileList.SelectedItem as ActivityRowViewModel;

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Return) || SelectedRow is not { } row)
        {
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.None)
        {
            row.OpenCommand.Execute(null);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (row.ShowChangesCommand.CanExecute(null))
            {
                row.ShowChangesCommand.Execute(null);
            }

            e.Handled = true; // the key belongs to the row even when its changes cannot be shown (the note says why)
        }
    }

    private void OnListDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // A double click on a row (not on its buttons, which take their own clicks) opens it.
        if (SelectedRow is { } row && e.OriginalSource is DependencyObject source && !IsInButton(source, FileList))
        {
            row.OpenCommand.Execute(null);
            e.Handled = true;
        }
    }

    private static bool IsInButton(DependencyObject source, DependencyObject stop)
    {
        for (DependencyObject? node = source; node is not null && !ReferenceEquals(node, stop); node = System.Windows.Media.VisualTreeHelper.GetParent(node))
        {
            if (node is System.Windows.Controls.Primitives.ButtonBase)
            {
                return true;
            }
        }

        return false;
    }

    private void OnFilterKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down && Keyboard.Modifiers == ModifierKeys.None && FileList.IsVisible && FileList.Items.Count > 0)
        {
            FocusList();
            e.Handled = true;
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None || e.Handled)
        {
            return;
        }

        if (FilterBox.IsKeyboardFocusWithin && FilterBox.Text.Length > 0)
        {
            FilterBox.Clear(); // the first Escape clears the filter; the next one closes the panel
        }
        else
        {
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }

        e.Handled = true;
    }
}
