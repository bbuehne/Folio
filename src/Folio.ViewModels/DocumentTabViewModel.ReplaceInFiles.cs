using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.ViewModels.Editor;

namespace Folio.ViewModels;

/// <summary>The tab's side of Replace in Files (folio-5al, ADR 0825).</summary>
public sealed partial class DocumentTabViewModel
{
    /// <summary>
    /// Replace in Files on an open tab: makes <paramref name="target"/> (<paramref name="planned"/> with the ticked replacements)
    /// the buffer, as an edit. Nothing is written to disk; the tab becomes dirty and is saved as usual. With an editor page the
    /// change goes to the page first as one <c>doc.applyEdits</c> batch (reason <c>replaceInFiles</c>), which Monaco records as
    /// one undo step, so Ctrl+Z in the tab undoes it; Core takes it from the page's echo (ADR 0511). Any edit after
    /// <paramref name="planned"/> (the text the preview was made from) cancels it: <see cref="PageEditOutcome.Overtaken"/>.
    /// UI thread.
    /// </summary>
    internal async Task<PageEditOutcome> ApplyReplaceInFilesAsync(TextDocument planned, TextDocument target)
    {
        ArgumentNullException.ThrowIfNull(planned);
        ArgumentNullException.ThrowIfNull(target);
        void Commit() => Replace(target, DocumentChangeCause.Edited);

        if (PageLink is { } page)
        {
            return await page.ReplaceThroughPageAsync(
                new PageReplacement(planned, target, ApplyEditsReason.ReplaceInFiles, Highlight: false, Commit, WaitWhileBusy: true),
                CancellationToken.None).ConfigureAwait(true);
        }

        if (!ReferenceEquals(_document, planned))
        {
            return PageEditOutcome.Overtaken;
        }

        Commit();
        return PageEditOutcome.Applied;
    }
}
