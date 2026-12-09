using Folio.ViewModels.Shell;

namespace Folio.ViewModels;

/// <summary>
/// The one implementation of the "unsaved changes" flow (SPEC 5.1), shared by closing a tab, closing a
/// window and exiting the app so all three behave the same way.
/// </summary>
internal static class CloseGuard
{
    /// <summary>
    /// Returns true when it is fine to discard <paramref name="tabs"/>' open state. Clean tabs are ignored;
    /// if any are dirty, ONE prompt lists them all. Save saves them in order and stops at the first one that
    /// does not save (failure or a cancelled Save As), returning false and leaving every tab as it is;
    /// tabs saved before the stop stay saved. Don't save returns true. Cancel returns false.
    /// </summary>
    public static async Task<bool> ConfirmAsync(
        IReadOnlyList<DocumentTabViewModel> tabs,
        IDialogService dialogs,
        CancellationToken cancellationToken)
    {
        DocumentTabViewModel[] dirty = [.. tabs.Where(t => t.IsDirty)];
        if (dirty.Length == 0)
        {
            return true;
        }

        UnsavedChangesChoice choice = await dialogs
            .PromptUnsavedChangesAsync([.. dirty.Select(t => new UnsavedDocument(t.Title, t.FilePath))])
            .ConfigureAwait(true);

        switch (choice)
        {
            case UnsavedChangesChoice.DontSave:
                return true;
            case UnsavedChangesChoice.Save:
                foreach (DocumentTabViewModel tab in dirty)
                {
                    if (!await tab.SaveAsync(cancellationToken).ConfigureAwait(true))
                    {
                        return false;
                    }
                }

                return true;
            default:
                return false;
        }
    }
}
