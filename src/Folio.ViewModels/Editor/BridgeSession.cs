using System.ComponentModel;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Logging;
using Folio.Core.Preview;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using DocumentEdit = Folio.Core.Documents.TextEdit;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;
using PageLogLevel = Folio.Core.Bridge.Protocol.LogLevel;
using FormatKind = Folio.ViewModels.Documents.FormatKind;
using TabViewMode = Folio.ViewModels.Documents.ViewMode;
using WireViewMode = Folio.Core.Bridge.Protocol.ViewMode;

namespace Folio.ViewModels.Editor;

/// <summary>Settings of a <see cref="BridgeSession"/>.</summary>
public sealed record BridgeSessionOptions
{
    /// <summary>How long a save waits for <c>doc.changed</c> events the page sent before its <c>doc.flush</c> reply.</summary>
    public TimeSpan FlushCatchUpTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>How long an action the user chose (Revert, Reopen with Encoding, Reload) waits for a page load or another host
    /// edit in flight before it gives up without changing anything (ADR 0511).</summary>
    public TimeSpan HostEditIdleTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>How long a version view of local history the user asked for waits for the page to hold the document (a page still
    /// loading: a cold WebView2 start, a reload after a crash) before it gives up (ADR 0833 panel addendum).</summary>
    public TimeSpan PageOpenWaitTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>How long the data files of a document's charts must be quiet before the page draws them again (ADR 0310 addendum).</summary>
    public TimeSpan DataFileDelay { get; init; } = TimeSpan.FromMilliseconds(300);

    /// <summary>The longest a change waits while the files keep changing.</summary>
    public TimeSpan DataFileMaxDelay { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>How long a data file's first read waits until its folder is watched.</summary>
    public TimeSpan DataFileListTimeout { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>The most data files followed for a tab.</summary>
    public int MaxDataFiles { get; init; } = ServedFileWatch.DefaultMaxFiles;

    /// <summary>The most folders watched for them.</summary>
    public int MaxDataFolders { get; init; } = ServedFileWatch.DefaultMaxFolders;

    /// <summary>The clock of the data file times.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;
}

/// <summary>
/// Connects one tab's editor page to its <see cref="DocumentTabViewModel"/> (ARCHITECTURE 4, 6; ADR 0014, 0049,
/// 0120-0124, 0132). Core (the tab's <see cref="TextDocument"/>) owns the text; the page is a view of it:
/// <list type="bullet">
/// <item><c>bridge.hello</c> gets theme, settings, forwarded shortcuts and locale from <see cref="EditorHostContext"/>;
/// <c>theme.changed</c> / <c>settings.changed</c> follow it.</item>
/// <item><c>doc.open</c> carries the tab's current snapshot and restored view state; it is re-sent after every handshake
/// (reload, crash recovery) and whenever the two sides are found out of step.</item>
/// <item><c>doc.changed</c> (user, undo, redo) is applied as one <see cref="DocumentTabViewModel.ApplyEdits"/> batch per
/// event; <c>origin: host</c> echoes are not re-applied (ADR 0122), only their version is taken.</item>
/// <item>Text changes made by Core itself (revert) go to the page as one <c>doc.applyEdits</c> covering only the lines
/// that differ.</item>
/// <item>Before every save the page is flushed and its LF hash compared with Core's; a mismatch blocks the save,
/// takes the page's text into Core (editor wins, ARCHITECTURE 4.3) and shows an error.</item>
/// <item><c>view.state</c> goes to <see cref="DocumentTabViewModel.ViewState"/>; <see cref="DocumentTabViewModel.PendingRevealLine"/>
/// becomes <c>view.reveal</c>; <c>command.invoke</c> runs registry commands; <c>log.write</c> and <c>error.report</c>
/// are logged, and an <c>error.report</c> triggers a consistency check.</item>
/// </list>
/// </summary>
/// <remarks>
/// All state lives on the UI thread. Bridge events arrive on the endpoint's loop and are posted to the UI thread in
/// arrival order through <see cref="IUiDispatcher.Post"/>; public members other than the two delegates handed to the
/// web host (<see cref="HelloAsync"/>, <see cref="CreateOpenPayloadAsync"/>) and <see cref="NotifyDocumentOpened"/>
/// must be called on the UI thread.
/// </remarks>
public sealed partial class BridgeSession : IDisposable, IEditorPageLink
{
    private readonly DocumentTabViewModel _tab;
    private readonly EditorHostContext _context;
    private readonly ICommandRegistry _commands;
    private readonly IDialogService _dialogs;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger _log;
    private readonly BridgeSessionOptions _options;
    private readonly List<(long Version, TaskCompletionSource Signal)> _versionWaiters = [];
    private readonly List<TaskCompletionSource> _renderWaiters = [];

    private BridgeEndpoint? _endpoint;
    private IReadOnlyList<ForwardedShortcut>? _pageShortcuts; // the table the page has, null when this session does not know
    private IContentPolicyTarget? _policyTarget;
    private IPreviewPictureSource? _pictures;
    private IBlockRenderSurface? _surface;
    private PreviewContentPolicy? _policy;
    private PreviewContentPolicy? _openPolicy;
    private Task _policyUpdate = Task.CompletedTask;
    private TextDocument? _pageDocument;
    private long _version;
    private long _altVersionId;
    private long? _openingVersion;
    private bool _documentOpen;
    /// <summary>The content zoom the page shows as far as the host knows: from <c>doc.open</c>, <c>view.state</c> and
    /// <c>view.setZoom</c> (ADR 0734). UI thread.</summary>
    private double _pageZoom = 1.0;
    private int _opensSinceHello;
    private long _readySeq;
    private long _previewSeq;
    private long _previewVersion = -1;
    private bool _applyingFromPage;
    private int _diffHunkCount;
    private DiffKind? _diffKind;
    /// <summary>False from opening a diff until the page's first <c>diff.state</c> for it: the count is not known yet.</summary>
    private bool _diffCounted;
    private int _diffStateEvents;
    private int _resyncing;
    private bool _disposed;

    public BridgeSession(
        DocumentTabViewModel tab,
        EditorHostContext context,
        ICommandRegistry commands,
        IDialogService dialogs,
        IUiDispatcher dispatcher,
        ILogger log,
        BridgeSessionOptions? options = null)
    {
        _tab = tab ?? throw new ArgumentNullException(nameof(tab));
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _options = options ?? new BridgeSessionOptions();
        DocId = tab.Id.ToString("N");
    }

    /// <summary>The <c>docId</c> of this tab on the bridge: the tab id, stable across Save As and window moves.</summary>
    public string DocId { get; }

    public DocumentTabViewModel Tab => _tab;

    /// <summary>The page version Core is in step with (UI thread).</summary>
    public long Version => _version;

    /// <summary>True between the page's answer to <c>doc.open</c> and the next handshake (UI thread).</summary>
    public bool IsDocumentOpen => _documentOpen;

    /// <summary>True while the page shows the diff view for this tab (<see cref="OpenDiffAsync"/>; the page's <c>diff.state</c>
    /// events keep it current, so it turns false when the user closes the view) (UI thread).</summary>
    public bool IsDiffOpen => _diffKind is not null;

    /// <summary>The number of changes the page's diff view computed, 0 when it is closed or the buffer equals the disk text (UI thread).</summary>
    public int DiffHunkCount => _diffHunkCount;

    /// <summary>What the open diff compares the buffer with, or null while none is open (UI thread, ADR 0352, 0868).</summary>
    public DiffKind? OpenDiffKind => _diffKind;

    /// <summary>Raised on the UI thread when <see cref="IsDiffOpen"/>, <see cref="DiffHunkCount"/> or <see cref="OpenDiffKind"/> changed (ADR 0350).</summary>
    public event EventHandler<DiffStateChangedEventArgs>? DiffStateChanged;

    /// <summary>
    /// True when the page reported render-complete (<c>view.ready</c>) for the newest <c>doc.open</c> of its current
    /// load (ARCHITECTURE 10.1). The page only renders while shown, so a hidden editor stays false. In Rendered and
    /// Split mode the preview must also have reported <c>render.completed</c> for that <c>doc.open</c> and for the
    /// version Core is in step with (ADR 0215), so a waiter never sees a stale preview as complete.
    /// </summary>
    public bool IsRenderComplete =>
        _documentOpen && _opensSinceHello > 0 && _readySeq == _opensSinceHello && IsPreviewCurrent;

    /// <summary>True in Raw mode, otherwise when the page's last <c>render.completed</c> covers the newest
    /// <c>doc.open</c> and the current version (UI thread).</summary>
    private bool IsPreviewCurrent =>
        PageViewMode == TabViewMode.Raw || (_previewSeq == _opensSinceHello && _previewVersion == _version);

    /// <summary>Registers the bridge handlers on <paramref name="endpoint"/> and starts tracking the tab. Call once,
    /// before the page can receive <c>doc.open</c>: before the web view navigates, or, for a pre-warmed spare that has
    /// already handshaken without a document (ADR 0018 amendment), before the document is assigned to it. A spare's
    /// handshake did not go through <see cref="HelloAsync"/>; a new session's per-load state already equals the state
    /// <see cref="HelloAsync"/> resets to.</summary>
    /// <param name="endpoint">The page's bridge.</param>
    /// <param name="policyTarget">The web host's content-policy switches (ADR 0233, 0234); null when nothing enforces them
    /// (unit tests), then policies go to the page only.</param>
    /// <param name="pictures">Captures the page for Copy as Rich Text pictures (folio-u6y.6); null when the page cannot be
    /// captured, then formulas and diagrams are copied as their source.</param>
    /// <param name="surface">The hidden capture surface (folio-5ct) that draws blocks again in the light theme, off screen
    /// included; null when there is none, then only visible blocks of a light page are pictured.</param>
    public void Attach(BridgeEndpoint endpoint, IContentPolicyTarget? policyTarget = null, IPreviewPictureSource? pictures = null, IBlockRenderSurface? surface = null)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_endpoint is not null)
        {
            throw new InvalidOperationException("The session is already attached.");
        }

        _endpoint = endpoint;
        _policyTarget = policyTarget;
        _pictures = pictures;
        _surface = surface;
        endpoint.HandleRequest(BridgeMessages.LinkOpen, (p, _) => new ValueTask<LinkOpenResult>(OnUiAsync(() => OpenLinkAsync(p))));
        endpoint.HandleRequest(BridgeMessages.ContentRequestRemote, (p, _) => new ValueTask<ContentRequestRemoteResult>(OnUiAsync(() => AllowRemoteAsync(p))));
        CreateDataWatch();
        endpoint.HandleRequest(BridgeMessages.ContentReadData, ReadDataAsync);
        endpoint.OnEvent(BridgeMessages.ContentDataFiles, p => Post(() => OnDataFilesUsed(p)));
        _context.ContentSettingsChanged += OnContentSettingsChanged;
        endpoint.OnEvent(BridgeMessages.DocChanged, p => Post(() => OnDocChanged(p)));
        endpoint.OnEvent(BridgeMessages.ViewState, p => Post(() => OnViewState(p)));
        endpoint.OnEvent(BridgeMessages.ViewReady, p => Post(() => OnViewReady(p)));
        endpoint.OnEvent(BridgeMessages.RenderCompleted, p => Post(() => OnRenderCompleted(p)));
        endpoint.OnEvent(BridgeMessages.DiffState, p => Post(() => OnDiffState(p)));
        endpoint.OnEvent(BridgeMessages.HistoryState, p => Post(() => OnHistoryState(p)));
        endpoint.OnEvent(BridgeMessages.ChangeMarksCount, p => Post(() => OnChangeMarksCount(p)));
        endpoint.OnEvent(BridgeMessages.CommentsActivated, p => Post(() => OnCommentsActivated(p)));
        endpoint.OnEvent(BridgeMessages.ViewUserActive, p => Post(() => OnViewUserActive(p)));
        endpoint.OnEvent(BridgeMessages.ViewRevealPreview, p => Post(() => OnRevealPreview(p)));
        endpoint.OnEvent(BridgeMessages.CommandInvoke, p => Post(() => _ = InvokeCommandAsync(p)));
        endpoint.OnEvent(BridgeMessages.CommandTypedAhead, p => Post(() => OnTypedAhead(p))); // behind the command, in the order pressed
        endpoint.OnEvent(BridgeMessages.LogWrite, OnLogWrite);
        endpoint.OnEvent(BridgeMessages.ErrorReport, OnErrorReport);
        endpoint.HandleRequest(BridgeMessages.ClipboardPasteImage, PasteImageAsync);
        endpoint.PageGone += OnEndpointPageGone; // posted from the message loop, so behind every edit the page sent

        _tab.DocumentChanged += OnTabDocumentChanged;
        _tab.EditorActionRequested += OnTabEditorActionRequested;
        _tab.OutlineToggleRequested += OnTabOutlineToggleRequested;
        _tab.PropertyChanged += OnTabPropertyChanged;
        _tab.SaveVerifier = VerifyBeforeSaveAsync;
        _tab.PageLink = this; // external-change reloads and "Show changes" go through this page (ADR 0347)
        _context.ThemeChanged += OnThemeChanged;
        _context.SettingsChanged += OnSettingsChanged;
        _context.CustomCssChanged += OnCustomCssChanged;
        _context.ForwardedShortcutsChanged += OnForwardedShortcutsChanged;
    }

    private void OnEndpointPageGone(object? sender, EventArgs e) => Post(OnPageGone);

    // ---- Delegates for the web host (thread pool) -----------------------------------------------

    /// <summary><c>bridge.hello</c> handler: a new page load. Resets the per-load state.</summary>
    public async ValueTask<HelloResult> HelloAsync(HelloPayload hello, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hello);
        await _dispatcher.InvokeAsync(ResetForPageLoad).ConfigureAwait(false);
        HelloResult result = _context.CreateHelloResult();
        Volatile.Write(ref _pageShortcuts, result.ForwardedShortcuts);
        return result;
    }

