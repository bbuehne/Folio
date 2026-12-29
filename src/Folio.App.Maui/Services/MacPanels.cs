using Folio.App.Maui.Views;
using Folio.ViewModels;
using Folio.ViewModels.Commands;
using Folio.ViewModels.QuickOpen;
using Folio.ViewModels.Shell;
using Folio.ViewModels.TabColors;
using Microsoft.Extensions.Logging;
using UIKit;

namespace Folio.App.Maui.Services;

/// <summary>
/// Go to File (ADR 0886), the command palette (ADR 0893) and Tab Color (ADR 0907): one <see cref="OverlayPanel"/> at a time. The first two are
/// inside the window the user used last, Tab Color in the one that has the tab. Main thread.
/// </summary>
internal sealed class MacPanels(Func<FolioWindow?> front, Func<DocumentTabViewModel, FolioWindow?> windowOf, ILogger log)
    : IQuickOpenPresenter, ICommandPalettePresenter, ITabColorDialogPresenter
{
    private OverlayPanel? _open;

    public void Show(QuickOpenViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        if (!Show(front, window => new QuickOpenPanel(viewModel, window.OpenKeepingKeysAsync, log))) viewModel.Dispose();
    }

    public void Show(CommandPaletteViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        Show(front, _ => new CommandPalettePanel(viewModel, log));
    }

    public void Show(TabColorDialogViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        Show(() => windowOf(viewModel.Tab), _ => new TabColorPanel(viewModel));
    }

    /// <summary>Puts the panel away, if one is there; the text gets the keyboard back.</summary>
    public void Close() => _open?.Close();

    private bool Show(Func<FolioWindow?> place, Func<FolioWindow, OverlayPanel> create)
    {
        Close();
        if (place() is not { } window || (window.Handler?.PlatformView as UIWindow)?.RootViewController?.View is not { } room)
        {
            log.LogWarning("A panel found no window to appear in");
            return false;
        }

        OverlayPanel panel = create(window);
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
