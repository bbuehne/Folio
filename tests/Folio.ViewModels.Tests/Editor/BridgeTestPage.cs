using Xunit;
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// A scripted editor page on the far side of a real <see cref="BridgeEndpoint"/>: it answers the host's requests like
/// the Monaco page does (ADR 0120-0124) over an LF text model, and lets a test send page events.
/// </summary>
internal sealed class BridgeTestPage : IBridgeTransport, IAsyncDisposable
{
    public const string Source = "https://app.folio.invalid/editor.html?build=test";

    private readonly object _gate = new();
    private readonly List<(Envelope Envelope, JsonElement? Payload)> _received = [];
    private readonly List<(Func<Envelope, bool> Match, TaskCompletionSource Signal)> _waiters = [];
    private long _nextId;

    public BridgeTestPage()
    {
        Endpoint = new BridgeEndpoint(this, new BridgeEndpointOptions { HostBuildId = "test", RequestTimeoutOverride = TimeSpan.FromSeconds(10) });
    }

    public BridgeEndpoint Endpoint { get; }

    /// <summary>
    /// When set, every page-to-host message is handed to the endpoint on this (UI) thread, as the shell does: WebView2 raises
    /// <c>WebMessageReceived</c> on the UI thread (<c>WebMessagePump</c>). Without it the page answers from the thread pool, so
    /// an answer can reach the endpoint while the UI thread is between sending a request and awaiting it, which the real page
    /// never can; the session then sees the answer before (or after) events the page sent around it, an order production
    /// cannot produce (folio-hks). Race tests set it.
    /// </summary>
    public IUiDispatcher? DeliverOn { get; set; }

    /// <summary>The page model as Monaco's LF view.</summary>
    public string Text { get; private set; } = "";

    public long Version { get; private set; }

    public string? DocId { get; private set; }

    public int Opens { get; private set; }

    public ConcurrentQueue<DocOpenPayload> OpenPayloads { get; } = new();

    /// <summary>The <c>diff.open</c> payloads the host sent, in order (a chunked one is reassembled first).</summary>
    public ConcurrentQueue<DiffOpenPayload> DiffOpens { get; } = new();

    /// <summary>When set, <c>diff.open</c> is answered with this error instead of a result (a page without the document).</summary>
    public BridgeError? DiffOpenError { get; set; }

    /// <summary>The <c>history.openDiff</c> payloads the host sent, in order (a chunked one is reassembled first).</summary>
    public ConcurrentQueue<HistoryOpenDiffPayload> HistoryDiffOpens { get; } = new();

    /// <summary>The <c>history.openVersion</c> payloads the host sent, in order.</summary>
    public ConcurrentQueue<HistoryOpenVersionPayload> HistoryVersionOpens { get; } = new();

    /// <summary>When set, the history opens are answered with this error instead of a result (a page without the document).</summary>
    public BridgeError? HistoryOpenError { get; set; }

    /// <summary>What the page answers <c>history.openVersion</c> with (Rendered unless a test says the format has no rendered view).</summary>
    public HistoryViewKind VersionAnswer { get; set; } = HistoryViewKind.Rendered;

    /// <summary>The <c>export.html</c> payloads the host sent, in order.</summary>
    public ConcurrentQueue<ExportHtmlPayload> ExportRequests { get; } = new();

    /// <summary>What the page answers <c>export.html</c> with (built from the page's model version when the request arrives).</summary>
    public Func<long, ExportHtmlResult>? ExportResult { get; set; }

    /// <summary>When set, <c>export.html</c> is answered with this error instead.</summary>
    public BridgeError? ExportError { get; set; }

    /// <summary>The <c>clipboard.richSelection</c> payloads the host sent, in order.</summary>
    public ConcurrentQueue<ClipboardRichSelectionPayload> RichSelectionRequests { get; } = new();

    /// <summary>The <c>editor.edit</c> requests received (ADR 0851).</summary>
    public ConcurrentQueue<EditorEditPayload> EditRequests { get; } = new();

