using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Microsoft.Extensions.Logging;
using DocumentEdit = Folio.Core.Documents.TextEdit;

namespace Folio.ViewModels.Editor;

/// <summary>
/// Reopening the page from Core after a fault (ADR 0513, folio-ea2). The page and Core were found out of step, so the page is
/// rebuilt with <c>doc.open</c>; no keystroke may be lost on the way:
/// <list type="number">
/// <item>The page's text is read first (<c>doc.getText</c>). Every <c>doc.changed</c> the page sent before its answer reaches the
/// UI thread before the answer: those that fit Core's version are applied as usual, the others are part of the text read.</item>
/// <item>That text is folded into Core as a user edit (<see cref="FoldPageText"/>): what the page has and Core lacks is applied,
/// moved past whatever Core has and the page lacks; if both changed the same text, the page's text wins and a message says so.
/// After a page error (ADR 0120) the page's own change is not user input and is not folded.</item>
/// <item>While the <c>doc.open</c> with Core's text is on its way the page still shows its old model. An edit made on it
/// (<see cref="OnLateDocChanged"/>) is applied to Core against the text just read, and reaches the new model by
/// <see cref="Converge"/> once the page answered.</item>
/// <item>A <c>doc.open</c> that fails is sent once more, after the page's text was read again; then the page is reported as failed
/// and locked (<see cref="OpenFailure"/>, ADR 0854).</item>
/// <item>Only when the page's text cannot be read (or an edit cannot be placed) can typing be missing; then a message says so.</item>
/// </list>
/// </summary>
public sealed partial class BridgeSession
{
    /// <summary>The page's old model while a reopen's <c>doc.open</c> is on its way: its text as Core knows it and its version.</summary>
    private (TextDocument Page, long Version)? _lateModel;

    /// <summary>User edits seen during the current reopen that Core could not take and that are not in the text it read.</summary>
    private int _unplacedEdits;

    /// <summary>Counts page loads (<see cref="HelloAsync"/>): a reopen started for an older load stops.</summary>
    private long _loadGeneration;

    /// <summary>
    /// Re-sends <c>doc.open</c> with Core's text because the page is out of step (ADR 0513). With <paramref name="takePageText"/>
    /// the page's text is first folded into Core (the editor's text is what the user sees, ARCHITECTURE 4.3); without it (a page
    /// error, a read-only document) Core's text is shown again. Either way edits typed while it runs are kept. A failed open is sent
    /// again <paramref name="retries"/> times, then the page counts as failed. UI thread.
    /// </summary>
    private async Task ReopenFromCoreAsync(string reason, bool takePageText = true, int retries = 1)
    {
        if (_disposed || _endpoint is not { IsReady: true } endpoint)
        {
            return;
        }

        if (Interlocked.Exchange(ref _resyncing, 1) == 1)
        {
            return; // One resync at a time; it reads the page after this point, so it covers what triggered this call too.
        }

        long generation = _loadGeneration;
        _unplacedEdits = 0;
        _log.LogWarning("Reloading the editor of {Title} from Folio's copy: {Reason}", _tab.Title, reason);
        try
        {
            for (int attempt = 0; ; attempt++)
            {
                PageTextState read = await TakePageTextAsync(endpoint, takePageText, CancellationToken.None).ConfigureAwait(true);
                if (_disposed || generation != _loadGeneration)
                {
                    return; // A new page load sends its own doc.open from Core.
                }

                // Whatever was in flight was answered before the text (the page answers in order); what is left had no answer.
                _corePush = null;
                _pageEdit = null;
                _echoTakenFromReply = null;
                if (read != PageTextState.Taken)
                {
                    PlaceEarlyEditsWithoutPage();
                    _lateModel = null; // its text is unknown: an edit still made on it cannot be placed
                }

                DocOpenPayload payload = BuildOpenPayload();
                string failure;
                try
                {
                    DocOpenResult result = await endpoint.RequestAsync(BridgeMessages.DocOpen, payload).ConfigureAwait(true);
                    if (generation == _loadGeneration)
                    {
                        _lateModel = null;
                        OnDocumentOpened(result.Version);
                    }

                    return;
                }
                catch (Exception e) when (e is BridgeException or InvalidOperationException or ObjectDisposedException)
                {
                    _log.LogWarning("Reloading the editor of {Title} failed: {Message}", _tab.Title, e.Message);
                    if (_disposed || generation != _loadGeneration || !endpoint.IsReady || e is not BridgeException { Code: not ErrorCode.Cancelled })
                    {
                        return; // The page went away. A reload or crash recovery sends its own doc.open from Core, which holds every edit it took.
                    }

                    failure = e.Message;
                }

                if (attempt >= retries)
                {
                    await GiveUpOpeningAsync(endpoint, failure).ConfigureAwait(true);
                    return;
                }
            }
        }
        finally
        {
            int unplaced = _unplacedEdits;
            _unplacedEdits = 0;
            if (generation == _loadGeneration)
            {
                if (OpenFailure is null)
                {
                    _lateModel = null; // a page that failed keeps it: it still shows that model
                }

                Interlocked.Exchange(ref _resyncing, 0);
                Converge(); // edits made on the old model while the doc.open was on its way
                ReplayEarlyEdits(); // edits made on the new model before its open was acknowledged
            }

            if (unplaced > 0 && !_disposed)
            {
                ReportUnplacedEdits(unplaced);
            }

            SignalIdle();
            SignalOpen();
        }
    }

