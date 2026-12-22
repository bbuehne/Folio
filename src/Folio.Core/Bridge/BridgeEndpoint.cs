using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Channels;
using Folio.Core.Bridge.Protocol;

namespace Folio.Core.Bridge;

/// <summary>
/// Host end of the bridge for one page (ARCHITECTURE 6). Validates origin and envelopes, runs the
/// <c>bridge.hello</c> handshake, reassembles chunked payloads, correlates requests with
/// responses (timeouts, cancellation) and dispatches typed messages to registered handlers.
/// </summary>
/// <remarks>
/// <para>Ordering: incoming messages are processed one at a time, in arrival order, on the
/// endpoint's own loop. A message that follows a chunked message waits until that transfer has
/// completed or failed, so reassembly never reorders messages; only <c>transfer.chunk</c> events
/// bypass the queue.</para>
/// <para>Event handlers are synchronous and run on the loop in order. They must hand longer work
/// to the document's queue instead of blocking; they cannot await a page response (that response
/// would queue behind them). Request handlers are asynchronous and run concurrently.</para>
/// <para>Before the handshake completes, requests other than <c>bridge.hello</c> are answered with
/// <c>bad_request</c> and events are dropped. A new <c>bridge.hello</c> (page reload) restarts the
/// handshake and fails outstanding host requests with <c>cancelled</c>.</para>
/// </remarks>
public sealed class BridgeEndpoint : IAsyncDisposable
{
    private readonly IBridgeTransport _transport;
    private readonly BridgeEndpointOptions _options;
    private readonly Channel<WorkItem> _inbox =
        Channel.CreateUnbounded<WorkItem>(new UnboundedChannelOptions { SingleReader = true });
    private readonly ConcurrentDictionary<string, PendingRequest> _pending = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, RequestHandler> _requestHandlers = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, EventSubscription> _eventHandlers = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Task _loop;

    // Loop-only state.
    private readonly TransferAssembler _assembler;
    private readonly Queue<Held> _held = new();
    private readonly Dictionary<string, Held> _heldByTransfer = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ITimer> _transferTimers = new(StringComparer.Ordinal);

    private Func<HelloPayload, CancellationToken, ValueTask<HelloResult>>? _helloHandler;
    private long _nextId;
    private long _nextTransferId;
    private volatile bool _ready;
    private int _pageEpoch; // loop writes, a running hello reads: a hello of a page that is gone must not make the endpoint ready
    private int _disposed;