    /// <summary>The answer to an <c>editor.edit</c>; null answers <c>target: editor</c> with nothing else.</summary>
    public Func<EditorEditPayload, EditorEditResult>? EditAnswer { get; set; }

    /// <summary>The answer to a <c>comments.passage</c>, given how often it was asked before and the page version; null answers "nothing selected".</summary>
    public Func<int, long, CommentsPassageResult>? PassageAnswer { get; set; }

    /// <summary>What the page answers <c>clipboard.richSelection</c> with; null answers "nothing selected".</summary>
    public ClipboardRichSelectionResult? RichSelection { get; set; }

    private int _passageRequests;

    /// <summary>When set, <c>clipboard.richSelection</c> is answered with this error instead.</summary>
    public BridgeError? RichSelectionError { get; set; }

    /// <summary>The answer to <c>view.regions</c> (region cycling, ADR 0821); null answers the editor alone.</summary>
    public ViewRegionsResult? Regions { get; set; }

    /// <summary>When set, <c>view.regions</c> fails with it.</summary>
    public BridgeError? RegionsError { get; set; }

    /// <summary>Number of <c>transfer.chunk</c> events the host sent (chunked payloads, ADR 0045).</summary>
    public int ChunkEvents => Volatile.Read(ref _chunkEvents);

    private readonly TransferAssembler _transfers = new((int)ProtocolConstants.ChunkChars, (int)ProtocolConstants.MaxTransferChars, (int)ProtocolConstants.MaxConcurrentTransfers);
    private readonly Dictionary<string, Envelope> _carriers = new(StringComparer.Ordinal);
    private int _chunkEvents;

    /// <summary>When set, <c>doc.flush</c> answers with this hash instead of the real one (a desynchronized page).</summary>
    public string? FlushHashOverride { get; set; }

    /// <summary>When set, awaited when a <c>doc.applyEdits</c> arrives, before the page looks at it (a test can type first: a racing keystroke).</summary>
    public Func<DocApplyEditsPayload, Task>? BeforeApplyEdits { get; set; }

    /// <summary>When set, awaited after the page applied a <c>doc.applyEdits</c> and sent its echo, before its reply (a keystroke
    /// right after the host edit).</summary>
    public Func<DocApplyEditsPayload, Task>? AfterApplyEdits { get; set; }

    /// <summary>When true the page replies to <c>doc.applyEdits</c> before it sends the echo (a late echo; the real page sends the
    /// echo first, ADR 0122).</summary>
    public bool EchoAfterReply { get; set; }

    /// <summary>With <see cref="EchoAfterReply"/>: awaited between the reply and the late echo.</summary>
    public Func<DocApplyEditsPayload, Task>? BetweenReplyAndEcho { get; set; }

    /// <summary>When set, the next <c>doc.applyEdits</c> (after <see cref="BeforeApplyEdits"/>) is answered with this error and not
    /// applied; then it is cleared (a page that refuses one edit: <c>bad_request</c>, or a failed request).</summary>
    public BridgeError? ApplyEditsErrorOnce { get; set; }

    /// <summary>When set, awaited when a <c>doc.getText</c> arrives, before the page reads its model (a keystroke just before).</summary>
    public Func<Task>? BeforeGetText { get; set; }

    /// <summary>When set, <c>doc.getText</c> is answered with this error (a page that cannot report its text).</summary>
    public BridgeError? GetTextError { get; set; }

    /// <summary>When set, awaited when a <c>doc.open</c> arrives, before the page replaces its model (a keystroke on the old model).</summary>
    public Func<DocOpenPayload, Task>? BeforeOpen { get; set; }

    /// <summary>When it returns an error, <c>doc.open</c> is answered with it (after the model was attached, see
    /// <see cref="AttachOnFailedOpen"/>).</summary>
    public Func<DocOpenPayload, BridgeError?>? OpenError { get; set; }

