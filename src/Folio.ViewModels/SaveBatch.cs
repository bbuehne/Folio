using Folio.Core;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels;

/// <summary>
/// Saves a list of dirty tabs for Save All, close-with-Save and exit (ADR 0809). A tab whose file is read-only is not
/// a failure to hide: after the writable tabs are saved, ONE message names the read-only files and offers Save As, Skip
/// (Save All only) or Cancel. Nothing is ever written to a read-only file, and a skipped or cancelled tab stays dirty.
/// </summary>
internal static class SaveBatch
{
    /// <summary>The id of the "Save As" answer in the read-only message.</summary>
    internal const string SaveAsChoice = "saveas";

    /// <summary>The id of the "Skip" answer in the read-only message.</summary>
    internal const string SkipChoice = "skip";

    /// <summary>
    /// Saves <paramref name="dirty"/> in order. A tab that does not save for another reason (failed write, cancelled Save As)
    /// stops the batch (the user was told why); tabs saved before it stay saved. Read-only tabs are collected and handled
    /// at the end. Returns true when every tab was saved. A <paramref name="allowSkip"/> of false (closing, exiting)
    /// offers only Save As and Cancel, so the caller never continues past a tab whose text would be lost.
    /// </summary>
    public static async Task<bool> SaveAsync(
        IReadOnlyList<DocumentTabViewModel> dirty,
        IDialogService dialogs,
        bool allowSkip,
        CancellationToken cancellationToken)
    {
        List<DocumentTabViewModel> blocked = [];
        foreach (DocumentTabViewModel tab in dirty)
        {
            if (tab.IsReadOnly)
            {
                blocked.Add(tab);
                continue;
            }

            if (!await tab.SaveAsync(cancellationToken).ConfigureAwait(true))
            {
                if (tab.IsReadOnly)
                {
                    blocked.Add(tab); // became read-only while the batch ran
                    continue;
                }

                return false;
            }
        }

        if (blocked.Count == 0)
        {
            return true;
        }

        string names = string.Join("\n", blocked.Select(t => "  " + (t.FilePath ?? t.Title)));
        string consequence = allowSkip
            ? "Skip leaves them unsaved."
            : "Folio will not close while their changes would be lost.";
        List<ChoiceOption> options = [new(SaveAsChoice, "Save As...")];
        if (allowSkip)
        {
            options.Add(new(SkipChoice, "Skip"));
        }

        string? answer = await dialogs.PickChoiceAsync(new ChoiceRequest(
            "Read-only files cannot be saved",
            $"{(SystemWords.IsMac ? "You do not have permission to write to these files" : "These files have the read-only attribute")}, so Folio did not write to them:\n{names}\n\nSave As writes a copy under a new name. {consequence}",
            options)).ConfigureAwait(true);

        switch (answer)
        {
            case SaveAsChoice:
                foreach (DocumentTabViewModel tab in blocked)
                {
                    if (!await tab.SaveAsAsync(cancellationToken).ConfigureAwait(true))
                    {
                        return false; // cancelled or failed: the tab keeps its text and stays dirty
                    }
                }

                return true;
            default:
                return false; // Skip or Cancel: unsaved tabs stay dirty
        }
    }
}
