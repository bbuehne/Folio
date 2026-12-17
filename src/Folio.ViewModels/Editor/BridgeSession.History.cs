using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels.Editor;

/// <summary>
/// The read-only version views of local history (folio-d64.1.3, ADR 0833): a diff of two versions of this tab's document, or one
/// version rendered or as text, shown by the page in place of the editor panes. The page keeps the versions in models of its own, so
/// nothing here can change the document, its version or its dirty state, and no edit message exists for these views. The history
/// panel (folio-d64.1.4) decides which versions to send; this is only the thin sending side and the state the page reports back.
/// </summary>
public sealed partial class BridgeSession
{
    private HistoryViewKind? _historyKind;
    private int _historyChangeCount;
    private int _historyCurrentChange;
    private int _historyStateEvents;
    private int _historyOpenRequests;

    /// <summary>What the page's history view shows for this tab, or null while none is open (UI thread). The page's <c>history.state</c>
    /// events keep it current, so it turns null when the user closes the view with Escape or Close.</summary>
    public HistoryViewKind? HistoryView => _historyKind;

    /// <summary>The number of changes of a shown version diff, 0 for anything else (UI thread).</summary>
    public int HistoryChangeCount => _historyChangeCount;

    /// <summary>The 1-based change the diff is on, 0 when none (UI thread).</summary>
    public int HistoryCurrentChange => _historyCurrentChange;

    /// <summary>Raised on the UI thread when what the page's history view shows, or its position, changed (ADR 0833).</summary>
    public event EventHandler<HistoryViewStateChangedEventArgs>? HistoryViewStateChanged;

    /// <summary>
    /// Shows <paramref name="older"/> against <paramref name="newer"/> in the page's read-only diff (both sides read-only, nothing to accept).
    /// Showing again replaces what is shown. Returns what the page shows, or null when no page document is open or the page refused;
    /// nothing is thrown for a page that is gone. Call on the UI thread.
    /// </summary>
    /// <param name="older">The left side.</param>
    /// <param name="newer">The right side.</param>
    /// <param name="differOnlyInEncoding">True when the two are equal as text but differ as bytes (line endings, BOM, encoding): the page
    /// then says "Differs only in line endings or encoding" instead of "No differences".</param>
    /// <param name="cancellationToken">Cancels the wait for the page's answer.</param>
    public Task<HistoryViewKind?> OpenVersionDiffAsync(
        HistoryVersion older,
        HistoryVersion newer,
        bool differOnlyInEncoding = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(older);
        ArgumentNullException.ThrowIfNull(newer);
        return OpenHistoryViewAsync(
            BridgeMessages.HistoryOpenDiff,
            new HistoryOpenDiffPayload { DocId = DocId, Left = older, Right = newer, DiffersOnlyInEncoding = differOnlyInEncoding ? true : null },
            cancellationToken);
    }

    /// <summary>
    /// Shows one version read-only: rendered by the page when its format has a page-side rendered view (Markdown, CSV, TSV), else as text
    /// (HTML included: its rendered view is the host's isolated one). Returns what the page shows, or null as for
    /// <see cref="OpenVersionDiffAsync"/>. Call on the UI thread.
    /// </summary>
    public Task<HistoryViewKind?> OpenVersionAsync(HistoryVersion version, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(version);
        return OpenHistoryViewAsync(BridgeMessages.HistoryOpenVersion, new HistoryOpenVersionPayload { DocId = DocId, Version = version }, cancellationToken);
    }

    /// <summary>Hides the page's history view (<c>history.close</c>); the page gives back the layout and focus it replaced and answers with a
    /// <c>history.state</c> event. Does nothing when none is open. Call on the UI thread.</summary>
    public void CloseHistoryView()
    {
        if (_historyKind is not null)
        {
            Send(BridgeMessages.HistoryClose, new HistoryClosePayload { DocId = DocId });
        }
    }

    /// <inheritdoc cref="IEditorPageLink.OpenVersionDiffAsync"/>
    Task<HistoryViewKind?> IEditorPageLink.OpenVersionDiffAsync(HistoryVersion older, HistoryVersion newer, bool differOnlyInEncoding, CancellationToken cancellationToken) =>
        OpenVersionDiffAsync(older, newer, differOnlyInEncoding, cancellationToken);

    /// <inheritdoc cref="IEditorPageLink.OpenVersionAsync"/>
    Task<HistoryViewKind?> IEditorPageLink.OpenVersionAsync(HistoryVersion version, CancellationToken cancellationToken) =>
        OpenVersionAsync(version, cancellationToken);

    /// <inheritdoc cref="IEditorPageLink.CloseHistoryView"/>
    void IEditorPageLink.CloseHistoryView() => CloseHistoryView();

