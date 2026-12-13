using System.Windows;
using Folio.App.Wpf.Services;
using Folio.ViewModels.Shell;
using Folio.ViewModels.TabColors;

namespace Folio.App.Wpf.TabColors;

/// <summary>
/// <see cref="ITabColorDialogPresenter"/>: one modeless <see cref="TabColorDialog"/>, owned by the window the user used last (ADR 0823).
/// Shown through <see cref="ShellActivation"/> like Quick Open, so automation and UI tests never take the keyboard; a person at the
/// keyboard gets it activated. Opening it again replaces the open one.
/// </summary>
internal sealed class TabColorDialogPresenter(Func<Window?> owner) : ITabColorDialogPresenter
{
    private TabColorDialog? _window;

    /// <summary>The open dialog, or null.</summary>
    public TabColorDialog? Window => _window;

    public void Show(TabColorDialogViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        _window?.Close();
        var window = new TabColorDialog(viewModel);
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
        _ = ShellActivation.TryActivate(window); // never in no-activate mode or a quiet start (ADR 0114)
    }
}
