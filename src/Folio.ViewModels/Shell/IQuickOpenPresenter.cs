using Folio.ViewModels.QuickOpen;

namespace Folio.ViewModels.Shell;

/// <summary>
/// Shows Quick Open (SPEC 5.7, ADR 0540) over the window the user used last. At most one exists: <see cref="Show"/> while it is
/// open brings it forward with the new model. It closes itself on Escape, on losing focus and after a file was chosen.
/// </summary>
public interface IQuickOpenPresenter
{
    /// <summary>Shows (or activates) Quick Open for <paramref name="viewModel"/>; the presenter disposes the model when it closes.</summary>
    void Show(QuickOpenViewModel viewModel);
}
