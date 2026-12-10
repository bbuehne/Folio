using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Text;
using Microsoft.Extensions.Logging;
using DocumentEdit = Folio.Core.Documents.TextEdit;

namespace Folio.ViewModels.Editor;

/// <summary>
/// What the external-change service needs from the page that shows a tab (ADR 0347): apply an automatic reload without ever
/// discarding user input, and open the diff view. Implemented by <see cref="BridgeSession"/>; set on
/// <see cref="DocumentTabViewModel.PageLink"/> while a page is attached.
/// </summary>
internal interface IEditorPageLink
{
    /// <summary>
    /// Brings the tab to <paramref name="reloaded"/> (the file as decoded from disk) through the page. Applied in the page first
    /// and taken into Core only from the page's echo, so a keystroke that races the reload is kept and the reload is abandoned
    /// (<see cref="ReloadOutcome.BufferDirty"/>). Call on the UI thread.
    /// </summary>
    Task<ReloadOutcome> ApplyReloadAsync(TextDocument reloaded, CancellationToken cancellationToken);

    /// <summary>Opens the diff view (<see cref="BridgeSession.OpenDiffAsync"/>).</summary>
    Task<bool> OpenDiffAsync(string diskText, string? diskLabel, CancellationToken cancellationToken);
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

    private PendingReload? _pendingReload;

    private static bool HighlightsReloadOf(TextDocument reloaded) => reloaded.Text.Length <= MaxHighlightedReloadChars;

    /// <inheritdoc cref="IEditorPageLink.ApplyReloadAsync"/>
    /// <remarks>
    /// <para>Unlike every other Core change (revert, line-ending commands), which Core applies first and then pushes
    /// (ADR 0131), a reload goes to the page first as one <c>doc.applyEdits</c> (reason <c>reload</c>, highlight, keep scroll)
    /// whose edits are the line diff from Core's text to the disk text (<see cref="LineDiff"/>). Core replaces its snapshot
    /// with the reloaded document (exact bytes, encoding, terminators) only when the page's echo arrives. Until then Core still
    /// holds the text the page shows, so a user edit that the page made before it saw the reload is a normal edit for Core;
    /// the page answers the reload with <c>conflict</c> and the reload is abandoned.</para>
    /// <para>Outcomes: <see cref="ReloadOutcome.Applied"/>; <see cref="ReloadOutcome.BufferDirty"/> when the buffer had or got
    /// unsaved edits; <see cref="ReloadOutcome.Busy"/> when a doc.open, resync or another host edit is in flight (retry later);
    /// <see cref="ReloadOutcome.Failed"/> on a bridge error. Without an open page Core takes the reload directly; the next
    /// <c>doc.open</c> carries it.</para>
    /// </remarks>
    public async Task<ReloadOutcome> ApplyReloadAsync(TextDocument reloaded, CancellationToken cancellationToken = default)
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

        if (_endpoint is not { IsReady: true } endpoint || !_documentOpen)
        {
            if (_openingVersion is not null && _endpoint is { IsReady: true })
            {
                return ReloadOutcome.Busy; // A doc.open with the older text is on its way; reload after it landed.
            }

            // No page holds the document: Core is all there is, and the next doc.open carries the reloaded text.
            _tab.ApplyReload(reloaded);
            return ReloadOutcome.Applied;
        }

        if (IsBusyForReload())
        {
            return ReloadOutcome.Busy;
        }

        TextDocument current = _tab.Document;
        IReadOnlyList<DocumentEdit> edits = current.Text.Length + reloaded.Text.Length > 256 * 1024
            ? await Task.Run(() => LineDiff.ComputeEdits(current, reloaded), cancellationToken).ConfigureAwait(true)
            : LineDiff.ComputeEdits(current, reloaded);

        // The world may have moved while the diff ran.
        if (_disposed)
        {
            return ReloadOutcome.Busy;
        }

        if (_tab.IsDirty)
        {
            return ReloadOutcome.BufferDirty;
        }

        if (!ReferenceEquals(_tab.Document, current) || !_documentOpen || IsBusyForReload())
        {
            return ReloadOutcome.Busy;
        }

        if (edits.Count == 0)
        {
            // Same lines: only terminators or the encoding differ. The page's LF view is already right, so Core can take the
            // reload at once; a user edit in flight has ranges that are just as valid against the reloaded lines.
            _tab.ApplyReload(reloaded);
            return ReloadOutcome.Applied;
        }

