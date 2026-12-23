using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Text;
using Microsoft.Extensions.Logging;
using DocumentEdit = Folio.Core.Documents.TextEdit;

namespace Folio.ViewModels.Editor;

/// <summary>
/// Host edits: every change of the text that does not come from the page (ARCHITECTURE 4.1, ADR 0510-0512, folio-4mr).
/// Nothing here ever discards a user edit:
/// <list type="bullet">
/// <item>Replacements the user or the change monitor asked for (Revert, Reopen with Encoding, Reload) go to the page first
/// (<see cref="ReplaceThroughPageAsync"/>); Core takes them from the echo, so a keystroke that races them reaches a Core that
/// still holds the text it was typed on. The replacement is then abandoned, never the keystroke.</item>
/// <item>Any other Core change (Change Line Endings, a change made while the page was loading) is pushed to the page
/// afterwards (<see cref="Converge"/>). A user edit typed on the page's older text is rebased past the pushed edit
/// (<see cref="HostEditRebase"/>); if it touches the same text, the user's edit wins and Folio's change to those lines is
/// dropped, with a message.</item>
/// </list>
/// </summary>
public sealed partial class BridgeSession
{
    private readonly List<TaskCompletionSource> _idleWaiters = [];

    /// <summary>The Core-first edit sent to the page and not yet echoed (at most one host edit is in flight).</summary>
    private CorePush? _corePush;

    /// <summary>The page-first replacement sent to the page and not yet echoed.</summary>
    private PageEdit? _pageEdit;

    /// <summary>A <c>doc.applyEdits</c> reply that was taken as its echo because the echo had not come (base, version); the
    /// echo, should it still arrive, is ignored.</summary>
    private (long BaseVersion, long Version)? _echoTakenFromReply;

    private ApplyEditsReason _pushReason = ApplyEditsReason.Reload;
    private bool _pushHighlight;

    /// <summary>
    /// True when a page-first edit can be sent now: the page holds the document, nothing else is in flight, and the page's text
    /// is Core's (UI thread).
    /// </summary>
    private bool IsIdleForHostEdit =>
        _documentOpen
        && _openingVersion is null
        && Volatile.Read(ref _resyncing) == 0
        && _corePush is null
        && _pageEdit is null
        && ReferenceEquals(_pageDocument, _tab.Document);

    /// <inheritdoc cref="IEditorPageLink.ReplaceThroughPageAsync"/>
    Task<PageEditOutcome> IEditorPageLink.ReplaceThroughPageAsync(PageReplacement replacement, CancellationToken cancellationToken) =>
        ReplaceThroughPageAsync(replacement, cancellationToken);