    private async Task<HistoryViewKind?> OpenHistoryViewAsync<TPayload>(
        BridgeRequestType<TPayload, HistoryOpenResult> type,
        TPayload payload,
        CancellationToken cancellationToken)
    {
        int request = ++_historyOpenRequests;
        if (_disposed)
        {
            return null;
        }

        // The user asked for this view: a page that is still loading the document (a cold WebView2 start, a reload) is waited for,
        // so a selection made early is shown once the page can, not dropped (folio-d64.1.4, seen on CI).
        if (!_documentOpen && !await WaitForDocumentOpenAsync(cancellationToken).ConfigureAwait(true))
        {
            _log.LogWarning("The editor of {Title} did not hold the document within {Timeout}; the history view was not opened", _tab.Title, _options.PageOpenWaitTimeout);
            return null;
        }

        if (_disposed || request != _historyOpenRequests || _endpoint is not { IsReady: true } endpoint)
        {
            return null; // gone, or a newer open was asked for while this one waited: only the newest is sent
        }

        int eventsBefore = _historyStateEvents;
        HistoryOpenResult result;
        try
        {
            result = await endpoint.RequestAsync(type, payload, cancellationToken).ConfigureAwait(true);
        }
        catch (Exception e) when (e is BridgeException or InvalidOperationException or ObjectDisposedException)
        {
            _log.LogWarning("The editor of {Title} could not open the history view: {Message}", _tab.Title, e.Message);
            return null;
        }

        // The page's history.state follows (a diff reports once it has compared). One that already arrived while this call resumed is
        // newer than the answer and stays authoritative.
        if (_historyStateEvents == eventsBefore)
        {
            SetHistoryState(result.Kind, _historyChangeCount, _historyCurrentChange, closeReason: null);
        }

        _log.LogInformation("History view of {Title}: the page shows {Kind}", _tab.Title, result.Kind);
        return result.Kind;
    }

    /// <summary>Completes true once the page holds the document, false after <see cref="BridgeSessionOptions.PageOpenWaitTimeout"/>
    /// or when the session is disposed. UI thread; <see cref="SignalIdle"/> (called when a document opens) wakes it.</summary>
    private async Task<bool> WaitForDocumentOpenAsync(CancellationToken cancellationToken)
    {
        DateTime deadline = DateTime.UtcNow + _options.PageOpenWaitTimeout;
        while (!_disposed && !_documentOpen)
        {
            TimeSpan left = deadline - DateTime.UtcNow;
            if (left <= TimeSpan.Zero)
            {
                return false;
            }

            var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _idleWaiters.Add(signal);
            try
            {
                await signal.Task.WaitAsync(left < TimeSpan.FromSeconds(1) ? left : TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(true);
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

        return !_disposed && _documentOpen;
    }

    private void OnHistoryState(HistoryStatePayload state)
    {
        if (_disposed || !string.Equals(state.DocId, DocId, StringComparison.Ordinal))
        {
            return;
        }

        _historyStateEvents++;
        _log.LogInformation("History view of {Title}: page state open={Open} kind={Kind} changes={Count} reason={Reason}", _tab.Title, state.Open, state.Kind, state.ChangeCount, state.CloseReason);
        SetHistoryState(
            state.Open ? state.Kind : null,
            (int)Math.Clamp(state.ChangeCount ?? 0, 0, int.MaxValue),
            (int)Math.Clamp(state.CurrentChange ?? 0, 0, int.MaxValue),
            state.CloseReason);
    }

    private void SetHistoryState(HistoryViewKind? kind, int changeCount, int currentChange, DiffCloseReason? closeReason)
    {
        int count = kind is HistoryViewKind.Diff ? changeCount : 0;
        int current = kind is HistoryViewKind.Diff ? currentChange : 0;
        if (_historyKind == kind && _historyChangeCount == count && _historyCurrentChange == current)
        {
            return;
        }

        _historyKind = kind;
        _historyChangeCount = count;
        _historyCurrentChange = current;
        if (ReferenceEquals(_tab.PageLink, this) || kind is null)
        {
            _tab.NoteHistoryView(kind, count, current); // the History panel's status, and the HTML/LaTeX layout (ADR 0833)
        }

        HistoryViewStateChanged?.Invoke(this, new HistoryViewStateChangedEventArgs(kind, count, current, closeReason));
    }
}

/// <summary>The page's history view opened, moved to another change or closed (<see cref="BridgeSession.HistoryViewStateChanged"/>).</summary>
/// <param name="Kind">What is shown, or null once the view closed.</param>
/// <param name="ChangeCount">The number of changes of a diff, 0 otherwise.</param>
/// <param name="CurrentChange">The 1-based change a diff is on, 0 when none or not a diff.</param>
/// <param name="CloseReason">Why the view closed (user, host or a new document); null while it is open or when a page reload ended it.</param>
public sealed record HistoryViewStateChangedEventArgs(HistoryViewKind? Kind, int ChangeCount, int CurrentChange, DiffCloseReason? CloseReason);
