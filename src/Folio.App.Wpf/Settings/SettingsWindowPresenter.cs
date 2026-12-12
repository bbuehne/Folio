using System.Windows;
using Folio.App.Wpf.Services;
using Folio.ViewModels.Settings;
using Folio.ViewModels.Shell;

namespace Folio.App.Wpf.Settings;

/// <summary>
/// <see cref="ISettingsPresenter"/>: one non-modal <see cref="SettingsWindow"/>, owned by the window the user used last.
/// Shown through <see cref="ShellActivation"/> so automation and UI tests never take the keyboard (ADR 0114).
/// </summary>
internal sealed class SettingsWindowPresenter(Func<Window?> owner) : ISettingsPresenter
{
    private SettingsWindow? _window;

    /// <summary>The open window, or null (tests, automation).</summary>
    public SettingsWindow? Window => _window;

    public void Show(SettingsViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        if (_window is { } existing && ReferenceEquals(existing.Model, viewModel))
        {
            if (existing.WindowState == WindowState.Minimized)
            {
                ShellActivation.Restore(existing);
            }

            _ = ShellActivation.TryActivate(existing); // never in no-activate mode or a quiet start (ADR 0114, folio-8gx.7)

            return;
        }

        var window = new SettingsWindow(viewModel);
        if (owner() is { IsLoaded: true } parent)
        {
            window.Owner = parent;
        }

        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_window, window))
            {
                _window = null;
            }
        };
        _window = window;
        ShellActivation.Show(window);
    }
}