        DocumentEdit[] batch = [.. edits];
        var pending = new PendingReload(batch, current, reloaded);
        _pendingReload = pending;
        _pendingHostBatches.Enqueue(batch);
        try
        {
            await endpoint.RequestAsync(BridgeMessages.DocApplyEdits, new DocApplyEditsPayload
            {
                DocId = DocId,
                BaseVersion = _version,
                Edits = BridgeTextEdits.ToWireEdits(batch),
                Reason = ApplyEditsReason.Reload,
                Highlight = HighlightsReloadOf(reloaded),
                KeepScroll = true,
            }, cancellationToken).ConfigureAwait(true);
        }
        catch (BridgeException e) when (e.Code == ErrorCode.Conflict)
        {
            // The page's model moved (the user typed) before it saw the reload; the edit already reached Core.
            Forget(pending);
            _log.LogInformation("Reload of {Title} abandoned: the editor changed first (user edit kept: {Kept})", _tab.Title, pending.OvertakenByUser);
            return _tab.IsDirty ? ReloadOutcome.BufferDirty : ReloadOutcome.Busy;
        }
        catch (Exception e) when (e is BridgeException or InvalidOperationException or ObjectDisposedException or OperationCanceledException)
        {
            Forget(pending);
            _log.LogWarning("Reload of {Title} through the editor failed: {Message}", _tab.Title, e.Message);
            return _tab.IsDirty ? ReloadOutcome.BufferDirty : ReloadOutcome.Failed;
        }

        if (pending.Applied)
        {
            return ReloadOutcome.Applied;
        }

        if (!ReferenceEquals(_pendingReload, pending) || _disposed)
        {
            // A reopen or a new page load replaced it; the page shows Core's (older) text.
            return _tab.IsDirty ? ReloadOutcome.BufferDirty : ReloadOutcome.Busy;
        }

        // The page applied the edits but sent no echo (ADR 0122 says it must). Core takes the reload and the page is rebuilt
        // from Core, as for any host edit without its echo.
        Forget(pending);
        if (ReferenceEquals(_tab.Document, pending.Base))
        {
            TakeIntoCore(pending);
        }

        await ReopenFromCoreAsync("doc.applyEdits for a reload was answered without its doc.changed echo").ConfigureAwait(true);
        return ReferenceEquals(_tab.Document, pending.Reloaded) ? ReloadOutcome.Applied : ReloadOutcome.Busy;
    }

    /// <summary>True when the only host batch in flight is the reload's: Core has not changed for it yet.</summary>
    private bool IsOnlyPendingReload() =>
        _pendingReload is { } reload && _pendingHostBatches.Count == 1 && ReferenceEquals(_pendingHostBatches.Peek(), reload.Batch);

    private bool IsBusyForReload() =>
        _openingVersion is not null
        || Volatile.Read(ref _resyncing) == 1
        || _pendingHostBatches.Count > 0
        || _pendingReload is not null
        || !ReferenceEquals(_pageDocument, _tab.Document);

    /// <summary>The page echoed the reload's edits: Core takes the reloaded document (exact encoding and terminators).</summary>
    private void TakeReload(PendingReload reload)
    {
        _pendingReload = null;
        if (!ReferenceEquals(_tab.Document, reload.Base))
        {
            // Cannot happen while the page answers conflicts for edits made on an older model; if it does, Core wins.
            _ = ReopenFromCoreAsync("Folio's copy changed while a reload was being applied");
            return;
        }

        TakeIntoCore(reload);
    }

    private void TakeIntoCore(PendingReload reload)
    {
        _applyingFromPage = true; // the page already shows it: nothing to push back
        try
        {
            _tab.ApplyReload(reload.Reloaded);
        }
        finally
        {
            _applyingFromPage = false;
        }

        SendEolIfChanged(reload.Base, _tab.Document);
        _pageDocument = _tab.Document;
        reload.Applied = true;
    }

    private void Forget(PendingReload pending)
    {
        if (ReferenceEquals(_pendingReload, pending))
        {
            _pendingReload = null;
        }

        if (_pendingHostBatches.Contains(pending.Batch))
        {
            DocumentEdit[][] rest = [.. _pendingHostBatches.Where(b => !ReferenceEquals(b, pending.Batch))];
            _pendingHostBatches.Clear();
            foreach (DocumentEdit[] b in rest)
            {
                _pendingHostBatches.Enqueue(b);
            }
        }
    }

    /// <summary>A reload sent to the page and not yet echoed.</summary>
    private sealed class PendingReload(DocumentEdit[] batch, TextDocument baseDocument, TextDocument reloaded)
    {
        public DocumentEdit[] Batch { get; } = batch;

        /// <summary>Core's snapshot the edits were computed from.</summary>
        public TextDocument Base { get; } = baseDocument;

        public TextDocument Reloaded { get; } = reloaded;

        /// <summary>Core took the reload (the echo arrived).</summary>
        public bool Applied { get; set; }

        /// <summary>A user edit made on the pre-reload text reached Core while the reload was in flight.</summary>
        public bool OvertakenByUser { get; set; }
    }
}
