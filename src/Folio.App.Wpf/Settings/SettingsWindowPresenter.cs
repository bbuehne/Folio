using System.Windows;
using Folio.App.Wpf.Interop;
using Folio.App.Wpf.Services;
using Folio.Core.Session;
using Folio.ViewModels.Settings;
using Folio.ViewModels.Shell;

namespace Folio.App.Wpf.Settings;

/// <summary>
/// <see cref="ISettingsPresenter"/>: one non-modal <see cref="SettingsWindow"/>, owned by the window the user used last.
/// The window remembers its size, position and maximized state (folio-5vt, ADR 0081 amendment): saved when it closes into
/// <see cref="WindowPlacementStore"/> (app state, not settings.json), fitted onto the current monitors when it opens, and
/// centred on its owner when there is nothing saved. Below the narrow breakpoint a restored size shows the picker layout.
/// Shown through <see cref="ShellActivation"/> so automation and UI tests never take the keyboard (ADR 0114).
/// </summary>
internal sealed class SettingsWindowPresenter(Func<Window?> owner, WindowPlacementStore? placements = null) : ISettingsPresenter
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

        if (placements?.GetFitted(WindowPlacementStore.Settings, MonitorInterop.GetWorkAreas()) is { } placement)
        {
            WindowPlacementTracker.Apply(window, placement);
        }

        if (placements is not null)
        {
            // Closing, not Closed: the window is still loaded and has its size. A minimized window keeps the last saved placement.
            window.Closing += (_, _) =>
            {
                if (WindowPlacementTracker.Read(window) is { } current)
                {
                    _ = placements.Set(WindowPlacementStore.Settings, current);
                }
            };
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