    /// <summary>
    /// The page's process ended (ADR 0865). Every edit the page sent before is already in Core or waits in
    /// <see cref="_earlyEdits"/>, which are placed now; from here Core's text is all there is, so Save, autosave, hot exit and
    /// closing work without waiting for a page that cannot answer. UI thread.
    /// </summary>
    private void OnPageGone()
    {
        if (_disposed)
        {
            return;
        }

        bool reopening = Volatile.Read(ref _resyncing) == 1; // then the reopen reports what it could not place
        ResetForPageLoad();
        if (!reopening && _unplacedEdits > 0)
        {
            int unplaced = _unplacedEdits;
            _unplacedEdits = 0;
            ReportUnplacedEdits(unplaced);
        }
    }

    /// <summary>Nothing of the page load before is left: forgets it. UI thread.</summary>
    private void ResetForPageLoad()
    {
        _documentOpen = false;
        _openingVersion = null;
        _opensSinceHello = 0;
        _readySeq = 0;
        _previewSeq = 0;
        _previewVersion = -1;
        _pageZoom = 1.0; // a new page load starts at 100% until its doc.open carries the tab's zoom
        _corePush = null; // the new page never saw it; its doc.open carries Core's text
        _pageEdit = null; // the new page never saw it; the caller sees Busy and retries or reports (ADR 0347, 0511)
        _echoTakenFromReply = null;
        PlaceEarlyEditsWithoutPage(); // typed into the old load, whose open was never acknowledged
        _loadGeneration++; // a reopen in flight belongs to the old load; this load's doc.open carries Core's text
        _lateModel = null;
        _sentOpen = null;
        SetOpenFailure(null);
        Interlocked.Exchange(ref _resyncing, 0);
        SetDiffState(kind: null, hunkCount: 0, counted: true, closeReason: null); // a new page load has no diff view
        SetHistoryState(kind: null, changeCount: 0, currentChange: 0, closeReason: null); // nor a history view
        _tab.NotePageEditState(null); // the new page reports its own once it shows the document (ADR 0851)
        ResetDataFiles(); // its charts read their files again
        UpdateRenderState();
        SignalIdle();
        SignalOpen();
    }

    /// <summary>The <c>doc.open</c> payload for the page, from the tab's current snapshot (read on the UI thread).</summary>
    public async ValueTask<DocOpenPayload> CreateOpenPayloadAsync(CancellationToken cancellationToken)
    {
        // The web host enforces the content policy before the page learns it (ADR 0233): a new load (spare, reload,
        // recreated WebView) gets the document folder and the remote switch first.
        Task? policyApplied = null;
        await _dispatcher.InvokeAsync(() => policyApplied = UpdateContentPolicyAsync(sendToPage: false, force: true)).ConfigureAwait(false);
        await policyApplied!.ConfigureAwait(false);
        DocOpenPayload? payload = null;
        await _dispatcher.InvokeAsync(() =>
        {
            if (!ReferenceEquals(Volatile.Read(ref _pageShortcuts), _context.ForwardedShortcuts))
            {
                SendShortcuts(); // changed while the page was loading, or a spare page this session did not greet (ADR 0866)
            }

            payload = BuildOpenPayload();
        }).ConfigureAwait(false);
        return payload!;
    }

    /// <summary>Tells the session the page answered a <c>doc.open</c> sent by the web host. Any thread.</summary>
    public void NotifyDocumentOpened(long version) => Post(() => OnDocumentOpened(version));

    // ---- Render-complete ------------------------------------------------------------------------

