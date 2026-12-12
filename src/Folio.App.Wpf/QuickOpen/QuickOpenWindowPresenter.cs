using System.Windows;
using Folio.App.Wpf.Services;
using Folio.ViewModels.QuickOpen;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.QuickOpen;

/// <summary>
/// <see cref="IQuickOpenPresenter"/>: one <see cref="QuickOpenWindow"/>, owned by the window the user used last (ADR 0540).
/// Shown through <see cref="ShellActivation"/> so automation and UI tests never take the keyboard (ADR 0114); a person at the
/// keyboard gets the window activated with the box focused. Opening it again replaces the model of the open window.
/// </summary>
internal sealed class QuickOpenWindowPresenter(Func<Window?> owner, ILogger log) : IQuickOpenPresenter
{
    private QuickOpenWindow? _window;

    /// <summary>The open window, or null.</summary>
    public QuickOpenWindow? Window => _window;

    public void Show(QuickOpenViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        if (_window is { } existing)
        {
            // Already open: close it and show the new model, so the list is built for the current window and folder.
            existing.Close();
        }

        var window = new QuickOpenWindow(viewModel, log);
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
