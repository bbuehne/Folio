using System.Text;
using Folio.Core.SessionBridge;

namespace Folio.Core.Ipc;

/// <summary>The running Folio does not accept session connections (it predates the <c>inbox</c> capability, ADR 0840, or
/// was started without it).</summary>
public sealed class InboxUnavailableException : IpcException
{
    public InboxUnavailableException()
        : base("The running Folio does not accept Claude sessions (no 'inbox' capability).")
    {
    }

    public InboxUnavailableException(string message)
        : base(message)
    {
    }

    public InboxUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Folio answered a session's <c>hello</c> with an <c>error</c> (<see cref="Error"/>).</summary>
public sealed class SessionRefusedException : IpcException
{
    public SessionRefusedException()
        : this(SessionBridgeCodec.Error(SessionBridgeProtocol.ErrorCodes.Invalid, "Folio refused the session."))
    {
    }

    public SessionRefusedException(string message)
        : this(SessionBridgeCodec.Error(SessionBridgeProtocol.ErrorCodes.Invalid, message))
    {
    }

    public SessionRefusedException(string message, Exception innerException)
        : base(message, innerException)
    {
        Error = SessionBridgeCodec.Error(SessionBridgeProtocol.ErrorCodes.Invalid, message);
    }

    public SessionRefusedException(SessionError error)
        : base($"{error?.Code}: {error?.Message}")
    {
        Error = error ?? throw new ArgumentNullException(nameof(error));
    }

    /// <summary>Folio's error message.</summary>
    public SessionError Error { get; }
}

/// <summary>
/// One session's connection to Folio's <c>inbox</c> capability (ADR 0840), the pipe end of <c>folio bridge</c>: the pipe's
/// hello/welcome, then the session's <c>hello</c> and Folio's <c>welcome</c>, then session messages both ways until either side
/// closes. One send and one receive may run at the same time.
/// </summary>
public sealed class InboxClient : IInboxConnection
{
    private readonly InstanceClient _client;
    private readonly IpcChannel _channel;
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    private InboxClient(InstanceClient client, IpcChannel channel, SessionWelcome welcome)
    {
        _client = client;
        _channel = channel;
        Welcome = welcome;
    }

    /// <inheritdoc/>
    public SessionWelcome Welcome { get; }

    /// <summary>Connects to the primary on <paramref name="pipeName"/> and introduces the session.</summary>
    /// <exception cref="InboxUnavailableException">The primary has no <c>inbox</c> capability.</exception>
    /// <exception cref="SessionRefusedException">Folio answered the hello with an error.</exception>
    /// <exception cref="TimeoutException">No connection or no welcome in time.</exception>
    /// <exception cref="IpcException">The connection broke or the reply was malformed.</exception>
    /// <exception cref="UnauthorizedAccessException">The pipe is not the current user's alone (it is never used).</exception>
    public static Task<InboxClient> ConnectAsync(
        string pipeName, SessionHello hello, TimeSpan connectTimeout, TimeSpan responseTimeout, CancellationToken cancellationToken) =>
        ConnectAsync(pipeName, hello, connectTimeout, responseTimeout, onWaiting: null, cancellationToken);

    /// <summary>How long a hello may wait for its welcome after Folio said <c>waiting</c> (the person's answer, at most
    /// <see cref="SessionBridgeProtocol.PermissionAnswerTimeout"/>, plus a margin).</summary>
    public static readonly TimeSpan WaitingTimeout = SessionBridgeProtocol.PermissionAnswerTimeout + TimeSpan.FromMinutes(1);