    /// <summary>Whether a <c>doc.open</c> answered with <see cref="OpenError"/> still attached its model: a page that threw after it
    /// showed the document, or one that finished after the host stopped waiting. False: the page keeps what it had.</summary>
    public bool AttachOnFailedOpen { get; set; } = true;

    /// <summary>With <see cref="OpenError"/>: awaited before the error goes out (a keystroke on the model that was attached).</summary>
    public Func<DocOpenPayload, Task>? BeforeOpenError { get; set; }

    /// <summary>When set, awaited after the page answered a <c>doc.open</c> (a keystroke on the new model).</summary>
    public Func<DocOpenPayload, Task>? AfterOpen { get; set; }

    /// <summary>The <c>doc.applyEdits</c> payloads the host sent, in order.</summary>
    public ConcurrentQueue<DocApplyEditsPayload> ApplyEdits { get; } = new();

    /// <summary>Sends <c>view.ready</c> after each <c>doc.open</c>, like a shown page.</summary>
    public bool AutoReady { get; set; } = true;

    public IReadOnlyList<Envelope> Received
    {
        get
        {
            lock (_gate) return [.. _received.Select(r => r.Envelope)];
        }
    }

    public T? LastEvent<T>(BridgeEventType<T> type)
    {
        lock (_gate)
        {
            (Envelope Envelope, JsonElement? Payload) last = _received.LastOrDefault(r => r.Envelope.Type == type.Name && r.Envelope.Kind == Kind.Event);
            return last.Payload is { } p ? p.Deserialize(type.Payload) : default;
        }
    }

    public int Count(string type)
    {
        lock (_gate) return _received.Count(r => r.Envelope.Type == type && r.Envelope.Kind != Kind.Response);
    }