    /// <summary>
    /// Sends <paramref name="replacement"/> to the page first (ADR 0347, 0511): one <c>doc.applyEdits</c> with the line diff from
    /// <see cref="PageReplacement.ExpectedBase"/> to <see cref="PageReplacement.Target"/> (<see cref="LineDiff"/>) against Core's
    /// version. Core is not changed until the echo, and then only if it still holds the expected base; a user edit that arrives
    /// first is applied to Core as usual, the page answers <c>conflict</c>, and the outcome is
    /// <see cref="PageEditOutcome.Overtaken"/>. Without a page that holds the document the commit runs at once.
    /// </summary>
    internal async Task<PageEditOutcome> ReplaceThroughPageAsync(PageReplacement replacement, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        while (true)
        {
            if (_disposed)
            {
                return PageEditOutcome.Busy;
            }

            if (!ReferenceEquals(_tab.Document, replacement.ExpectedBase))
            {
                return PageEditOutcome.Overtaken;
            }

            if (_endpoint is not { IsReady: true } || (!_documentOpen && _openingVersion is null))
            {
                // No page holds the document (or the page has not asked for it yet): Core is all there is, and the next
                // doc.open carries the result.
                replacement.Commit();
                return PageEditOutcome.Applied;
            }

            if (IsIdleForHostEdit)
            {
                break;
            }

            if (!replacement.WaitWhileBusy || !await WaitForIdleAsync(cancellationToken).ConfigureAwait(true))
            {
                return PageEditOutcome.Busy;
            }
        }

        TextDocument current = replacement.ExpectedBase;
        TextDocument target = replacement.Target;
        // Edits already known (an append, ADR 0846) skip the line diff of the whole text.
        IReadOnlyList<DocumentEdit> edits = replacement.Edits is { } known
            ? known
            : current.Text.Length + target.Text.Length > 256 * 1024
            ? await Task.Run(() => LineDiff.ComputeEdits(current, target), cancellationToken).ConfigureAwait(true)
            : LineDiff.ComputeEdits(current, target);

        // The world may have moved while the diff ran.
        if (_disposed)
        {
            return PageEditOutcome.Busy;
        }

        if (!ReferenceEquals(_tab.Document, current))
        {
            return PageEditOutcome.Overtaken;
        }

        if (!IsIdleForHostEdit || _endpoint is not { IsReady: true } endpoint)
        {
            return replacement.WaitWhileBusy ? await ReplaceThroughPageAsync(replacement, cancellationToken).ConfigureAwait(true) : PageEditOutcome.Busy;
        }

        if (edits.Count == 0)
        {
            // Same lines: only terminators or the encoding differ. The page's LF view is already right, so Core can take it
            // at once; a user edit in flight has ranges that are just as valid against the new lines.
            CommitFromPage(replacement.Commit, current);
            return PageEditOutcome.Applied;
        }

        DocumentEdit[] batch = [.. edits];
        var edit = new PageEdit(batch, current, target, replacement.Commit, _version);
        _pageEdit = edit;
        DocApplyEditsResult result;
        try
        {
            result = await endpoint.RequestAsync(BridgeMessages.DocApplyEdits, new DocApplyEditsPayload
            {
                DocId = DocId,
                BaseVersion = edit.BaseVersion,
                Edits = BridgeTextEdits.ToWireEdits(batch),
                Reason = replacement.Reason,
                Highlight = replacement.Highlight,
                KeepScroll = true,
                FollowEnd = replacement.FollowEnd ? true : null,
            }, cancellationToken).ConfigureAwait(true);
        }
        catch (BridgeException e) when (e.Code == ErrorCode.Conflict)
        {
            // The page's model moved before it saw the edit: the user typed, and that edit already reached Core.
            bool overtaken = edit.Overtaken;
            Forget(edit);
            _log.LogInformation("{Reason} of {Title} abandoned: the editor changed first (user edit kept: {Kept})", replacement.Reason, _tab.Title, overtaken);
            if (!overtaken && ReferenceEquals(_tab.Document, current))
            {
                // The page moved without telling Core: out of step.
                await ReopenFromCoreAsync("the page answered a replacement with a conflict but sent no edit").ConfigureAwait(true);
                return PageEditOutcome.Busy;
            }

            Converge();
            return PageEditOutcome.Overtaken;
        }
        catch (Exception e) when (e is BridgeException or InvalidOperationException or ObjectDisposedException or OperationCanceledException)
        {
            Forget(edit);
            _log.LogWarning("{Reason} of {Title} through the editor failed: {Message}", replacement.Reason, _tab.Title, e.Message);
            Converge();
            return edit.Overtaken ? PageEditOutcome.Overtaken : PageEditOutcome.Failed;
        }

        if (edit.Outcome is { } outcome)
        {
            return outcome;
        }

        if (!ReferenceEquals(_pageEdit, edit) || _disposed)
        {
            // A reopen or a new page load replaced it; the page shows Core's text.
            return ReferenceEquals(_tab.Document, current) ? PageEditOutcome.Busy : PageEditOutcome.Overtaken;
        }

        // The page applied the edits (its reply says so) but its echo has not come; ADR 0122 says the echo comes first. The reply
        // carries the page's version, so it stands for the echo (ADR 0510); a late echo is then ignored.
        _log.LogWarning("doc.applyEdits for {Title} was answered before its doc.changed echo; taking the reply as the echo", _tab.Title);
        _echoTakenFromReply = (edit.BaseVersion, result.Version);
        CompletePageEdit(edit, result.Version, result.Version);
        return edit.Outcome ?? PageEditOutcome.Busy;
    }

