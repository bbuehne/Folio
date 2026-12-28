using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using Folio.App.Wpf.WebHost;
using Folio.ViewModels.QuickOpen;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.QuickOpen;

/// <summary>
/// Quick Open (ADR 0540): a thin view over <see cref="QuickOpenViewModel"/>. It forwards Up, Down, Enter and Escape to the
/// view model, and closes itself on Escape, on losing the focus and when the view model asks after a file was chosen.
/// </summary>
public partial class QuickOpenWindow : Window
{
    private const int PageSize = 8;
    private readonly ILogger _log;
    private bool _closing;

    internal QuickOpenWindow(QuickOpenViewModel model, ILogger log)
    {
        Model = model;
        _log = log;
        DataContext = model;
        InitializeComponent();
        Folio.App.Wpf.Display.InterfaceScaling.Attach(this, scaleSize: true); // ADR 0734
        OpenFolderButton.Visibility = model.CanOpenFolder ? Visibility.Visible : Visibility.Collapsed;
        model.CloseRequested += OnCloseRequested;
        model.PropertyChanged += OnModelPropertyChanged;
        Loaded += (_, _) =>
        {
            QueryBox.Focus();
            ScrollSelectionIntoView();
        };
    }

    internal QuickOpenViewModel Model { get; }

    /// <summary>Text typed behind Ctrl+P before this window had the keyboard (ADR 0887).</summary>
    internal void TypeAhead(string text) => HeldTyping.Put(QueryBox, text);

    protected override void OnClosed(EventArgs e)
    {
        Model.CloseRequested -= OnCloseRequested;
        Model.PropertyChanged -= OnModelPropertyChanged;
        Model.Dispose();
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
                OpenSelected();
                break;
        }
    }

    private void OnOpenClick(object sender, RoutedEventArgs e) => OpenSelected();

    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        OpenSelected();
    }

    private async void OnOpenFolderClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await Model.OpenFolderAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Open Folder from Quick Open failed");
        }
    }

    /// <summary>The view model closes the window (through <see cref="QuickOpenViewModel.CloseRequested"/>) before it opens the file.</summary>
    private async void OpenSelected()
    {
        // Until the file is shown, the document window keeps what is typed out of the document the user is leaving (ADR 0887).
        WindowEditorHost? host = IsActive && Model.SelectedItem is not null ? WindowEditorHost.Find(Owner) : null;
        try
        {
            if (host is not null) host.WaitForFile(Model.SelectedItem!.FullPath);
            Task opening = Model.OpenSelectedAsync();
            host?.Keyboard.RestorePageFocus(); // this window is closed by now, and its owner active
            await opening.ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            // OpenSelectedAsync reports open failures itself; anything else must not crash the process from async void.
            _log.LogError(ex, "Opening a file from Quick Open failed");
        }
        finally
        {
            if (host is not null) await host.EndWaitingAsync().ConfigureAwait(true);
        }
    }

    private void OnCloseRequested(object? sender, EventArgs e) => CloseOnce();

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QuickOpenViewModel.SelectedItem))
        {
            ScrollSelectionIntoView();
        }
    }

    private void ScrollSelectionIntoView()
    {
        if (Model.SelectedItem is { } item)
        {
            FileList.ScrollIntoView(item);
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
