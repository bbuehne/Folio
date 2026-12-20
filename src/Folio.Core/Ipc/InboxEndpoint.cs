using System.Text;
using System.Threading.Channels;
using Folio.Core.SessionBridge;

namespace Folio.Core.Ipc;

/// <summary>
/// Turns on the <c>inbox</c> capability for an <see cref="InstanceServer"/> (ADR 0840): pass it as
/// <see cref="InstanceServerOptions.Inbox"/>. Each connection is one Claude session (through <c>folio bridge</c>): its first
/// message must be a valid <c>hello</c>; then its messages are validated again here (shape, sizes, the connection's own session)
/// and handed to the <see cref="IInboxHost"/> in order. Only answers and errors go back, and only to this connection.
/// It serves the real profile; the pipe admits only the current user at the same elevation (ADR 0041, folio-72m.33), which is
/// what <c>folio mcp</c> relies on too.
/// </summary>
public sealed class InboxEndpoint
{
    /// <summary>What a session is told when the connector is off (its hello, or its live connection when switched off).</summary>
    public const string ConnectorOffMessage =
        "Claude sessions are switched off in Folio. Turn them on in Folio's Settings, Connections, to send items to Folio.";

    /// <summary>The <c>waiting</c> text a session gets while Folio asks the person (ADR 0844 amendment).</summary>
    public const string WaitingMessage =
        "Claude sessions are switched off in Folio. Folio is asking the person whether this session may connect (up to 2 minutes).";

    /// <summary>The refusal after the person chose Deny.</summary>
    public const string DeniedMessage =
        "Denied: the person did not let this session connect to Folio. Claude sessions are switched off in Folio's Settings, Connections.";

    /// <summary>The refusal when nobody answered in time ("not answered").</summary>
    public const string NotAnsweredMessage =
        "Not answered: Folio asked whether this session may connect, and nobody answered within 2 minutes. Claude sessions are switched off in Folio's Settings, Connections.";

    /// <summary>The refusal when too many sessions wait for an answer already.</summary>
    public const string TooManyWaitingMessage =
        "Claude sessions are switched off in Folio, and too many sessions are already waiting for the person's answer. Try again later.";

    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(5);

    private readonly System.Collections.Concurrent.ConcurrentDictionary<CancellationTokenSource, byte> _live = new();

    /// <param name="host">The Inbox model.</param>
    /// <param name="gate">The connector's switch (ADR 0844); null accepts every session (tests of the protocol alone).</param>
    /// <param name="time">The clock that spaces each session's <c>session.status</c> messages (tests pass a fake one).</param>
    public InboxEndpoint(IInboxHost host, InboxGate? gate = null, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        Host = host;
        Gate = gate;
        Time = time ?? TimeProvider.System;
        if (gate is not null)
        {
            gate.Closed += (_, _) => SwitchOffLiveSessions();
        }
    }

    internal IInboxHost Host { get; }

    internal InboxGate? Gate { get; }

    internal TimeProvider Time { get; }

    private void SwitchOffLiveSessions()
    {
        foreach (CancellationTokenSource off in _live.Keys)
        {
            try
            {
                off.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // That connection ended meanwhile.
            }
        }
    }

    /// <summary>Runs one session connection until <c>bye</c>, the pipe closing, or shutdown. <paramref name="first"/> is the
    /// connection's first <c>inbox</c> envelope.</summary>
    internal async Task HandleAsync(IpcChannel channel, IpcMessage first, CancellationToken shutdown)
    {
        // The connection's reads outlive the session's waits: a session that stops waiting (switched off) leaves its read
        // pending, and that read is finished here, after the last write, before the connection's close reads (folio-8dv).
        var reads = new ConnectionReads(channel, shutdown);
        try
        {
            await HandleSessionAsync(channel, reads, first, shutdown).ConfigureAwait(false);
        }
        finally
        {
            await reads.StopAsync().ConfigureAwait(false);
        }
    }

