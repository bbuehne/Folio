using System.Collections.Concurrent;
using System.IO.Pipes;
using Folio.Core.CommandLine;
using Folio.Core.OpenRequests;

namespace Folio.Core.Ipc;

/// <summary>Tuning for <see cref="InstanceServer"/>. Defaults suit the real app; tests shorten them.</summary>
public sealed class InstanceServerOptions
{
    /// <summary>How long a connected client may take to send <c>hello</c> and its request. A client
    /// that stalls is sent <c>error timeout</c> and disconnected, so it cannot pin a pipe instance.</summary>
    public TimeSpan HandshakeTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Largest accepted message body.</summary>
    public int MaxMessageBytes { get; init; } = IpcProtocol.MaxMessageBytes;

    /// <summary>Diagnostics hook for per-connection failures (malformed input, broken pipes, handler
    /// exceptions). Called on a threadpool thread; must not throw. The server keeps running.</summary>
    public Action<Exception>? ConnectionError { get; init; }

    /// <summary>When set, the server also accepts the automation commands (<see cref="AutomationProtocol"/>) and
    /// announces <see cref="AutomationProtocol.Capability"/>. Null (the default): they get <c>error unknownType</c>.</summary>
    public AutomationEndpoint? Automation { get; init; }

    /// <summary>When set, the server also accepts the display commands (<see cref="DisplayProtocol"/>, used by <c>folio mcp</c>,
    /// ADR 0711) and announces <see cref="DisplayProtocol.Capability"/>. Null (the default): they get <c>error unknownType</c>.</summary>
    public DisplayEndpoint? Display { get; init; }

    /// <summary>When set, the server also accepts session connections (<see cref="InboxProtocol"/>, used by <c>folio bridge</c>,
    /// ADR 0840) and announces <see cref="InboxProtocol.Capability"/>. Null (the default): they get <c>error unknownType</c>.</summary>
    public InboxEndpoint? Inbox { get; init; }

    /// <summary>When set, the server also takes connectors' requests to open a project file (ADR 0881) and announces
    /// <see cref="OpenRequestProtocol.Capability"/>. Null (the default): they get <c>error unknownType</c>.</summary>
    public OpenRequestEndpoint? OpenRequests { get; init; }

    /// <summary>For tests: creates a pipe instance (name, first instance). Null: <see cref="CurrentUserPipe.CreateServer"/>.</summary>
    internal Func<string, bool, NamedPipeServerStream>? CreatePipe { get; init; }
}

/// <summary>
/// The primary's pipe server (ARCHITECTURE 9, ADR 0041). Always keeps one listening pipe instance,
/// creating the next one before handing a connected instance to its handler, so the pipe name never
/// disappears while the server runs. Every connection runs independently: sequential and concurrent
/// clients are served, and malformed input only ends that one connection.
/// </summary>
public sealed class InstanceServer : IAsyncDisposable
{
    private readonly string _pipeName;
    private readonly OpenRequestHandler _handler;
    private readonly InstanceServerOptions _options;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly ConcurrentDictionary<int, Task> _connections = new();
    private readonly Task _acceptLoop;
    private int _nextConnectionId;
    private int _disposed;

    private InstanceServer(string pipeName, OpenRequestHandler handler, InstanceServerOptions options, NamedPipeServerStream first)
    {
        _pipeName = pipeName;
        _handler = handler;
        _options = options;
        _acceptLoop = Task.Run(() => AcceptLoopAsync(first));
    }

    /// <summary>Completes when the accept loop ends, after <see cref="DisposeAsync"/>. A pipe instance that cannot be created
    /// does not end it: the server tries again (folio-927.10).</summary>
    public Task Completion => _acceptLoop;

