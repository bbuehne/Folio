using System.Windows;
using Folio.App.Wpf.Services;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.CommandPalette;

/// <summary>
/// <see cref="ICommandPalettePresenter"/>: one <see cref="CommandPaletteWindow"/>, owned by the window the user used last
/// (ADR 0165). Shown through <see cref="ShellActivation"/> so automation and UI tests never take the keyboard (ADR 0114);
/// a person at the keyboard gets the window activated with the filter box focused.
/// </summary>
internal sealed class CommandPaletteWindowPresenter(Func<Window?> owner, ILogger log) : ICommandPalettePresenter
{
    private CommandPaletteWindow? _window;

    /// <summary>The open window, or null.</summary>
    public CommandPaletteWindow? Window => _window;

    public void Show(CommandPaletteViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        if (_window is { } existing)
        {
            // Already open: bring it forward and start from a clean list (the new model is simply dropped).
            existing.Model.Query = string.Empty;
            existing.Model.Refresh();
            _ = ShellActivation.TryActivate(existing); // never in no-activate mode or a quiet start (ADR 0114, folio-8gx.7)

            return;
        }

        var window = new CommandPaletteWindow(viewModel, log);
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
        _ = ShellActivation.TryActivate(window); // never in no-activate mode or a quiet start (ADR 0114, folio-8gx.7)
    }
}
