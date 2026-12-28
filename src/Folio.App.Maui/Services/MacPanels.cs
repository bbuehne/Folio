using Folio.App.Maui.Views;
using Folio.ViewModels.Commands;
using Folio.ViewModels.QuickOpen;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using UIKit;

namespace Folio.App.Maui.Services;

/// <summary>
/// Go to File (ADR 0886) and the command palette (ADR 0893): one <see cref="ChoicePanel"/> at a time, inside the window the user used last.
/// Main thread.
/// </summary>
internal sealed class MacPanels(Func<FolioWindow?> front, ILogger log) : IQuickOpenPresenter, ICommandPalettePresenter
{
    private ChoicePanel? _open;

    public void Show(QuickOpenViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        if (!Show(window => new QuickOpenPanel(viewModel, window.OpenKeepingKeysAsync, log))) viewModel.Dispose();
    }

    public void Show(CommandPaletteViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        Show(_ => new CommandPalettePanel(viewModel, log));
    }

    /// <summary>Puts the panel away, if one is there; the text gets the keyboard back.</summary>
    public void Close() => _open?.Close();

    private bool Show(Func<FolioWindow, ChoicePanel> create)
    {
        Close();
        if (front() is not { } window || (window.Handler?.PlatformView as UIWindow)?.RootViewController?.View is not { } room)
        {
            log.LogWarning("A panel found no window to appear in");
            return false;
        }

        ChoicePanel panel = create(window);
        panel.Closed += () =>
        {
            if (ReferenceEquals(_open, panel)) _open = null;
            window.TakeKeyboard();
        };
        _open = panel;
        window.LeaveKeyboard();
        panel.ShowIn(room);
        return true;
    }
}