    private async Task HandleSessionAsync(IpcChannel channel, ConnectionReads reads, IpcMessage first, CancellationToken shutdown)
    {
        // Every write goes through the peer's queue, so this loop keeps reading while a write waits for the bridge to read:
        // the pipe has no buffer (CurrentUserPipe), and a write completes only when the other side reads it. The peer is
        // disposed (what is queued is written) before the reads stop, so the final error goes out while the read still drains.
        PipePeer peer = new(channel);
        await using (peer.ConfigureAwait(false))
        {
            SessionParseResult parsed = Parse(first);
            if (parsed.Message is not SessionHello hello)
            {
                peer.Post(parsed.Error ?? SessionBridgeCodec.Error(SessionBridgeProtocol.ErrorCodes.HelloFirst, "The first message must be 'hello'."));
                return;
            }

            int version = SessionBridgeProtocol.VersionOf(hello);
            if (!SessionBridgeProtocol.IsSupported(version))
            {
                peer.Post(SessionBridgeCodec.Error(
                    SessionBridgeProtocol.ErrorCodes.UnsupportedProtocol,
                    $"This Folio speaks session bridge protocol {SessionBridgeProtocol.MinVersion} to {SessionBridgeProtocol.Version}, not {version}."));
                return;
            }

            peer.Session = hello.Session;
            peer.Version = version;

            // The first read starts now: while the hello waits for the gate (the person's answer), it notices the connection
            // going away. A session sends nothing before its welcome; once admitted, this read is the session's first message.
            // A refused connection leaves this read pending; HandleAsync finishes it before the connection closes.
            Task<IpcMessage?> firstRead = reads.Next();

            // Registered before the gate is read: a switch-off between the check and the session's start still reaches it.
            using var off = new CancellationTokenSource();
            _live.TryAdd(off, 0);
            try
            {
                if (Gate is { } gate && !await AdmitAsync(gate, peer, hello, version, firstRead, shutdown).ConfigureAwait(false))
                {
                    return;
                }

                await RunAttachedAsync(channel, reads, peer, hello, off, shutdown).ConfigureAwait(false);
            }
            finally
            {
                _live.TryRemove(off, out _);
            }
        }
    }

    /// <summary>
    /// Asks the gate (ADR 0844 and its amendment). True: go on. False: the session was refused (told why) or its connection went
    /// away while it waited. A session of protocol 2 or later is told when its hello waits for the person (<c>waiting</c>).
    /// </summary>
    private static async Task<bool> AdmitAsync(
        InboxGate gate, PipePeer peer, SessionHello hello, int version, Task<IpcMessage?> firstRead, CancellationToken shutdown)
    {
        Action? onWaiting = version >= SessionBridgeProtocol.WaitingVersion
            ? () => peer.Post(new SessionWaiting(SessionBridgeProtocol.WaitReasons.Permission, WaitingMessage))
            : null;
        using var admitting = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
        Task<InboxAdmission> admit = gate.AdmitAsync(hello, onWaiting, admitting.Token);
        if (await Task.WhenAny(admit, firstRead).ConfigureAwait(false) != admit)
        {
            // The connection closed (or the session spoke before its welcome) while the hello waited: it leaves the queue.
            await admitting.CancelAsync().ConfigureAwait(false);
            Observe(admit);
            if (firstRead.IsCompletedSuccessfully && firstRead.Result is not null)
            {
                peer.Post(SessionBridgeCodec.Error(SessionBridgeProtocol.ErrorCodes.HelloFirst, "Wait for 'welcome' before sending more."));
            }

            return false;
        }

        InboxAdmission admission = await admit.ConfigureAwait(false);
        string? refusal = admission switch
        {
            InboxAdmission.Admitted => null,
            InboxAdmission.Denied => DeniedMessage,
            InboxAdmission.NotAnswered => NotAnsweredMessage,
            InboxAdmission.TooManyWaiting => TooManyWaitingMessage,
            _ => ConnectorOffMessage,
        };
        if (refusal is null)
        {
            return true;
        }

        peer.Post(SessionBridgeCodec.Error(SessionBridgeProtocol.ErrorCodes.ConnectorOff, refusal));
        return false;
    }

