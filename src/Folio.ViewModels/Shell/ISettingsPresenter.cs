using Folio.ViewModels.Settings;

namespace Folio.ViewModels.Shell;

/// <summary>
/// Shows the settings window (ADR 0161). At most one exists: <see cref="Show"/> for a model that is already shown brings
/// that window forward. The shell disposes the model when its window closes.
/// </summary>
public interface ISettingsPresenter
{
    /// <summary>Shows (or activates) the settings window for <paramref name="viewModel"/>.</summary>
    void Show(SettingsViewModel viewModel);
}