    /// <summary>
    /// Takes the page's text into Core as a user edit (ADR 0513). The base is the text Core last knew the page had
    /// (<paramref name="known"/>): what the page has beyond it is the user's, what Core has beyond it is Folio's. The user's part is
    /// moved past Folio's (<see cref="HostEditRebase"/>); when the two touch the same text Core takes the page's text and a message
    /// says so. Returns the page model's text. UI thread.
    /// </summary>
    private TextDocument FoldPageText(string pageLf, TextDocument known)
    {
        TextDocument core = _tab.Document;
        string coreLf = LfText.Of(core);
        if (string.Equals(coreLf, pageLf, StringComparison.Ordinal))
        {
            return core;
        }

        string knownLf = LfText.Of(known);
        DocumentEdit? fromPage = LfText.Diff(knownLf, pageLf);
        if (fromPage is null)
        {
            return known; // The page has nothing Core lacks; Core is ahead and the doc.open shows it.
        }

        _applyingFromPage = true;
        try
        {
            DocumentEdit? fromCore = LfText.Diff(knownLf, coreLf);
            if (fromCore is null)
            {
                // Core holds the known text (in the LF view): the page's part applies as it is.
                _tab.ApplyEdits([fromPage]);
                _log.LogWarning("Took text from the editor of {Title} that Folio's copy did not have before reloading the editor", _tab.Title);
                return _tab.Document;
            }

            if (HostEditRebase.TryShiftPast([fromPage], fromCore, out DocumentEdit[] shifted))
            {
                _tab.ApplyEdits(shifted);
                _log.LogWarning("Took text from the editor of {Title} that Folio's copy did not have, moved past Folio's own change, before reloading the editor", _tab.Title);
                return known.ApplyEdits([fromPage]);
            }

            // Both changed the same text. The editor's text is what the user sees: Core takes it.
            _tab.ApplyEdits([LfText.Diff(coreLf, pageLf)!]);
            _log.LogWarning("The editor of {Title} and Folio's copy both changed the same text while out of step; Folio took the editor's text", _tab.Title);
            string title = _tab.Title;
            _dispatcher.Post(() => _ = _dialogs.ShowErrorAsync(
                $"Your edit to \"{title}\" was kept",
                "The editor and Folio's copy of this document were out of step, and Folio had changed the same lines. Folio took the editor's text, so your edit is kept and Folio's change to those lines was not applied. Check the document before you save."));
            return _tab.Document;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            _log.LogError("Taking the editor's text of {Title} into Folio's copy failed: {Message}", _tab.Title, e.Message);
            _unplacedEdits++;
            return DocumentWithLf(known, pageLf);
        }
        finally
        {
            _applyingFromPage = false;
        }
    }

    /// <summary>
    /// A <c>doc.changed</c> from the page's old model while a reopen's <c>doc.open</c> is on its way (ADR 0513): applied to Core
    /// against the text the reopen read, so the <see cref="Converge"/> after the open brings it to the new model.
    /// </summary>
    private void OnLateDocChanged(DocChangedPayload change, (TextDocument Page, long Version) late)
    {
        if (change.Origin == ChangeOrigin.Host)
        {
            _log.LogDebug("Ignored a host echo {Version} from the old editor model of {Title}", change.Version, _tab.Title);
            return;
        }

        if (change.BaseVersion != late.Version)
        {
            _unplacedEdits++;
            _log.LogWarning("Could not place doc.changed {BaseVersion}->{Version} from the old editor model of {Title} (expected base {Expected})",
                change.BaseVersion, change.Version, _tab.Title, late.Version);
            return;
        }

        try
        {
            _applyingFromPage = true;
            TextDocument after = ApplyUserEdits(change, late.Page);
            _lateModel = (after, change.Version);
            _log.LogInformation("Kept a {Origin} edit of {Title} made while the editor was being reloaded", change.Origin, _tab.Title);
        }
        catch (Exception e) when (e is BridgeException or ArgumentException or InvalidOperationException)
        {
            _unplacedEdits++;
            _log.LogError("Could not apply doc.changed {Version} from the old editor model of {Title}: {Message}", change.Version, _tab.Title, e.Message);
        }
        finally
        {
            _applyingFromPage = false;
        }
    }

    /// <summary>A user edit was not applied because the page is out of step; the reopen's fold normally takes it from the page's text.</summary>
    private void NoteUnappliedEdit(DocChangedPayload change)
    {
        if (Volatile.Read(ref _resyncing) == 1)
        {
            _unplacedEdits++;
            _log.LogDebug("doc.changed {Version} ({Origin}) of {Title} is taken from the editor's text by the reload", change.Version, change.Origin, _tab.Title);
        }
    }

    /// <summary>Tells the user that typing may be missing: the page's text could not be read or an edit could not be placed.</summary>
    private void ReportUnplacedEdits(int count)
    {
        _log.LogError("{Count} edit(s) from the editor of {Title} could not be taken into Folio's copy while the editor was reloaded", count, _tab.Title);
        string title = _tab.Title;
        _dispatcher.Post(() => _ = _dialogs.ShowErrorAsync(
            $"Some typing in \"{title}\" may be missing",
            "The editor and Folio's copy of this document were out of step, and the editor was reloaded with Folio's copy before it could report everything you typed. Check the end of what you typed last and type it again if it is missing."));
    }

    /// <summary>A document whose LF view is <paramref name="lf"/>: <paramref name="basis"/> with the lines that differ replaced.</summary>
    private static TextDocument DocumentWithLf(TextDocument basis, string lf) =>
        LfText.Diff(LfText.Of(basis), lf) is { } edit ? basis.ApplyEdits([edit]) : basis;
}