    private static void Observe(Task task) =>
        task.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    private async Task RunAttachedAsync(
        IpcChannel channel, ConnectionReads reads, PipePeer peer, SessionHello hello, CancellationTokenSource off, CancellationToken shutdown)
    {
        InboxAttachResult attach = await Host.AttachAsync(hello, peer, shutdown).ConfigureAwait(false);
        if (attach.Sink is not { } sink)
        {
            peer.Post(attach.Refusal!);
            return;
        }

        using var session = CancellationTokenSource.CreateLinkedTokenSource(shutdown, off.Token);
        using var into = new SessionStatusCoalescer(sink, Time);
        InboxSessionEnd end = InboxSessionEnd.ConnectionLost;
        try
        {
            await peer.SendWelcomeAsync(session.Token).ConfigureAwait(false);
            end = await RunSessionAsync(channel, reads, peer, hello.Session, peer.Version, into, session.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
        {
            end = InboxSessionEnd.FolioShuttingDown;
            throw;
        }
        catch (OperationCanceledException) when (off.IsCancellationRequested)
        {
            // Switched off in Settings > Connections: the session is told why, then its connection closes (the queue is written
            // out when the peer is disposed).
            end = InboxSessionEnd.SwitchedOff;
            peer.Post(SessionBridgeCodec.Error(SessionBridgeProtocol.ErrorCodes.ConnectorOff, ConnectorOffMessage));
        }
        finally
        {
            // No answer can go out once the host hears the end, and no status (one may wait for its interval) comes after it.
            peer.Close();
            into.Close();
            sink.End(end);
        }
    }

    private static async Task<InboxSessionEnd> RunSessionAsync(
        IpcChannel channel,
        ConnectionReads reads,
        PipePeer peer,
        string session,
        int version,
        SessionStatusCoalescer sink,
        CancellationToken ending)
    {
        while (true)
        {
            IpcMessage? message;
            try
            {
                // The first message was already being read while the hello waited (HandleAsync). Only the wait ends with the
                // session (switch-off); the read itself stays with the connection until HandleAsync stops it.
                message = await reads.Next().WaitAsync(ending).ConfigureAwait(false);
                reads.Taken();
            }
            catch (IpcConnectionLostException)
            {
                return InboxSessionEnd.ConnectionLost;
            }

            if (message is null)
            {
                return InboxSessionEnd.ConnectionLost;
            }

            if (message.Version != channel.Version || message.Type != InboxProtocol.MessageTypes.Inbox)
            {
                throw new IpcProtocolException(
                    IpcProtocol.ErrorCodes.ProtocolViolation,
                    $"An inbox connection carries only 'inbox' messages of protocol {channel.Version}, not '{message.Type}' v{message.Version}.");
            }

            SessionParseResult parsed = Parse(message);
            if (parsed.Message is not { } received)
            {
                peer.Post(parsed.Error!);
                continue;
            }

            string? id = IdOf(received);
            if (received is SessionHello)
            {
                peer.Post(SessionBridgeCodec.Error(SessionBridgeProtocol.ErrorCodes.HelloFirst, "'hello' was already sent on this connection."));
                continue;
            }

            if (SessionOf(received) is { } other && other != session)
            {
                // Never let one connection speak for another session (concept section 6: no cross-talk).
                peer.Post(SessionBridgeCodec.Error(
                    SessionBridgeProtocol.ErrorCodes.WrongSession, "The message names another session than this connection's 'hello'.", id));
                continue;
            }

            if (received is SessionBye)
            {
                return InboxSessionEnd.Bye;
            }

            if (RefusedForVersion(received, version) is { } tooNew)
            {
                peer.Post(tooNew);
                continue;
            }

            if (received is SessionStatus status)
            {

                // Coalesced: at most one status per interval reaches the Inbox, the latest one (ADR 0840 amendment).
                sink.Offer(status);
                continue;
            }

            sink.Deliver(received);
        }
    }

    private static SessionParseResult Parse(IpcMessage message) =>
        message.Payload is { } payload
            ? SessionBridgeCodec.Parse(Encoding.UTF8.GetBytes(payload.GetRawText()), SessionBridgeDirection.ToFolio)
            : new SessionParseResult(null, SessionBridgeCodec.Error(SessionBridgeProtocol.ErrorCodes.Malformed, "The inbox message has no payload."));

    /// <summary>The refusal of a message (from a session) that the version its hello said does not have, or null when the version
    /// has it: <c>session.status</c> (<see cref="SessionBridgeProtocol.StatusVersion"/>), and an item carrying <c>status</c> or
    /// <c>assumption</c> (<see cref="SessionBridgeProtocol.CorrectionVersion"/>). Used by the endpoint and by <c>folio bridge</c>.</summary>
    internal static SessionError? RefusedForVersion(SessionMessage message, int version) => message switch
    {
        SessionStatus when version < SessionBridgeProtocol.StatusVersion => StatusNeedsVersion(version),
        SessionItemAdd { Status: InboxItemStatus.Assumed } or SessionItemAdd { Assumption: not null }
            or SessionItemUpdate { Status: not null } or SessionItemUpdate { Assumption: not null }
            when version < SessionBridgeProtocol.CorrectionVersion => SessionBridgeCodec.Error(
                SessionBridgeProtocol.ErrorCodes.Invalid,
                $"An item's 'status' and 'assumption' need session bridge protocol {SessionBridgeProtocol.CorrectionVersion}; this session's hello said {version}.",
                IdOf(message)),
        _ => null,
    };

    /// <summary>The refusal of a <c>session.status</c> on a connection whose hello said a version without it.</summary>
    internal static SessionError StatusNeedsVersion(int version) =>
        SessionBridgeCodec.Error(
            SessionBridgeProtocol.ErrorCodes.UnknownType,
            $"'{SessionBridgeProtocol.MessageTypes.SessionStatus}' needs session bridge protocol {SessionBridgeProtocol.StatusVersion}; this session's hello said {version}.");

    internal static string? SessionOf(SessionMessage message) => message switch
    {
        SessionStatus m => m.Session,
        SessionHello m => m.Session,
        SessionItemAdd m => m.Session,
        SessionItemUpdate m => m.Session,
        SessionItemRemove m => m.Session,
        SessionAnswer m => m.Session,
        SessionAnswerDelivered m => m.Session,
        SessionAnswerFailed m => m.Session,
        SessionBye m => m.Session,
        _ => null,
    };

    internal static string? IdOf(SessionMessage message) => message switch
    {
        SessionItemAdd m => m.Id,
        SessionItemUpdate m => m.Id,
        SessionItemRemove m => m.Id,
        SessionAnswer m => m.Id,
        SessionAnswerDelivered m => m.Id,
        SessionAnswerFailed m => m.Id,
        SessionError m => m.Id,
        _ => null,
    };

    /// <summary>
    /// The reads of one connection, one at a time (folio-8dv). A read is started with a token that only shutdown or
    /// <see cref="StopAsync"/> cancels, never the session's own end, so the session can stop waiting for its message (switched
    /// off, refused) without abandoning a read that would still be pending when <see cref="InstanceServer"/>'s close starts its
    /// own read: two reads on one pipe split its bytes, and the channel refuses the second.
    /// </summary>
    private sealed class ConnectionReads(IpcChannel channel, CancellationToken shutdown)
    {
        private readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
        private Task<IpcMessage?>? _current;

        /// <summary>The read whose message nobody has taken yet, or a new one.</summary>
        public Task<IpcMessage?> Next() => _current ??= channel.ReceiveAsync(_stop.Token);

        /// <summary>The current read's message was taken; the next <see cref="Next"/> reads again.</summary>
        public void Taken() => _current = null;

        /// <summary>Cancels the read still pending, if any, and waits until it has ended. What it read (after the session
        /// ended) is dropped, as the close drops what a client sends after the conversation ended.</summary>
        public async Task StopAsync()
        {
            Task<IpcMessage?>? pending = _current;
            _current = null;
            try
            {
                if (pending is not null)
                {
                    await _stop.CancelAsync().ConfigureAwait(false);
                    await pending.ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is IpcException or OperationCanceledException)
            {
                // Cancelled, broken pipe or garbage: the connection is ending either way.
            }
            finally
            {
                _stop.Dispose();
            }
        }
    }

    /// <summary>The way back to one connection: messages are queued and written one at a time by a single writer, each
    /// within <see cref="ReplyTimeout"/>; a bridge that does not read in time loses its connection's answers (they fail).
    /// Nothing is accepted after <see cref="Close"/>; disposing writes what is queued, then stops.</summary>
    private sealed class PipePeer : IInboxSessionPeer, IAsyncDisposable
    {
        private const int MaxQueued = 64;

        private readonly IpcChannel _channel;
        private readonly Channel<Outgoing> _queue = Channel.CreateBounded<Outgoing>(new BoundedChannelOptions(MaxQueued) { SingleReader = true });
        private readonly Task _writer;
        private volatile bool _closed;
        private volatile bool _broken;
        private volatile bool _welcomed;

        public PipePeer(IpcChannel channel)
        {
            _channel = channel;
            _writer = Task.Run(WriteLoopAsync);
        }

        /// <summary>The session of this connection's validated hello; set once, before the host sees the peer.</summary>
        public string? Session { get; set; }

        /// <summary>The protocol version of this connection's hello (its welcome says it); set once, before the gate is asked.</summary>
        public int Version { get; set; } = SessionBridgeProtocol.MinVersion;

        public async Task SendAnswerAsync(SessionAnswer answer, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(answer);

            // Answers go out only after the session was welcomed, and only to the session of this connection's hello.
            if (!_welcomed || answer.Session != Session)
            {
                throw new ArgumentException("An answer can only go to the session of its own connection.", nameof(answer));
            }

            // A session that said protocol 1 cannot read the flag (and never had an assumed item to correct).
            if (answer.AsCorrection && Version < SessionBridgeProtocol.CorrectionVersion)
            {
                throw new ArgumentException(
                    $"A correction needs session bridge protocol {SessionBridgeProtocol.CorrectionVersion}; this session said {Version}.", nameof(answer));
            }

            await EnqueueAsync(answer, cancellationToken).ConfigureAwait(false);
        }

        public async Task ReportAsync(SessionError error, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(error);
            await EnqueueAsync(error, cancellationToken).ConfigureAwait(false);
        }

        public async Task SendWelcomeAsync(CancellationToken cancellationToken)
        {
            // EnqueueAsync queues synchronously and then waits for the write. Answers are allowed as soon as the welcome is
            // queued: the single writer keeps queue order, so no answer can reach the bridge before the welcome. Setting the
            // flag only after the write completed raced with the bridge, which can see the welcome (and a host answer) before
            // this continuation runs on a busy thread pool (folio-ltg.1 flaky test).
            Task written = EnqueueAsync(new SessionWelcome(Version), cancellationToken);
            _welcomed = true;
            await written.ConfigureAwait(false);
        }

        /// <summary>Queues an error (or, before the welcome, <c>waiting</c>) without waiting for it to be written (from the read
        /// loop, which must keep reading).</summary>
        public void Post(SessionMessage message) => _ = ObserveAsync(EnqueueAsync(message, CancellationToken.None));

        public void Close()
        {
            _closed = true;
            _queue.Writer.TryComplete();
        }

        public async ValueTask DisposeAsync()
        {
            Close();
            await _writer.ConfigureAwait(false);
        }

        private async Task EnqueueAsync(SessionMessage message, CancellationToken cancellationToken)
        {
            byte[] payload = SessionBridgeCodec.SerializeToUtf8(message);
            var item = new Outgoing(payload, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
            if (_closed || _broken)
            {
                throw new IpcConnectionLostException("The session's connection has ended.");
            }

            if (!_queue.Writer.TryWrite(item))
            {
                throw new IpcConnectionLostException(_closed ? "The session's connection has ended." : "The session is not reading its messages.");
            }

            await item.Done.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        private async Task WriteLoopAsync()
        {
            await foreach (Outgoing item in _queue.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                if (_broken)
                {
                    item.Done.TrySetException(new IpcConnectionLostException("The session's connection has ended."));
                    continue;
                }

                try
                {
                    using var timeout = new CancellationTokenSource(ReplyTimeout);
                    await _channel.SendRawAsync(InboxProtocol.MessageTypes.Inbox, item.Payload, timeout.Token).ConfigureAwait(false);
                    item.Done.TrySetResult();
                }
                catch (Exception ex) when (ex is IpcException or OperationCanceledException)
                {
                    _broken = true;
                    item.Done.TrySetException(new IpcConnectionLostException("The session did not take the message in time, or its connection broke.", ex));
                }
            }
        }

        private static async Task ObserveAsync(Task task)
        {
            try
            {
                await task.ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IpcException or OperationCanceledException)
            {
                // Best effort: the session may already be gone.
            }
        }

        private sealed record Outgoing(byte[] Payload, TaskCompletionSource Done);
    }
}