    /// <summary>Completes when nothing is in flight any more, or after <see cref="BridgeSessionOptions.HostEditIdleTimeout"/>
    /// (false). UI thread.</summary>
    private async Task<bool> WaitForIdleAsync(CancellationToken cancellationToken)
    {
        DateTime deadline = DateTime.UtcNow + _options.HostEditIdleTimeout;
        while (!_disposed && (_documentOpen || _openingVersion is not null) && !IsIdleForHostEdit)
        {
            TimeSpan left = deadline - DateTime.UtcNow;
            if (left <= TimeSpan.Zero)
            {
                _log.LogWarning("The editor of {Title} stayed busy for {Timeout}; a change from Folio was not made", _tab.Title, _options.HostEditIdleTimeout);
                return false;
            }

            var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _idleWaiters.Add(signal);
            try
            {
                await signal.Task.WaitAsync(left, cancellationToken).ConfigureAwait(true);
            }
            catch (TimeoutException)
            {
                // Checked again above.
            }
            finally
            {
                _idleWaiters.Remove(signal);
            }
        }

        return true;
    }

    /// <summary>Wakes <see cref="WaitForIdleAsync"/> callers so they look again, and sends comment marks and issues that waited (UI thread).</summary>
    private void SignalIdle()
    {
        SendCommentMarks();
        SendIssues();
        if (_idleWaiters.Count == 0)
        {
            return;
        }

        foreach (TaskCompletionSource signal in _idleWaiters.ToArray())
        {
            signal.TrySetResult();
        }
    }

    /// <summary>Runs a replacement's commit without sending the change back to the page, which already shows it.</summary>
    private void CommitFromPage(Action commit, TextDocument pageHad)
    {
        _applyingFromPage = true;
        try
        {
            commit();
        }
        finally
        {
            _applyingFromPage = false;
        }

        if (pageHad.IsText != _tab.Document.IsText)
        {
            SendFormatChanged();
        }

        SendEolIfChanged(pageHad, _tab.Document);
        _pageDocument = _tab.Document;
        SendImage(); // a picture's text never changes, so this is where a rewritten one comes by
        SignalIdle();
    }

    /// <summary>The page echoed (or answered) a page-first edit: Core takes the target if it still holds the base.</summary>
    private void CompletePageEdit(PageEdit edit, long version, long altVersionId)
    {
        if (ReferenceEquals(_pageEdit, edit))
        {
            _pageEdit = null;
        }

        _version = version;
        _altVersionId = altVersionId;
        if (ReferenceEquals(_tab.Document, edit.Base))
        {
            try
            {
                CommitFromPage(edit.Commit, edit.Base);
                edit.Outcome = PageEditOutcome.Applied;

                // Loading another version of the file (a reload; a revert of a file that had changed) is an undo step that undo can go
                // back past (q68). Any other edit by Folio belongs to the text it was made on.
                bool newVersion = edit.Target.Disk is { } loaded && !string.Equals(loaded.Sha256, edit.Base.Disk?.Sha256, StringComparison.OrdinalIgnoreCase);
                _tab.TrackOutsideUndo(u =>
                {
                    if (newVersion)
                    {
                        u.Reloaded(version);
                    }
                    else
                    {
                        u.Edited(version);
                    }
                });
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or IOException)
            {
                _log.LogError("Taking a change of {Title} into Folio's copy failed: {Message}", _tab.Title, e.Message);
                edit.Outcome = PageEditOutcome.Failed;
                _pageDocument = edit.Target;
                Converge(); // the page shows the target; bring it back to Core
            }
        }
        else
        {
            // Core changed under the page by something that is not a page edit (Change Line Endings while a reload was on its
            // way). Core keeps its state; the page, which now shows the target's lines, is brought back to Core (ADR 0511).
            _log.LogInformation("A change of {Title} reached the editor after Folio's copy had moved on; the editor follows Folio's copy", _tab.Title);
            edit.Outcome = PageEditOutcome.Overtaken;
            _pageDocument = edit.Target;
            Converge();
        }

        SignalVersion();
        SignalIdle();
    }

    private void Forget(PageEdit edit)
    {
        if (ReferenceEquals(_pageEdit, edit))
        {
            _pageEdit = null;
        }

        SignalIdle();
    }

