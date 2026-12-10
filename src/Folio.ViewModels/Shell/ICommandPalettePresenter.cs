using Folio.ViewModels.Commands;

namespace Folio.ViewModels.Shell;

/// <summary>
/// Shows the command palette (ADR 0165) over the window the user used last. At most one exists: <see cref="Show"/>
/// while it is open brings it forward. The palette closes itself on Escape, on losing focus and after a command ran.
/// </summary>
public interface ICommandPalettePresenter
{
    /// <summary>Shows (or activates) the palette for <paramref name="viewModel"/>.</summary>
    void Show(CommandPaletteViewModel viewModel);
}
