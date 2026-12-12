using System.Windows;
using Folio.App.Wpf.Services;
using Folio.ViewModels.Welcome;

namespace Folio.App.Wpf.Welcome;

/// <summary>
/// <see cref="IWelcomePresenter"/>: one non-modal <see cref="WelcomeWindow"/>, owned by the window the user used last
/// (ADR 0731). Shown through <see cref="ShellActivation"/>: on a real first run it is activated (the user just ran Setup,
/// which started Folio, so Folio coming forward is expected); automation and UI tests never take the keyboard (ADR 0114).
/// </summary>
internal sealed class WelcomeWindowPresenter(Func<Window?> owner) : IWelcomePresenter
{
    private WelcomeWindow? _window;
    private TaskCompletionSource? _closed;

    public Task ShowAsync(WelcomeViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (_window is { } existing && _closed is { } open && ReferenceEquals(existing.Model, model))
        {
            if (existing.WindowState == WindowState.Minimized)
            {
                ShellActivation.Restore(existing);
            }

            _ = ShellActivation.TryActivate(existing); // never in no-activate mode or a quiet start (ADR 0114, folio-8gx.7)

            return open.Task;
        }

        var window = new WelcomeWindow(model);
        if (owner() is { IsLoaded: true } parent)
        {
            window.Owner = parent;
        }

        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_window, window))
            {
                _window = null;
                _closed = null;
            }

            closed.TrySetResult();
        };
        _window = window;
        _closed = closed;
        ShellActivation.Show(window);
        return closed.Task;
    }
}
