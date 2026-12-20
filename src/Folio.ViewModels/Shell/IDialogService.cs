namespace Folio.ViewModels.Shell;

/// <summary>The answer to the unsaved-changes prompt (SPEC 5.1).</summary>
public enum UnsavedChangesChoice
{
    /// <summary>Save every listed document, then continue.</summary>
    Save = 0,

    /// <summary>Discard the changes and continue.</summary>
    DontSave,

    /// <summary>Stop; nothing is closed.</summary>
    Cancel,
}

/// <summary>One entry in the unsaved-changes prompt.</summary>
/// <param name="Title">Tab title, for example "notes.md" or "Untitled-1".</param>
/// <param name="FilePath">Full path, or null for an untitled document.</param>
public sealed record UnsavedDocument(string Title, string? FilePath);

/// <summary>A file type group in a file picker, for example <c>("Markdown", ["md", "markdown"])</c>. Extensions have no dot.</summary>
public sealed record FileTypeFilter(string Name, IReadOnlyList<string> Extensions);

/// <summary>Parameters for the Open dialog.</summary>
public sealed record OpenFileRequest(IReadOnlyList<FileTypeFilter> Filters, string? InitialDirectory = null);

/// <summary>Parameters for the Save As dialog.</summary>
/// <param name="SuggestedFileName">File name pre-filled in the dialog.</param>
/// <param name="InitialDirectory">Folder to start in, or null for the shell's default.</param>
/// <param name="Filters">Type groups; the first one matches the document's own format.</param>
public sealed record SaveFileRequest(string SuggestedFileName, string? InitialDirectory, IReadOnlyList<FileTypeFilter> Filters)
{
    /// <summary>The dialog title; null for "Save As".</summary>
    public string? Title { get; init; }
}

/// <summary>A yes/no question where "yes" does something the user may regret.</summary>
/// <param name="Title">Dialog title.</param>
/// <param name="Message">The question.</param>
/// <param name="ConfirmText">Label of the confirming button, for example "Revert".</param>
public sealed record ConfirmRequest(string Title, string Message, string ConfirmText);

/// <summary>One answer in a <see cref="ChoiceRequest"/>.</summary>
/// <param name="Id">Stable id returned when it is chosen (also the automation id suffix: <c>Choice_{Id}</c>).</param>
/// <param name="Label">Button text.</param>
public sealed record ChoiceOption(string Id, string Label);

/// <summary>A question with a short list of answers (the encoding and line-ending pickers, ADR 0220, 0221).</summary>
/// <param name="Title">Dialog title.</param>
/// <param name="Message">What is being chosen, and the current state.</param>
/// <param name="Options">The answers, in display order.</param>
public sealed record ChoiceRequest(string Title, string Message, IReadOnlyList<ChoiceOption> Options)
{
    /// <summary>The label of the button that answers nothing (null is returned); "Cancel" unless set ("Close" for About Folio).</summary>
    public string CancelText { get; init; } = "Cancel";
}

/// <summary>
/// Every dialog the view models need. Implementations show native UI and complete when the user has
/// answered; they never throw for "the user said no" (that is a return value). The WPF shell wraps its
/// windows and common dialogs.
/// </summary>
public interface IDialogService
{
    /// <summary>
    /// Asks what to do with unsaved changes. One prompt lists every dirty document of a batch (closing a
    /// window or exiting the app), never one prompt per document.
    /// </summary>
    Task<UnsavedChangesChoice> PromptUnsavedChangesAsync(IReadOnlyList<UnsavedDocument> documents);

    /// <summary>Shows the Open dialog; returns the chosen full paths, or an empty list when cancelled.</summary>
    Task<IReadOnlyList<string>> PickOpenFilesAsync(OpenFileRequest request);

    /// <summary>Shows the Save As dialog (including its own overwrite confirmation); returns the chosen full path, or null when cancelled.</summary>
    Task<string?> PickSaveFileAsync(SaveFileRequest request);

    /// <summary>Asks a yes/no question; true means the user confirmed.</summary>
    Task<bool> ConfirmAsync(ConfirmRequest request);

    /// <summary>Asks the user to pick one of <see cref="ChoiceRequest.Options"/>; returns its id, or null when cancelled.</summary>
    Task<string?> PickChoiceAsync(ChoiceRequest request);

    /// <summary>Shows an error message the user must acknowledge.</summary>
    Task ShowErrorAsync(string title, string message);
}
