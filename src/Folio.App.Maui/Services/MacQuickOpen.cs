using Folio.App.Maui.Views;
using Folio.ViewModels.QuickOpen;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using UIKit;

namespace Folio.App.Maui.Services;

/// <summary>Go to File: one <see cref="QuickOpenPanel"/>, inside the window the user used last (ADR 0886). Main thread.</summary>
internal sealed class MacQuickOpen(Func<FolioWindow?> front, ILogger log) : IQuickOpenPresenter
{
    private QuickOpenPanel? _open;

    public void Show(QuickOpenViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        Close();
        if (front() is not { } window || (window.Handler?.PlatformView as UIWindow)?.RootViewController?.View is not { } room)
        {
            viewModel.Dispose();
            log.LogWarning("Go to File found no window to appear in");
            return;
        }

        var panel = new QuickOpenPanel(viewModel, window.OpenKeepingKeysAsync, log);
        panel.Closed += () =>
        {
            if (ReferenceEquals(_open, panel)) _open = null;
            window.TakeKeyboard();
        };
        _open = panel;
        window.LeaveKeyboard();
        panel.ShowIn(room);
    }

    /// <summary>Puts the panel away, if it is there; the text gets the keyboard back.</summary>
    public void Close() => _open?.Close();
}
