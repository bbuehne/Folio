using System.Windows;
using System.Windows.Threading;
using Folio.App.Wpf.Dialogs;
using Folio.ViewModels.Shell;

namespace Folio.App.Wpf.Services;

/// <summary>
/// <see cref="IExternalLinkPrompt"/> for WPF (ADR 0857): a <see cref="ShellDialog"/> over the window in use. Cancel is what Enter,
/// Escape and Space do, and the other buttons have no access key and accept a click only after a moment, so a key press or click
/// meant for the page cannot confirm it.
/// </summary>
internal sealed class ExternalLinkPrompt(Func<Window?> owner) : IExternalLinkPrompt
{
    public async Task<ExternalLinkChoice> AskAsync(ExternalLinkRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        // The request comes from a window message of the web view's mailbox: its handler returns before the modal loop starts.
        await Dispatcher.Yield(DispatcherPriority.Normal);
        return Show(owner(), request);
    }

    /// <summary>Shows the dialog modally and returns the answer.</summary>
    internal static ExternalLinkChoice Show(Window? owner, ExternalLinkRequest request)
    {
        List<DialogButton> buttons = [new DialogButton("Open", "OpenLinkButton", ExternalLinkChoice.Open) { IsGuarded = true }];
        if (request.AlwaysLabel is { } always)
        {
            buttons.Add(new DialogButton(always, "AlwaysOpenLinkButton", ExternalLinkChoice.AlwaysOpenSite) { IsGuarded = true });
        }

        buttons.Add(new DialogButton("Cancel", "CancelButton", ExternalLinkChoice.Cancel, IsDefault: true, IsCancel: true));
        return (ExternalLinkChoice)ShellDialog.ShowWithAddress(
            owner, request.Title, request.Message, new DialogAddress(request.Heading, request.Address), buttons);
    }
}
