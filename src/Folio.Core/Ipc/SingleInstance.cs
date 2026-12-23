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

    /// <summary><see cref="SingleInstance.ConnectOrStartPrimaryAsync"/>: overall deadline for reaching a primary when one
    /// had to be started first (a cold start of the app, ADR 0150). Past it the launch fails with
    /// <see cref="InstanceUnavailableException"/> (exit code 3).</summary>
    public TimeSpan StartedPrimaryTimeout { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>A primary process started by <see cref="SingleInstance.ConnectOrStartPrimaryAsync"/> (ADR 0150).</summary>
public interface IStartedPrimary : IDisposable
{
    /// <summary>The started process's id (diagnostics).</summary>
    int ProcessId { get; }

    /// <summary>True once the started process has ended.</summary>
    bool HasExited { get; }

    /// <summary>The exit code once <see cref="HasExited"/>; undefined before.</summary>
    int ExitCode { get; }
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
/// <para>A pipe or mutex with the identity's name that belongs to someone else (another user, an older Folio build
/// whose pipe has another owner, or any other squatter) ends the launch at once with
/// <see cref="InstanceUnavailableException"/> (exit 3), its inner exception the access failure. Nothing is sent to
/// such a pipe, and the launch never becomes a second primary beside it (ADR 0041, amendment for folio-72m.34).</para>
/// </summary>
public static class SingleInstance
{
    /// <exception cref="InstanceUnavailableException">Neither role could be taken before the deadline, or the
    /// identity's pipe or mutex belongs to someone else (then <see cref="Exception.InnerException"/> is an
    /// <see cref="UnauthorizedAccessException"/> or <see cref="WaitHandleCannotBeOpenedException"/>).</exception>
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

            PrimaryMutex? mutex;
            try
            {
                mutex = PrimaryMutex.TryAcquire(identity.MutexName);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
            {
                // The mutex name is held by an object this user may not use: not ours, and it will not become ours by
                // waiting. Fail now rather than spin until the deadline.
                throw ForeignMutex(identity, ex);
            }

            if (mutex is not null)
            {
                try
                {
                    InstanceServer server = InstanceServer.Start(identity.PipeName, handler, options.Server);
                    return InstanceLaunch.Primary(mutex, server, options);
                }
                catch (PipeIntegrityException ex)
                {
                    // An elevated process that cannot label its pipe High (folio-sp0): not a passing state, and an
                    // unlabelled pipe would be refused by every elevated client. Fail closed now.
                    mutex.Dispose();
                    throw new InstanceUnavailableException(
                        $@"Folio could not create its instance pipe ({CurrentUserPipe.DisplayName(identity.PipeName)}) with the integrity label " +
                        "an elevated Folio requires, so it did not start.",
                        ex);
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
            catch (UnauthorizedAccessException ex)
            {
                // The pipe exists but is not this user's alone (or will not let this user in). Folio's own pipe gets
                // its security at creation, so this is not a passing state: fail fast, never talk to it, and never
                // start a second primary beside it (folio-72m.34).
                throw ForeignPipe(identity, ex);
            }
            catch (Exception ex) when (ex is TimeoutException or IpcConnectionLostException or IOException)
            {
                // No server yet (the primary is still starting) or it died mid-handshake: retry.
                lastFailure = ex;
            }
        }
    }

    private static InstanceUnavailableException ForeignPipe(InstanceIdentity identity, UnauthorizedAccessException ex) =>
        ex is PipeIntegrityException
            ? new(
                $@"Folio's instance pipe ({CurrentUserPipe.DisplayName(identity.PipeName)}) exists but lacks the High integrity label of an " +
                "elevated Folio, so this elevated Folio did not use it. A program running without elevation may have " +
                "created it. Close that program and try again.",
                ex)
            : new(
            $@"Folio's instance pipe ({CurrentUserPipe.DisplayName(identity.PipeName)}) exists but does not belong to the current user alone, " +
            "so Folio did not use it. It may belong to another user, to a Folio of an older version, or to another " +
            "program. Close that program (or sign out the other user) and try again.",
            ex);

    private static InstanceUnavailableException ForeignMutex(InstanceIdentity identity, Exception ex) =>
        new(
            $"Folio's instance mutex ({Path.GetFileName(identity.MutexName)}) exists but this user cannot use it, so Folio did not start. " +
            "It may belong to another user or another program. Close that program and try again.",
            ex);

    /// <summary>
    /// For a <c>--wait</c> launch (ADR 0150): always ends up a client, never the primary. If no primary runs (the
    /// identity's mutex does not exist), <paramref name="startPrimary"/> starts one, at most once per call, and the
    /// launch connects to whichever primary wins the election (the started one, or one a concurrent launch started).
    /// The caller then forwards its request with <see cref="InstanceLaunch.ForwardAsync"/>, so a first launch with
    /// <c>--wait</c> behaves exactly like one made while Folio was already running.
    /// </summary>
    /// <param name="startPrimary">Starts a primary process for the same identity; returns a handle to it, which this
    /// method disposes before returning. Exceptions it throws propagate.</param>
    /// <exception cref="InstanceUnavailableException">No primary could be reached before
    /// <see cref="SingleInstanceOptions.StartedPrimaryTimeout"/>, or the started process ended while no primary ran, or
    /// the identity's pipe belongs to someone else (inner <see cref="UnauthorizedAccessException"/>, raised at once).</exception>
    /// <exception cref="IpcRemoteErrorException">The primary refused the connection (e.g. no common protocol version).</exception>
    public static async Task<InstanceLaunch> ConnectOrStartPrimaryAsync(
        InstanceIdentity identity,
        Func<IStartedPrimary> startPrimary,
        SingleInstanceOptions? options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(startPrimary);
        options ??= new SingleInstanceOptions();

        DateTime deadline = DateTime.UtcNow + options.StartedPrimaryTimeout;
        Exception? lastFailure = null;
        IStartedPrimary? started = null;
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Only looks at the mutex; never owns it, so this launch can never become the primary itself.
                bool primaryPresent = PrimaryMutex.Exists(identity.MutexName);
                if (!primaryPresent && started is null)
                {
                    started = startPrimary();
                }
                else if (!primaryPresent && started is { HasExited: true })
                {
                    // The started process ended (crash, or it lost the election to a primary that has gone since)
                    // and nothing serves the identity now. Starting again could loop; report it instead.
                    throw new InstanceUnavailableException(
                        $"The Folio instance started for --wait (pid {started.ProcessId}) exited with code {started.ExitCode} before it could be reached.",
                        lastFailure ?? new TimeoutException());
                }

                TimeSpan remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero)
                {
                    throw new InstanceUnavailableException(
                        $"No Folio instance for identity {identity.Id} could be reached within {options.StartedPrimaryTimeout}" +
                        (started is null ? "." : $" after starting one (pid {started.ProcessId})."),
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
                catch (UnauthorizedAccessException ex)
                {
                    // Someone else's pipe under Folio's name: not used, and waiting will not change it (folio-72m.34). A
                    // primary started above fails its own election the same way and exits.
                    throw ForeignPipe(identity, ex);
                }
                catch (Exception ex) when (ex is TimeoutException or IpcConnectionLostException or IOException)
                {
                    // The started primary is still coming up (its pipe server starts before its window), or a
                    // primary died mid-handshake: look again.
                    lastFailure = ex;
                }
            }
        }
        finally
        {
            started?.Dispose();
        }
    }
}
