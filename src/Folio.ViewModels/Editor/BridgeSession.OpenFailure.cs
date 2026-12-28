using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels.Editor;

/// <summary>
/// A <c>doc.open</c> that is not acknowledged yet, or that failed (ADR 0854, folio-yzu.3). The page may hold a live model all the
/// same: it can attach the model and then throw, or finish after the host stopped waiting. So:
/// <list type="number">
/// <item>An edit made on the new model but handled before the session heard that the open succeeded waits in
/// <see cref="_earlyEdits"/> and is applied then.</item>
/// <item>A failed open is retried once, after the page's text was read and folded into Core.</item>
/// <item>If the retry fails too, <see cref="OpenFailure"/> is set: the shell shows why in place of the page, the page is told to be
/// read-only, and anything still typed is taken from the page's text.</item>
/// <item>A save or drain of such a page reads the page's text first. When the page cannot say what it holds, they fail; when it
/// holds no document, Core's text is all there is.</item>
/// </list>
/// </summary>
public sealed partial class BridgeSession
{
    /// <summary>
    /// How far a new <c>doc.open</c> version lies above every version seen so far. The page counts its old model up by one per edit,
    /// so with a gap an edit's base version tells which model it was made on, also while an open is on its way.
    /// </summary>
    internal const long OpenVersionGap = 1L << 20;

    /// <summary>User edits based on a <c>doc.open</c> the session has not heard to have succeeded, in page order.</summary>
    private readonly List<DocChangedPayload> _earlyEdits = [];

    private readonly List<TaskCompletionSource> _openWaiters = [];

    /// <summary>The newest <c>doc.open</c> sent and not acknowledged: its text and version. Kept after a failure, because the page may hold it.</summary>
    private (TextDocument Document, long Version)? _sentOpen;

    private bool _sentReadOnly;
    private string _sentLanguageId = string.Empty;
    private string _sentName = string.Empty;
    private Task<PageTextState>? _takingPageText;

    /// <summary>What a read of the page's text found.</summary>
    private enum PageTextState
    {
        /// <summary>The page answered and Core holds what it had.</summary>
        Taken,

        /// <summary>The page answered that it holds no such document: nothing can have been typed there.</summary>
        NoDocument,

        /// <summary>The page did not answer, or its text could not be placed: Core may lack typing.</summary>
        Unknown,
    }

    /// <summary>What a save or drain found while no open was acknowledged.</summary>
    private enum OpenState
    {
        /// <summary>The page holds the document and is in step: check it as usual.</summary>
        Open,

        /// <summary>Core's text is all there is.</summary>
        CoreIsAll,

        /// <summary>The page may hold typing Core does not have.</summary>
        Unknown,
    }

    /// <summary>Why the page could not open the document (after one retry), or null. Cleared by the next successful open (UI thread).</summary>
    public string? OpenFailure { get; private set; }

    /// <summary>True when <see cref="OpenFailure"/> says that the page is gone and is not loaded again by itself (ADR 0865): the shell
    /// offers to try again. Core's text is complete: there is no page that could hold more.</summary>
    public bool IsPageStopped { get; private set; }

    /// <summary>Raised on the UI thread when <see cref="OpenFailure"/> changed.</summary>
    public event EventHandler? OpenFailureChanged;

    /// <summary>
    /// Raised on the UI thread each time the page opened the document: the first time, after a retry the session made itself, and after
    /// every reload or reopen. Handlers that send to the page wait for the next turn of the UI thread: a reopen ends in this one.
    /// </summary>
    public event EventHandler? DocumentOpened;

    /// <summary>Tells the session that a <c>doc.open</c> sent by the web host failed; the session retries it once. Any thread.</summary>
    public void NotifyDocumentOpenFailed(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        Post(() =>
        {
            if (!_disposed && !_documentOpen)
            {
                _ = ReopenFromCoreAsync("the page could not open the document: " + error.Message, retries: 0); // this is the retry
            }
        });
    }

    /// <summary>
    /// Tells the session that its page is gone and will not be loaded again until the user asks (ADR 0865). Call after
    /// <see cref="BridgeEndpoint.NotePageGoneAsync"/> completed. The next page load clears it. Any thread.
    /// </summary>
    public void NotifyPageStopped(string message)
    {
        ArgumentException.ThrowIfNullOrEmpty(message);
        Post(() =>
        {
            if (!_disposed && _endpoint is not { IsReady: true })
            {
                SetOpenFailure(message, pageStopped: true);
            }
        });
    }

    /// <summary>The user asked for the page again: it is about to load. UI thread.</summary>
    public void NotifyPageRetried()
    {
        if (!_disposed && IsPageStopped)
        {
            SetOpenFailure(null);
        }
    }

