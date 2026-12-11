using System.Windows;
using Folio.ViewModels.Welcome;

namespace Folio.App.Wpf.Welcome;

/// <summary>
/// The first-run Welcome (ADR 0731): a thin view over <see cref="WelcomeViewModel"/>. Done applies the choices (the model
/// writes settings.json and raises <see cref="WelcomeViewModel.CloseRequested"/>); Not now, Escape and the title bar close
/// the window without writing anything.
/// </summary>
public partial class WelcomeWindow : Window
{
    internal WelcomeWindow(WelcomeViewModel model)
    {
        Model = model;
        DataContext = model;
        InitializeComponent();
        Folio.App.Wpf.Display.InterfaceScaling.Attach(this, scaleSize: true); // ADR 0734
        model.CloseRequested += OnCloseRequested;
    }

    internal WelcomeViewModel Model { get; }

    protected override void OnClosed(EventArgs e)
    {
        Model.CloseRequested -= OnCloseRequested;
        base.OnClosed(e);
    }

    private void OnCloseRequested(object? sender, EventArgs e) => Close();

    private void OnNotNowClick(object sender, RoutedEventArgs e) => Close();
}