    /// <summary>
    /// Creates the first pipe instance with <c>FirstPipeInstance | Asynchronous</c>, owned by and open only to the
    /// current user (<see cref="CurrentUserPipe"/>), and starts accepting. Throws if any instance of the pipe already exists.
    /// </summary>
    /// <exception cref="IOException">or <see cref="UnauthorizedAccessException"/>: the pipe name is taken.</exception>
    /// <exception cref="PipeIntegrityException">Elevated, but the pipe could not get its High integrity label (folio-sp0).</exception>
    public static InstanceServer Start(string pipeName, OpenRequestHandler handler, InstanceServerOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);
        ArgumentNullException.ThrowIfNull(handler);
        options ??= new InstanceServerOptions();
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.HandshakeTimeout, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxMessageBytes);

        NamedPipeServerStream first = CreatePipe(options, pipeName, firstInstance: true);
        return new InstanceServer(pipeName, handler, options, first);
    }

    /// <summary>Stops accepting, tells waiting clients <c>error shuttingDown</c>, and waits for every
    /// connection handler to finish. The pipe name is free when this returns.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _shutdown.CancelAsync().ConfigureAwait(false);
        try
        {
            await _acceptLoop.ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Already surfaced through Completion; shutting down regardless.
        }

        await Task.WhenAll(_connections.Values).ConfigureAwait(false);
        _shutdown.Dispose();
    }

    // Owner and only allowed user: the token's user SID, not PipeOptions.CurrentUserOnly's default owner (folio-72m.33).
    private static NamedPipeServerStream CreatePipe(InstanceServerOptions options, string pipeName, bool firstInstance) =>
        options.CreatePipe?.Invoke(pipeName, firstInstance) ?? CurrentUserPipe.CreateServer(pipeName, firstInstance);

    private async Task AcceptLoopAsync(NamedPipeServerStream first)
    {
        CancellationToken shutdown = _shutdown.Token;
        NamedPipeServerStream? listening = first;
        int lostClients = 0; // in a row
        try
        {
            while (true)
            {
                listening ??= await CreateNextAsync(shutdown).ConfigureAwait(false);
                try
                {
                    await listening.WaitForConnectionAsync(shutdown).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException)
                {
                    // A client connected and vanished before the connection completed (on macOS also: the system could not
                    // accept it, e.g. short of handles). Replace the
                    // instance (the new one exists before the old one is disposed, so the name stays).
                    _options.ConnectionError?.Invoke(ex);
                    NamedPipeServerStream broken = listening;
                    listening = TryCreateNext(failures: 0);
                    await broken.DisposeAsync().ConfigureAwait(false);
                    if (++lostClients > 1)
                    {
                        // Not a passing event: do not spin. A client can already connect to the new instance meanwhile.
                        await Task.Delay(RetryPause(lostClients), shutdown).ConfigureAwait(false);
                    }

                    continue;
                }

                lostClients = 0;
                NamedPipeServerStream connected = listening;
                listening = TryCreateNext(failures: 0);
                int id = Interlocked.Increment(ref _nextConnectionId);
                _connections[id] = RunConnectionAsync(id, connected); // served also when no further instance could be created
            }
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
        {
            // Disposed.
        }
        finally
        {
            if (listening is not null)
            {
                await listening.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Creates the listening instance after an attempt failed: tries until it works or the server is disposed. Without this one
    /// failure (short of memory or handles) would leave a running Folio that no launch can reach (folio-927.10).
    /// </summary>
    private async Task<NamedPipeServerStream> CreateNextAsync(CancellationToken shutdown)
    {
        for (int failures = 1; ; failures++)
        {
            await Task.Delay(RetryPause(failures), shutdown).ConfigureAwait(false);
            if (TryCreateNext(failures) is { } created)
            {
                return created;
            }
        }
    }

    /// <summary>The next listening instance, or null (reported: the first failure, then ever more rarely).</summary>
    private NamedPipeServerStream? TryCreateNext(int failures)
    {
        try
        {
            // While an instance of ours exists the name is ours. With none left another program could have taken it: then only a
            // first instance will do, which fails as long as any other exists.
            bool nameIsFree = failures > 0 && _connections.IsEmpty;
            return CreatePipe(_options, _pipeName, firstInstance: nameIsFree);
        }
        catch (Exception ex)
        {
            if (System.Numerics.BitOperations.IsPow2(failures + 1))
            {
                // Type and code only: this goes to the log, and an exception's text can carry a path.
                _options.ConnectionError?.Invoke(new IpcException(
                    $"The next instance of Folio's pipe could not be created ({ex.GetType().Name}, 0x{ex.HResult:X8}; failures in a row: {failures + 1}). Trying again."));
            }

            return null;
        }
    }

    /// <summary>The pause before attempt <paramref name="failures"/> + 1: 50 ms, doubling, at most 2 s. A launch looks for the
    /// primary for 10 s (<see cref="SingleInstanceOptions.StartupTimeout"/>), so it sees several attempts.</summary>
    internal static TimeSpan RetryPause(int failures) =>
        TimeSpan.FromMilliseconds(Math.Min(2000, 50 * Math.Pow(2, Math.Clamp(failures, 1, 20) - 1)));

    private async Task RunConnectionAsync(int id, NamedPipeServerStream pipe)
    {
        await Task.Yield();
        try
        {
            await using (pipe.ConfigureAwait(false))
            {
                await new Connection(this, pipe).RunAsync().ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            // Never let one connection take the server down; report it and move on.
            _options.ConnectionError?.Invoke(ex);
        }
        finally
        {
            _connections.TryRemove(id, out _);
        }
    }

    private sealed class Connection
    {
        private static readonly TimeSpan LingerTimeout = TimeSpan.FromSeconds(2);

        private readonly InstanceServer _server;
        private readonly NamedPipeServerStream _pipe;
        private readonly IpcChannel _channel;
        private readonly CancellationToken _shutdown;

        public Connection(InstanceServer server, NamedPipeServerStream pipe)
        {
            _server = server;
            _pipe = pipe;
            _channel = new IpcChannel(pipe, server._options.MaxMessageBytes);
            _shutdown = server._shutdown.Token;
        }

        public async Task RunAsync()
        {
            using var handshake = CancellationTokenSource.CreateLinkedTokenSource(_shutdown);
            handshake.CancelAfter(_server._options.HandshakeTimeout);

            try
            {
                (int clientPid, IpcMessage? request) = await ReceiveRequestAsync(handshake.Token).ConfigureAwait(false);
                if (request is null)
                {
                    return;
                }

                if (request.Type == IpcProtocol.MessageTypes.Open)
                {
                    await HandleOpenAsync(clientPid, IpcChannel.ParsePayload(request, IpcJsonContext.Default.OpenPayload)).ConfigureAwait(false);
                }
                else if (DisplayProtocol.MessageTypes.IsRequest(request.Type))
                {
                    // ReceiveRequestAsync only lets display requests through when the display endpoint is set.
                    await _server._options.Display!.HandleAsync(_channel, request, _shutdown).ConfigureAwait(false);
                }
                else if (InboxProtocol.MessageTypes.IsRequest(request.Type))
                {
                    // ReceiveRequestAsync only lets inbox messages through when the inbox endpoint is set. The connection
                    // then lives as long as the session (ADR 0840); the handshake timeout no longer applies.
                    await _server._options.Inbox!.HandleAsync(_channel, request, _shutdown).ConfigureAwait(false);
                }
                else if (request.Type == OpenRequestProtocol.AskOpen)
                {
                    // ReceiveRequestAsync only lets these through when the endpoint is set.
                    await _server._options.OpenRequests!.HandleAsync(_channel, request).ConfigureAwait(false);
                }
                else
                {
                    // ReceiveRequestAsync only lets automation requests through when automation is enabled.
                    await _server._options.Automation!.HandleAsync(_channel, request, _shutdown).ConfigureAwait(false);
                }
            }
            catch (IpcProtocolException ex)
            {
                await TrySendErrorAsync(ex.Code, ex.Message).ConfigureAwait(false);
                throw;
            }
            catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
            {
                await TrySendErrorAsync(IpcProtocol.ErrorCodes.ShuttingDown, "Folio is shutting down.").ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (handshake.IsCancellationRequested)
            {
                await TrySendErrorAsync(IpcProtocol.ErrorCodes.Timeout, "The request did not arrive in time.").ConfigureAwait(false);
                throw new TimeoutException("A client connected but did not send its request in time.");
            }
            finally
            {
                await LingerAsync().ConfigureAwait(false);
            }
        }

        // Closing the server end right after the last write could cost the client that message, so
        // wait (briefly) for the client to hang up first. The client closes as soon as it has read
        // the final message; a misbehaving client only delays its own connection by LingerTimeout.
        private async Task LingerAsync()
        {
            using var timeout = new CancellationTokenSource(LingerTimeout);
            try
            {
                while (await _channel.ReceiveAsync(timeout.Token).ConfigureAwait(false) is not null)
                {
                    // Discard anything a client sends after the conversation ended.
                }
            }
            catch (Exception ex) when (ex is IpcException or OperationCanceledException)
            {
                // Broken pipe, garbage or timeout: the connection ends either way.
            }
        }

        // Returns (pid, null) when the client hung up cleanly, or after an error reply was sent. Otherwise the request:
        // an 'open', or (only when automation is enabled) an automation request.
        private async Task<(int ClientPid, IpcMessage? Request)> ReceiveRequestAsync(CancellationToken cancellationToken)
        {
            IpcMessage? message = await _channel.ReceiveAsync(cancellationToken).ConfigureAwait(false);
            if (message is null)
            {
                return (0, null);
            }

            // The DACL lets in the user SID only; this also requires the same elevation (folio-72m.33). Checked after the
            // first read (Windows captures the client's identity with its data) and before anything is sent back.
            if (!CurrentUserPipe.IsClientSameUserAndElevation(_pipe))
            {
                throw new UnauthorizedAccessException("A client of another user or elevation level connected; it was disconnected.");
            }

            if (message.Type != IpcProtocol.MessageTypes.Hello)
            {
                throw new IpcProtocolException(
                    IpcProtocol.ErrorCodes.ProtocolViolation, $"Expected 'hello' first, got '{message.Type}'.");
            }

            HelloPayload hello = IpcChannel.ParsePayload(message, IpcJsonContext.Default.HelloPayload);
            int version = Math.Min(hello.MaxVersion, IpcProtocol.MaxVersion);
            if (hello.MinVersion > hello.MaxVersion || version < Math.Max(hello.MinVersion, IpcProtocol.MinVersion))
            {
                await _channel.SendErrorAsync(
                    IpcProtocol.ErrorCodes.UnsupportedVersion,
                    $"The client speaks protocol {hello.MinVersion}..{hello.MaxVersion}; this Folio speaks {IpcProtocol.MinVersion}..{IpcProtocol.MaxVersion}.",
                    cancellationToken,
                    IpcProtocol.MinVersion,
                    IpcProtocol.MaxVersion).ConfigureAwait(false);
                return (hello.ClientProcessId, null);
            }

            _channel.Version = version;
            await _channel.SendAsync(
                IpcProtocol.MessageTypes.Welcome,
                new WelcomePayload
                {
                    Version = version,
                    ServerProcessId = Environment.ProcessId,
                    Capabilities = Capabilities(_server._options),
                },
                IpcJsonContext.Default.WelcomePayload,
                cancellationToken).ConfigureAwait(false);

            message = await _channel.ReceiveAsync(cancellationToken).ConfigureAwait(false);
            if (message is null)
            {
                return (hello.ClientProcessId, null);
            }

            if (message.Version != version)
            {
                throw new IpcProtocolException(
                    IpcProtocol.ErrorCodes.ProtocolViolation,
                    $"The message uses protocol {message.Version}, but {version} was negotiated.");
            }

            if (message.Type == IpcProtocol.MessageTypes.Open)
            {
                return (hello.ClientProcessId, message);
            }

            // Without automation the automation types are unknown here, exactly as on a build that predates them
            // (ADR 0041 extension rule): the client cannot tell "disabled" from "not implemented", and need not.
            bool automationEnabled = _server._options.Automation is not null;
            if (automationEnabled && AutomationProtocol.MessageTypes.IsRequest(message.Type))
            {
                return (hello.ClientProcessId, message);
            }

            bool displayEnabled = _server._options.Display is not null;
            if (displayEnabled && DisplayProtocol.MessageTypes.IsRequest(message.Type))
            {
                return (hello.ClientProcessId, message);
            }

            if (_server._options.Inbox is not null && InboxProtocol.MessageTypes.IsRequest(message.Type))
            {
                return (hello.ClientProcessId, message);
            }

            if (_server._options.OpenRequests is not null && message.Type == OpenRequestProtocol.AskOpen)
            {
                return (hello.ClientProcessId, message);
            }

            throw new IpcProtocolException(
                IsKnownType(message.Type) || (automationEnabled && AutomationProtocol.MessageTypes.IsKnown(message.Type))
                    || (displayEnabled && DisplayProtocol.MessageTypes.IsKnown(message.Type))
                    ? IpcProtocol.ErrorCodes.ProtocolViolation
                    : IpcProtocol.ErrorCodes.UnknownType,
                $"Unexpected message type '{message.Type}'.");
        }

        private async Task HandleOpenAsync(int clientPid, OpenPayload open)
        {
            if (!TryValidate(open, out List<OpenTarget>? targets, out string? problem))
            {
                await _channel.SendErrorAsync(IpcProtocol.ErrorCodes.InvalidRequest, problem!, _shutdown).ConfigureAwait(false);
                return;
            }

            using var clientGone = new CancellationTokenSource();
            var request = new OpenRequest(
                Guid.NewGuid().ToString("N"),
                _channel.Version,
                clientPid,
                open.WorkingDirectory,
                targets!,
                open.NewWindow,
                open.Wait,
                clientGone.Token);

            try
            {
                // WaitAsync: a handler that ignores the token must not block server shutdown.
                await _server._handler(request, _shutdown).WaitAsync(_shutdown).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                await TrySendErrorAsync(IpcProtocol.ErrorCodes.Rejected, "Folio could not open the request: " + ex.Message)
                    .ConfigureAwait(false);
                throw new IpcException("The open request handler failed.", ex);
            }

            // The shell has accepted the request, so the ack goes out even if shutdown has begun; a
            // waiting client then learns about the shutdown from the next message (exit code 5).
            using (var ackTimeout = new CancellationTokenSource(LingerTimeout))
            {
                try
                {
                    await _channel.SendAsync(
                        IpcProtocol.MessageTypes.Opened,
                        new OpenedPayload { RequestId = request.RequestId },
                        IpcJsonContext.Default.OpenedPayload,
                        ackTimeout.Token).ConfigureAwait(false);
                }
                catch
                {
                    // The client went away before the ack (e.g. Ctrl+C on a waiting launch right after sending, ADR 0150).
                    // The shell may already track the request; tell it, or a --wait would be tracked forever.
                    await clientGone.CancelAsync().ConfigureAwait(false);
                    throw;
                }
            }

            if (request.Completion is not { } completion)
            {
                return;
            }

            // Watch the pipe while waiting: the client sends nothing more, so any read result
            // (end of stream, a broken pipe or a stray message) means it is gone or misbehaving.
            using var stopWatching = CancellationTokenSource.CreateLinkedTokenSource(_shutdown);
            Task watch = WatchForDisconnectAsync(stopWatching.Token);
            Task finished = await Task.WhenAny(completion.Completed, watch, Task.Delay(Timeout.Infinite, _shutdown))
                .ConfigureAwait(false);

            if (finished == completion.Completed)
            {
                await stopWatching.CancelAsync().ConfigureAwait(false);

                // Not the shutdown token: closing the last tab may be what ends Folio, and the client should still hear it. But
                // a suspended client never reads, and Folio's exit waits for this connection (folio-927.10).
                using var sendTimeout = new CancellationTokenSource(LingerTimeout);
                try
                {
                    await _channel.SendAsync(
                        IpcProtocol.MessageTypes.Completed,
                        new CompletedPayload { RequestId = request.RequestId },
                        IpcJsonContext.Default.CompletedPayload,
                        sendTimeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw new IpcException("A waiting client did not take the message that its documents were closed; it was disconnected.");
                }
            }
            else if (finished == watch)
            {
                await clientGone.CancelAsync().ConfigureAwait(false);
            }
            else
            {
                await stopWatching.CancelAsync().ConfigureAwait(false);
                await TrySendErrorAsync(IpcProtocol.ErrorCodes.ShuttingDown, "Folio is shutting down; the wait cannot complete.")
                    .ConfigureAwait(false);
            }

            await SwallowAsync(watch).ConfigureAwait(false);
        }

        private async Task WatchForDisconnectAsync(CancellationToken cancellationToken)
        {
            try
            {
                await _channel.ReceiveAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IpcException)
            {
                // Broken pipe or garbage: treated as the client going away.
            }
        }

        private static async Task SwallowAsync(Task task)
        {
            try
            {
                await task.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected when the watch was stopped.
            }
        }

        private async Task TrySendErrorAsync(string code, string message)
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await _channel.SendErrorAsync(code, message, timeout.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IpcException or OperationCanceledException)
            {
                // Best effort: the client may already be gone.
            }
        }

        // "open" first, then the extensions in a fixed order (tests compare the list).
        private static string[] Capabilities(InstanceServerOptions options)
        {
            var capabilities = new List<string> { IpcProtocol.OpenCapability };
            if (options.Automation is not null)
            {
                capabilities.Add(AutomationProtocol.Capability);
            }

            if (options.Display is not null)
            {
                capabilities.Add(DisplayProtocol.Capability);
            }

            if (options.Inbox is not null)
            {
                capabilities.Add(InboxProtocol.Capability);
            }

            if (options.OpenRequests is not null)
            {
                capabilities.Add(OpenRequestProtocol.Capability);
            }

            return [.. capabilities];
        }

        private static bool IsKnownType(string type) =>
            type is IpcProtocol.MessageTypes.Hello or IpcProtocol.MessageTypes.Welcome or IpcProtocol.MessageTypes.Open
                or IpcProtocol.MessageTypes.Opened or IpcProtocol.MessageTypes.Completed or IpcProtocol.MessageTypes.Error;

        private static bool TryValidate(OpenPayload open, out List<OpenTarget>? targets, out string? problem)
        {
            targets = null;
            if (string.IsNullOrWhiteSpace(open.WorkingDirectory) || !Path.IsPathFullyQualified(open.WorkingDirectory))
            {
                problem = "workingDirectory must be a fully qualified path.";
                return false;
            }

            if (open.Wait && open.Targets.Length == 0)
            {
                problem = "wait needs at least one target.";
                return false;
            }

            var result = new List<OpenTarget>(open.Targets.Length);
            foreach (OpenTargetPayload? target in open.Targets)
            {
                if (target is null)
                {
                    problem = "targets must not contain null.";
                    return false;
                }

                if (target.Line is < 1)
                {
                    problem = $"line must be 1 or greater, but was {target.Line}.";
                    return false;
                }

                // Clients send fully qualified paths; a relative one is resolved against the client's
                // working directory, never against this process's.
                if (!CommandLineParser.TryResolvePath(target.Path, open.WorkingDirectory, out string? fullPath, out string? error))
                {
                    problem = error;
                    return false;
                }

                result.Add(new OpenTarget(fullPath!, target.Line));
            }

            targets = result;
            problem = null;
            return true;
        }
    }
}
