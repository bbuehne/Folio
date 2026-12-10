namespace Folio.ViewModels.Shell;

/// <summary>A one-line text question (a new name in the workspace tree).</summary>
/// <param name="Title">Dialog title.</param>
/// <param name="Message">What to enter.</param>
/// <param name="InitialText">Pre-filled text.</param>
/// <param name="ConfirmText">Label of the confirming button, for example "Rename".</param>
/// <param name="Validate">Returns why the text cannot be used (shown under the box, confirm disabled), or null when it can.</param>
/// <param name="SelectionLength">How much of <paramref name="InitialText"/> is selected from its start (a file name without its extension); -1 for all.</param>
public sealed record TextPromptRequest(
    string Title,
    string Message,
    string InitialText,
    string ConfirmText,
    Func<string, string?>? Validate = null,
    int SelectionLength = -1);

/// <summary>
/// The shell services the workspace tree needs beyond <see cref="IDialogService"/> (folio-y2u.1): a folder picker, a text prompt
/// and showing a file in File Explorer. Separate from <see cref="IDialogService"/> so its existing fakes stay as they are.
/// </summary>
public interface IWorkspaceShell
{
    /// <summary>Shows the folder picker; returns the chosen folder, or null when cancelled.</summary>
    Task<string?> PickFolderAsync(string? initialDirectory);

    /// <summary>Asks for one line of text; returns it, or null when cancelled.</summary>
    Task<string?> PromptTextAsync(TextPromptRequest request);

    /// <summary>Opens File Explorer on the folder of <paramref name="path"/> with it selected; false when the shell failed.</summary>
    bool RevealInExplorer(string path);
}
