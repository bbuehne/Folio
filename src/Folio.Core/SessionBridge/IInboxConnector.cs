using Folio.Core.Ipc;

namespace Folio.Core.SessionBridge;

/// <summary>Opens a session's connection to Folio for <c>folio bridge</c> (the seam its tests replace).</summary>
public interface IInboxConnector
{
    /// <summary>Reaches Folio (starting it quietly when none runs), introduces the session and returns the open connection.</summary>
    /// <exception cref="InstanceUnavailableException">No Folio could be reached or started.</exception>
    /// <exception cref="InboxUnavailableException">The running Folio does not accept sessions.</exception>
    /// <exception cref="SessionRefusedException">Folio refused the hello.</exception>
    /// <exception cref="TimeoutException">No connection or no welcome in time.</exception>
    /// <exception cref="IpcException">The connection broke.</exception>
    Task<IInboxConnection> ConnectAsync(SessionHello hello, CancellationToken cancellationToken);
}

/// <summary>A session's open connection to Folio.</summary>
public interface IInboxConnection : IAsyncDisposable
{
    /// <summary>Folio's answer to the hello.</summary>
    SessionWelcome Welcome { get; }

    /// <summary>Sends one session message (item.*, answer.delivered/failed, bye) to Folio.</summary>
    /// <exception cref="IpcException">The connection is gone.</exception>
    Task SendAsync(SessionMessage message, CancellationToken cancellationToken);

    /// <summary>The next message from Folio (answer or error), or null when Folio closed the connection.</summary>
    /// <exception cref="IpcException">The connection broke, or Folio ended it with a pipe-level error.</exception>
    Task<SessionMessage?> ReceiveAsync(CancellationToken cancellationToken);
}

/// <summary>
/// <see cref="IInboxConnector"/> over the current-user pipe: like <c>folio mcp</c>'s open (ADR 0710, 0150), it connects to the
/// running primary of <paramref name="identity"/>, or starts one with <paramref name="startPrimary"/> (the shell's quiet
/// <c>--background-primary --quiet-start</c> process, which never takes the foreground) and connects to whichever primary wins.
/// </summary>
public sealed class PipeInboxConnector(InstanceIdentity identity, Func<IStartedPrimary> startPrimary, SingleInstanceOptions? options = null) : IInboxConnector
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan WelcomeTimeout = TimeSpan.FromSeconds(30);

    private readonly InstanceIdentity _identity = identity ?? throw new ArgumentNullException(nameof(identity));
    private readonly Func<IStartedPrimary> _startPrimary = startPrimary ?? throw new ArgumentNullException(nameof(startPrimary));
    private readonly SingleInstanceOptions _options = options ?? new SingleInstanceOptions();

    public async Task<IInboxConnection> ConnectAsync(SessionHello hello, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hello);

        // Proves a primary serves the pipe (starting one when none runs); that connection carries no request.
        InstanceLaunch launch = await SingleInstance.ConnectOrStartPrimaryAsync(_identity, _startPrimary, _options, cancellationToken).ConfigureAwait(false);
        await launch.DisposeAsync().ConfigureAwait(false);
        return await InboxClient.ConnectAsync(_identity.PipeName, hello, ConnectTimeout, WelcomeTimeout, cancellationToken).ConfigureAwait(false);
    }
}
