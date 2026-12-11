using System.Windows;
using Folio.ViewModels.Settings;

namespace Folio.App.Wpf.Settings;

/// <summary>
/// The settings window (ADR 0161): a thin view over <see cref="SettingsViewModel"/>. Changes apply as they are made.
/// Closing the window disposes the model.
/// </summary>
public partial class SettingsWindow : Window
{
    internal SettingsWindow(SettingsViewModel model)
    {
        Model = model;
        DataContext = model;
        InitializeComponent();
        Folio.App.Wpf.Display.InterfaceScaling.Attach(this, scaleSize: true); // ADR 0734
    }

    internal SettingsViewModel Model { get; }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        Model.Dispose();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
