using Folio.Core.Bridge.Protocol;
using Folio.Core.Changes;
using Folio.Core.Documents;

namespace Folio.ViewModels.Editor;

/// <summary>
/// What the tab needs from the page that shows it (ADR 0347, 0511): replace the text without ever discarding user input,
/// and open the diff view. Implemented by <see cref="BridgeSession"/>; set on <see cref="DocumentTabViewModel.PageLink"/> while
/// a page is attached.
/// </summary>
internal interface IEditorPageLink
{
    /// <summary>
    /// Brings the tab to <paramref name="reloaded"/> (the file as decoded from disk) through the page. Applied in the page first
    /// and taken into Core only from the page's echo, so a keystroke that races the reload is kept and the reload is abandoned
    /// (<see cref="ReloadOutcome.BufferDirty"/>). Call on the UI thread.
    /// </summary>
    Task<ReloadOutcome> ApplyReloadAsync(TextDocument reloaded, CancellationToken cancellationToken);

    /// <summary>
    /// Like <see cref="ApplyReloadAsync"/> for a file that only grew (ADR 0846): when Core still holds
    /// <see cref="TextAppend.Base"/>, the page is sent the append's insertion at the end instead of a line diff of the whole text.
    /// Same outcomes and the same rule that a racing keystroke wins.
    /// </summary>
    Task<ReloadOutcome> ApplyAppendAsync(TextDocument reloaded, TextAppend append, CancellationToken cancellationToken) =>
        ApplyReloadAsync(reloaded, cancellationToken);

    /// <summary>
    /// Replaces the whole text the user agreed to replace (Revert, Reopen with Encoding, an explicit Reload) through the page
    /// first (ADR 0511): <see cref="PageReplacement.Commit"/> runs only from the page's echo, and only if Core still holds
    /// <see cref="PageReplacement.ExpectedBase"/>; any edit after that snapshot cancels the replacement and is kept. Call on the
    /// UI thread.
    /// </summary>
    Task<PageEditOutcome> ReplaceThroughPageAsync(PageReplacement replacement, CancellationToken cancellationToken);

    /// <summary>
    /// Brings edits the page has not sent yet into Core (<see cref="BridgeSession.DrainAsync"/>); false when the page did not confirm
    /// within <paramref name="timeout"/>, so Core may lack the last typing.
    /// </summary>
    Task<bool> DrainAsync(TimeSpan timeout) => Task.FromResult(true);

    /// <summary>Opens the diff view (<see cref="BridgeSession.OpenDiffAsync"/>).</summary>
    Task<bool> OpenDiffAsync(string diskText, string? diskLabel, CancellationToken cancellationToken);

    /// <summary>Compares an older version with the live buffer, each change revertible (<see cref="BridgeSession.OpenComparisonAsync"/>, ADR 0868); false when not shown.</summary>
    Task<bool> OpenComparisonAsync(string versionText, string label, CancellationToken cancellationToken) => Task.FromResult(false);

    /// <summary>Hides the page's diff view (<see cref="BridgeSession.CloseDiff"/>).</summary>
    void CloseDiff()
    {
    }

    /// <summary>
    /// Makes the self-contained HTML export of the document (<see cref="BridgeSession.ExportHtmlAsync(ThemeMode?, CancellationToken)"/>,
    /// ADR 0600) in <paramref name="theme"/>, or the page's theme when null (ADR 0614).
    /// </summary>
    Task<HtmlExportAttempt> ExportHtmlAsync(ThemeMode? theme, CancellationToken cancellationToken);

    /// <summary>Copies the rendered selection as rich text (<see cref="BridgeSession.CopyRichSelectionAsync"/>, ADR 0620).</summary>
    Task<RichCopyAttempt> CopyRichSelectionAsync(CancellationToken cancellationToken);

    /// <summary>What the preview shows and its problems (<see cref="BridgeSession.RenderReportAsync"/>, ADR 0713).</summary>
    Task<Folio.Core.Ipc.RenderReport> RenderReportAsync(CancellationToken cancellationToken);

    /// <summary>The page regions shown and the focused one (<see cref="BridgeSession.GetPageRegionsAsync"/>, ADR 0821); null when the page cannot say.</summary>
    Task<Focus.PageRegionsAnswer?> GetPageRegionsAsync(CancellationToken cancellationToken) => Task.FromResult<Focus.PageRegionsAnswer?>(null);