    /// <summary>Waits until the host sent <paramref name="count"/> messages of <paramref name="type"/>.</summary>
    public Task WaitForAsync(string type, int count = 1)
    {
        bool Done() => Count(type) >= count;
        lock (_gate)
        {
            if (Done()) return Task.CompletedTask;
            var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Add((_ => Done(), signal));
            return signal.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    /// <summary>Runs the handshake as a freshly loaded page.</summary>
    public async Task<HelloResult> ConnectAsync()
    {
        string id = NextId();
        var response = new TaskCompletionSource<HelloResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingHello = (id, response);
        await DeliverAsync(Serialize(new Envelope { V = 1, Id = id, Kind = Kind.Request, Type = BridgeMessages.BridgeHello.Name },
            new HelloPayload { ProtocolVersion = 1, BuildId = "test", Page = PageKind.Editor }, BridgeJsonContext.Default.HelloPayload));
        return await response.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    private (string Id, TaskCompletionSource<HelloResult> Response)? _pendingHello;

    private readonly ConcurrentDictionary<string, TaskCompletionSource<Envelope>> _pageRequests = new();

    /// <summary>The page sends a request to the host (like <c>clipboard.pasteImage</c>) and returns the host's response envelope.</summary>
    public async Task<Envelope> RequestEnvelopeAsync<TPayload, TResult>(BridgeRequestType<TPayload, TResult> type, TPayload payload)
    {
        string id = NextId();
        var response = new TaskCompletionSource<Envelope>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pageRequests[id] = response;
        await DeliverAsync(Serialize(new Envelope { V = 1, Id = id, Kind = Kind.Request, Type = type.Name }, payload, type.Payload));
        return await response.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    /// <summary>The user edits the model: one <c>doc.changed</c> with these changes (old ranges, end of document first).</summary>
    public Task TypeAsync(ChangeOrigin origin, params TextEdit[] changes) =>
        SendEventAsync(BridgeMessages.DocChanged, ApplyLocally(origin, changes));

    /// <summary>
    /// The user undoes or redoes: the model returns to the state first seen at <paramref name="state"/> (<c>altVersionId</c>), as
    /// the real page reports it.
    /// </summary>
    public Task MoveToAsync(ChangeOrigin origin, long state, params TextEdit[] changes) =>
        SendEventAsync(BridgeMessages.DocChanged, ApplyLocally(origin, changes) with { AltVersionId = state });

    /// <summary>The user edits the model, but the <c>doc.changed</c> reports a base version <paramref name="baseOffset"/> away from
    /// the model's (a page whose counter went out of step with the host's).</summary>
    public Task TypeOnWrongBaseAsync(long baseOffset, params TextEdit[] changes)
    {
        DocChangedPayload change = ApplyLocally(ChangeOrigin.User, changes);
        return SendEventAsync(BridgeMessages.DocChanged, change with { BaseVersion = change.BaseVersion + baseOffset, Version = change.Version + baseOffset });
    }

    /// <summary>Changes the model and returns the <c>doc.changed</c> that reports it, without sending it.</summary>
    private DocChangedPayload ApplyLocally(ChangeOrigin origin, TextEdit[] changes)
    {
        long baseVersion;
        lock (_gate)
        {
            baseVersion = Version;
            Text = Apply(Text, changes);
            Version++;
        }

        return new DocChangedPayload
        {
            DocId = DocId!, BaseVersion = baseVersion, Version = baseVersion + 1, AltVersionId = baseVersion + 1, Changes = changes, Origin = origin,
        };
    }

    /// <summary>The user edits the model and its version moves, but the <c>doc.changed</c> never reaches the host.</summary>
    public void TypeUnreported(params TextEdit[] changes) => ApplyLocally(ChangeOrigin.User, changes);

    /// <summary>Changes the model without telling the host (an unforwarded Monaco event).</summary>
    public void ChangeSilently(string lfText)
    {
        lock (_gate) Text = lfText;
    }

    /// <summary>
    /// Sends a page-to-host request (<c>link.open</c>, <c>content.requestRemote</c>) and returns the host's result;
    /// throws <see cref="BridgeException"/> for an error reply.
    /// </summary>
    public async Task<TResult> RequestAsync<TPayload, TResult>(BridgeRequestType<TPayload, TResult> type, TPayload payload)
    {
        string id = NextId();
        var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate) _waiters.Add((e => e.Kind == Kind.Response && e.CorrelationId == id, signal));
        await DeliverAsync(Serialize(new Envelope { V = 1, Id = id, Kind = Kind.Request, Type = type.Name }, payload, type.Payload));
        await signal.Task.WaitAsync(TimeSpan.FromSeconds(10));
        (Envelope Envelope, JsonElement? Payload) response;
        lock (_gate) response = _received.Last(r => r.Envelope.Kind == Kind.Response && r.Envelope.CorrelationId == id);
        if (response.Envelope.Error is { } error)
        {
            throw new BridgeException(error.Code, error.Message);
        }

        return response.Payload!.Value.Deserialize(type.Result)!;
    }

    /// <summary>The host messages of <paramref name="type"/>, in order (requests and events).</summary>
    public IReadOnlyList<string> Types()
    {
        lock (_gate) return [.. _received.Select(r => r.Envelope.Kind == Kind.Response ? "response:" + r.Envelope.Type : r.Envelope.Type)];
    }

    public Task SendEventAsync<T>(BridgeEventType<T> type, T payload) =>
        DeliverAsync(Serialize(new Envelope { V = 1, Id = NextId(), Kind = Kind.Event, Type = type.Name }, payload, type.Payload));

    public static TextEdit Edit(long startLine, long startColumn, long endLine, long endColumn, string text) => new()
    {
        Range = new TextRange { StartLine = startLine, StartColumn = startColumn, EndLine = endLine, EndColumn = endColumn },
        Text = text,
    };

    public static string LfSha256(string lf) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(lf)));

    // ---- Host -> page ----------------------------------------------------------------------------------

    public ValueTask SendAsync(string json, CancellationToken cancellationToken)
    {
        DecodeResult decoded = EnvelopeCodec.Decode(json);
        Envelope envelope = decoded.Envelope ?? throw new InvalidOperationException("The host sent an invalid envelope: " + decoded.Error?.Message);
        if (envelope.Transfer is { } carrier)
        {
            // A chunked payload: wait for its chunks, then handle the message as if it had arrived whole.
            lock (_gate)
            {
                BridgeError? refused = _transfers.Begin(carrier);
                if (refused is not null) throw new InvalidOperationException("The host sent a transfer the page refuses: " + refused.Message);
                _carriers[carrier.TransferId] = envelope;
            }

            return ValueTask.CompletedTask;
        }

        if (envelope.Kind == Kind.Event && envelope.Type == BridgeMessages.TransferChunk.Name)
        {
            Interlocked.Increment(ref _chunkEvents);
            TransferChunk chunk = envelope.Payload!.Value.Deserialize(BridgeJsonContext.Default.TransferChunk)!;
            Envelope? whole = null;
            lock (_gate)
            {
                TransferUpdate update = _transfers.Add(chunk);
                if (update.Status == TransferStatus.Completed && _carriers.Remove(chunk.TransferId, out Envelope? carrierEnvelope))
                {
                    whole = carrierEnvelope with { Transfer = null, Payload = JsonDocument.Parse(update.PayloadJson!).RootElement.Clone() };
                }
                else if (update.Status == TransferStatus.Failed)
                {
                    throw new InvalidOperationException("A chunked host message failed to reassemble: " + update.Error?.Message);
                }
            }

            if (whole is null) return ValueTask.CompletedTask;
            envelope = whole;
        }

        // Recorded on receipt, before waiters are signalled: a test that waited for the Nth doc.open must see its payload.
        if (envelope.Kind == Kind.Request && envelope.Type == "doc.open")
        {
            OpenPayloads.Enqueue(envelope.Payload!.Value.Deserialize(BridgeJsonContext.Default.DocOpenPayload)!);
        }
        else if (envelope.Kind == Kind.Request && envelope.Type == "diff.open")
        {
            DiffOpens.Enqueue(envelope.Payload!.Value.Deserialize(BridgeJsonContext.Default.DiffOpenPayload)!);
        }
        else if (envelope.Kind == Kind.Request && envelope.Type == "history.openDiff")
        {
            HistoryDiffOpens.Enqueue(envelope.Payload!.Value.Deserialize(BridgeJsonContext.Default.HistoryOpenDiffPayload)!);
        }
        else if (envelope.Kind == Kind.Request && envelope.Type == "history.openVersion")
        {
            HistoryVersionOpens.Enqueue(envelope.Payload!.Value.Deserialize(BridgeJsonContext.Default.HistoryOpenVersionPayload)!);
        }

        lock (_gate)
        {
            _received.Add((envelope, envelope.Payload?.Clone()));
            foreach (var waiter in _waiters.ToList())
            {
                if (waiter.Match(envelope))
                {
                    _waiters.Remove(waiter);
                    waiter.Signal.TrySetResult();
                }
            }
        }

        if (envelope.Kind == Kind.Response && envelope.CorrelationId is { } correlation && _pageRequests.TryRemove(correlation, out var pageRequest))
        {
            pageRequest.TrySetResult(envelope);
        }
        else if (envelope.Kind == Kind.Response && _pendingHello is { } hello && envelope.CorrelationId == hello.Id)
        {
            _pendingHello = null;
            hello.Response.TrySetResult(envelope.Payload!.Value.Deserialize(BridgeJsonContext.Default.HelloResult)!);
        }
        else if (envelope.Kind == Kind.Request)
        {
            // Answer asynchronously, like the real page (never inside the host's send).
            _ = Task.Run(() => AnswerAsync(envelope));
        }

        return ValueTask.CompletedTask;
    }

    private async Task AnswerAsync(Envelope request)
    {
        JsonElement payload = request.Payload!.Value;
        switch (request.Type)
        {
            case "doc.open":
            {
                DocOpenPayload open = payload.Deserialize(BridgeJsonContext.Default.DocOpenPayload)!;
                if (BeforeOpen is { } beforeOpen)
                {
                    await beforeOpen(open);
                }

                BridgeError? openError = OpenError?.Invoke(open);
                int seq;
                lock (_gate)
                {
                    if (openError is null || AttachOnFailedOpen)
                    {
                        Text = open.Content.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
                        Version = open.Version;
                        DocId = open.DocId;
                    }

                    seq = ++Opens;
                }

                if (openError is not null)
                {
                    if (BeforeOpenError is { } beforeError)
                    {
                        await beforeError(open);
                    }

                    await ReplyErrorAsync(request, openError);
                    break;
                }

                await ReplyAsync(request, new DocOpenResult { Version = open.Version }, BridgeJsonContext.Default.DocOpenResult);
                if (AfterOpen is { } afterOpen)
                {
                    await afterOpen(open);
                }

                if (AutoReady)
                {
                    await SendEventAsync(BridgeMessages.ViewReady, new ViewReadyPayload { DocId = open.DocId, Surface = Surface.Editor, Seq = seq });
                }

                break;
            }

            case "diff.open":
            {
                if (DiffOpenError is { } error)
                {
                    await ReplyErrorAsync(request, error);
                    break;
                }

                long version;
                lock (_gate) version = Version;
                await ReplyAsync(request, new DiffOpenResult { Version = version }, BridgeJsonContext.Default.DiffOpenResult);
                break;
            }

            case "history.openDiff":
            case "history.openVersion":
            {
                if (HistoryOpenError is { } historyError)
                {
                    await ReplyErrorAsync(request, historyError);
                    break;
                }

                HistoryViewKind kind = request.Type == "history.openDiff" ? HistoryViewKind.Diff : VersionAnswer;
                await ReplyAsync(request, new HistoryOpenResult { Kind = kind }, BridgeJsonContext.Default.HistoryOpenResult);
                break;
            }

            case "export.html":
            {
                ExportRequests.Enqueue(payload.Deserialize(BridgeJsonContext.Default.ExportHtmlPayload)!);
                if (ExportError is { } exportError)
                {
                    await ReplyErrorAsync(request, exportError);
                    break;
                }

                long version;
                lock (_gate) version = Version;
                ExportHtmlResult result = ExportResult?.Invoke(version)
                    ?? new ExportHtmlResult { Html = "<!DOCTYPE html><p>empty</p>", Images = [], Version = version, BlockErrors = 0 };
                await ReplyAsync(request, result, BridgeJsonContext.Default.ExportHtmlResult);
                break;
            }

            case "editor.edit":
            {
                EditorEditPayload edit = payload.Deserialize(BridgeJsonContext.Default.EditorEditPayload)!;
                EditRequests.Enqueue(edit);
                EditorEditResult editAnswer = EditAnswer?.Invoke(edit) ?? new EditorEditResult { Target = EditTarget.Editor };
                await ReplyAsync(request, editAnswer, BridgeJsonContext.Default.EditorEditResult);
                break;
            }

            case "comments.passage":
            {
                long version;
                lock (_gate) version = Version;
                CommentsPassageResult passage = PassageAnswer?.Invoke(_passageRequests++, version)
                    ?? new CommentsPassageResult { Version = version, View = EditPane.Preview, None = CommentPassageNone.NoSelection };
                await ReplyAsync(request, passage, BridgeJsonContext.Default.CommentsPassageResult);
                break;
            }

            case "clipboard.richSelection":
            {
                RichSelectionRequests.Enqueue(payload.Deserialize(BridgeJsonContext.Default.ClipboardRichSelectionPayload)!);
                if (RichSelectionError is { } selectionError)
                {
                    await ReplyErrorAsync(request, selectionError);
                    break;
                }

                ClipboardRichSelectionResult answer = RichSelection
                    ?? new ClipboardRichSelectionResult { Empty = true, Html = "", Text = "", Rtf = "", Images = [] };
                await ReplyAsync(request, answer, BridgeJsonContext.Default.ClipboardRichSelectionResult);
                break;
            }

            case "view.regions":
            {
                if (RegionsError is { } regionsError)
                {
                    await ReplyErrorAsync(request, regionsError);
                    break;
                }

                ViewRegionsResult regions = Regions ?? new ViewRegionsResult { Regions = [PageRegion.Editor] };
                await ReplyAsync(request, regions, BridgeJsonContext.Default.ViewRegionsResult);
                break;
            }

            case "doc.flush" or "doc.getText" when DocId is null:
                await ReplyErrorAsync(request, new BridgeError { Code = ErrorCode.NotFound, Message = "no document is open in this page" });
                break;

            case "doc.flush":
            {
                string text;
                long version;
                lock (_gate)
                {
                    text = Text;
                    version = Version;
                }

                await ReplyAsync(request, new DocFlushResult { Version = version, LfSha256 = FlushHashOverride ?? LfSha256(text), Length = text.Length },
                    BridgeJsonContext.Default.DocFlushResult);
                break;
            }

            case "doc.getText":
            {
                if (BeforeGetText is { } beforeGetText)
                {
                    await beforeGetText();
                }

                if (GetTextError is { } getTextError)
                {
                    await ReplyErrorAsync(request, getTextError);
                    break;
                }

                string text;
                long version;
                lock (_gate)
                {
                    text = Text;
                    version = Version;
                }

                await ReplyAsync(request, new DocGetTextResult { Version = version, Content = text }, BridgeJsonContext.Default.DocGetTextResult);
                break;
            }

            case "doc.applyEdits":
            {
                DocApplyEditsPayload edits = payload.Deserialize(BridgeJsonContext.Default.DocApplyEditsPayload)!;
                ApplyEdits.Enqueue(edits);
                if (BeforeApplyEdits is { } hold)
                {
                    await hold(edits);
                }

                if (ApplyEditsErrorOnce is { } refusal)
                {
                    ApplyEditsErrorOnce = null;
                    await ReplyErrorAsync(request, refusal);
                    break;
                }

                long baseVersion;
                lock (_gate) baseVersion = Version;
                if (edits.BaseVersion != baseVersion)
                {
                    await ReplyErrorAsync(request, new BridgeError { Code = ErrorCode.Conflict, Message = "conflict" });
                    break;
                }

                if (edits.Edits.Count > 0 && EchoAfterReply)
                {
                    // A late echo: the model changes, the reply goes out, and only then the doc.changed (origin host).
                    DocChangedPayload echo = ApplyLocally(ChangeOrigin.Host, [.. edits.Edits]);
                    await ReplyAsync(request, new DocApplyEditsResult { Version = echo.Version }, BridgeJsonContext.Default.DocApplyEditsResult);
                    if (BetweenReplyAndEcho is { } between)
                    {
                        await between(edits);
                    }

                    await SendEventAsync(BridgeMessages.DocChanged, echo);
                    break;
                }

                if (edits.Edits.Count > 0)
                {
                    await TypeAsync(ChangeOrigin.Host, [.. edits.Edits]);
                    if (AfterApplyEdits is { } after)
                    {
                        await after(edits); // the user types right after the page applied it (behind the echo)
                    }
                }

                long now;
                lock (_gate) now = Version;
                await ReplyAsync(request, new DocApplyEditsResult { Version = now }, BridgeJsonContext.Default.DocApplyEditsResult);
                break;
            }
        }
    }

    private Task ReplyAsync<T>(Envelope request, T result, JsonTypeInfo<T> info) =>
        DeliverAsync(Serialize(new Envelope
        {
            V = 1, Id = NextId(), Kind = Kind.Response, Type = request.Type, CorrelationId = request.Id,
        }, result, info));

    private Task ReplyErrorAsync(Envelope request, BridgeError error) =>
        DeliverAsync(EnvelopeCodec.Serialize(new Envelope
        {
            V = 1, Id = NextId(), Kind = Kind.Response, Type = request.Type, CorrelationId = request.Id, Error = error,
        }));

    /// <summary>Hands one message to the endpoint (on <see cref="DeliverOn"/> when set); completes when the endpoint processed it.</summary>
    private Task DeliverAsync(string json)
    {
        if (DeliverOn is not { } ui)
        {
            return Endpoint.ReceiveAsync(Source, json);
        }

        var processed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ui.Post(() => Endpoint.ReceiveAsync(Source, json).ContinueWith(_ => processed.TrySetResult(), CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default));
        return processed.Task;
    }

    private static string Serialize<T>(Envelope envelope, T payload, JsonTypeInfo<T> info) =>
        EnvelopeCodec.Serialize(envelope with { Payload = JsonSerializer.SerializeToElement(payload, info) });

    private string NextId() => "w-" + Interlocked.Increment(ref _nextId).ToString(CultureInfo.InvariantCulture);

    /// <summary>Applies Monaco-style changes (old ranges, applied in array order) to an LF text.</summary>
    private static string Apply(string text, IReadOnlyList<TextEdit> changes)
    {
        foreach (TextEdit change in changes)
        {
            int start = Offset(text, change.Range.StartLine, change.Range.StartColumn);
            int end = Offset(text, change.Range.EndLine, change.Range.EndColumn);
            string insert = change.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
            text = string.Concat(text.AsSpan(0, start), insert, text.AsSpan(end));
        }

        return text;
    }

    private static int Offset(string text, long line, long column)
    {
        int offset = 0;
        for (long l = 1; l < line; l++)
        {
            offset = text.IndexOf('\n', offset) + 1;
        }

        return offset + (int)column - 1;
    }

    public ValueTask DisposeAsync() => Endpoint.DisposeAsync();
}

/// <summary>A UI thread for view-model tests: one thread, a FIFO queue and a synchronization context, like WPF's dispatcher.</summary>
internal sealed class TestUiThread : IUiDispatcher, IDisposable
{
    private readonly BlockingCollection<Action> _queue = [];
    private readonly Thread _thread;

