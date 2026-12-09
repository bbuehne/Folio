using Folio.Core.CommandLine;

namespace Folio.Core.Ipc;

/// <summary>Timeouts for <see cref="SingleInstance.StartAsync"/>. Defaults suit the real app.</summary>
public sealed class SingleInstanceOptions
{
    /// <summary>Overall deadline for becoming the primary or reaching it. Past it the launch fails
    /// with <see cref="InstanceUnavailableException"/> (exit code 3).</summary>
    public TimeSpan StartupTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>One connection attempt to an existing primary; after it the election is retried
    /// (the primary may have died in between).</summary>
    public TimeSpan ConnectAttemptTimeout { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>How long the primary may take to answer <c>hello</c>.</summary>
    public TimeSpan ResponseTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>How long the primary's shell may take to accept an open request
    /// (<see cref="InstanceLaunch.ForwardAsync"/>).</summary>
    public TimeSpan AckTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Options for the pipe server when this launch becomes the primary.</summary>
    public InstanceServerOptions Server { get; init; } = new();
}

/// <summary>
/// The result of <see cref="SingleInstance.StartAsync"/>: either this process is the primary (owns the
/// mutex and runs the pipe server) or it is connected to the primary as a client.
/// </summary>
public sealed class InstanceLaunch : IAsyncDisposable
{
    private readonly PrimaryMutex? _mutex;
    private readonly SingleInstanceOptions _options;

    private InstanceLaunch(PrimaryMutex? mutex, InstanceServer? server, InstanceClient? client, SingleInstanceOptions options)
    {
        _mutex = mutex;
        Server = server;
        Client = client;
        _options = options;
    }

    /// <summary>True when this process is the primary. The shell then opens its own command-line
    /// targets itself and keeps this object alive (disposing it ends single-instance service).</summary>
    public bool IsPrimary => Server is not null;

    /// <summary>The running pipe server; set exactly when <see cref="IsPrimary"/>.</summary>
    public InstanceServer? Server { get; }

    /// <summary>The handshaken connection to the primary; set exactly when not <see cref="IsPrimary"/>.</summary>
    public InstanceClient? Client { get; }

    /// <summary>Primary only: the previous primary died without releasing the mutex (crash). The shell
    /// may use this to offer hot-exit recovery.</summary>
    public bool PreviousPrimaryCrashed => _mutex?.WasAbandoned ?? false;

    /// <summary>Client only: forwards the launch to the primary and returns the exit code
    /// (<see cref="InstanceClient.ForwardAsync"/>).</summary>
    public Task<int> ForwardAsync(LaunchOptions options, CancellationToken cancellationToken)
    {
        if (Client is null)
        {
            throw new InvalidOperationException("The primary instance opens its own targets; only a client forwards them.");
        }

        return Client.ForwardAsync(options, _options.AckTimeout, cancellationToken);
    }

    /// <summary>Primary: stops the server (pipe name freed) and then releases the mutex, so a launch
    /// in between keeps retrying instead of finding a mutex owner with no pipe. Client: closes the pipe.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Server is not null)
        {
            await Server.DisposeAsync().ConfigureAwait(false);
        }

        _mutex?.Dispose();

        if (Client is not null)
        {
            await Client.DisposeAsync().ConfigureAwait(false);
        }
    }

    internal static InstanceLaunch Primary(PrimaryMutex mutex, InstanceServer server, SingleInstanceOptions options) =>
        new(mutex, server, null, options);

    internal static InstanceLaunch Secondary(InstanceClient client, SingleInstanceOptions options) =>
        new(null, null, client, options);
}

/// <summary>
/// Race-safe single-instance startup (SPEC 5.9, ARCHITECTURE 9, ADR 0041).
/// <para>Loop until the deadline: try to take the identity's named mutex without waiting. The winner
/// starts the pipe server (first instance, current user only) and is the primary. A loser tries to
/// connect to the pipe for <see cref="SingleInstanceOptions.ConnectAttemptTimeout"/>; on success it is a
/// client, on timeout it retries the election (the primary may have just exited). The mutex decides
/// the race atomically in the kernel, so of any number of simultaneous launches exactly one becomes
/// the primary; Windows abandons the mutex if the primary dies, so a crash never blocks the next launch.</para>
/// </summary>
public static class SingleInstance
{
    /// <exception cref="InstanceUnavailableException">Neither role could be taken before the deadline.</exception>
    /// <exception cref="IpcRemoteErrorException">The primary refused the connection (e.g. no common protocol version).</exception>
    public static async Task<InstanceLaunch> StartAsync(
        InstanceIdentity identity,
        OpenRequestHandler handler,
        SingleInstanceOptions? options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(handler);
        options ??= new SingleInstanceOptions();

        DateTime deadline = DateTime.UtcNow + options.StartupTimeout;
        Exception? lastFailure = null;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            PrimaryMutex? mutex = PrimaryMutex.TryAcquire(identity.MutexName);
            if (mutex is not null)
            {
                try
                {
                    InstanceServer server = InstanceServer.Start(identity.PipeName, handler, options.Server);
                    return InstanceLaunch.Primary(mutex, server, options);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // The pipe still exists without a mutex owner: a previous primary is between
                    // disposing its server and releasing its mutex, or is being torn down by Windows.
                    mutex.Dispose();
                    lastFailure = ex;
                }
            }

            TimeSpan remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                throw new InstanceUnavailableException(
                    $"No Folio instance for identity {identity.Id} could be reached or started within {options.StartupTimeout}.",
                    lastFailure ?? new TimeoutException());
            }

            TimeSpan attempt = remaining < options.ConnectAttemptTimeout ? remaining : options.ConnectAttemptTimeout;
            try
            {
                InstanceClient client = await InstanceClient.ConnectAsync(
                    identity.PipeName, attempt, options.ResponseTimeout, cancellationToken, options.Server.MaxMessageBytes)
                    .ConfigureAwait(false);
                return InstanceLaunch.Secondary(client, options);
            }
            catch (Exception ex) when (ex is TimeoutException or IpcConnectionLostException or IOException)
            {
                // No server yet (the primary is still starting) or it died mid-handshake: retry.
                lastFailure = ex;
            }
        }
    }
}