    /// <summary>Gives a page region the keyboard inside the page (<see cref="BridgeSession.FocusPageRegion"/>, ADR 0821); false when it could not be sent.</summary>
    bool FocusPageRegion(Focus.FocusRegion region) => false;

    /// <summary>Shows two versions in the page's read-only diff (<see cref="BridgeSession.OpenVersionDiffAsync"/>, ADR 0833); null when not shown.</summary>
    Task<HistoryViewKind?> OpenVersionDiffAsync(HistoryVersion older, HistoryVersion newer, bool differOnlyInEncoding, CancellationToken cancellationToken) =>
        Task.FromResult<HistoryViewKind?>(null);

    /// <summary>Shows one version read-only in the page (<see cref="BridgeSession.OpenVersionAsync"/>, ADR 0833); null when not shown.</summary>
    Task<HistoryViewKind?> OpenVersionAsync(HistoryVersion version, CancellationToken cancellationToken) => Task.FromResult<HistoryViewKind?>(null);

    /// <summary>Hides the page's version view (<see cref="BridgeSession.CloseHistoryView"/>).</summary>
    void CloseHistoryView()
    {
    }

    /// <summary>Runs an Edit menu command in the page (<see cref="BridgeSession.RunEditAsync"/>, ADR 0851).</summary>
    Task RunEditAsync(EditCommand command, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>The passage a new comment would be about (<see cref="BridgeSession.GetCommentPassageAsync"/>, ADR 0869).</summary>
    Task<CommentPassage> GetCommentPassageAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new CommentPassage(CommentPassageStatus.NotReady, EditPane.Editor));

    /// <summary>Shows the comments as marks (<see cref="BridgeSession.SetCommentMarks"/>, ADR 0869); false when the tab holds another text by now.</summary>
    bool SetCommentMarks(TextDocument document, IReadOnlyList<PlacedComment> comments) => false;
}

/// <summary>A text replacement sent to the page first (ADR 0347, 0511).</summary>
/// <param name="ExpectedBase">The Core snapshot the replacement may discard: what the user confirmed (or, without a
/// confirmation, the text when the action started). Core holding anything else cancels the replacement.</param>
/// <param name="Target">The document Core will hold (decoded from disk: its lines are what the page is sent).</param>
/// <param name="Reason">The <c>doc.applyEdits</c> reason.</param>
/// <param name="Highlight">Whether the page marks the changed lines (only for a reload, ADR 0352).</param>
/// <param name="Commit">Makes Core hold <paramref name="Target"/> with its bookkeeping (baseline, flags). Runs on the UI
/// thread from the echo, or at once when no page holds the document; the page is not sent the change again.</param>
/// <param name="WaitWhileBusy">True for an action the user chose: wait (up to <see cref="BridgeSessionOptions.HostEditIdleTimeout"/>)
/// while a page load or another host edit is in flight. False: answer <see cref="PageEditOutcome.Busy"/> at once.</param>
/// <param name="Edits">Page edits from <paramref name="ExpectedBase"/> to <paramref name="Target"/> already known (an append,
/// ADR 0846); null: the line diff is computed.</param>
/// <param name="FollowEnd">Ask the page to keep the end in view if it was (the tab's Follow end, ADR 0846).</param>
internal sealed record PageReplacement(
    TextDocument ExpectedBase,
    TextDocument Target,
    ApplyEditsReason Reason,
    bool Highlight,
    Action Commit,
    bool WaitWhileBusy,
    IReadOnlyList<Folio.Core.Documents.TextEdit>? Edits = null,
    bool FollowEnd = false);

/// <summary>How a <see cref="PageReplacement"/> ended.</summary>
internal enum PageEditOutcome
{
    /// <summary>Core and the page hold the target.</summary>
    Applied = 0,

    /// <summary>Not applied: the text changed after <see cref="PageReplacement.ExpectedBase"/> (a keystroke, or another
    /// change); that change is kept and nothing was discarded.</summary>
    Overtaken,

    /// <summary>Not applied: the page was loading or busy with another host edit for too long. Nothing changed.</summary>
    Busy,

    /// <summary>Not applied: the bridge failed. Nothing changed in Core.</summary>
    Failed,
}

