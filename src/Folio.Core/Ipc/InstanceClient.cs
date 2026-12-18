using System.IO.Pipes;
using Folio.Core.CommandLine;

namespace Folio.Core.Ipc;

/// <summary>The primary's acknowledgement of an open request.</summary>
public sealed record OpenAcknowledgement(string RequestId);

/// <summary>
/// A second launch's connection to the primary (ARCHITECTURE 9, ADR 0041): connect, negotiate the
/// protocol version, send one open request, optionally wait for completion.
/// </summary>
public sealed class InstanceClient : IAsyncDisposable
{
    private readonly NamedPipeClientStream _pipe;
    private readonly IpcChannel _channel;
    private OpenAcknowledgement? _acknowledged;
    private bool _waitRequested;
    private bool _requestSent;

    private InstanceClient(NamedPipeClientStream pipe, IpcChannel channel, int version, int serverProcessId, IReadOnlyList<string> capabilities)
    {
        _pipe = pipe;
        _channel = channel;
        ProtocolVersion = version;
        ServerProcessId = serverProcessId;
        ServerCapabilities = capabilities;
    }

    /// <summary>The negotiated protocol version.</summary>
    public int ProtocolVersion { get; }

    /// <summary>The primary's process id, e.g. for <c>AllowSetForegroundWindow</c> in the shell.</summary>
    public int ServerProcessId { get; }

    /// <summary>Request types the primary accepts on this connection.</summary>
    public IReadOnlyList<string> ServerCapabilities { get; }

    /// <summary>
    /// Connects to the primary's pipe, checks that it belongs to the current user alone (<see cref="CurrentUserPipe"/>),
    /// and performs the hello/welcome handshake.
    /// </summary>
    /// <param name="connectTimeout">How long to wait for the pipe to exist and accept the connection.</param>
    /// <param name="responseTimeout">How long to wait for <c>welcome</c>.</param>
    /// <exception cref="TimeoutException">No server accepted the connection in time.</exception>
    /// <exception cref="IpcRemoteErrorException">The server refused (e.g. <c>unsupportedVersion</c>).</exception>
    /// <exception cref="IpcConnectionLostException">The server closed the connection during the handshake.</exception>
    /// <exception cref="IpcProtocolException">The server's reply was malformed.</exception>
    /// <exception cref="UnauthorizedAccessException">A pipe of that name is not owned by the current user, or lets
    /// others in.</exception>
    public static async Task<InstanceClient> ConnectAsync(
        string pipeName,
        TimeSpan connectTimeout,
        TimeSpan responseTimeout,
        CancellationToken cancellationToken,
        int maxMessageBytes = IpcProtocol.MaxMessageBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);

        NamedPipeClientStream pipe = CurrentUserPipe.CreateClient(pipeName);
        try
        {
            // Checks the server's owner and DACL against the token's user SID before anything is sent (folio-72m.33).
            await CurrentUserPipe.ConnectAsync(pipe, connectTimeout, cancellationToken).ConfigureAwait(false);

            var channel = new IpcChannel(pipe, maxMessageBytes);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(responseTimeout);

            await SendWithTimeoutAsync(timeout.Token, cancellationToken, "hello", ct => channel.SendAsync(
                IpcProtocol.MessageTypes.Hello,
                new HelloPayload
                {
                    MinVersion = IpcProtocol.MinVersion,
                    MaxVersion = IpcProtocol.MaxVersion,
                    ClientProcessId = Environment.ProcessId,
                },
                IpcJsonContext.Default.HelloPayload,
                ct)).ConfigureAwait(false);

            IpcMessage reply = await ReceiveRequiredAsync(channel, timeout.Token, cancellationToken, "welcome").ConfigureAwait(false);
            ThrowIfError(reply);
            if (reply.Type != IpcProtocol.MessageTypes.Welcome)
            {
                throw new IpcProtocolException(
                    IpcProtocol.ErrorCodes.ProtocolViolation, $"Expected 'welcome', got '{reply.Type}'.");
            }

            WelcomePayload welcome = IpcChannel.ParsePayload(reply, IpcJsonContext.Default.WelcomePayload);
            if (welcome.Version is < IpcProtocol.MinVersion or > IpcProtocol.MaxVersion)
            {
                throw new IpcProtocolException(
                    IpcProtocol.ErrorCodes.UnsupportedVersion, $"The primary chose protocol {welcome.Version}, which this build does not speak.");
            }

            channel.Version = welcome.Version;
            return new InstanceClient(pipe, channel, welcome.Version, welcome.ServerProcessId, welcome.Capabilities);
        }
        catch
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Sends the open request and waits for the acknowledgement.</summary>
    /// <exception cref="IpcRemoteErrorException">The primary rejected the request.</exception>
    /// <exception cref="IpcConnectionLostException">The connection closed before the acknowledgement.</exception>
    /// <exception cref="TimeoutException">No acknowledgement within <paramref name="ackTimeout"/>.</exception>
    /// <exception cref="IpcProtocolException">The reply was malformed.</exception>
    public async Task<OpenAcknowledgement> SendOpenAsync(LaunchOptions options, TimeSpan ackTimeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (_acknowledged is not null || _requestSent)
        {
            throw new InvalidOperationException("A connection carries one open request.");
        }

        _requestSent = true;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ackTimeout);

