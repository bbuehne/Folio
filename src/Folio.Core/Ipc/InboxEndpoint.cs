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

    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(5);

    private readonly System.Collections.Concurrent.ConcurrentDictionary<CancellationTokenSource, byte> _live = new();

    /// <param name="host">The Inbox model.</param>
    /// <param name="gate">The connector's switch (ADR 0844); null accepts every session (tests of the protocol alone).</param>
    public InboxEndpoint(IInboxHost host, InboxGate? gate = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        Host = host;
        Gate = gate;
        if (gate is not null)
        {
            gate.Closed += (_, _) => SwitchOffLiveSessions();
        }
    }

    internal IInboxHost Host { get; }

    internal InboxGate? Gate { get; }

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
        // Every write goes through the peer's queue, so this loop keeps reading while a write waits for the bridge to read:
        // the pipe has no buffer (CurrentUserPipe), and a write completes only when the other side reads it.
        PipePeer peer = new(channel);
        await using (peer.ConfigureAwait(false))
        {
            SessionParseResult parsed = Parse(first);
            if (parsed.Message is not SessionHello hello)
            {
                peer.Post(parsed.Error ?? SessionBridgeCodec.Error(SessionBridgeProtocol.ErrorCodes.HelloFirst, "The first message must be 'hello'."));
                return;
            }

            if (hello.Protocol is { } version && version != SessionBridgeProtocol.Version)
            {
                peer.Post(SessionBridgeCodec.Error(
                    SessionBridgeProtocol.ErrorCodes.UnsupportedProtocol,
                    $"This Folio speaks session bridge protocol {SessionBridgeProtocol.Version}, not {version}."));
                return;
            }

            peer.Session = hello.Session;

            // Registered before the gate is read: a switch-off between the check and the session's start still reaches it.
            using var off = new CancellationTokenSource();
            _live.TryAdd(off, 0);
            try
            {
                if (Gate is { } gate && !await gate.IsOpenAsync(shutdown).ConfigureAwait(false))
                {
                    peer.Post(SessionBridgeCodec.Error(SessionBridgeProtocol.ErrorCodes.ConnectorOff, ConnectorOffMessage));
                    return;
                }

                await RunAttachedAsync(channel, peer, hello, off, shutdown).ConfigureAwait(false);
            }
            finally
            {
                _live.TryRemove(off, out _);
            }
        }
    }

    private async Task RunAttachedAsync(IpcChannel channel, PipePeer peer, SessionHello hello, CancellationTokenSource off, CancellationToken shutdown)
    {
        InboxAttachResult attach = await Host.AttachAsync(hello, peer, shutdown).ConfigureAwait(false);
        if (attach.Sink is not { } sink)
        {
            peer.Post(attach.Refusal!);
            return;
        }

        using var session = CancellationTokenSource.CreateLinkedTokenSource(shutdown, off.Token);
        InboxSessionEnd end = InboxSessionEnd.ConnectionLost;
        try
        {
            await peer.SendWelcomeAsync(session.Token).ConfigureAwait(false);
            end = await RunSessionAsync(channel, peer, hello.Session, sink, session.Token).ConfigureAwait(false);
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
            // No answer can go out once the host hears the end.
            peer.Close();
            sink.End(end);
        }
    }

    private static async Task<InboxSessionEnd> RunSessionAsync(
        IpcChannel channel, PipePeer peer, string session, IInboxSessionSink sink, CancellationToken shutdown)
    {
        while (true)
        {
            IpcMessage? message;
            try
            {
                message = await channel.ReceiveAsync(shutdown).ConfigureAwait(false);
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

            sink.Receive(received);
        }
    }

    private static SessionParseResult Parse(IpcMessage message) =>
        message.Payload is { } payload
            ? SessionBridgeCodec.Parse(Encoding.UTF8.GetBytes(payload.GetRawText()), SessionBridgeDirection.ToFolio)
            : new SessionParseResult(null, SessionBridgeCodec.Error(SessionBridgeProtocol.ErrorCodes.Malformed, "The inbox message has no payload."));

    internal static string? SessionOf(SessionMessage message) => message switch
    {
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

        public async Task SendAnswerAsync(SessionAnswer answer, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(answer);

            // Answers go out only after the session was welcomed, and only to the session of this connection's hello.
            if (!_welcomed || answer.Session != Session)
            {
                throw new ArgumentException("An answer can only go to the session of its own connection.", nameof(answer));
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
            Task written = EnqueueAsync(new SessionWelcome(SessionBridgeProtocol.Version), cancellationToken);
            _welcomed = true;
            await written.ConfigureAwait(false);
        }

        /// <summary>Queues an error without waiting for it to be written (from the read loop, which must keep reading).</summary>
        public void Post(SessionError error) => _ = ObserveAsync(EnqueueAsync(error, CancellationToken.None));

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
