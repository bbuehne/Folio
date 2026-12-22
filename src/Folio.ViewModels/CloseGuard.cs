using Folio.ViewModels.Shell;

namespace Folio.ViewModels;

/// <summary>
/// The one implementation of the "unsaved changes" flow (SPEC 5.1), shared by closing a tab, closing a
/// window and exiting the app so all three behave the same way.
/// </summary>
internal static class CloseGuard
{
    /// <summary>
    /// How long closing waits for the pages to hand over edits they have not sent (ADR 0854). A page answers in milliseconds; one that
    /// does not is hung, and closing must not wait long for it. All tabs are asked at once.
    /// </summary>
    public static readonly TimeSpan DrainBound = TimeSpan.FromSeconds(1);

    /// <summary>The wait for a document over <see cref="LargeDocumentChars"/>: its page hashes the whole text to answer.</summary>
    public static readonly TimeSpan LargeDrainBound = TimeSpan.FromSeconds(5);

    /// <summary>Above this many characters <see cref="LargeDrainBound"/> applies.</summary>
    public const int LargeDocumentChars = 5_000_000;

    /// <summary>
    /// Brings every edit the pages of <paramref name="tabs"/> have not sent yet into Core, so the dirty flags are true. Returns the
    /// tabs whose page did not confirm in time: their last typing may be missing from Core. Never shows UI. UI thread.
    /// </summary>
    /// <param name="tabs">The tabs to ask.</param>
    /// <param name="bound">One wait for every tab instead of the usual ones.</param>
    public static async Task<IReadOnlyList<DocumentTabViewModel>> DrainAsync(IReadOnlyList<DocumentTabViewModel> tabs, TimeSpan? bound = null)
    {
        (DocumentTabViewModel Tab, Task<bool> Drained)[] pending =
        [
            .. tabs.Where(t => t.PageLink is not null)
                .Select(t => (t, t.PageLink!.DrainAsync(bound ?? (t.Document.Text.Length > LargeDocumentChars ? LargeDrainBound : DrainBound)))),
        ];
        await Task.WhenAll(pending.Select(p => p.Drained)).ConfigureAwait(true);
        return [.. pending.Where(p => !p.Drained.Result).Select(p => p.Tab)];
    }

    /// <summary>
    /// Asks whether to close although the editors of <paramref name="tabs"/> did not confirm what they hold. True when there are none
    /// or the user agrees.
    /// </summary>
    public static async Task<bool> ConfirmUnansweredAsync(IReadOnlyList<DocumentTabViewModel> tabs, IDialogService dialogs) =>
        tabs.Count == 0 || await dialogs.ConfirmAsync(new ConfirmRequest(
            "The editor does not answer",
            "Folio could not check whether everything you typed last in " + string.Join(", ", tabs.Select(t => $"\"{t.Title}\""))
            + " has reached it. If you close now, the last few characters may be lost.",
            "Close anyway")).ConfigureAwait(true);

    /// <summary>
    /// Returns true when it is fine to discard <paramref name="tabs"/>' open state. Clean tabs are ignored;
    /// if any are dirty, ONE prompt lists them all. Save saves them in order and stops at the first one that
    /// does not save (failure or a cancelled Save As), returning false and leaving every tab as it is; read-only files get
    /// one message offering Save As or Cancel (ADR 0809);
    /// tabs saved before the stop stay saved. Don't save returns true. Cancel returns false.
    /// The pages first hand over what they have not sent (<see cref="DrainAsync"/>); a clean tab whose page does not answer in time
    /// is asked about (<see cref="ConfirmUnansweredAsync"/>), a dirty one is in the prompt anyway.
    /// </summary>
    public static async Task<bool> ConfirmAsync(
        IReadOnlyList<DocumentTabViewModel> tabs,
        IDialogService dialogs,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<DocumentTabViewModel> unanswered = await DrainAsync(tabs).ConfigureAwait(true);
        if (!await ConfirmUnansweredAsync([.. unanswered.Where(t => !t.IsDirty)], dialogs).ConfigureAwait(true))
        {
            return false;
        }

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
                return await SaveBatch.SaveAsync(dirty, dialogs, allowSkip: false, cancellationToken).ConfigureAwait(true);
            default:
                return false;
        }
    }
}