    private void SetOpenFailure(string? failure, bool pageStopped = false)
    {
        if (string.Equals(OpenFailure, failure, StringComparison.Ordinal) && IsPageStopped == pageStopped)
        {
            return;
        }

        OpenFailure = failure;
        IsPageStopped = pageStopped;
        UpdateRenderState();
        OpenFailureChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The page refused the document twice: take what it holds, lock it and report it. UI thread.</summary>
    private async Task GiveUpOpeningAsync(BridgeEndpoint endpoint, string failure)
    {
        _openingVersion = null;
        _log.LogError("The editor page could not open {Title}, also when tried again: {Message}", _tab.Title, failure);
        Send(BridgeMessages.DocSetOptions, new DocSetOptionsPayload { DocId = DocId, ReadOnly = true }); // it may still hold a live model
        long generation = _loadGeneration;
        await TakePageTextAsync(endpoint, foldAlways: true, CancellationToken.None).ConfigureAwait(true);
        if (!_disposed && generation == _loadGeneration && !_documentOpen)
        {
            SetOpenFailure(failure);
        }
    }

    /// <summary>The text Core last knew the page model at <paramref name="version"/> to have; null when that model is unknown.</summary>
    private TextDocument? KnownPageModel(long version)
    {
        if (_sentOpen is not { } sent)
        {
            return _pageDocument ?? _tab.Document;
        }

        if (_lateModel is { } late && (version < sent.Version || late.Version >= sent.Version))
        {
            return late.Page;
        }

        return version >= sent.Version ? sent.Document : null;
    }

    /// <summary>
    /// Reads the page's text and brings Core up to it. With <paramref name="foldAlways"/> false only a model whose open was not
    /// acknowledged is folded; otherwise the page's own change is not user input (ADR 0120). UI thread.
    /// </summary>
    private async Task<PageTextState> TakePageTextAsync(BridgeEndpoint endpoint, bool foldAlways, CancellationToken cancellationToken)
    {
        long generation = _loadGeneration;
        DocGetTextResult page;
        try
        {
            page = await endpoint.RequestAsync(BridgeMessages.DocGetText, new DocGetTextPayload { DocId = DocId }, cancellationToken).ConfigureAwait(true);
        }
        catch (BridgeException e) when (e.Code == ErrorCode.NotFound)
        {
            return PageTextState.NoDocument;
        }
        catch (Exception e) when (e is BridgeException or InvalidOperationException or ObjectDisposedException or OperationCanceledException)
        {
            _log.LogWarning("Could not read the text of the editor of {Title}: {Message}", _tab.Title, e.Message);
            return PageTextState.Unknown;
        }

        if (_disposed || generation != _loadGeneration)
        {
            return PageTextState.Unknown; // the page was replaced; its next load gets Core's text
        }

        if (KnownPageModel(page.Version) is not { } known)
        {
            _log.LogError("The editor of {Title} answered with a text (version {Version}) Folio cannot relate to its copy", _tab.Title, page.Version);
            _unplacedEdits++;
            return PageTextState.Unknown;
        }

        // Every doc.changed the page sent before its answer was handled before it: what did not fit is in this text.
        string pageLf = LfText.Normalize(page.Content);
        bool fold = (foldAlways || (_sentOpen is { } sent && page.Version >= sent.Version)) && !_tab.IsReadOnly;
        if (fold)
        {
            _unplacedEdits = 0;
            _earlyEdits.Clear();
        }

        TextDocument model = fold ? FoldPageText(pageLf, known) : DocumentWithLf(known, pageLf);
        _lateModel = (model, page.Version);
        _version = Math.Max(_version, page.Version); // the next open's version follows every version this model reported
        return _unplacedEdits > 0 ? PageTextState.Unknown : PageTextState.Taken;
    }

    /// <summary>
    /// For a page whose open failed for good: takes its text into Core. One read at a time; a caller that finds one running waits
    /// for it and reads again, so its answer covers everything typed before the call. UI thread.
    /// </summary>
    private async Task<PageTextState> TakeFailedPageTextAsync(CancellationToken cancellationToken)
    {
        while (_takingPageText is { IsCompleted: false } running)
        {
            await running.WaitAsync(cancellationToken).ConfigureAwait(true);
        }

        if (_disposed || OpenFailure is null || _endpoint is not { IsReady: true } endpoint)
        {
            return PageTextState.Taken;
        }

        _unplacedEdits = 0;
        Task<PageTextState> take = TakePageTextAsync(endpoint, foldAlways: true, cancellationToken);
        _takingPageText = take;
        return await take.ConfigureAwait(true);
    }

    /// <summary>
    /// A <c>doc.changed</c> of this document while the page's open is not acknowledged. Returns true when it was handled here. UI thread.
    /// </summary>
    private bool TryHandleEditWhileNotOpen(DocChangedPayload change)
    {
        if (_openingVersion is { } opening && change.BaseVersion >= opening)
        {
            _earlyEdits.Add(change); // made on the new model: applied when the open is acknowledged, or read with the page's text
            return true;
        }

        if (_lateModel is { } late && (_openingVersion is not null || change.BaseVersion == late.Version))
        {
            OnLateDocChanged(change, late); // the page still shows its old model (ADR 0513)
            return true;
        }

        if (OpenFailure is null && _openingVersion is null)
        {
            return false; // no document was sent to this page load
        }

        if (OpenFailure is not null)
        {
            if (change.Origin != ChangeOrigin.Host)
            {
                _ = TakeTypedTextAsync();
            }

            return true;
        }

        if (change.Origin != ChangeOrigin.Host)
        {
            _unplacedEdits++; // the old model could not be read before it was replaced: the reopen reports it
        }

        return true;

        async Task TakeTypedTextAsync()
        {
            if (await TakeFailedPageTextAsync(CancellationToken.None).ConfigureAwait(true) == PageTextState.Unknown && !_disposed)
            {
                ReportUnplacedEdits(1);
            }
        }
    }

    /// <summary>Applies the edits that came before the news of their open, now that the page is open. UI thread.</summary>
    private void ReplayEarlyEdits()
    {
        if (_earlyEdits.Count == 0 || !_documentOpen)
        {
            return;
        }

        DocChangedPayload[] edits = [.. _earlyEdits];
        _earlyEdits.Clear();
        foreach (DocChangedPayload edit in edits)
        {
            OnDocChanged(edit);
        }
    }

    /// <summary>
    /// Puts the waiting edits into Core without the page: it cannot be read, or a new load replaced it. Their ranges refer to the
    /// text of the open they were made on. UI thread.
    /// </summary>
    private void PlaceEarlyEditsWithoutPage()
    {
        if (_earlyEdits.Count == 0 || _sentOpen is not { } sent)
        {
            return;
        }

        DocChangedPayload[] edits = [.. _earlyEdits];
        _earlyEdits.Clear();
        _lateModel = (sent.Document, sent.Version);
        foreach (DocChangedPayload edit in edits)
        {
            OnLateDocChanged(edit, _lateModel!.Value);
        }
    }

    private void SignalOpen()
    {
        foreach (TaskCompletionSource signal in _openWaiters.ToArray())
        {
            signal.TrySetResult();
        }
    }

    /// <summary>
    /// For a save or drain while no open is acknowledged: waits up to <paramref name="timeout"/> for the open in flight, and asks a
    /// page that failed to open what it holds. Nothing can be typed into a page that has not answered at all, so an open still
    /// pending after the wait, with no edit seen, leaves Core's text as all there is. UI thread.
    /// </summary>
    private async Task<OpenState> SettleOpenAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (!_disposed && _endpoint is { IsReady: true } && !_documentOpen && OpenFailure is null
            && (_openingVersion is not null || Volatile.Read(ref _resyncing) == 1))
        {
            TimeSpan left = deadline - DateTime.UtcNow;
            if (left <= TimeSpan.Zero)
            {
                break;
            }

            var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _openWaiters.Add(signal);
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
                _openWaiters.Remove(signal);
            }
        }

