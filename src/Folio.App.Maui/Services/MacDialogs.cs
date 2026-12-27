using Folio.ViewModels;
using Folio.ViewModels.Settings;
using Folio.ViewModels.Shell;
using UIKit;
using OpenFileRequest = Folio.ViewModels.Shell.OpenFileRequest;

namespace Folio.App.Maui.Services;

/// <summary>Questions as Mac alerts, files through the Mac's own Open and Save panels. Main thread.</summary>
internal sealed class MacDialogs(Func<UIWindow?> window) : IDialogService, ISettingsPresenter, IExternalLinkPrompt
{
    public async Task<UnsavedChangesChoice> PromptUnsavedChangesAsync(IReadOnlyList<UnsavedDocument> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        bool one = documents.Count == 1;
        string title = one ? $"Do you want to save the changes to \"{documents[0].Title}\"?" : $"Do you want to save the changes to {documents.Count} documents?";
        string message = (one ? string.Empty : string.Join("\n", documents.Select(d => d.Title)) + "\n\n") + "Your changes are lost if you don't save them.";
        int answer = await AskAsync(title, message, [(one ? "Save" : "Save All", UIAlertActionStyle.Default), ("Don't Save", UIAlertActionStyle.Destructive), ("Cancel", UIAlertActionStyle.Cancel)], cancel: 2).ConfigureAwait(true);
        return answer switch { 0 => UnsavedChangesChoice.Save, 1 => UnsavedChangesChoice.DontSave, _ => UnsavedChangesChoice.Cancel };
    }

    public Task<IReadOnlyList<string>> PickOpenFilesAsync(OpenFileRequest request) => MacAppKit.PickOpenFilesAsync(request.InitialDirectory);

    public Task<string?> PickSaveFileAsync(SaveFileRequest request) =>
        MacAppKit.PickSaveFileAsync(request.Title, request.SuggestedFileName, request.InitialDirectory);

    public async Task<bool> ConfirmAsync(ConfirmRequest request) =>
        await AskAsync(request.Title, request.Message, [(request.ConfirmText, UIAlertActionStyle.Default), ("Cancel", UIAlertActionStyle.Cancel)], cancel: 1).ConfigureAwait(true) == 0;

    public async Task<string?> PickChoiceAsync(ChoiceRequest request)
    {
        (string, UIAlertActionStyle)[] buttons = [.. request.Options.Select(o => (o.Label, UIAlertActionStyle.Default)), (request.CancelText, UIAlertActionStyle.Cancel)];
        int answer = await AskAsync(request.Title, request.Message, buttons, cancel: request.Options.Count).ConfigureAwait(true);
        return answer < request.Options.Count ? request.Options[answer].Id : null;
    }

    /// <summary>Escape cancels and no button is the default, so a key meant for the page cannot open the link.</summary>
    public async Task<ExternalLinkChoice> AskAsync(ExternalLinkRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        List<(string, UIAlertActionStyle)> buttons = [("Open", UIAlertActionStyle.Default)];
        if (request.AlwaysLabel is { } always) buttons.Add((always, UIAlertActionStyle.Default));
        buttons.Add(("Cancel", UIAlertActionStyle.Cancel));
        int cancel = buttons.Count - 1;
        int answer = await AskAsync(request.Title, $"{request.Heading}\n\n{request.Address}\n\n{request.Message}", [.. buttons], cancel, preferred: null).ConfigureAwait(true);
        return answer == cancel ? ExternalLinkChoice.Cancel : answer == 0 ? ExternalLinkChoice.Open : ExternalLinkChoice.AlwaysOpenSite;
    }

    public Task ShowErrorAsync(string title, string message) => AskAsync(title, message, [("OK", UIAlertActionStyle.Default)], cancel: 0);

    public void Show(SettingsViewModel viewModel) =>
        _ = ShowErrorAsync("Settings", "The Mac version has no Settings window yet. Folio follows the settings.json file in its data folder.");

    /// <summary>True while a question is open in the window in use: a menu command must wait for the answer.</summary>
    public bool IsAsking => window()?.RootViewController?.PresentedViewController is UIAlertController { IsBeingDismissed: false };

    /// <summary>The index of the button pressed; <paramref name="cancel"/> when no window can show the question.</summary>
    private async Task<int> AskAsync(string title, string message, (string Text, UIAlertActionStyle Style)[] buttons, int cancel, int? preferred = 0)
    {
        UIViewController? top = window()?.RootViewController;
        while (top?.PresentedViewController is { IsBeingDismissed: false } shown) top = shown;
        if (top is null) return cancel;

        var answer = new TaskCompletionSource<int>();
        UIAlertController alert = UIAlertController.Create(title, message, UIAlertControllerStyle.Alert);
        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            UIAlertAction action = UIAlertAction.Create(buttons[i].Text, buttons[i].Style, _ => answer.TrySetResult(index));
            alert.AddAction(action);
            if (i == preferred) alert.PreferredAction = action;
        }

        top.PresentViewController(alert, true, null);
        int result = await answer.Task.ConfigureAwait(true);
        // Let the alert go away before the caller closes its window or asks the next question.
        await Task.Yield();
        return result;
    }
}
