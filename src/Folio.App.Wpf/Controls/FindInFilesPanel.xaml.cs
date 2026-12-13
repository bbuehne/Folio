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

    public FindInFilesPanel()
    {
        InitializeComponent();
        ResultsTree.OpenItemCommand = new DelegateCommand<object>(item => _model?.ActivateAsync(item) ?? Task.CompletedTask);
        CloseButton.Click += (_, _) => _model?.Close();
        QueryBox.KeyDown += OnQueryKeyDown;
        PreviewKeyDown += OnPreviewKeyDown;
        DataContextChanged += OnDataContextChanged;
    }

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
        }

        _model = e.NewValue as FindInFilesViewModel;
        if (_model is not null)
        {
            _model.FocusRequested += OnFocusRequested;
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