        if (_documentOpen)
        {
            return OpenState.Open;
        }

        if (_disposed || _endpoint is not { IsReady: true })
        {
            return OpenState.CoreIsAll;
        }

        if (OpenFailure is not null)
        {
            return await TakeFailedPageTextAsync(cancellationToken).ConfigureAwait(true) == PageTextState.Unknown ? OpenState.Unknown : OpenState.CoreIsAll;
        }

        return _earlyEdits.Count > 0 ? OpenState.Unknown : OpenState.CoreIsAll;
    }

    /// <summary>The read-only state, the language or the name changed while the page was loading the <c>doc.open</c> that carried the old one.</summary>
    private void SendChangedOpenOptions()
    {
        bool readOnly = _tab.IsReadOnly;
        string language = _tab.Format.LanguageId;
        bool languageChanged = !string.Equals(language, _sentLanguageId, StringComparison.Ordinal);
        bool nameChanged = !string.Equals(_tab.Title, _sentName, StringComparison.Ordinal);
        if (readOnly != _sentReadOnly || languageChanged || nameChanged)
        {
            Send(BridgeMessages.DocSetOptions, new DocSetOptionsPayload
            {
                DocId = DocId,
                ReadOnly = readOnly != _sentReadOnly ? readOnly : null,
                LanguageId = languageChanged ? language : null,
                DisplayName = nameChanged ? _tab.Title : null,
            });
        }
    }
}