    /// <summary>
    /// Brings the page to Core's text when they differ and nothing else is in flight (ADR 0510): one <c>doc.applyEdits</c> with
    /// the minimal edit from the page's text to Core's (<see cref="LfText.Diff"/>). Called after every Core change that did not
    /// come from the page and whenever a host edit resolves. UI thread.
    /// </summary>
    private void Converge()
    {
        if (_disposed
            || _endpoint is not { IsReady: true } endpoint
            || !_documentOpen
            || _openingVersion is not null
            || Volatile.Read(ref _resyncing) == 1
            || _corePush is not null
            || _pageEdit is not null
            || _pageDocument is not { } page)
        {
            return; // Picked up when whatever is in flight resolves (or by the next doc.open).
        }

        TextDocument current = _tab.Document;
        if (ReferenceEquals(page, current))
        {
            SignalIdle();
            return;
        }

        DocumentEdit? edit = LfText.Diff(LfText.Of(page), LfText.Of(current));
        if (edit is null)
        {
            _pageDocument = current; // Only terminators or the encoding changed: the page's LF view is already right.
            SignalIdle();
            return;
        }

        var push = new CorePush([edit], current, _version);
        _corePush = push;
        ApplyEditsReason reason = _pushReason;
        bool highlight = _pushHighlight;
        _pushReason = ApplyEditsReason.Reload;
        _pushHighlight = false;
        _ = SendPushAsync(endpoint, push, reason, highlight);
    }

    private async Task SendPushAsync(BridgeEndpoint endpoint, CorePush push, ApplyEditsReason reason, bool highlight)
    {
        DocApplyEditsResult result;
        try
        {
            result = await endpoint.RequestAsync(BridgeMessages.DocApplyEdits, new DocApplyEditsPayload
            {
                DocId = DocId,
                BaseVersion = push.BaseVersion,
                Edits = BridgeTextEdits.ToWireEdits(push.Batch),
                Reason = reason,
                Highlight = highlight,
                KeepScroll = true,
            }).ConfigureAwait(true);
        }
        catch (BridgeException e) when (e.Code == ErrorCode.Conflict && push.Overtaken && ReferenceEquals(_corePush, push))
        {
            // The user typed first; that edit was rebased into Core (or won). Send what is still missing.
            _corePush = null;
            Converge();
            SignalIdle();
            return;
        }
        catch (Exception e) when (e is BridgeException or InvalidOperationException or ObjectDisposedException)
        {
            if (!ReferenceEquals(_corePush, push))
            {
                return; // A reopen or a new page load already replaced it.
            }

            _corePush = null;
            string why = e is BridgeException { Code: ErrorCode.Conflict } ? "the page had moved on (conflict) without sending its edit" : "doc.applyEdits failed: " + e.Message;
            _log.LogWarning("doc.applyEdits to the editor of {Title} failed: {Message}", _tab.Title, e.Message);
            await ReopenFromCoreAsync(why).ConfigureAwait(true); // Core holds every user edit: nothing is lost
            return;
        }

        if (!ReferenceEquals(_corePush, push) || _disposed)
        {
            return; // Echoed (the usual case), or replaced by a reopen or a new page load.
        }

        if (push.Overtaken)
        {
            // The page says it applied the edit, yet a user edit on the older text arrived meanwhile: out of step.
            _corePush = null;
            await ReopenFromCoreAsync("doc.applyEdits succeeded after a racing user edit").ConfigureAwait(true);
            return;
        }

        _log.LogWarning("doc.applyEdits for {Title} was answered before its doc.changed echo; taking the reply as the echo", _tab.Title);
        _echoTakenFromReply = (push.BaseVersion, result.Version);
        CompletePush(push, result.Version, result.Version);
    }

    private void CompletePush(CorePush push, long version, long altVersionId)
    {
        if (ReferenceEquals(_corePush, push))
        {
            _corePush = null;
        }

        _pageDocument = push.Target;
        _version = version;
        _altVersionId = altVersionId;
        _tab.TrackOutsideUndo(u => u.Edited(version));
        SignalVersion();
        Converge(); // Core may have moved on meanwhile
        SignalIdle();
    }

    /// <summary>An <c>origin: host</c> <c>doc.changed</c>: the echo of the edit in flight. Core already holds a Core-first edit
    /// (ADR 0122: only the version is taken); a page-first edit is taken into Core now.</summary>
    private void OnHostEcho(DocChangedPayload change)
    {
        if (_echoTakenFromReply is { } taken && taken.BaseVersion == change.BaseVersion && taken.Version == change.Version)
        {
            _echoTakenFromReply = null; // Its reply already counted for it.
            return;
        }

        if (change.BaseVersion == _version && _corePush is { } push)
        {
            CompletePush(push, change.Version, change.AltVersionId);
            return;
        }

        if (change.BaseVersion == _version && _pageEdit is { } edit)
        {
            CompletePageEdit(edit, change.Version, change.AltVersionId);
            return;
        }

        _ = ReopenFromCoreAsync($"unexpected host echo {change.BaseVersion}->{change.Version} at Core version {_version}");
    }