/// <summary>The automatic reload path of <see cref="BridgeSession"/> (ADR 0347, folio-4mr).</summary>
public sealed partial class BridgeSession
{
    /// <summary>
    /// Reloads of documents longer than this (UTF-16 code units, about 2 MB) are sent without <c>highlight</c>: the page would
    /// otherwise keep a second copy of the whole text for "What changed" (ADR 0352) and mark regions nobody can take in
    /// (ADR 0347).
    /// </summary>
    internal const int MaxHighlightedReloadChars = 1_000_000;

    /// <summary>Whether a reload to <paramref name="reloaded"/> is sent with <c>highlight</c> (ADR 0347, 0352).</summary>
    internal static bool HighlightsReloadOf(TextDocument reloaded) => reloaded.Text.Length <= MaxHighlightedReloadChars;

    /// <inheritdoc cref="IEditorPageLink.ApplyReloadAsync"/>
    /// <remarks>
    /// <para>A reload goes to the page first as one <c>doc.applyEdits</c> (reason <c>reload</c>, highlight, keep scroll) whose
    /// edits are the line diff from Core's text to the disk text (<see cref="LineDiff"/>). Core replaces its snapshot with the
    /// reloaded document (exact bytes, encoding, terminators) only when the page's echo arrives. Until then Core still holds the
    /// text the page shows, so a user edit that the page made before it saw the reload is a normal edit for Core; the page
    /// answers the reload with <c>conflict</c> and the reload is abandoned (<see cref="ReplaceThroughPageAsync"/>).</para>
    /// <para>Outcomes: <see cref="ReloadOutcome.Applied"/>; <see cref="ReloadOutcome.BufferDirty"/> when the buffer had or got
    /// unsaved edits; <see cref="ReloadOutcome.Busy"/> when a doc.open, resync or another host edit is in flight (retry later);
    /// <see cref="ReloadOutcome.Failed"/> on a bridge error. Without an open page Core takes the reload directly; the next
    /// <c>doc.open</c> carries it.</para>
    /// </remarks>
    public Task<ReloadOutcome> ApplyReloadAsync(TextDocument reloaded, CancellationToken cancellationToken = default) =>
        ApplyReloadAsync(reloaded, append: null, cancellationToken);

    /// <inheritdoc cref="IEditorPageLink.ApplyAppendAsync"/>
    public Task<ReloadOutcome> ApplyAppendAsync(TextDocument reloaded, TextAppend append, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(append);
        return ApplyReloadAsync(reloaded, append, cancellationToken);
    }

    private async Task<ReloadOutcome> ApplyReloadAsync(TextDocument reloaded, TextAppend? append, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reloaded);
        if (_disposed)
        {
            return ReloadOutcome.Busy; // The tab's next page (or none) takes it on the retry.
        }

        if (_tab.IsDirty)
        {
            return ReloadOutcome.BufferDirty;
        }

        if (_endpoint is not { IsReady: true } || !_documentOpen)
        {
            if (_openingVersion is not null && _endpoint is { IsReady: true })
            {
                return ReloadOutcome.Busy; // A doc.open with the older text is on its way; reload after it landed.
            }

            // No page holds the document: Core is all there is, and the next doc.open carries the reloaded text.
            _tab.ApplyReload(reloaded);
            return ReloadOutcome.Applied;
        }

        // An append to the text Core holds is sent as its insertion at the end; anything else as the line diff (ADR 0846).
        TextDocument current = _tab.Document;
        IReadOnlyList<Folio.Core.Documents.TextEdit>? edits = append is not null && ReferenceEquals(append.Base, current) ? append.PageEdits : null;
        PageEditOutcome outcome = await ReplaceThroughPageAsync(
            new PageReplacement(current, reloaded, ApplyEditsReason.Reload, HighlightsReloadOf(reloaded), () => _tab.ApplyReload(reloaded), WaitWhileBusy: false, edits, _tab.FollowEnd),
            cancellationToken).ConfigureAwait(true);
        return outcome switch
        {
            PageEditOutcome.Applied => ReloadOutcome.Applied,
            PageEditOutcome.Failed => _tab.IsDirty ? ReloadOutcome.BufferDirty : ReloadOutcome.Failed,
            _ => _tab.IsDirty ? ReloadOutcome.BufferDirty : ReloadOutcome.Busy,
        };
    }
}
