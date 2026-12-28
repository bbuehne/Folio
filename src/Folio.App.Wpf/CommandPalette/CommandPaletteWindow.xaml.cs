using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Folio.App.Wpf.WebHost;
using Folio.ViewModels.Commands;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.CommandPalette;

/// <summary>
/// The command palette (ADR 0165): a thin view over <see cref="CommandPaletteViewModel"/>. It forwards Up, Down,
/// Enter and Escape to the view model, and closes itself on Escape, on losing the focus and when the view model
/// asks after a command was chosen.
/// </summary>
public partial class CommandPaletteWindow : Window
{
    private const int PageSize = 8;
    private readonly ILogger _log;
    private bool _closing;

    internal CommandPaletteWindow(CommandPaletteViewModel model, ILogger log)
    {
        Model = model;
        _log = log;
        DataContext = model;
        InitializeComponent();
        Folio.App.Wpf.Display.InterfaceScaling.Attach(this, scaleSize: true); // ADR 0734
        model.CloseRequested += OnCloseRequested;
        model.PropertyChanged += OnModelPropertyChanged;
        Loaded += (_, _) =>
        {
            QueryBox.Focus();
            ScrollSelectionIntoView();
        };
    }

    internal CommandPaletteViewModel Model { get; }

    /// <summary>Text typed behind Ctrl+Shift+P before this window had the keyboard (ADR 0886).</summary>
    internal void TypeAhead(string text) => HeldTyping.Put(QueryBox, text);

    protected override void OnClosed(EventArgs e)
    {
        Model.CloseRequested -= OnCloseRequested;
        Model.PropertyChanged -= OnModelPropertyChanged;
        base.OnClosed(e);
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        CloseOnce();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                CloseOnce();
                break;
            case Key.Down:
                e.Handled = true;
                Model.MoveSelection(1);
                break;
            case Key.Up:
                e.Handled = true;
                Model.MoveSelection(-1);
                break;
            case Key.PageDown:
                e.Handled = true;
                Model.MoveSelection(PageSize);
                break;
            case Key.PageUp:
                e.Handled = true;
                Model.MoveSelection(-PageSize);
                break;
            case Key.Enter:
                e.Handled = true;
                RunSelected();
                break;
        }
    }

    private void OnRunClick(object sender, RoutedEventArgs e) => RunSelected();

    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        RunSelected();
    }

    /// <summary>The view model closes the window (through <see cref="CommandPaletteViewModel.CloseRequested"/>) before it runs the command.</summary>
    private async void RunSelected()
    {
        try
        {
            await Model.RunSelectedAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            // RunSelectedAsync reports command failures itself; anything else must not crash the process from async void.
            _log.LogError(ex, "Running a command from the palette failed");
        }
    }

    private void OnCloseRequested(object? sender, EventArgs e) => CloseOnce();

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CommandPaletteViewModel.SelectedItem))
        {
            ScrollSelectionIntoView();
        }
    }

    private void ScrollSelectionIntoView()
    {
        if (Model.SelectedItem is { } item)
        {
            CommandList.ScrollIntoView(item);
        }
    }

    private void CloseOnce()
    {
        if (_closing)
        {
            return;
        }

        _closing = true;
        Close();
    }
}