    /// <summary>
    /// Like <see cref="ConnectAsync(string, SessionHello, TimeSpan, TimeSpan, CancellationToken)"/>; when Folio holds the hello
    /// (<c>waiting</c>, protocol 2: it asks the person), <paramref name="onWaiting"/> hears it and the time allowed for the welcome
    /// becomes <see cref="WaitingTimeout"/>. Folio sends <c>waiting</c> only to a hello of protocol 2 or later.
    /// </summary>
    public static async Task<InboxClient> ConnectAsync(
        string pipeName,
        SessionHello hello,
        TimeSpan connectTimeout,
        TimeSpan responseTimeout,
        Func<SessionWaiting, CancellationToken, Task>? onWaiting,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hello);
        byte[] helloJson = SessionBridgeCodec.SerializeToUtf8(hello);
        InstanceClient client = await InstanceClient.ConnectAsync(pipeName, connectTimeout, responseTimeout, cancellationToken).ConfigureAwait(false);
        try
        {
            if (!client.ServerCapabilities.Contains(InboxProtocol.Capability))
            {
                throw new InboxUnavailableException();
            }

            IpcChannel channel = client.BeginConversation();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(responseTimeout);
            SessionMessage reply;
            try
            {
                await channel.SendRawAsync(InboxProtocol.MessageTypes.Inbox, helloJson, timeout.Token).ConfigureAwait(false);
                while (true)
                {
                    reply = await ReceiveMessageAsync(channel, timeout.Token).ConfigureAwait(false)
                        ?? throw new IpcConnectionLostException("Folio closed the connection before welcoming the session.");
                    if (reply is not SessionWaiting waiting)
                    {
                        break;
                    }

                    // Folio asks the person; the welcome (or a refusal) comes when they answer or the time limit passes.
                    timeout.CancelAfter(WaitingTimeout);
                    if (onWaiting is not null)
                    {
                        await onWaiting(waiting, timeout.Token).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException("Folio did not welcome the session in time.");
            }

            return reply switch
            {
                SessionWelcome welcome => new InboxClient(client, channel, welcome),
                SessionError error => throw new SessionRefusedException(error),
                _ => throw new IpcProtocolException(IpcProtocol.ErrorCodes.ProtocolViolation, $"Expected 'welcome', got '{reply.Type}'."),
            };
        }
        catch
        {
            await client.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task SendAsync(SessionMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        byte[] json = SessionBridgeCodec.SerializeToUtf8(message);
        if (SessionBridgeCodec.DirectionOf(message.Type) != SessionBridgeDirection.ToFolio)
        {
            throw new ArgumentException($"A session does not send '{message.Type}'.", nameof(message));
        }

        await _sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _channel.SendRawAsync(InboxProtocol.MessageTypes.Inbox, json, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    /// <inheritdoc/>
    public Task<SessionMessage?> ReceiveAsync(CancellationToken cancellationToken) => ReceiveMessageAsync(_channel, cancellationToken);

    public ValueTask DisposeAsync() => _client.DisposeAsync();

    // A session message from Folio, null when Folio closed the connection. An invalid message from Folio becomes an error
    // message (shown to the session as such); a pipe-level error (e.g. shuttingDown) ends the conversation.
    private static async Task<SessionMessage?> ReceiveMessageAsync(IpcChannel channel, CancellationToken cancellationToken)
    {
        IpcMessage? message = await channel.ReceiveAsync(cancellationToken).ConfigureAwait(false);
        if (message is null)
        {
            return null;
        }

        if (message.Type == IpcProtocol.MessageTypes.Error)
        {
            ErrorPayload error = IpcChannel.ParsePayload(message, IpcJsonContext.Default.ErrorPayload);
            throw new IpcRemoteErrorException(error.Code, error.Message);
        }

        if (message.Type != InboxProtocol.MessageTypes.Inbox || message.Payload is not { } payload)
        {
            throw new IpcProtocolException(IpcProtocol.ErrorCodes.ProtocolViolation, $"Expected an 'inbox' message, got '{message.Type}'.");
        }

        SessionParseResult parsed = SessionBridgeCodec.Parse(Encoding.UTF8.GetBytes(payload.GetRawText()), SessionBridgeDirection.ToSession);
        return parsed.Message ?? parsed.Error;
    }
}