        await SendWithTimeoutAsync(timeout.Token, cancellationToken, "open", ct => _channel.SendAsync(
            IpcProtocol.MessageTypes.Open,
            new OpenPayload
            {
                WorkingDirectory = options.WorkingDirectory,
                Targets = [.. options.Targets.Select(t => new OpenTargetPayload { Path = t.Path, Line = t.Line })],
                NewWindow = options.NewWindow,
                Wait = options.Wait,
            },
            IpcJsonContext.Default.OpenPayload,
            ct)).ConfigureAwait(false);

        IpcMessage reply = await ReceiveRequiredAsync(_channel, timeout.Token, cancellationToken, "opened").ConfigureAwait(false);
        ThrowIfError(reply);
        if (reply.Type != IpcProtocol.MessageTypes.Opened)
        {
            throw new IpcProtocolException(IpcProtocol.ErrorCodes.ProtocolViolation, $"Expected 'opened', got '{reply.Type}'.");
        }

        OpenedPayload opened = IpcChannel.ParsePayload(reply, IpcJsonContext.Default.OpenedPayload);
        _waitRequested = options.Wait;
        _acknowledged = new OpenAcknowledgement(opened.RequestId);
        return _acknowledged;
    }

    /// <summary>
    /// After a <c>--wait</c> request was acknowledged: completes when the primary reports completion.
    /// There is no timeout (the user decides when to close the documents), but it never hangs on a
    /// dead primary: a crashed or exited primary breaks the pipe and this throws.
    /// </summary>
    /// <exception cref="IpcConnectionLostException">The primary exited or the pipe broke.</exception>
    /// <exception cref="IpcRemoteErrorException">The primary reported an error (e.g. <c>shuttingDown</c>).</exception>
    /// <exception cref="IpcProtocolException">The primary sent something unexpected.</exception>
    public async Task WaitForCompletionAsync(CancellationToken cancellationToken)
    {
        if (_acknowledged is null || !_waitRequested)
        {
            throw new InvalidOperationException("Only an acknowledged --wait request can be waited for.");
        }

        IpcMessage? message = await _channel.ReceiveAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new IpcConnectionLostException("The Folio instance closed the connection before the documents were closed.");
        ThrowIfError(message);
        if (message.Type != IpcProtocol.MessageTypes.Completed)
        {
            throw new IpcProtocolException(IpcProtocol.ErrorCodes.ProtocolViolation, $"Expected 'completed', got '{message.Type}'.");
        }

        CompletedPayload completed = IpcChannel.ParsePayload(message, IpcJsonContext.Default.CompletedPayload);
        if (completed.RequestId != _acknowledged.RequestId)
        {
            throw new IpcProtocolException(IpcProtocol.ErrorCodes.ProtocolViolation, "The completion is for a different request.");
        }
    }

    /// <summary>
    /// Sends <paramref name="options"/> and, with <c>--wait</c>, waits for completion. Returns the
    /// process exit code (<see cref="ExitCodes"/>): 0 on success; 3 if the connection was lost, timed
    /// out or the primary was shutting down before the acknowledgement; 4 if the primary rejected the request or broke the protocol;
    /// 5 if the primary went away or shut down during a wait. <paramref name="cancellationToken"/>
    /// cancellation propagates as <see cref="OperationCanceledException"/>.
    /// </summary>
    public async Task<int> ForwardAsync(LaunchOptions options, TimeSpan ackTimeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        try
        {
            await SendOpenAsync(options, ackTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IpcConnectionLostException or TimeoutException
            || ex is IpcRemoteErrorException { Code: IpcProtocol.ErrorCodes.ShuttingDown })
        {
            // The primary vanished or is going away before it accepted the request: nothing opened.
            return ExitCodes.InstanceUnavailable;
        }
        catch (Exception ex) when (ex is IpcRemoteErrorException or IpcProtocolException)
        {
            return ExitCodes.RequestRejected;
        }

        if (!options.Wait)
        {
            return ExitCodes.Success;
        }

        return await WaitForCompletionExitCodeAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The wait phase of <see cref="ForwardAsync"/> on its own, for an acknowledged <c>--wait</c>
    /// request: 0 when the primary reports completion, 5 (<see cref="ExitCodes.WaitAborted"/>) when
    /// the primary went away, shut down or broke the protocol during the wait.
    /// </summary>
    public async Task<int> WaitForCompletionExitCodeAsync(CancellationToken cancellationToken)
    {
        try
        {
            await WaitForCompletionAsync(cancellationToken).ConfigureAwait(false);
            return ExitCodes.Success;
        }
        catch (IpcException)
        {
            return ExitCodes.WaitAborted;
        }
    }

    public ValueTask DisposeAsync() => _pipe.DisposeAsync();

    /// <summary>Hands the negotiated channel to a long conversation (the inbox capability, ADR 0840) instead of one request.
    /// The connection then carries no <c>open</c> or other request.</summary>
    internal IpcChannel BeginConversation()
    {
        if (_acknowledged is not null || _requestSent)
        {
            throw new InvalidOperationException("A connection carries one request.");
        }

        _requestSent = true;
        return _channel;
    }

    /// <summary>Sends one request (an automation command) and returns the reply; an <c>error</c> reply throws
    /// <see cref="IpcRemoteErrorException"/>, a reply of another type than <paramref name="expectedType"/> throws
    /// <see cref="IpcProtocolException"/>, no reply within <paramref name="timeout"/> throws <see cref="TimeoutException"/>.</summary>
    internal async Task<IpcMessage> RequestAsync<T>(
        string type, T payload, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo, string expectedType, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (_acknowledged is not null || _requestSent)
        {
            throw new InvalidOperationException("A connection carries one request.");
        }

        _requestSent = true;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(timeout);
        await SendWithTimeoutAsync(linked.Token, cancellationToken, type, ct => _channel.SendAsync(type, payload, typeInfo, ct)).ConfigureAwait(false);
        IpcMessage reply = await ReceiveRequiredAsync(_channel, linked.Token, cancellationToken, expectedType).ConfigureAwait(false);
        ThrowIfError(reply);
        if (reply.Type != expectedType)
        {
            throw new IpcProtocolException(IpcProtocol.ErrorCodes.ProtocolViolation, $"Expected '{expectedType}', got '{reply.Type}'.");
        }

        return reply;
    }

    // Receives one message; end of stream becomes IpcConnectionLostException and the local timeout
    // (as opposed to the caller's cancellation) becomes TimeoutException.
    private static async Task<IpcMessage> ReceiveRequiredAsync(
        IpcChannel channel, CancellationToken timeoutToken, CancellationToken callerToken, string expected)
    {
        try
        {
            return await channel.ReceiveAsync(timeoutToken).ConfigureAwait(false)
                ?? throw new IpcConnectionLostException($"The Folio instance closed the connection before sending '{expected}'.");
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
        {
            throw new TimeoutException($"The Folio instance did not send '{expected}' in time.");
        }
    }

    private static async Task SendWithTimeoutAsync(
        CancellationToken timeoutToken, CancellationToken callerToken, string what, Func<CancellationToken, Task> send)
    {
        try
        {
            await send(timeoutToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
        {
            throw new TimeoutException($"Sending '{what}' to the Folio instance timed out.");
        }
    }

    private static void ThrowIfError(IpcMessage message)
    {
        if (message.Type == IpcProtocol.MessageTypes.Error)
        {
            ErrorPayload error = IpcChannel.ParsePayload(message, IpcJsonContext.Default.ErrorPayload);
            throw new IpcRemoteErrorException(error.Code, error.Message);
        }
    }
}