    /// <summary>
    /// A user, undo or redo <c>doc.changed</c> based on Core's version. When Core holds the page's text it is applied as is.
    /// When Core is ahead of the page (a pushed edit not yet echoed), the edit is rebased past the difference; if it touches
    /// the same text the user's edit wins (ADR 0510). Either way it is never dropped.
    /// </summary>
    private void ApplyPageEdit(DocChangedPayload change) => _pageDocument = ApplyUserEdits(change, _pageDocument);

    /// <summary>
    /// Applies a user, undo or redo <c>doc.changed</c> whose ranges refer to <paramref name="page"/> (the text the page model
    /// held, as Core knows it; null when Core holds it) to Core, rebased past whatever Core has that the page lacks (ADR 0510).
    /// Returns the page model's text after the edit. Used for the open page and for the old model of a reopen (ADR 0513).
    /// </summary>
    private TextDocument ApplyUserEdits(DocChangedPayload change, TextDocument? page)
    {
        IReadOnlyList<DocumentEdit> edits = BridgeTextEdits.ToDocumentEdits(change.Changes);
        TextDocument core = _tab.Document;
        if (page is null || ReferenceEquals(page, core))
        {
            _tab.ApplyEdits(edits);
            return _tab.Document;
        }

        DocumentEdit? ahead = LfText.Diff(LfText.Of(page), LfText.Of(core));
        if (ahead is null)
        {
            // Core differs only in terminators or encoding (Change Line Endings): the ranges are as valid against Core.
            _tab.ApplyEdits(edits);
            return _tab.Document;
        }

        TextDocument pageAfter = page.ApplyEdits(edits);
        if (HostEditRebase.TryShiftPast(edits, ahead, out DocumentEdit[] shifted))
        {
            _tab.ApplyEdits(shifted);
            _log.LogInformation("Kept a {Origin} edit of {Title} that raced a change from Folio (moved past it)", change.Origin, _tab.Title);
            return pageAfter;
        }

        // The user edited the text Folio's change replaces. The user's edit wins: Core takes the page's text, so Folio's change
        // to those lines is not applied (and the edit in flight is answered with a conflict).
        DocumentEdit? toPage = LfText.Diff(LfText.Of(core), LfText.Of(pageAfter));
        if (toPage is not null)
        {
            _tab.ApplyEdits([toPage]);
        }

        _log.LogWarning("A {Origin} edit of {Title} touched the lines a change from Folio was replacing; the user's edit was kept and Folio's change to those lines dropped", change.Origin, _tab.Title);
        string title = _tab.Title;
        _dispatcher.Post(() => _ = _dialogs.ShowErrorAsync(
            $"Your edit to \"{title}\" was kept",
            "Folio was changing the same lines when you typed. Your edit is kept, and Folio's change to those lines was not applied. Check the document before you save."));
        return _tab.Document;
    }

    /// <summary>A Core-first edit in flight: <see cref="Target"/> is the Core snapshot the page reaches when it applies <see cref="Batch"/>.</summary>
    private sealed class CorePush(DocumentEdit[] batch, TextDocument target, long baseVersion)
    {
        public DocumentEdit[] Batch { get; } = batch;

        public TextDocument Target { get; } = target;

        public long BaseVersion { get; } = baseVersion;

        /// <summary>A user edit made on the page's older text reached Core first; the page answers with a conflict.</summary>
        public bool Overtaken { get; set; }
    }

    /// <summary>A page-first replacement sent to the page and not yet echoed (ADR 0347, 0511).</summary>
    private sealed class PageEdit(DocumentEdit[] batch, TextDocument baseDocument, TextDocument target, Action commit, long baseVersion)
    {
        public DocumentEdit[] Batch { get; } = batch;

        /// <summary>Core's snapshot the edits were computed from.</summary>
        public TextDocument Base { get; } = baseDocument;

        public TextDocument Target { get; } = target;

        public Action Commit { get; } = commit;

        public long BaseVersion { get; } = baseVersion;

        /// <summary>Set once the echo (or the reply standing for it) was handled.</summary>
        public PageEditOutcome? Outcome { get; set; }

        /// <summary>A user edit made on the base text reached Core while the edit was in flight.</summary>
        public bool Overtaken { get; set; }
    }
}