    public BridgeEndpoint(IBridgeTransport transport, BridgeEndpointOptions options)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxMessageBytes, 1024);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((long)options.ChunkChars * 6 + 1024, options.MaxMessageBytes, nameof(options.ChunkChars));
        _transport = transport;
        _options = options;
        _assembler = new TransferAssembler(options.ChunkChars, options.MaxTransferChars, options.MaxConcurrentTransfers);
        _loop = Task.Run(RunLoopAsync);
    }

    /// <summary>Raised (on a thread-pool thread) after a successful <c>bridge.hello</c> response was sent.</summary>
    public event EventHandler<HelloPayload>? HandshakeCompleted;

    /// <summary>Raised on the message loop when the page is gone (<see cref="NotePageGoneAsync"/>), after every message it sent
    /// before was handled. Like an event handler it must not block.</summary>
    public event EventHandler? PageGone;

    /// <summary>True between a successful handshake and disposal (or the next <c>bridge.hello</c>, or <see cref="NotePageGoneAsync"/>).</summary>
    public bool IsReady => _ready;

    /// <summary>Sets the handler that builds the <c>bridge.hello</c> result. The endpoint fills in protocol version and build id.</summary>
    public void SetHelloHandler(Func<HelloPayload, CancellationToken, ValueTask<HelloResult>> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _helloHandler = handler;
    }

    /// <summary>Registers the handler for a page-to-host request type (one per type).</summary>
    public void HandleRequest<TPayload, TResult>(
        BridgeRequestType<TPayload, TResult> type, Func<TPayload, CancellationToken, ValueTask<TResult>> handler)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(handler);
        if (!type.HostReceives) throw new ArgumentException($"'{type.Name}' is not sent by the page.", nameof(type));
        if (ReferenceEquals(type, BridgeMessages.BridgeHello)) throw new ArgumentException("Use SetHelloHandler for bridge.hello.", nameof(type));
        if (!_requestHandlers.TryAdd(type.Name, new RequestHandler<TPayload, TResult>(type, handler)))
        {
            throw new InvalidOperationException($"A handler for '{type.Name}' is already registered.");
        }
    }

    /// <summary>Registers the handler for a page-to-host event type (one per type). Runs synchronously on the loop.</summary>
    public void OnEvent<TPayload>(BridgeEventType<TPayload> type, Action<TPayload> handler)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(handler);
        if (!type.HostReceives) throw new ArgumentException($"'{type.Name}' is not sent by the page.", nameof(type));
        if (ReferenceEquals(type, BridgeMessages.TransferChunk)) throw new ArgumentException("transfer.chunk is handled by the endpoint.", nameof(type));
        if (!_eventHandlers.TryAdd(type.Name, new EventSubscription<TPayload>(type, handler)))
        {
            throw new InvalidOperationException($"A handler for '{type.Name}' is already registered.");
        }
    }

    /// <summary>
    /// Feeds one message from the page (<c>WebMessageReceived</c>: <c>args.Source</c>,
    /// <c>args.WebMessageAsJson</c>). Messages from any other origin are dropped with a security
    /// diagnostic and no reply. The returned task completes when the message has been processed;
    /// it never faults, so the caller may ignore it.
    /// </summary>
    public Task ReceiveAsync(string? sourceUri, string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (Volatile.Read(ref _disposed) != 0) return Task.CompletedTask;
        if (!OriginValidator.IsAppOrigin(sourceUri))
        {
            Report(BridgeDiagnosticLevel.Security, $"Dropped a message from unexpected source '{Truncate(sourceUri)}'.");
            return Task.CompletedTask;
        }

        var item = new IncomingItem(json);
        return _inbox.Writer.TryWrite(item) ? item.Processed.Task : Task.CompletedTask;
    }

    /// <summary>
    /// The page's process ended. In order after the messages already received: outstanding requests fail with <c>cancelled</c>,
    /// <see cref="IsReady"/> turns false (nothing is sent to a page that cannot answer) and <see cref="PageGone"/> is raised. The
    /// next <c>bridge.hello</c> starts over. The task completes when that is done; it never faults. Any thread.
    /// </summary>
    public Task NotePageGoneAsync()
    {
        if (Volatile.Read(ref _disposed) != 0) return Task.CompletedTask;
        var item = new PageGoneItem();
        return _inbox.Writer.TryWrite(item) ? item.Processed.Task : Task.CompletedTask;
    }

    /// <summary>Sends a host-to-page request and waits for its response.</summary>
    /// <exception cref="BridgeException">The page answered with an error, the response was invalid, or it timed out.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    /// <remarks>
    /// The returned task is the pending request's own task, completed on the message loop when the response is dispatched. A
    /// caller awaiting it on a synchronization context (the UI thread) therefore gets its continuation posted at that moment, in
    /// order with the event handlers that post the messages before and after the response (ADR 0513). Do not wrap it in an
    /// <c>async</c> method that awaits with <c>ConfigureAwait(false)</c>: the extra thread-pool hop lets later events overtake it.
    /// </remarks>
    public Task<TResult> RequestAsync<TPayload, TResult>(
        BridgeRequestType<TPayload, TResult> type, TPayload payload, CancellationToken cancellationToken = default)
    {
        string id;
        PendingRequest<TResult> pending;
        try
        {
            ArgumentNullException.ThrowIfNull(type);
            ThrowIfNotReady();
            if (!type.HostSends) throw new ArgumentException($"'{type.Name}' is not sent by the host.", nameof(type));
            if (cancellationToken.IsCancellationRequested) return Task.FromCanceled<TResult>(cancellationToken);

            id = NextId();
            pending = new PendingRequest<TResult>(this, id, type, type.Result);
            _pending[id] = pending;
            pending.Start(_options.RequestTimeoutOverride ?? type.Timeout, cancellationToken);
        }
        catch (Exception e)
        {
            return Task.FromException<TResult>(e);
        }

        _ = SendRequestAsync(id, type, payload, cancellationToken);
        return pending.Task;
    }

    /// <summary>Sends the request envelope of <see cref="RequestAsync{TPayload, TResult}"/>; a failure fails the pending request.</summary>
    private async Task SendRequestAsync<TPayload, TResult>(
        string id, BridgeRequestType<TPayload, TResult> type, TPayload payload, CancellationToken cancellationToken)
    {
        try
        {
            var envelope = new Envelope { V = BridgeVersion.Current, Id = id, Kind = Kind.Request, Type = type.Name };
            await SendAsync(envelope, PayloadJson.Serialize(payload, type.Payload), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Complete(id, p => p.Fail(e));
        }
    }

    /// <summary>Sends a host-to-page event.</summary>
    public Task SendEventAsync<TPayload>(BridgeEventType<TPayload> type, TPayload payload, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(type);
        ThrowIfNotReady();
        if (!type.HostSends || ReferenceEquals(type, BridgeMessages.TransferChunk))
        {
            throw new ArgumentException($"'{type.Name}' is not an event the host sends.", nameof(type));
        }

        var envelope = new Envelope { V = BridgeVersion.Current, Id = NextId(), Kind = Kind.Event, Type = type.Name };
        return SendAsync(envelope, PayloadJson.Serialize(payload, type.Payload), cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _ready = false;
        _inbox.Writer.TryComplete();
        await _lifetime.CancelAsync().ConfigureAwait(false);
        try
        {
            await _loop.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected: the loop stops on the lifetime token.
        }

        while (_inbox.Reader.TryRead(out WorkItem? item))
        {
            Finished(item);
        }

        FailAllPending(new BridgeException(ErrorCode.Cancelled, "The bridge endpoint was disposed."));
        foreach (ITimer timer in _transferTimers.Values) await timer.DisposeAsync().ConfigureAwait(false);
        _transferTimers.Clear();
        _lifetime.Dispose();
    }

    // ---- Loop --------------------------------------------------------------------------------

    private async Task RunLoopAsync()
    {
        await foreach (WorkItem item in _inbox.Reader.ReadAllAsync(_lifetime.Token).ConfigureAwait(false))
        {
            try
            {
                switch (item)
                {
                    case IncomingItem incoming:
                        ProcessIncoming(incoming.Json);
                        break;
                    case TransferTimeoutItem timeout:
                        ProcessTransferTimeout(timeout.TransferId);
                        break;
                    case PageGoneItem:
                        ProcessPageGone();
                        break;
                }
            }
            catch (Exception e)
            {
                Report(BridgeDiagnosticLevel.Error, $"Unexpected failure while processing a message: {e}");
            }
            finally
            {
                Finished(item);
            }
        }
    }

    private static void Finished(WorkItem item)
    {
        (item as IncomingItem)?.Processed.TrySetResult();
        (item as PageGoneItem)?.Processed.TrySetResult();
    }

    private void ProcessPageGone()
    {
        // The rest of a transfer will never come: let the messages behind it through.
        foreach (string transferId in _heldByTransfer.Keys.ToArray())
        {
            if (_assembler.Expire(transferId) is { } update) FinishTransfer(update);
        }

        Drain();
        Interlocked.Increment(ref _pageEpoch);
        _ready = false;
        FailAllPending(new BridgeException(ErrorCode.Cancelled, "The page is gone."));
        PageGone?.Invoke(this, EventArgs.Empty);
    }

    private void ProcessIncoming(string json)
    {
        DecodeResult decoded = EnvelopeCodec.Decode(json, _options.MaxMessageBytes);
        if (decoded.Envelope is not { } envelope)
        {
            Report(BridgeDiagnosticLevel.Warning, $"Rejected a message: {decoded.Error!.Message}", decoded.ReplyTo?.Type);
            if (decoded.ReplyTo is { } replyTo) ReplyError(replyTo, decoded.Error!);
            return;
        }

        if (envelope.Kind == Kind.Event && envelope.Type == BridgeMessages.TransferChunk.Name)
        {
            ProcessChunk(envelope);
        }
        else if (envelope.Transfer is { } transfer)
        {
            BridgeError? refused = _assembler.Begin(transfer);
            var held = new Held(envelope) { Pending = refused is null, Error = refused };
            _held.Enqueue(held);
            if (refused is null)
            {
                _heldByTransfer[transfer.TransferId] = held;
                _transferTimers[transfer.TransferId] = _options.TimeProvider.CreateTimer(
                    static state => ((BridgeEndpoint)((object[])state!)[0]).OnTransferIdle((string)((object[])state)[1]),
                    new object[] { this, transfer.TransferId }, _options.TransferIdleTimeout, Timeout.InfiniteTimeSpan);
            }
        }
        else
        {
            _held.Enqueue(new Held(envelope) { Payload = envelope.Payload });
        }

        Drain();
    }

    private void ProcessChunk(Envelope envelope)
    {
        TransferChunk? chunk = TryDeserialize(envelope.Payload, BridgeMessages.TransferChunk.Payload, out string? problem);
        if (chunk is null)
        {
            Report(BridgeDiagnosticLevel.Warning, $"Dropped an invalid transfer.chunk: {problem}", envelope.Type);
            return;
        }

        TransferUpdate update = _assembler.Add(chunk);
        switch (update.Status)
        {
            case TransferStatus.Pending:
                _transferTimers.GetValueOrDefault(chunk.TransferId)?.Change(_options.TransferIdleTimeout, Timeout.InfiniteTimeSpan);
                return;
            case TransferStatus.Ignored:
                Report(BridgeDiagnosticLevel.Warning, $"Dropped a chunk of unknown or closed transfer '{Truncate(chunk.TransferId)}'.");
                return;
            default:
                FinishTransfer(update);
                Drain();
                return;
        }
    }

    private void ProcessTransferTimeout(string transferId)
    {
        if (_assembler.Expire(transferId) is { } update)
        {
            FinishTransfer(update);
            Drain();
        }
    }

    private void OnTransferIdle(string transferId) => _inbox.Writer.TryWrite(new TransferTimeoutItem(transferId));

    private void FinishTransfer(TransferUpdate update)
    {
        if (_transferTimers.Remove(update.TransferId, out ITimer? timer)) timer.Dispose();
        if (!_heldByTransfer.Remove(update.TransferId, out Held? held)) return;
        held.Pending = false;
        if (update.Status != TransferStatus.Completed)
        {
            held.Error = update.Error;
            return;
        }

        // The bytes are kept as they are and deserialized from directly when the message is dispatched (folio-8gx.10): no
        // JsonDocument (which rents a metadata buffer the shared pool would keep) and no clone of the text. They are checked here,
        // as JsonDocument.Parse checked them, so a malformed payload still fails the carrier before it is dispatched.
        byte[] utf8 = update.PayloadUtf8!;
        if (PayloadJson.TryValidate(utf8, out bool isObject, out string? problem))
        {
            held.Payload = new IncomingPayload(null, utf8, isObject);
        }
        else
        {
            held.Error = new BridgeError { Code = ErrorCode.BadRequest, Message = $"Reassembled payload is not JSON: {problem}" };
        }
    }

    /// <summary>Dispatches queued messages in order, stopping at the first one still waiting for chunks.</summary>
    private void Drain()
    {
        while (_held.TryPeek(out Held? head) && !head.Pending)
        {
            _held.Dequeue();
            if (head.Error is { } error)
            {
                FailCarrier(head.Envelope, error);
            }
            else
            {
                Dispatch(head.Envelope, head.Payload);
            }
        }
    }

    private void FailCarrier(Envelope carrier, BridgeError error)
    {
        Report(BridgeDiagnosticLevel.Warning, $"Chunked {carrier.Kind} '{carrier.Type}' failed: {error.Message}", carrier.Type);
        switch (carrier.Kind)
        {
            case Kind.Request:
                ReplyError(new RequestIdentity(carrier.Id, carrier.Type), error);
                break;
            case Kind.Response:
                Complete(carrier.CorrelationId!, p => p.Fail(BridgeException.FromBridgeError(error)));
                break;
        }
    }

    private void Dispatch(Envelope envelope, IncomingPayload payload)
    {
        switch (envelope.Kind)
        {
            case Kind.Response:
                DispatchResponse(envelope, payload);
                break;
            case Kind.Request when envelope.Type == BridgeMessages.BridgeHello.Name:
                DispatchHello(envelope, payload);
                break;
            case Kind.Request:
                DispatchRequest(envelope, payload);
                break;
            case Kind.Event:
                DispatchEvent(envelope, payload);
                break;
        }
    }

    private void DispatchResponse(Envelope envelope, IncomingPayload payload)
    {
        string correlationId = envelope.CorrelationId!;
        if (!_pending.TryGetValue(correlationId, out PendingRequest? pending))
        {
            Report(BridgeDiagnosticLevel.Warning, $"Dropped a late or unknown response to '{Truncate(correlationId)}'.", envelope.Type);
            return;
        }

        if (!string.Equals(pending.Type.Name, envelope.Type, StringComparison.Ordinal))
        {
            Complete(correlationId, p => p.Fail(new BridgeException(
                ErrorCode.BadRequest, $"Response type '{envelope.Type}' does not match request type '{p.Type.Name}'.")));
            return;
        }

        if (envelope.Error is { } error)
        {
            Complete(correlationId, p => p.Fail(BridgeException.FromBridgeError(error)));
            return;
        }

        IncomingPayload result = payload;
        Complete(correlationId, p => p.SetResult(result));
    }

    private void DispatchHello(Envelope envelope, IncomingPayload payload)
    {
        var replyTo = new RequestIdentity(envelope.Id, envelope.Type);
        HelloPayload? hello = TryDeserialize(payload, BridgeMessages.BridgeHello.Payload, out string? problem);
        if (hello is null)
        {
            ReplyError(replyTo, new BridgeError { Code = ErrorCode.BadRequest, Message = $"Invalid bridge.hello: {problem}" });
            return;
        }

        // A new hello means a new page: whatever was in flight to the old one will never be answered.
        _ready = false;
        FailAllPending(new BridgeException(ErrorCode.Cancelled, "The page restarted the handshake."));

        switch (BridgeVersion.Negotiate(hello, _options.HostBuildId))
        {
            case HandshakeOutcome.MajorMismatch:
                Report(BridgeDiagnosticLevel.Error,
                    $"Page speaks protocol {hello.ProtocolVersion}, host speaks {BridgeVersion.Current}.", envelope.Type);
                ReplyError(replyTo, new BridgeError
                {
                    Code = ErrorCode.VersionMismatch,
                    Message = $"Host speaks protocol version {BridgeVersion.Current}.",
                    Details = new Dictionary<string, JsonElement>
                    {
                        ["hostProtocolVersion"] = JsonSerializer.SerializeToElement(BridgeVersion.Current, BridgeJsonContext.Default.Int64),
                    },
                });
                return;
            case HandshakeOutcome.BuildMismatch:
                Report(BridgeDiagnosticLevel.Warning,
                    $"Page build '{Truncate(hello.BuildId)}' differs from host build '{_options.HostBuildId}'.", envelope.Type);
                break;
        }

        Func<HelloPayload, CancellationToken, ValueTask<HelloResult>>? handler = _helloHandler;
        if (handler is null)
        {
            ReplyError(replyTo, new BridgeError { Code = ErrorCode.Internal, Message = "The host has no bridge.hello handler." });
            return;
        }

        _ = RunHelloAsync(replyTo, hello, handler);
    }

    private async Task RunHelloAsync(
        RequestIdentity replyTo, HelloPayload hello, Func<HelloPayload, CancellationToken, ValueTask<HelloResult>> handler)
    {
        int epoch = Volatile.Read(ref _pageEpoch);
        HelloResult result;
        try
        {
            result = await handler(hello, _lifetime.Token).ConfigureAwait(false) with
            {
                ProtocolVersion = BridgeVersion.Current,
                BuildId = _options.HostBuildId,
            };
        }
        catch (Exception e)
        {
            await SendErrorAsync(replyTo, ToBridgeError(e, replyTo.Type)).ConfigureAwait(false);
            return;
        }

        if (epoch != Volatile.Read(ref _pageEpoch)) return; // the page went away meanwhile

        // Ready before the response leaves: the page may answer it at once, and its next message
        // must not be refused as "before the handshake".
        _ready = true;
        try
        {
            await SendResponseAsync(replyTo, PayloadJson.Serialize(result, BridgeMessages.BridgeHello.Result)).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            _ready = false;
            if (e is not OperationCanceledException)
            {
                Report(BridgeDiagnosticLevel.Error, $"Could not send the bridge.hello response: {e.Message}", replyTo.Type);
            }

            return;
        }

        try
        {
            HandshakeCompleted?.Invoke(this, hello);
        }
        catch (Exception e)
        {
            Report(BridgeDiagnosticLevel.Error, $"HandshakeCompleted handler failed: {e}");
        }
    }

    private void DispatchRequest(Envelope envelope, IncomingPayload payload)
    {
        var replyTo = new RequestIdentity(envelope.Id, envelope.Type);
        if (!_ready)
        {
            ReplyError(replyTo, new BridgeError { Code = ErrorCode.BadRequest, Message = "bridge.hello must complete first." });
            return;
        }

        if (!_options.Catalogue.TryGetValue(envelope.Type, out BridgeMessageType? type) || type.Kind != Kind.Request || !type.HostReceives)
        {
            ReplyError(replyTo, new BridgeError { Code = ErrorCode.UnknownType, Message = $"The host does not accept request '{envelope.Type}'." });
            return;
        }

        if (!_requestHandlers.TryGetValue(type.Name, out RequestHandler? handler))
        {
            ReplyError(replyTo, new BridgeError { Code = ErrorCode.UnknownType, Message = $"No handler is registered for '{type.Name}'." });
            return;
        }

        Func<CancellationToken, Task<string>> bound;
        try
        {
            bound = handler.Bind(payload);
        }
        catch (JsonException e)
        {
            ReplyError(replyTo, new BridgeError { Code = ErrorCode.BadRequest, Message = $"Invalid '{type.Name}' payload: {e.Message}" });
            return;
        }

        _ = RunRequestAsync(replyTo, bound);
    }

    private async Task RunRequestAsync(RequestIdentity replyTo, Func<CancellationToken, Task<string>> bound)
    {
        string resultJson;
        try
        {
            resultJson = await bound(_lifetime.Token).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            await SendErrorAsync(replyTo, ToBridgeError(e, replyTo.Type)).ConfigureAwait(false);
            return;
        }

        try
        {
            await SendResponseAsync(replyTo, resultJson).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Disposed while sending.
        }
        catch (Exception e)
        {
            Report(BridgeDiagnosticLevel.Error, $"Could not send the '{replyTo.Type}' response: {e.Message}", replyTo.Type);
            await SendErrorAsync(replyTo, ToBridgeError(e, replyTo.Type)).ConfigureAwait(false);
        }
    }

    private void DispatchEvent(Envelope envelope, IncomingPayload payload)
    {
        if (!_ready)
        {
            Report(BridgeDiagnosticLevel.Warning, $"Dropped event '{envelope.Type}' received before the handshake.", envelope.Type);
            return;
        }

        if (!_options.Catalogue.TryGetValue(envelope.Type, out BridgeMessageType? type) || type.Kind != Kind.Event || !type.HostReceives)
        {
            Report(BridgeDiagnosticLevel.Warning, $"Dropped unknown event '{Truncate(envelope.Type)}'.", envelope.Type);
            return;
        }

        if (!_eventHandlers.TryGetValue(type.Name, out EventSubscription? handler))
        {
            Report(BridgeDiagnosticLevel.Info, $"No handler for event '{type.Name}'; dropped.", type.Name);
            return;
        }

        try
        {
            handler.Invoke(payload);
        }
        catch (JsonException e)
        {
            Report(BridgeDiagnosticLevel.Warning, $"Dropped invalid '{type.Name}' event: {e.Message}", type.Name);
        }
        catch (Exception e)
        {
            Report(BridgeDiagnosticLevel.Error, $"Handler for '{type.Name}' failed: {e}", type.Name);
        }
    }

    // ---- Sending -----------------------------------------------------------------------------

    private void ReplyError(RequestIdentity replyTo, BridgeError error) => _ = SendErrorAsync(replyTo, error);

    private async Task SendErrorAsync(RequestIdentity replyTo, BridgeError error)
    {
        try
        {
            var envelope = new Envelope
            {
                V = BridgeVersion.Current,
                Id = NextId(),
                Kind = Kind.Response,
                Type = replyTo.Type,
                CorrelationId = replyTo.Id,
                Error = error,
            };
            await SendAsync(envelope, null, _lifetime.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Disposed.
        }
        catch (Exception e)
        {
            Report(BridgeDiagnosticLevel.Error, $"Could not send an error response for '{replyTo.Type}': {e.Message}", replyTo.Type);
        }
    }

    private Task SendResponseAsync(RequestIdentity replyTo, string resultJson)
    {
        var envelope = new Envelope
        {
            V = BridgeVersion.Current,
            Id = NextId(),
            Kind = Kind.Response,
            Type = replyTo.Type,
            CorrelationId = replyTo.Id,
        };
        return SendAsync(envelope, resultJson, _lifetime.Token);
    }

    /// <summary>
    /// Sends <paramref name="envelope"/> with <paramref name="payloadJson"/> inline if the result fits
    /// <c>maxMessageBytes</c>, otherwise as a carrier followed by <c>transfer.chunk</c> events.
    /// </summary>
    private async Task SendAsync(Envelope envelope, string? payloadJson, CancellationToken cancellationToken)
    {
        if (payloadJson is null)
        {
            await SendJsonAsync(EnvelopeCodec.Serialize(envelope), cancellationToken).ConfigureAwait(false);
            return;
        }

        // UTF-8 bytes >= UTF-16 units, so a longer payload cannot fit inline.
        if (payloadJson.Length <= _options.MaxMessageBytes)
        {
            using JsonDocument document = JsonDocument.Parse(payloadJson);
            string json = EnvelopeCodec.Serialize(envelope with { Payload = document.RootElement });
            if (EnvelopeCodec.Utf8Length(json) <= _options.MaxMessageBytes)
            {
                await SendJsonAsync(json, cancellationToken).ConfigureAwait(false);
                return;
            }
        }

        if (payloadJson.Length > _options.MaxTransferChars)
        {
            throw new BridgeException(ErrorCode.TooLarge,
                $"Payload of {payloadJson.Length} characters exceeds the transfer limit of {_options.MaxTransferChars}.");
        }

        string transferId = "ht-" + Interlocked.Increment(ref _nextTransferId).ToString(CultureInfo.InvariantCulture);
        (TransferRef reference, IReadOnlyList<TransferChunk> chunks) = TransferSplitter.Split(payloadJson, transferId, _options.ChunkChars);
        await SendJsonAsync(EnvelopeCodec.Serialize(envelope with { Transfer = reference }), cancellationToken).ConfigureAwait(false);
        foreach (TransferChunk chunk in chunks)
        {
            var chunkEnvelope = new Envelope
            {
                V = BridgeVersion.Current,
                Id = NextId(),
                Kind = Kind.Event,
                Type = BridgeMessages.TransferChunk.Name,
                Payload = JsonSerializer.SerializeToElement(chunk, BridgeMessages.TransferChunk.Payload),
            };
            string json = EnvelopeCodec.Serialize(chunkEnvelope);
            if (EnvelopeCodec.Utf8Length(json) > _options.MaxMessageBytes)
            {
                throw new InvalidOperationException("A transfer.chunk exceeded maxMessageBytes; chunkChars is too large.");
            }

            await SendJsonAsync(json, cancellationToken).ConfigureAwait(false);
        }
    }

    private ValueTask SendJsonAsync(string json, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        return _transport.SendAsync(json, cancellationToken);
    }

    // ---- Pending requests --------------------------------------------------------------------

    private void Complete(string id, Action<PendingRequest> action)
    {
        if (_pending.TryRemove(id, out PendingRequest? pending))
        {
            pending.Dispose();
            action(pending);
        }
    }

    private void FailAllPending(Exception error)
    {
        foreach (string id in _pending.Keys)
        {
            Complete(id, p => p.Fail(error));
        }
    }

    private abstract class PendingRequest(BridgeEndpoint owner, string id, BridgeMessageType type) : IDisposable
    {
        private ITimer? _timer;
        private CancellationTokenRegistration _registration;

        public BridgeMessageType Type { get; } = type;

        public void Start(TimeSpan timeout, CancellationToken cancellationToken)
        {
            _timer = owner._options.TimeProvider.CreateTimer(
                static state => ((PendingRequest)state!).OnTimeout(), this, timeout, Timeout.InfiniteTimeSpan);
            if (cancellationToken.CanBeCanceled)
            {
                CancellationToken = cancellationToken;
                _registration = cancellationToken.Register(
                    static state => ((PendingRequest)state!).OnCancelled(), this);
            }
        }

        protected CancellationToken CancellationToken { get; private set; }

        public abstract void SetResult(IncomingPayload payload);

        public abstract void Fail(Exception error);

        protected abstract void Cancel();

        public void Dispose()
        {
            _timer?.Dispose();
            _registration.Dispose();
        }

        private void OnTimeout() => owner.Complete(id, p => p.Fail(new BridgeException(
            ErrorCode.Timeout, $"No response to '{Type.Name}' within the timeout.", retryable: true)));

        private void OnCancelled() => owner.Complete(id, p => p.Cancel());
    }

    private sealed class PendingRequest<TResult>(
        BridgeEndpoint owner, string id, BridgeMessageType type, JsonTypeInfo<TResult> resultInfo)
        : PendingRequest(owner, id, type)
    {
        private readonly TaskCompletionSource<TResult> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<TResult> Task => _completion.Task;

        public override void SetResult(IncomingPayload payload)
        {
            TResult? result = TryDeserialize(payload, resultInfo, out string? problem);
            if (result is null)
            {
                _completion.TrySetException(new BridgeException(ErrorCode.BadRequest, $"Invalid '{Type.Name}' result: {problem}"));
                return;
            }

            _completion.TrySetResult(result);
        }

        public override void Fail(Exception error) => _completion.TrySetException(error);

        protected override void Cancel() => _completion.TrySetCanceled(CancellationToken);
    }

    // ---- Handlers ----------------------------------------------------------------------------

    private abstract class RequestHandler
    {
        /// <summary>Deserializes the payload (throws <see cref="JsonException"/>) and returns the call.</summary>
        public abstract Func<CancellationToken, Task<string>> Bind(IncomingPayload payload);
    }

    private sealed class RequestHandler<TPayload, TResult>(
        BridgeRequestType<TPayload, TResult> type, Func<TPayload, CancellationToken, ValueTask<TResult>> handler) : RequestHandler
    {
        public override Func<CancellationToken, Task<string>> Bind(IncomingPayload payload)
        {
            TPayload value = TryDeserialize(payload, type.Payload, out string? problem) ?? throw new JsonException(problem);
            return async cancellationToken =>
            {
                TResult result = await handler(value, cancellationToken).ConfigureAwait(false);
                return PayloadJson.Serialize(result, type.Result);
            };
        }
    }

    private abstract class EventSubscription
    {
        public abstract void Invoke(IncomingPayload payload);
    }

    private sealed class EventSubscription<TPayload>(BridgeEventType<TPayload> type, Action<TPayload> handler) : EventSubscription
    {
        public override void Invoke(IncomingPayload payload)
        {
            TPayload value = TryDeserialize(payload, type.Payload, out string? problem) ?? throw new JsonException(problem);
            handler(value);
        }
    }

    // ---- Helpers -----------------------------------------------------------------------------

    private static T? TryDeserialize<T>(IncomingPayload payload, JsonTypeInfo<T> typeInfo, out string? problem)
    {
        problem = null;
        if (!payload.IsObject)
        {
            problem = "payload must be a JSON object.";
            return default;
        }

        try
        {
            // Long strings are read by PayloadJson's converter, which unescapes them without a pooled buffer (folio-8gx.10).
            T? value = payload.Utf8 is { } utf8 ? PayloadJson.Deserialize(utf8, typeInfo) : PayloadJson.Deserialize(payload.Element!.Value, typeInfo);
            if (value is null) problem = "payload is null.";
            return value;
        }
        catch (JsonException e)
        {
            problem = e.Message;
            return default;
        }
    }

    private BridgeError ToBridgeError(Exception e, string type)
    {
        switch (e)
        {
            case BridgeException bridge:
                return bridge.ToBridgeError();
            case OperationCanceledException:
                return new BridgeError { Code = ErrorCode.Cancelled, Message = "The request was cancelled." };
            default:
                Report(BridgeDiagnosticLevel.Error, $"Handler for '{type}' failed: {e}", type);
                return new BridgeError { Code = ErrorCode.Internal, Message = $"{e.GetType().Name}: {e.Message}" };
        }
    }

    private void ThrowIfNotReady()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (!_ready) throw new InvalidOperationException("The bridge handshake (bridge.hello) has not completed.");
    }

    private string NextId() => "h-" + Interlocked.Increment(ref _nextId).ToString(CultureInfo.InvariantCulture);

    private void Report(BridgeDiagnosticLevel level, string message, string? messageType = null)
    {
        try
        {
            _options.Diagnostics?.Invoke(new BridgeDiagnostic(level, message, messageType));
        }
        catch (Exception)
        {
            // A failing logger must not break the bridge.
        }
    }

    private static string Truncate(string? value) =>
        value is null ? "(null)" : value.Length <= 200 ? value : value[..200] + "...";

    private abstract record WorkItem;

    private sealed record IncomingItem(string Json) : WorkItem
    {
        public TaskCompletionSource Processed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed record TransferTimeoutItem(string TransferId) : WorkItem;

    private sealed record PageGoneItem : WorkItem
    {
        public TaskCompletionSource Processed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class Held(Envelope envelope)
    {
        public Envelope Envelope { get; } = envelope;

        public bool Pending { get; set; }

        public IncomingPayload Payload { get; set; }

        public BridgeError? Error { get; set; }
    }

    /// <summary>
    /// A received payload: the envelope's own element (messages up to <c>maxMessageBytes</c>), or the UTF-8 text of a reassembled
    /// transfer (folio-8gx.10), already checked to be one JSON value.
    /// </summary>
    private readonly record struct IncomingPayload(JsonElement? Element, byte[]? Utf8, bool Utf8IsObject)
    {
        public bool IsObject => Utf8 is not null ? Utf8IsObject : Element is { ValueKind: JsonValueKind.Object };

        public static implicit operator IncomingPayload(JsonElement? element) => new(element, null, false);
    }
}
