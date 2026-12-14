using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Folio.App.Wpf.Input;
using Folio.ViewModels.Search;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The Find in Files panel (SPEC 5.7, folio-y2u.6, ADR 0507): a thin view over the window's <see cref="FindInFilesViewModel"/>.
/// Enter in the query searches at once; Escape cancels a running search, or closes the panel when none runs; a match row
/// invoked (double click, Enter, UI Automation Invoke) opens the file at the match.
/// </summary>
public partial class FindInFilesPanel : UserControl
{
    private FindInFilesViewModel? _model;

    /// <summary>Theme brushes the panel uses beyond the window's own (checked at startup, see <see cref="App.ReportMissingThemeResources"/>).</summary>
    internal static readonly string[] ThemeResourceKeys =
    [
        "SystemFillColorCriticalBackgroundBrush",
        "SystemFillColorSuccessBackgroundBrush",
        "SystemFillColorCautionBrush",
        "AccentButtonStyle",
    ];

    public FindInFilesPanel()
    {
        InitializeComponent();
        ResultsTree.OpenItemCommand = new DelegateCommand<object>(item => _model?.ActivateAsync(item) ?? Task.CompletedTask);
        CloseButton.Click += (_, _) => _model?.Close();
        QueryBox.KeyDown += OnQueryKeyDown;
        PreviewKeyDown += OnPreviewKeyDown;
        DataContextChanged += OnDataContextChanged;

        // Replace in Files (folio-5al, ADR 0825): the WPF side only renders and forwards; the view models decide.
        ReplaceBox.KeyDown += OnReplaceKeyDown;
        PreviewReplaceButton.Click += (_, _) => _ = _model?.PreviewReplaceAsync();
        CancelPlanningButton.Click += (_, _) => _model?.Replace.Cancel();
        ApplyReplaceButton.Click += (_, _) => _ = _model?.Replace.ApplyAsync();
        CancelPreviewButton.Click += (_, _) => _model?.Replace.Cancel();
        UndoReplaceButton.Click += (_, _) => _ = _model?.Replace.UndoAsync();
        DoneButton.Click += (_, _) => _model?.Replace.Close();
        PreviewTree.OpenItemCommand = new DelegateCommand<object>(item => _model?.Replace.OpenPreviewItemAsync(item) ?? Task.CompletedTask);
        PreviewTree.PreviewKeyDown += OnPreviewTreeKeyDown;
        SummaryList.KeyDown += OnSummaryKeyDown;
        SummaryList.MouseDoubleClick += (_, _) => OpenSummaryItem();
    }

    private void OnReplaceKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _model is not null)
        {
            _ = _model.PreviewReplaceAsync();
            e.Handled = true;
        }
    }

    /// <summary>Space ticks or unticks the selected row; the check boxes themselves do not take the keyboard.</summary>
    private void OnPreviewTreeKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None)
        {
            ReplaceInFilesViewModel.Toggle(PreviewTree.SelectedItem);
            e.Handled = true;
        }
    }

    private void OnSummaryKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            OpenSummaryItem();
            e.Handled = true;
        }
    }

    private void OpenSummaryItem()
    {
        if (_model is not null && SummaryList.SelectedItem is ReplaceSummaryItem item)
        {
            _ = _model.Replace.OpenAsync(item);
        }
    }

    /// <summary>The preview or the summary appeared: the keyboard goes to it (its first row), once laid out.</summary>
    private void OnStageShown(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (_model?.Replace.IsPreviewShown == true && PreviewTree.IsVisible)
            {
                if (PreviewTree.ItemContainerGenerator.ContainerFromIndex(0) is TreeViewItem first)
                {
                    first.IsSelected = true;
                    first.Focus();
                }
                else
                {
                    PreviewTree.Focus();
                }
            }
            else if (_model?.Replace.IsSummaryShown == true && SummaryList.IsVisible)
            {
                SummaryList.SelectedIndex = SummaryList.Items.Count > 0 ? 0 : -1;
                if (SummaryList.ItemContainerGenerator.ContainerFromIndex(0) is ListBoxItem first)
                {
                    first.Focus();
                }
                else
                {
                    DoneButton.Focus();
                }
            }
        });

    /// <summary>Ctrl+Shift+H: the Replace box gets the keyboard (or the query box while it is empty), once laid out.</summary>
    private void OnReplaceFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            TextBox box = QueryBox.Text.Length == 0 ? QueryBox : ReplaceBox;
            if (box.IsVisible)
            {
                box.Focus();
                box.SelectAll();
            }
        });

    /// <summary>The panel is a named Pane in UI Automation (screen readers, UI tests), like the window's other regions.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new PanePeer(this);

    private sealed class PanePeer(FindInFilesPanel owner) : UserControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => nameof(FindInFilesPanel);
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_model is not null)
        {
            _model.FocusRequested -= OnFocusRequested;
            _model.ReplaceFocusRequested -= OnReplaceFocusRequested;
            _model.Replace.StageShown -= OnStageShown;
        }

        _model = e.NewValue as FindInFilesViewModel;
        if (_model is not null)
        {
            _model.FocusRequested += OnFocusRequested;
            _model.ReplaceFocusRequested += OnReplaceFocusRequested;
            _model.Replace.StageShown += OnStageShown;
        }
    }

    /// <summary>Ctrl+Shift+F: the query box gets the keyboard with its text selected, once the panel is laid out.</summary>
    private void OnFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (QueryBox.IsVisible)
            {
                QueryBox.Focus();
                QueryBox.SelectAll();
            }
        });

    /// <summary>Gives the query box the keyboard (Focus Next/Previous Region, ADR 0821). False while the panel is not shown.</summary>
    internal bool FocusQuery() => QueryBox.IsVisible && QueryBox.Focus();

    private void OnQueryKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _model is not null)
        {
            _model.SearchNow();
            e.Handled = true;
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _model is not null)
        {
            if (!_model.Escape())
            {
                _model.Close();
            }

            e.Handled = true;
        }
    }
}