    /// <summary>Completes when <see cref="IsRenderComplete"/> holds (UI thread). Never completes for a superseded load.</summary>
    public async Task WaitForRenderCompleteAsync(CancellationToken cancellationToken)
    {
        while (!IsRenderComplete)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _renderWaiters.Add(signal);
            await signal.Task.WaitAsync(cancellationToken).ConfigureAwait(true);
        }
    }

    // ---- Save check -----------------------------------------------------------------------------

    /// <summary>
    /// The pre-save consistency check (ARCHITECTURE 4.2, 4.3): <c>doc.flush</c>, wait for the page's pending
    /// <c>doc.changed</c>, compare version and LF hash. True when saving may go ahead (also when no page holds the
    /// document: then Core is all there is). An edit the page made that never arrived is taken from the page's text. False after
    /// a mismatch (the page's text was taken into Core and an error shown), when the page did not answer, or when a page that
    /// failed to open the document cannot say what it holds (ADR 0854).
    /// </summary>
    internal async Task<bool> VerifyBeforeSaveAsync(CancellationToken cancellationToken)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (_disposed || _endpoint is not { IsReady: true } endpoint)
            {
                return true;
            }

            if (!_documentOpen)
            {
                switch (await SettleOpenAsync(_options.FlushCatchUpTimeout, cancellationToken).ConfigureAwait(true))
                {
                    case OpenState.CoreIsAll:
                        return true;
                    case OpenState.Unknown:
                        _log.LogError("The editor of {Title} did not open the document and cannot say what it holds; not saving", _tab.Title);
                        await _dialogs.ShowErrorAsync(
                            $"Could not save \"{_tab.Title}\"",
                            "The editor could not open this document, and Folio cannot tell whether you typed something there that it does not have. Nothing was written. Close the tab and open the document again, then save.")
                            .ConfigureAwait(true);
                        return false;
                }

                if (_disposed || _endpoint is not { IsReady: true })
                {
                    return true;
                }
            }

            DocFlushResult result;
            try
            {
                result = await endpoint.RequestAsync(BridgeMessages.DocFlush, new DocFlushPayload { DocId = DocId }, cancellationToken)
                    .ConfigureAwait(true);
            }
            catch (BridgeException e) when (e.Code == ErrorCode.Cancelled)
            {
                // The page restarted; the new load gets Core's text, which is what will be saved.
                return true;
            }
            catch (InvalidOperationException) when (!endpoint.IsReady)
            {
                return true;
            }
            catch (BridgeException e)
            {
                _log.LogError("doc.flush for {Title} failed ({Code}): {Message}; not saving", _tab.Title, e.Code, e.Message);
                await _dialogs.ShowErrorAsync(
                    $"Could not save \"{_tab.Title}\"",
                    "The editor did not confirm its content, so nothing was written. Your text is still in Folio; try saving again.")
                    .ConfigureAwait(true);
                return false;
            }

            await WaitForVersionAsync(result.Version, cancellationToken).ConfigureAwait(true);
            if (_disposed)
            {
                return true;
            }

            if (!_documentOpen)
            {
                continue; // Being reopened: wait for it, then ask again.
            }

            if (_version < result.Version)
            {
                // The page made an edit whose doc.changed never arrived. Waiting longer does not help: take the page's text.
                _log.LogWarning("An edit in the editor of {Title} never reached Folio's copy; reading the editor's text", _tab.Title);
                if (_corePush is null && _pageEdit is null && Volatile.Read(ref _resyncing) == 0)
                {
                    await ResyncFromPageAsync().ConfigureAwait(true);
                }
                else
                {
                    await ReopenFromCoreAsync("the editor's edit never arrived").ConfigureAwait(true);
                }

                continue;
            }

            if (_version != result.Version)
            {
                // The user typed after the flush; the comparison needs both sides at one version. Ask again.
                continue;
            }

            TextDocument core = _tab.Document;
            string coreHash = await Task.Run(core.ComputeLfNormalizedSha256, cancellationToken).ConfigureAwait(true);
            if (string.Equals(coreHash, result.LfSha256, StringComparison.Ordinal))
            {
                return true;
            }

            _log.LogError(
                "Editor and Folio's copy of {Title} disagree at version {Version}: page LF hash {PageHash} (length {Length}), Core LF hash {CoreHash}. Save blocked; taking the editor's text",
                _tab.Title, result.Version, result.LfSha256, result.Length, coreHash);
            bool kept = await ResyncFromPageAsync().ConfigureAwait(true);
            await _dialogs.ShowErrorAsync(
                $"Could not save \"{_tab.Title}\"",
                kept
                    ? "The editor and Folio's copy of this document disagreed, so nothing was written. Folio now holds the editor's text (lines both sides agreed on keep their original line endings). Check the document and save again."
                    : "The editor and Folio's copy of this document disagreed, so nothing was written. The editor was reloaded with Folio's copy. Check the document and save again.")
                .ConfigureAwait(true);
            return false;
        }

        _log.LogWarning("doc.flush for {Title} kept racing with new edits; not saving this time", _tab.Title);
        await _dialogs.ShowErrorAsync(
            $"Could not save \"{_tab.Title}\"",
            "The document kept changing while Folio checked it, so nothing was written. Try saving again.").ConfigureAwait(true);
        return false;
    }

    /// <summary>
    /// Called before the page is disposed while its tab stays open (moved to another window, evicted by the live-editor
    /// cap; ADR 0141): sends <c>doc.flush</c> and waits until every <c>doc.changed</c> the page sent before its reply
    /// has reached Core, so an edit typed just before the move is not lost with the page. True when the page answered
    /// and Core caught up (or no page holds the document); false when it did not answer within
    /// <paramref name="timeout"/>, or failed to open the document and cannot say what it holds: then Core keeps what it has and
    /// the last typing may be missing from it. Never shows UI.
    /// </summary>
    public async Task<bool> DrainAsync(TimeSpan timeout)
    {
        if (_disposed || _endpoint is not { IsReady: true } endpoint)
        {
            return true;
        }

        using var cts = new CancellationTokenSource(timeout);
        try
        {
            if (!_documentOpen)
            {
                OpenState state = await SettleOpenAsync(timeout / 2, cts.Token).ConfigureAwait(true);
                if (state != OpenState.Open)
                {
                    return state == OpenState.CoreIsAll;
                }
            }

            DocFlushResult result = await endpoint.RequestAsync(BridgeMessages.DocFlush, new DocFlushPayload { DocId = DocId }, cts.Token)
                .ConfigureAwait(true);
            await WaitForVersionAsync(result.Version, cts.Token, timeout / 2).ConfigureAwait(true);
            if (!_disposed && _documentOpen && _version < result.Version)
            {
                await ResyncFromPageAsync().WaitAsync(cts.Token).ConfigureAwait(true); // an edit that never arrived: take the page's text
            }

            return _disposed || _version >= result.Version;
        }
        catch (Exception e) when (e is BridgeException or InvalidOperationException or ObjectDisposedException or OperationCanceledException)
        {
            _log.LogWarning("The editor of {Title} did not confirm its last edits before it was released: {Message}", _tab.Title, e.Message);
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        DisposeDataFiles();
        UpdateRenderState();
        _tab.DocumentChanged -= OnTabDocumentChanged;
        _tab.EditorActionRequested -= OnTabEditorActionRequested;
        _tab.OutlineToggleRequested -= OnTabOutlineToggleRequested;
        _tab.PropertyChanged -= OnTabPropertyChanged;
        if (_tab.SaveVerifier == VerifyBeforeSaveAsync)
        {
            _tab.SaveVerifier = null;
        }

        if (ReferenceEquals(_tab.PageLink, this))
        {
            _tab.PageLink = null;
            if (_historyKind is not null)
            {
                _tab.NoteHistoryView(null, 0, 0); // the page that showed a version is gone (ADR 0833)
            }

            if (_diffKind is not null)
            {
                _tab.NoteDiffView(null, null); // and the one that showed a diff (ADR 0868)
            }

            _tab.NoteChangeMarkCount(0); // the marks went with the page (ADR 0834)
            _tab.NotePageEditState(null); // no page, no Edit commands for it (ADR 0851)
        }

        _pageEdit = null;
        _corePush = null;
        _lateModel = null;
        SignalIdle();
        SignalOpen();

        _context.ThemeChanged -= OnThemeChanged;
        _context.SettingsChanged -= OnSettingsChanged;
        _context.CustomCssChanged -= OnCustomCssChanged;
        _context.ForwardedShortcutsChanged -= OnForwardedShortcutsChanged;
        _context.ContentSettingsChanged -= OnContentSettingsChanged;
        foreach ((_, TaskCompletionSource signal) in _versionWaiters)
        {
            signal.TrySetResult();
        }

        _versionWaiters.Clear();
        foreach (TaskCompletionSource signal in _renderWaiters)
        {
            signal.TrySetException(new ObjectDisposedException(nameof(BridgeSession)));
        }

        _renderWaiters.Clear();
    }

    // ---- Opening ----------------------------------------------------------------------------------

    private DocOpenPayload BuildOpenPayload()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        TextDocument document = _tab.Document;
        long previous = Math.Max(_version, _openingVersion ?? _sentOpen?.Version ?? 0);
        long version = previous == 0 ? 1 : previous + OpenVersionGap; // see OpenVersionGap
        _openingVersion = version;
        _sentOpen = (document, version);
        _sentReadOnly = _tab.IsReadOnly;
        _sentLanguageId = _tab.Format.LanguageId;
        _sentName = _tab.Title;
        _documentOpen = false;
        _pageDocument = document;
        _sentImage = null;
        _commentMarksSent = false; // the page drops the marks with the document it replaces (ADR 0869)
        _issuesSent = false; // as above (ADR 0880)
        _pageHasIssues = false;
        _opensSinceHello++;
        SignalRender();
        return new DocOpenPayload
        {
            DocId = DocId,
            DisplayName = _sentName,
            LanguageId = _sentLanguageId,
            // The model EOL only decides what Monaco writes for typed breaks; Core re-terminates them (ADR 0120).
            // The protocol has no CR: a CR-dominant document opens as LF.
            NewLineEol = ToEol(document.NewLineEnding),
            Content = document.Text,
            Version = version,
            ReadOnly = _sentReadOnly,
            ViewState = OpenViewState(),
            ContentPolicy = (_openPolicy = _policy ?? CurrentContentPolicy()).ToWire(),
            FollowEnd = _tab.FollowEnd ? true : null, // ADR 0846: without a view state the page opens at the end
        };
    }

    /// <summary>
    /// The view state <c>doc.open</c> restores, at the tab's zoom (ADR 0734): the saved page state carries the zoom the page last
    /// showed, but a tab that follows <c>editor.zoom</c> must open at the setting as it is now.
    /// </summary>
    private EditorViewState? OpenViewState()
    {
        double zoom = _tab.EffectiveZoom;
        EditorViewState? state = EditorViewStates.ToEditorViewState(_tab.ViewState, zoom);
        if (state is not null)
        {
            state = state with { Zoom = zoom };
            _pageZoom = zoom;
        }

        return state;
    }

    // ---- Content policy and links (folio-7aq.5, ADR 0232-0234) -----------------------------------

    /// <summary>The tab's content policy now: its folder (if saved and servable) and whether remote images may load.</summary>
    public PreviewContentPolicy CurrentContentPolicy()
    {
        string? folder = _tab.FilePath is { } path ? DocumentFolderHost.Normalize(Path.GetDirectoryName(path)) : null;
        string? host = DocumentFolderHost.HostFor(folder);
        return new PreviewContentPolicy(host is null ? null : folder, host, _context.AllowRemoteContent || _tab.RemoteContentAllowed);
    }

    /// <summary>
    /// Brings the web host and then the page to <see cref="CurrentContentPolicy"/>. Updates run one after another, so the
    /// page always ends with the newest policy and never learns one before the host enforces it. UI thread.
    /// </summary>
    private Task UpdateContentPolicyAsync(bool sendToPage, bool force = false)
    {
        Task previous = _policyUpdate;
        _policyUpdate = RunAsync();
        return _policyUpdate;

        async Task RunAsync()
        {
            try
            {
                await previous.ConfigureAwait(true);
            }
            catch (Exception e)
            {
                _log.LogDebug("An earlier content policy update of {Title} failed: {Message}", _tab.Title, e.Message);
            }

            if (_disposed)
            {
                return;
            }

            PreviewContentPolicy next = CurrentContentPolicy();
            if (!force && next == _policy)
            {
                return;
            }

            if (_policyTarget is { } target)
            {
                await target.ApplyContentPolicyAsync(next).ConfigureAwait(true);
            }

            if (!string.Equals(_policy?.Folder, next.Folder, StringComparison.Ordinal))
            {
                ResetDataFiles(); // the same names are other files now
            }

            _policy = next;
            if (sendToPage && !_disposed && _documentOpen && _endpoint is { IsReady: true } endpoint)
            {
                try
                {
                    await endpoint.SendEventAsync(BridgeMessages.ContentPolicy, new ContentPolicyPayload { DocId = DocId, Policy = next.ToWire() })
                        .ConfigureAwait(true);
                }
                catch (Exception e) when (e is BridgeException or InvalidOperationException or ObjectDisposedException or OperationCanceledException)
                {
                    _log.LogDebug("Could not send content.policy to the editor of {Title}: {Message}", _tab.Title, e.Message);
                }

                SendImage(); // the file has another address in another folder
            }
        }
    }

    private void OnContentSettingsChanged(object? sender, EventArgs e) => Post(() => _ = UpdateContentPolicyAsync(sendToPage: true));

    /// <summary><c>content.requestRemote</c>: the user clicked "Load for this document" (ADR 0234). The new policy reaches the
    /// page as <c>content.policy</c> before this answer.</summary>
    private async Task<ContentRequestRemoteResult> AllowRemoteAsync(ContentRequestRemotePayload payload)
    {
        if (_disposed || !string.Equals(payload.DocId, DocId, StringComparison.Ordinal))
        {
            throw new BridgeException(ErrorCode.NotFound, $"No document '{payload.DocId}' in this editor.");
        }

        _tab.RemoteContentAllowed = true; // raises PropertyChanged, which starts the update
        await UpdateContentPolicyAsync(sendToPage: true).ConfigureAwait(true);
        _log.LogInformation("Remote content allowed for {Title} (this session)", _tab.Title);
        return new ContentRequestRemoteResult { Allowed = true };
    }

    /// <summary><c>link.open</c>: a link clicked in the preview (ADR 0232). The page never navigates; Folio decides.</summary>
    private async Task<LinkOpenResult> OpenLinkAsync(LinkOpenPayload payload)
    {
        if (_disposed || !string.Equals(payload.DocId, DocId, StringComparison.Ordinal))
        {
            throw new BridgeException(ErrorCode.NotFound, $"No document '{payload.DocId}' in this editor.");
        }

        LinkTarget target = LinkResolver.Resolve(payload.Href, _tab.FilePath);
        switch (target.Kind)
        {
            case LinkTargetKind.External when _context.ExternalLauncher is { } launcher:
                bool opened = launcher.TryOpen(target.Uri!);
                if (!opened)
                {
                    _log.LogWarning("The system could not open a link from {Title}: {Uri}", _tab.Title, LogPrivacy.SiteOf(target.Uri));
                }

                return new LinkOpenResult { Opened = opened, Outcome = opened ? LinkOpenOutcome.External : LinkOpenOutcome.Refused };
            case LinkTargetKind.LocalFile when _context.LinkOpener is { } opener:
                LinkOpenOutcome outcome = await opener.OpenLinkedDocumentAsync(_tab, target.Path!, target.Fragment).ConfigureAwait(true);
                return new LinkOpenResult { Opened = outcome == LinkOpenOutcome.Document, Outcome = outcome };
            default:
                _log.LogInformation("Refused a link from the preview of {Title}: {Reason}", _tab.Title, target.Reason ?? "no handler");
                return new LinkOpenResult { Opened = false, Outcome = LinkOpenOutcome.Refused };
        }
    }

    /// <summary>
    /// <c>content.readData</c> (folio-7aq.20, ADR 0310): a chart or map reads its data. Decided again here under the policy
    /// the page was given: a relative path only from the document's folder (<see cref="DocumentDataFiles"/>), an http(s)
    /// URL only when remote content is allowed and only through <see cref="EditorHostContext.RemoteData"/>. The read runs
    /// off the UI thread.
    /// </summary>
    private async ValueTask<ContentReadDataResult> ReadDataAsync(ContentReadDataPayload request, CancellationToken cancellationToken)
    {
        var state = new TaskCompletionSource<(bool Known, PreviewContentPolicy Policy, string Title)>(TaskCreationOptions.RunContinuationsAsynchronously);
        _dispatcher.Post(() => state.TrySetResult((
            !_disposed && string.Equals(request.DocId, DocId, StringComparison.Ordinal), _policy ?? PreviewContentPolicy.None, _tab.Title)));
        (bool known, PreviewContentPolicy policy, string title) = await state.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        if (!known)
        {
            throw new BridgeException(ErrorCode.NotFound, $"No document '{request.DocId}' in this editor.");
        }

        string url = request.Url ?? string.Empty;
        bool remote = url.StartsWith("http:", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https:", StringComparison.OrdinalIgnoreCase);
        DataReadResult result;
        if (remote)
        {
            if (!policy.RemoteAllowed)
            {
                throw Refused("remote content is blocked for this document");
            }

            if (_context.RemoteData is not { } fetcher)
            {
                throw Refused("remote data is not available");
            }

            result = await fetcher.FetchTextAsync(url, cancellationToken).ConfigureAwait(false);
        }
        else if (policy.Folder is not { } folder)
        {
            throw Refused("save the document first; data files are read from its folder");
        }
        else
        {
            await FollowDataFileAsync(folder, url, cancellationToken).ConfigureAwait(false);
            result = await Task.Run(() => DocumentDataFiles.ReadTextAsync(folder, url, cancellationToken), cancellationToken).ConfigureAwait(false);
        }

        if (result.IsRead)
        {
            return new ContentReadDataResult { Text = result.Text! };
        }

        _log.LogInformation("Chart data for {Title} not read ({Url}): {Reason}", title, LogPrivacy.SiteOf(url), result.Reason);
        throw new BridgeException(
            result.Problem switch
            {
                DocumentFileProblem.NotFound => ErrorCode.NotFound,
                DocumentFileProblem.TooLarge => ErrorCode.TooLarge,
                _ => ErrorCode.Forbidden,
            },
            result.Reason ?? "refused");

        BridgeException Refused(string reason)
        {
            _log.LogInformation("Chart data for {Title} refused: {Reason}", title, reason);
            return new BridgeException(ErrorCode.Forbidden, reason);
        }
    }

    /// <summary>Runs <paramref name="work"/> on the UI thread and returns its result (for request handlers on the bridge loop).</summary>
    private async Task<T> OnUiAsync<T>(Func<Task<T>> work)
    {
        Task<T>? task = null;
        await _dispatcher.InvokeAsync(() => task = work()).ConfigureAwait(false);
        return await task!.ConfigureAwait(false);
    }

    /// <summary>The protocol has no CR: a CR-dominant document uses LF for typed breaks (Core re-terminates them anyway, ADR 0120).</summary>
    private static EolKind ToEol(LineEnding ending) => ending == LineEnding.CrLf ? EolKind.Crlf : EolKind.Lf;

    /// <summary>
    /// Brings the page's model EOL (typed breaks, clipboard text) in step with Core after "Change Line Endings" (ADR 0221).
    /// The text itself needs nothing: the page holds the same lines whatever their terminators.
    /// </summary>
    private void SendEolIfChanged(TextDocument sent, TextDocument current)
    {
        if (ToEol(sent.NewLineEnding) != ToEol(current.NewLineEnding))
        {
            Send(BridgeMessages.DocSetOptions, new DocSetOptionsPayload { DocId = DocId, Eol = ToEol(current.NewLineEnding) });
        }
    }

    /// <summary>
    /// The status bar's render state (ADR 0222, amended at the folio-7aq.14 merge): Rendering until the editor is ready
    /// for the newest <c>doc.open</c> and, outside Raw mode, the preview has rendered that open at least once. Unlike
    /// <see cref="IsRenderComplete"/> it ignores later versions, so typing in Split mode does not flash "Rendering…" on
    /// every keystroke; waiters (tests, Folio.Snap) keep the strict rule.
    /// </summary>
    private void UpdateRenderState()
    {
        bool editorReady = _readySeq == _opensSinceHello;
        bool previewShown = PageViewMode == TabViewMode.Raw || _previewSeq == _opensSinceHello;
        TabRenderState state = _disposed || _opensSinceHello == 0 || OpenFailure is not null
            ? TabRenderState.None
            : editorReady && previewShown ? TabRenderState.Complete : TabRenderState.Rendering;
        _tab.SetRenderState(state);
    }

    /// <summary>The user works in the page (<c>view.userActive</c>, ADR 0835): follow mode holds its switches for a few seconds.</summary>
    private void OnViewUserActive(ViewUserActivePayload payload)
    {
        if (!_disposed && string.Equals(payload.DocId, DocId, StringComparison.Ordinal))
        {
            _tab.NoteUserActive();
        }
    }

    /// <summary>The page's number of marked places (<c>changeMarks.count</c>, ADR 0834): the tab's status bar item.</summary>
    private void OnChangeMarksCount(ChangeMarksCountPayload payload)
    {
        if (_disposed || !string.Equals(payload.DocId, DocId, StringComparison.Ordinal))
        {
            return;
        }

        _changeMarkCount = (int)Math.Clamp(payload.Count, 0, int.MaxValue);
        PushChangeMarkCount();
    }

    private int _changeMarkCount;

    private void PushChangeMarkCount()
    {
        if (!_disposed && ReferenceEquals(_tab.PageLink, this))
        {
            _tab.NoteChangeMarkCount(_context.Settings.ChangeMarks is Folio.Core.Bridge.Protocol.ChangeMarksMode.Fade ? 0 : _changeMarkCount);
        }
    }

    private void OnDocumentOpened(long version)
    {
        if (_disposed || _openingVersion != version)
        {
            return; // A newer doc.open superseded this one.
        }

        _openingVersion = null;
        _sentOpen = null;
        _version = version;
        _altVersionId = version;
        _documentOpen = true;
        SetOpenFailure(null);
        _tab.TrackOutsideUndo(static u => u.Opened());
        SignalVersion();
        SignalRender();

        // Core may have changed (a line-ending change, a reload with no page) while the page was loading the older snapshot.
        if (_pageDocument is { } sent)
        {
            TextDocument current = _tab.Document;
            Converge();
            SendEolIfChanged(sent, current);
        }

        SendChangedOpenOptions();
        if (Volatile.Read(ref _resyncing) == 0)
        {
            ReplayEarlyEdits(); // after Converge, so they are moved past what Core changed meanwhile; a reopen does it when it ends
        }

        SignalIdle();
        SignalOpen();

        SendPendingReveal();
        SendPendingFragment();
        SendViewMode();
        SendZoom(); // the tab's zoom changed while the page was loading

        // The policy changed while the page was loading the doc.open that carried the old one.
        if (_policy is { } policy && policy != _openPolicy)
        {
            Send(BridgeMessages.ContentPolicy, new ContentPolicyPayload { DocId = DocId, Policy = policy.ToWire() });
        }

        SendImage();
        DocumentOpened?.Invoke(this, EventArgs.Empty);
    }

    // ---- Page -> Core -----------------------------------------------------------------------------

    private void OnDocChanged(DocChangedPayload change)
    {
        if (_disposed)
        {
            return;
        }

        if (!_documentOpen && string.Equals(change.DocId, DocId, StringComparison.Ordinal) && TryHandleEditWhileNotOpen(change))
        {
            return; // The page's doc.open is on its way or failed: the edit is kept (ADR 0513, 0854).
        }

        if (!string.Equals(change.DocId, DocId, StringComparison.Ordinal) || !_documentOpen)
        {
            _log.LogWarning("Ignored doc.changed for {DocId} (open {Open}) in the editor of {Title}", change.DocId, _documentOpen, _tab.Title);
            return;
        }

        // While a reopen reads the page's text (ADR 0513), edits are still handled as usual where they fit Core's version; one that
        // does not fit is part of the text being read (the page answers after it), so it is not lost.
        if (change.Origin == ChangeOrigin.Host)
        {
            OnHostEcho(change);
            SignalIdle();
            return;
        }

        if (change.BaseVersion != _version)
        {
            _ = ReopenFromCoreAsync($"doc.changed based on version {change.BaseVersion}, Core is at {_version}");
            NoteUnappliedEdit(change);
            return;
        }

        // Never dropped (ADR 0510, 0511): Core either holds the text this edit was made on (a page-first edit in flight has not
        // changed Core yet) or is ahead of the page by a pushed edit, which the user's edit is rebased past.
        try
        {
            _applyingFromPage = true;
            ApplyPageEdit(change);
        }
        catch (Exception e) when (e is BridgeException or ArgumentException or InvalidOperationException)
        {
            _log.LogError("Could not apply doc.changed {Version} to {Title}: {Message}", change.Version, _tab.Title, e.Message);
            _ = ReopenFromCoreAsync("an edit from the page could not be applied");
            NoteUnappliedEdit(change);
            return;
        }
        finally
        {
            _applyingFromPage = false;
        }

        // A host edit in flight was made on the text before this edit: the page answers it with a conflict.
        if (_corePush is { } push)
        {
            push.Overtaken = true;
        }

        if (_pageEdit is { } pageEdit)
        {
            pageEdit.Overtaken = true;
        }

        _version = change.Version;
        _altVersionId = change.AltVersionId;
        _tab.TrackOutsideUndo(u =>
        {
            if (change.Origin is ChangeOrigin.Undo or ChangeOrigin.Redo)
            {
                u.Moved(change.Version, change.AltVersionId);
            }
            else
            {
                u.Edited(change.Version);
            }

            if (!_tab.IsDirty)
            {
                u.MatchesFile();
            }
        });
        SignalVersion();
        SignalIdle();
    }

    private void OnViewState(ViewStatePayload payload)
    {
        if (_disposed || !string.Equals(payload.DocId, DocId, StringComparison.Ordinal))
        {
            return;
        }

        // The page's zoom (Ctrl+wheel and the zoom keys in the page, ADR 0734) is the tab's zoom: its own, or none when it is the
        // setting. A report still in flight from before a view.setZoom briefly sets the old zoom; the page's next report corrects it.
        _pageZoom = Folio.Core.Settings.ZoomLevels.Normalize(payload.State.Zoom);
        bool follows = Folio.Core.Settings.ZoomLevels.Same(_pageZoom, _tab.DefaultZoom);
        var next = EditorViewStates.WithContentZoom(EditorViewStates.ToTabViewState(payload.State, _tab.ViewState), follows ? null : _pageZoom);
        if (!_tab.IsText)
        {
            next = next with { CaretLine = null, CaretColumn = null }; // a picture has no caret for the status bar to show
        }

        if (!EditorViewStates.SameEditorState(next, _tab.ViewState))
        {
            _tab.ViewState = next;
        }

        _tab.NotePageEditState(payload.Edit); // the Edit menu's enablement (ADR 0851); null from a page older than M9
    }

    private void OnViewReady(ViewReadyPayload payload)
    {
        if (_disposed || !string.Equals(payload.DocId, DocId, StringComparison.Ordinal) || payload.Surface != Surface.Editor)
        {
            return;
        }

        _readySeq = payload.Seq;
        SignalRender();
    }

    /// <summary><c>render.completed</c> (ADR 0215): the preview shows <c>version</c> of the page's <c>doc.open</c>
    /// number <c>seq</c>. Events arrive in order behind the <c>doc.changed</c> that produced the version.</summary>
    private void OnRenderCompleted(RenderCompletedPayload payload)
    {
        if (_disposed || !string.Equals(payload.DocId, DocId, StringComparison.Ordinal))
        {
            return;
        }

        _previewSeq = payload.Seq;
        _previewVersion = payload.Version;
        if (payload.BlockErrors > 0)
        {
            _log.LogInformation("The preview of {Title} rendered version {Version} with {Errors} block error(s)", _tab.Title, payload.Version, payload.BlockErrors);
        }

        SignalRender();
    }

    /// <summary>
    /// Raised on the UI thread for each key typed behind a command that takes the keyboard elsewhere, while the page still had it (ADR 0887).
    /// The page did not enter it: the shell puts it where the command went. Only with a context that holds typing.
    /// </summary>
    public event EventHandler<TypedAheadEventArgs>? TypedAhead;

    private void OnTypedAhead(CommandTypedAheadPayload payload)
    {
        // One key: a character is at most a surrogate pair.
        if (_disposed || payload.Text.Length is 0 or > 2 || !_context.HoldsTypingBehind(payload.CommandId))
        {
            return;
        }

        TypedAhead?.Invoke(this, new TypedAheadEventArgs(payload.CommandId, payload.Text));
    }

    private async Task InvokeCommandAsync(CommandInvokePayload payload)
    {
        if (_disposed)
        {
            return;
        }

        if (!_context.PageMayInvoke(payload.CommandId, payload.Args))
        {
            _log.LogWarning("command.invoke from the editor of {Title} was refused: not a command the page sends", _tab.Title);
            return;
        }

        try
        {
            CommandExecutionResult result = await _commands.ExecuteAsync(payload.CommandId, payload.Args).ConfigureAwait(true);
            if (result != CommandExecutionResult.Executed)
            {
                _log.LogInformation("command.invoke {CommandId} from the editor of {Title}: {Result}", payload.CommandId, _tab.Title, result);
            }
        }
        catch (Exception e)
        {
            _log.LogError(e, "command.invoke {CommandId} from the editor of {Title} failed", payload.CommandId, _tab.Title);
        }
    }

    private void OnLogWrite(LogWritePayload payload)
    {
        LogLevel level = payload.Level switch
        {
            PageLogLevel.Debug => LogLevel.Debug,
            PageLogLevel.Info => LogLevel.Information,
            PageLogLevel.Warn => LogLevel.Warning,
            _ => LogLevel.Error,
        };
        string context = payload.Context is { Count: > 0 } c ? " " + string.Join(", ", c.Select(kv => $"{kv.Key}={kv.Value}")) : string.Empty;
        _log.Log(level, "[editor page {DocId}] {Message}{Context}", DocId, payload.Message, context);
    }

    private void OnErrorReport(ErrorReportPayload payload)
    {
        _log.LogError("[editor page {DocId}] {Source}: {Message}{Stack}", DocId, payload.Source, payload.Message,
            payload.Stack is null ? string.Empty : Environment.NewLine + payload.Stack);
        Post(() => _ = CheckAfterPageErrorAsync());
    }

    /// <summary>After a page error the page's model may have changed without a forwarded event (ADR 0120): compare,
    /// and reload the page from Core if they differ.</summary>
    private async Task CheckAfterPageErrorAsync()
    {
        if (_disposed || _endpoint is not { IsReady: true } endpoint || !_documentOpen)
        {
            return;
        }

        try
        {
            DocFlushResult result = await endpoint.RequestAsync(BridgeMessages.DocFlush, new DocFlushPayload { DocId = DocId }).ConfigureAwait(true);
            await WaitForVersionAsync(result.Version, CancellationToken.None).ConfigureAwait(true);
            if (_disposed || !_documentOpen || _version != result.Version)
            {
                return; // Moved on meanwhile; the next save checks again.
            }

            string coreHash = await Task.Run(_tab.Document.ComputeLfNormalizedSha256).ConfigureAwait(true);
            if (!string.Equals(coreHash, result.LfSha256, StringComparison.Ordinal))
            {
                // The page's model changed without telling Core (ADR 0120): that is not user input, so Core's text is shown
                // again; edits typed meanwhile are still kept (ADR 0513).
                await ReopenFromCoreAsync($"page error left it out of step (page {result.LfSha256}, Core {coreHash})", takePageText: false).ConfigureAwait(true);
            }
        }
        catch (Exception e) when (e is BridgeException or InvalidOperationException or ObjectDisposedException)
        {
            _log.LogWarning("Consistency check after a page error in {Title} failed: {Message}", _tab.Title, e.Message);
        }
    }

    /// <summary>
    /// Save mismatch: the editor's text wins (ARCHITECTURE 4.3). Core takes it as one edit over the lines that differ,
    /// so lines both sides agree on keep their own terminators. Returns false when the page text could not be taken
    /// (read-only document, page gone); then the page is reloaded from Core instead.
    /// </summary>
    private async Task<bool> ResyncFromPageAsync()
    {
        if (_disposed || _endpoint is not { IsReady: true } endpoint)
        {
            return false;
        }

        if (_tab.IsReadOnly)
        {
            await ReopenFromCoreAsync("read-only document differed from the editor", takePageText: false).ConfigureAwait(true);
            return false;
        }

        try
        {
            DocGetTextResult page = await endpoint.RequestAsync(BridgeMessages.DocGetText, new DocGetTextPayload { DocId = DocId }).ConfigureAwait(true);
            TextDocument core = _tab.Document;
            DocumentEdit? edit = await Task.Run(() => LfText.Diff(LfText.Of(core), LfText.Normalize(page.Content))).ConfigureAwait(true);
            if (!ReferenceEquals(core, _tab.Document))
            {
                await ReopenFromCoreAsync("the document changed during the resync").ConfigureAwait(true);
                return false;
            }

            if (edit is not null)
            {
                _applyingFromPage = true;
                try
                {
                    _tab.ApplyEdits([edit]);
                }
                finally
                {
                    _applyingFromPage = false;
                }
            }

            _pageDocument = _tab.Document;
            _version = page.Version;
            SignalVersion();
            _log.LogWarning("Took the editor's text into Folio's copy of {Title} (version {Version})", _tab.Title, page.Version);
            return true;
        }
        catch (Exception e) when (e is BridgeException or ArgumentException or InvalidOperationException or ObjectDisposedException)
        {
            _log.LogError("Taking the editor's text of {Title} failed: {Message}", _tab.Title, e.Message);
            await ReopenFromCoreAsync("taking the editor's text failed").ConfigureAwait(true);
            return false;
        }
    }

    // ---- Editor actions and paste-image (folio-7aq.15) ------------------------------------------------

    // ---- Diff view (folio-e33.6, ADR 0350) ----------------------------------------------------------

    /// <summary>
    /// Shows the page's diff view for this tab: <paramref name="diskText"/> (the file as Core decoded it, any terminators) on the left,
    /// the page's live buffer on the right. Large text is chunked by the bridge like <c>doc.open</c> content. Opening again replaces
    /// the disk text. Accepting a change in the view is an ordinary edit that arrives as <c>doc.changed</c> (origin <c>user</c>), so
    /// Core, dirty tracking and hot exit need nothing special. Returns false when no page document is open or the page refused;
    /// nothing is thrown for a page that is gone. Call on the UI thread.
    /// </summary>
    /// <remarks>Called by <c>ExternalChangeViewModel.ShowChangesCommand</c> (ADR 0348); the banner that shows that command is
    /// folio-e33.5 (ADR 0350).</remarks>
    /// <param name="diskText">The text on disk.</param>
    /// <param name="diskLabel">Optional caption for the disk side, for example <c>On disk, changed 14:03</c>.</param>
    /// <param name="cancellationToken">Cancels the wait for the page's answer.</param>
    public Task<bool> OpenDiffAsync(string diskText, string? diskLabel = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(diskText);
        return OpenDiffCoreAsync(new DiffOpenPayload { DocId = DocId, DiskText = diskText, DiskLabel = diskLabel }, cancellationToken);
    }

    /// <summary>
    /// Shows <paramref name="versionText"/>, an older version from local history, against the page's live buffer in the same diff view
    /// (ADR 0868): its actions are worded as reverting and put the version's lines back into the buffer as ordinary undoable edits.
    /// Nothing is written to the file. Waits for a page that is still loading, like the version views; a newer request for a version
    /// or comparison made meanwhile wins. False when it is not shown. Call on the UI thread.
    /// </summary>
    public async Task<bool> OpenComparisonAsync(string versionText, string label, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(versionText);
        ArgumentNullException.ThrowIfNull(label);
        int request = ++_historyOpenRequests;
        if (_disposed || (!_documentOpen && !await WaitForDocumentOpenAsync(cancellationToken).ConfigureAwait(true)) || request != _historyOpenRequests)
        {
            return false;
        }

        return await OpenDiffCoreAsync(new DiffOpenPayload { DocId = DocId, DiskText = versionText, DiskLabel = label, Kind = DiffKind.History }, cancellationToken).ConfigureAwait(true);
    }

    private async Task<bool> OpenDiffCoreAsync(DiffOpenPayload payload, CancellationToken cancellationToken)
    {
        if (_disposed || !_documentOpen || _endpoint is not { IsReady: true } endpoint)
        {
            return false;
        }

        int eventsBefore = _diffStateEvents;
        try
        {
            await endpoint.RequestAsync(BridgeMessages.DiffOpen, payload, cancellationToken)
                .ConfigureAwait(true);
        }
        catch (Exception e) when (e is BridgeException or InvalidOperationException or ObjectDisposedException)
        {
            _log.LogWarning("The editor of {Title} could not open the diff view: {Message}", _tab.Title, e.Message);
            return false;
        }

        // The page's diff.state follows with the hunk count. If one already arrived while this call resumed, it is newer
        // than the page's answer and stays authoritative.
        if (_diffStateEvents == eventsBefore)
        {
            DiffKind kind = payload.Kind ?? DiffKind.Disk;
            SetDiffState(kind, _diffHunkCount, counted: _diffKind == kind && _diffCounted, closeReason: null);
        }

        return true;
    }

    /// <summary>Hides the page's diff view (<c>diff.close</c>). Does nothing when none is open. The page answers with a <c>diff.state</c>
    /// event, which clears <see cref="IsDiffOpen"/>. Call on the UI thread.</summary>
    public void CloseDiff()
    {
        if (IsDiffOpen)
        {
            Send(BridgeMessages.DiffClose, new DiffClosePayload { DocId = DocId });
        }
    }

    private void OnDiffState(DiffStatePayload state)
    {
        if (_disposed || !string.Equals(state.DocId, DocId, StringComparison.Ordinal))
        {
            return;
        }

        _diffStateEvents++;
        SetDiffState(state.Open ? state.Kind ?? DiffKind.Disk : null, (int)Math.Clamp(state.HunkCount, 0, int.MaxValue), counted: true, state.CloseReason);
    }

    private void SetDiffState(DiffKind? kind, int hunkCount, bool counted, DiffCloseReason? closeReason)
    {
        bool open = kind is not null;
        int count = open ? hunkCount : 0;
        bool changed = _diffKind != kind || _diffHunkCount != count;
        if (!changed && _diffCounted == counted)
        {
            return;
        }

        _diffKind = kind;
        _diffHunkCount = count;
        _diffCounted = counted;
        if (ReferenceEquals(_tab.PageLink, this) || !open)
        {
            _tab.NoteDiffView(kind, counted ? count : null); // the History panel's status, and the HTML/LaTeX layout (ADR 0868)
        }

        if (changed)
        {
            DiffStateChanged?.Invoke(this, new DiffStateChangedEventArgs(open, count, closeReason));
        }
    }

    /// <summary>The tab asked the page to run an action (<c>editor.action</c>, ADR 0243). The page edits like a user, so the
    /// result comes back as an ordinary <c>doc.changed</c>.</summary>
    private void OnTabEditorActionRequested(object? sender, EditorActionEventArgs e)
    {
        if (_documentOpen)
        {
            Send(BridgeMessages.EditorAction, new EditorActionPayload { DocId = DocId, Action = e.Action });
        }
    }

    /// <summary>
    /// <c>clipboard.pasteImage</c> (ADR 0244): the page saw an image and no text on the clipboard. The host reads the clipboard
    /// image itself (on the UI thread, through <see cref="IClipboard"/>), saves it as a new file in <c>assets/</c> beside the
    /// document and answers with the relative path; the page inserts the Markdown link as an ordinary edit. Untitled and
    /// read-only documents are refused with a message. Nothing but the new image file is ever written.
    /// </summary>
    private async ValueTask<ClipboardPasteImageResult> PasteImageAsync(ClipboardPasteImagePayload request, CancellationToken cancellationToken)
    {
        if (!string.Equals(request.DocId, DocId, StringComparison.Ordinal))
        {
            throw new BridgeException(ErrorCode.NotFound, $"Document '{request.DocId}' is not open in this editor.");
        }

        IClipboard clipboard = _context.Clipboard
            ?? throw new BridgeException(ErrorCode.Internal, "The host has no clipboard to read an image from.");

        // Everything about the tab and the clipboard is read on the UI thread; the file write happens off it.
        var read = new TaskCompletionSource<(string? Path, bool ReadOnly, string Title, ClipboardImage? Image)>(TaskCreationOptions.RunContinuationsAsynchronously);
        _dispatcher.Post(async () =>
        {
            try
            {
                string? path = _tab.FilePath;
                bool readOnly = _tab.IsReadOnly;
                string title = _tab.Title;
                ClipboardImage? image = path is null || readOnly ? null : await clipboard.GetImageAsync().ConfigureAwait(true);
                read.TrySetResult((path, readOnly, title, image));
            }
            catch (Exception e)
            {
                read.TrySetException(e);
            }
        });
        string? documentPath;
        bool isReadOnly;
        string title;
        ClipboardImage? image;
        try
        {
            (documentPath, isReadOnly, title, image) = await read.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ClipboardUnavailableException e)
        {
            // The page has already cancelled the browser's own paste, so silence here would be a paste that does nothing
            // (folio-9om, ADR 0812): say why.
            _log.LogWarning(
                "Paste image into document {DocId}: the clipboard could not be read (HRESULT 0x{HResult:X8}, busy {Busy}, {Attempts} attempt(s) in {Elapsed} ms)",
                DocId, e.HResult, e.Busy, e.Attempts, (long)e.Elapsed.TotalMilliseconds);
            ShowPasteImageError("Cannot paste the image", e.Message);
            throw new BridgeException(ErrorCode.Internal, "The clipboard could not be read: " + e.Message);
        }

        if (isReadOnly)
        {
            ShowPasteImageError("Cannot paste the image", $"\"{title}\" is read-only, so Folio will not add an image next to it.");
            throw new BridgeException(ErrorCode.Forbidden, "The document is read-only.");
        }

        if (documentPath is null)
        {
            ShowPasteImageError("Save the document first", "Pasted images are saved in an \"assets\" folder next to the document. Save this document, then paste the image again.");
            throw new BridgeException(ErrorCode.Forbidden, "The document has no folder yet.");
        }

        if (image is null)
        {
            throw new BridgeException(ErrorCode.NotFound, "The clipboard holds no image.");
        }

        try
        {
            SavedAsset saved = await Task.Run(() => ImageAssets.SaveNew(documentPath, image.Bytes, image.Extension, DateTimeOffset.Now), cancellationToken).ConfigureAwait(false);
            _log.LogInformation("Saved a pasted image for {Title} as {Path}", title, LogPrivacy.HashPath(saved.FullPath));
            return new ClipboardPasteImageResult { RelativePath = saved.RelativePath };
        }
        catch (ArgumentOutOfRangeException)
        {
            ShowPasteImageError("Cannot paste the image", "The image on the clipboard is too large to save.");
            throw new BridgeException(ErrorCode.TooLarge, "The image is too large.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _log.LogWarning(e, "Could not save a pasted image for {Title}", title);
            ShowPasteImageError("Cannot paste the image", e.Message);
            throw new BridgeException(ErrorCode.Internal, "The image could not be saved: " + e.Message);
        }
    }

    private void ShowPasteImageError(string title, string message) =>
        _dispatcher.Post(() => _ = _dialogs.ShowErrorAsync(title, message));

    // ---- Core -> page -----------------------------------------------------------------------------

    private void OnTabDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        if (!_disposed && (e.Cause is DocumentChangeCause.ExternalReload or DocumentChangeCause.Reverted))
        {
            OnDocumentLoadedFromDisk();
        }

        if (_disposed || _applyingFromPage || !_documentOpen)
        {
            return; // Our own edit, or no page yet (OnDocumentOpened catches up).
        }

        if (e.Cause is DocumentChangeCause.Saved or DocumentChangeCause.SavedAs)
        {
            SendSaved(e);
        }
        else if (e.Previous.IsText != e.Current.IsText)
        {
            SendFormatChanged(); // read again under a name that says it is a picture, or no longer one (ADR 0875)
        }
        else if (e.Cause == DocumentChangeCause.Moved)
        {
            // Renamed in the workspace tree (ADR 0524): nothing was saved, but the extension, and so the language and the
            // available views, may differ. The folder change reaches the page through the FilePath property (content policy).
            SendFormatChanged();
        }

        TextDocument pageHad = _pageDocument ?? e.Previous;
        if (!string.Equals(e.Previous.Text, e.Current.Text, StringComparison.Ordinal))
        {
            // An automatic reload of what another program wrote is the one change the page highlights and explains (SPEC 5.4,
            // ADR 0352); a revert or reopen is the user's own action, and the other host edits are bookkeeping. Replacements
            // normally go to the page first (ADR 0511) and do not come here; this pushes what Core changed on its own.
            _pushReason = e.Cause is DocumentChangeCause.Reverted or DocumentChangeCause.Reopened ? ApplyEditsReason.Revert : ApplyEditsReason.Reload;
            _pushHighlight = e.Cause == DocumentChangeCause.ExternalReload && HighlightsReloadOf(e.Current);
            Converge();
        }
        else if (ReferenceEquals(_pageDocument, e.Previous))
        {
            _pageDocument = e.Current; // Same text (save, encoding): the page needs nothing.
            SignalIdle();
        }

        // Change Line Endings (and a revert or reopen that finds another dominant ending): the lines are the page's lines
        // already, only the model's EOL follows (ADR 0221).
        SendEolIfChanged(pageHad, e.Current);
        SendImage();
    }

    private void SendSaved(DocumentChangedEventArgs e)
    {
        Send(BridgeMessages.DocSaved, new DocSavedPayload { DocId = DocId, Version = _version, AltVersionId = _altVersionId });
        if (e.Cause == DocumentChangeCause.SavedAs)
        {
            SendFormatChanged();
        }
    }

    private void SendFormatChanged()
    {
        Send(BridgeMessages.DocSetOptions, new DocSetOptionsPayload { DocId = DocId, LanguageId = _tab.Format.LanguageId });
        SendViewMode(); // the new format may be HTML, whose rendered view is not the page's (ADR 0406)
        SignalRender();
    }

    private void OnTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DocumentTabViewModel.PendingRevealLine))
        {
            SendPendingReveal();
        }
        else if (e.PropertyName == nameof(DocumentTabViewModel.PendingRevealFragment))
        {
            SendPendingFragment();
        }
        else if (e.PropertyName == nameof(DocumentTabViewModel.EffectiveZoom))
        {
            SendZoom();
        }
        else if (e.PropertyName == nameof(DocumentTabViewModel.ViewMode))
        {
            SendViewMode();
            SignalRender(); // Raw needs no preview: a waiter may be done now (ADR 0215).
        }
        else if (e.PropertyName is nameof(DocumentTabViewModel.FilePath) or nameof(DocumentTabViewModel.RemoteContentAllowed))
        {
            // Save As moves the document to another folder; "Load" allows remote images (ADR 0233, 0234).
            _ = UpdateContentPolicyAsync(sendToPage: true);
        }
        else if (e.PropertyName == nameof(DocumentTabViewModel.EffectiveWatchMode))
        {
            OnDataWatchModeChanged();
        }
        else if (e.PropertyName == nameof(DocumentTabViewModel.Issues))
        {
            _issuesSent = false;
            SendIssues();
        }
        else if (e.PropertyName == nameof(DocumentTabViewModel.Title) && _documentOpen)
        {
            // Renamed, or saved under another name: the page's name for screen readers and the title of an export follow.
            Send(BridgeMessages.DocSetOptions, new DocSetOptionsPayload { DocId = DocId, DisplayName = _tab.Title });
        }
        else if (e.PropertyName == nameof(DocumentTabViewModel.IsReadOnly) && _documentOpen)
        {
            // The file's read-only attribute changed while the tab is open (ADR 0180): lock or unlock the editor.
            Send(BridgeMessages.DocSetOptions, new DocSetOptionsPayload { DocId = DocId, ReadOnly = _tab.IsReadOnly });
        }
    }

    /// <summary>
    /// Tells the page the tab's zoom (<c>view.setZoom</c>, ADR 0734) when it is not the zoom the page shows: a zoom command, the
    /// HTML view's own zoom, a new <c>editor.zoom</c> for a tab that follows it. A zoom the page reported itself is not sent back.
    /// </summary>
    private void SendZoom()
    {
        double zoom = _tab.EffectiveZoom;
        if (!_documentOpen || Folio.Core.Settings.ZoomLevels.Same(zoom, _pageZoom))
        {
            return;
        }

        _pageZoom = zoom;
        Send(BridgeMessages.ViewSetZoom, new ViewSetZoomPayload { DocId = DocId, Zoom = zoom });
    }

    /// <summary>
    /// Tells the page the tab's view mode (<c>view.setMode</c>, ADR 0170): after every <c>doc.open</c> and on every change
    /// while the document is open. A change while a (re)open is in flight is picked up by that open. Sent after every open,
    /// raw included: the page keeps its mode across a <c>doc.open</c> of the same page, so a tab switched back to raw
    /// during a reopen would otherwise stay rendered.
    /// </summary>
    private void SendViewMode()
    {
        if (!_documentOpen)
        {
            return;
        }

        Send(BridgeMessages.ViewSetMode, new ViewSetModePayload { DocId = DocId, Mode = ToWire(PageViewMode) });
    }

    /// <summary>
    /// The mode the editor page shows (ADR 0406): the tab's mode, except for HTML, whose rendered view is the isolated WebView2
    /// beside the page (SPEC 5.6), never the page's own preview; the page then shows only Monaco and the shell lays the
    /// isolated view out next to it (Split), alone (Rendered) or not at all (Raw).
    /// </summary>
    internal TabViewMode PageViewMode => _tab.Format.HasIsolatedRenderedView ? TabViewMode.Raw : _tab.ViewMode;

    private static WireViewMode ToWire(TabViewMode mode) => mode switch
    {
        TabViewMode.Rendered => WireViewMode.Rendered,
        TabViewMode.Split => WireViewMode.Split,
        _ => WireViewMode.Raw,
    };

    private void SendPendingReveal()
    {
        if (_disposed || !_documentOpen || _tab.PendingRevealLine is not { } line || _endpoint is not { IsReady: true })
        {
            return;
        }

        int? column = _tab.PendingRevealColumn;
        (int Line, int Column)? end = _tab.PendingRevealEnd;
        _tab.PendingRevealLine = null;
        Send(BridgeMessages.ViewReveal, new ViewRevealPayload
        {
            DocId = DocId,
            Line = line,
            Column = column,
            EndLine = end?.Line, // M5 (ADR 0532): an older page ignores the end and only moves the caret
            EndColumn = end?.Column,
        });
    }

    /// <summary>
    /// A link fragment waiting for the page (folio-dz3, ADR 0284): sent as the existing <c>editor.action</c> event, so the bridge
    /// schema is unchanged. The page resolves it with the renderer's slugs; no match leaves the document at the top.
    /// </summary>
    private void SendPendingFragment()
    {
        if (_disposed || !_documentOpen || _tab.PendingRevealFragment is not { Length: > 0 } fragment || _endpoint is not { IsReady: true })
        {
            return;
        }

        _tab.PendingRevealFragment = null;
        Send(BridgeMessages.EditorAction, new EditorActionPayload { DocId = DocId, Action = EditorActions.RevealFragmentPrefix + fragment });
    }

    private void OnThemeChanged(object? sender, EventArgs e) => Send(BridgeMessages.ThemeChanged, _context.Theme);

    private void OnCustomCssChanged(object? sender, EventArgs e) => Send(BridgeMessages.ThemeCustomCss, new ThemeCustomCssPayload { Css = _context.CustomCss });

    private void OnForwardedShortcutsChanged(object? sender, EventArgs e) => SendShortcuts();

    /// <summary>
    /// Gives the page the whole current table (ADR 0866). A page that is still loading has no use for it: it is compared with the table in
    /// its hello before its document opens (<see cref="CreateOpenPayloadAsync"/>).
    /// </summary>
    private void SendShortcuts()
    {
        if (_disposed || _endpoint is not { IsReady: true })
        {
            return;
        }

        IReadOnlyList<ForwardedShortcut> shortcuts = _context.ForwardedShortcuts;
        Volatile.Write(ref _pageShortcuts, shortcuts);
        Send(BridgeMessages.ShortcutsChanged, new ShortcutsChangedPayload { ForwardedShortcuts = shortcuts });
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        Send(BridgeMessages.SettingsChanged, _context.Settings);
        PushChangeMarkCount(); // the flash-only mode shows no count
    }

    /// <summary>Sends a host event if the page is connected; failures are logged (the next load gets the state in hello).</summary>
    private void Send<T>(BridgeEventType<T> type, T payload)
    {
        if (_disposed || _endpoint is not { IsReady: true } endpoint)
        {
            return;
        }

        _ = SendCoreAsync();

        async Task SendCoreAsync()
        {
            try
            {
                await endpoint.SendEventAsync(type, payload).ConfigureAwait(false);
            }
            catch (Exception e) when (e is BridgeException or InvalidOperationException or ObjectDisposedException or OperationCanceledException)
            {
                _log.LogDebug("Could not send {Type} to the editor of {Title}: {Message}", type.Name, _tab.Title, e.Message);
            }
        }
    }

    // ---- Waiting ------------------------------------------------------------------------------------

    private async Task WaitForVersionAsync(long version, CancellationToken cancellationToken, TimeSpan? limit = null)
    {
        if (_version >= version || _disposed)
        {
            return;
        }

        var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _versionWaiters.Add((version, signal));
        try
        {
            await signal.Task.WaitAsync(limit is { } l && l < _options.FlushCatchUpTimeout ? l : _options.FlushCatchUpTimeout, cancellationToken).ConfigureAwait(true);
        }
        catch (TimeoutException)
        {
            _log.LogWarning("The editor of {Title} reported version {Version}, but Core reached only {Core}", _tab.Title, version, _version);
        }
        finally
        {
            _versionWaiters.RemoveAll(w => w.Signal == signal);
        }
    }

    private void SignalVersion()
    {
        foreach ((long version, TaskCompletionSource signal) in _versionWaiters.ToArray())
        {
            if (_version >= version)
            {
                signal.TrySetResult();
            }
        }
    }

    private void SignalRender()
    {
        UpdateRenderState();
        TaskCompletionSource[] waiters = [.. _renderWaiters];
        _renderWaiters.Clear();
        foreach (TaskCompletionSource signal in waiters)
        {
            signal.TrySetResult();
        }
    }

    private void Post(Action action) => _dispatcher.Post(() =>
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            _log.LogError(e, "Handling a message from the editor of {Title} failed", _tab.Title);
        }
    });
}

/// <summary>The page's diff view opened, closed or found a different number of changes (<see cref="BridgeSession.DiffStateChanged"/>).</summary>
/// <param name="IsOpen">True while the view is shown.</param>
/// <param name="HunkCount">The number of changed blocks, 0 when the buffer equals the disk text or the view is closed.</param>
/// <param name="CloseReason">Why the view closed (user, host or a new document); null while it is open or when a page reload ended it.</param>
public sealed record DiffStateChangedEventArgs(bool IsOpen, int HunkCount, DiffCloseReason? CloseReason);