    public TestUiThread()
    {
        _thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new Context(this));
            foreach (Action action in _queue.GetConsumingEnumerable())
            {
                action();
            }
        })
        {
            IsBackground = true,
            Name = "Folio view-model test UI thread",
        };
        _thread.Start();
    }

    public bool CheckAccess() => Thread.CurrentThread == _thread;

    /// <summary>Like WPF's <c>BeginInvoke</c> after the dispatcher shut down, work posted after <see cref="Dispose"/> is dropped.</summary>
    public void Post(Action action) => PostOrDrop(action);

    public Task InvokeAsync(Action action)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add(() =>
        {
            try
            {
                action();
                done.SetResult();
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        });
        return done.Task;
    }

    /// <summary>Runs <paramref name="body"/> on the UI thread; its awaits continue there.</summary>
    public Task RunAsync(Func<Task> body)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add(async () =>
        {
            try
            {
                await body();
                done.SetResult();
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        });
        return done.Task.WaitAsync(TimeSpan.FromSeconds(60));
    }

    /// <summary>Waits (on the UI thread) until <paramref name="condition"/> holds, letting queued work run.</summary>
    public static async Task UntilAsync(Func<bool> condition, string what)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Timed out waiting for " + what);
            await Task.Delay(5);
        }
    }

    public void Dispose() => _queue.CompleteAdding();

    /// <summary>
    /// Queues <paramref name="action"/>, or drops it when the thread was shut down (folio-hks). A continuation of work the test
    /// started (a page answer, a timer) can still post here after the test disposed the thread; WPF's dispatcher ignores such
    /// a post, and throwing here instead would be an unhandled exception on the thread pool that kills the whole test run.
    /// </summary>
    private void PostOrDrop(Action action)
    {
        try
        {
            _queue.Add(action);
        }
        catch (InvalidOperationException) when (_queue.IsAddingCompleted)
        {
            // Shut down: nothing runs here any more.
        }
    }

    private sealed class Context(TestUiThread owner) : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) => owner.PostOrDrop(() => d(state));

        public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();
    }
}
