using Folio.ViewModels.TabColors;

namespace Folio.ViewModels.Shell;

/// <summary>
/// Shows the Tab Color dialog (folio-7s4, ADR 0823) over the window that holds the tab. Modeless and owned, like Quick Open, so
/// automation and the no-activate mode never take the keyboard. At most one exists: <see cref="Show"/> while it is open replaces it.
/// </summary>
public interface ITabColorDialogPresenter
{
    /// <summary>Shows the dialog for <paramref name="viewModel"/>.</summary>
    void Show(TabColorDialogViewModel viewModel);
}
