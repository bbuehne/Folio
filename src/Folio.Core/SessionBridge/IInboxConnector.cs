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
    /// <param name="hello">The session's hello as the session sent it.</param>
    /// <param name="onWaiting">Hears Folio's <c>waiting</c> (it holds the hello while it asks the person, ADR 0844 amendment)
    /// before the welcome or the refusal; null ignores it.</param>
    /// <param name="cancellationToken">Ends the attempt (for example: the session's input ended while it waited).</param>
    Task<IInboxConnection> ConnectAsync(SessionHello hello, Func<SessionWaiting, CancellationToken, Task>? onWaiting, CancellationToken cancellationToken);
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

    /// <summary>A connector that never starts Folio (<c>folio bridge --no-start</c>, ADR 0840 amendment, folio-ltg.7): without a
    /// running primary, <see cref="ConnectAsync"/> fails at once with <see cref="InstanceUnavailableException"/>. A primary that is
    /// still starting is waited for, as always.</summary>
    public static PipeInboxConnector ToRunningFolioOnly(InstanceIdentity identity, SingleInstanceOptions? options = null) =>
        new(identity, static () => throw new InstanceUnavailableException("Folio is not running, and this bridge does not start it (--no-start)."), options);

    public async Task<IInboxConnection> ConnectAsync(SessionHello hello, Func<SessionWaiting, CancellationToken, Task>? onWaiting, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hello);

        // Proves a primary serves the pipe (starting one when none runs); that connection carries no request.
        InstanceLaunch launch = await SingleInstance.ConnectOrStartPrimaryAsync(_identity, _startPrimary, _options, cancellationToken).ConfigureAwait(false);
        await launch.DisposeAsync().ConfigureAwait(false);

        // On the pipe the bridge speaks the newest protocol whatever the session speaks (it understands 'waiting' and passes on
        // to the session only what the session's version has; SessionBridgeRelay). An older Folio refuses that version: then
        // the hello is sent once more as an older Folio can read it (RetryHello).
        SessionHello onPipe = hello with { Protocol = SessionBridgeProtocol.Version };
        try
        {
            return await InboxClient.ConnectAsync(_identity.PipeName, onPipe, ConnectTimeout, WelcomeTimeout, onWaiting, cancellationToken).ConfigureAwait(false);
        }
        catch (SessionRefusedException ex) when (RetryHello(hello, onPipe, ex.Error) is { } older)
        {
            return await InboxClient.ConnectAsync(_identity.PipeName, older, ConnectTimeout, WelcomeTimeout, onWaiting, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The hello to send again after Folio refused <paramref name="sent"/> (the session's <paramref name="session"/> hello at the
    /// newest version), or null when there is nothing older to try. A Folio older than this bridge refuses the version
    /// (<c>unsupportedProtocol</c>), or, when the hello carries <c>root</c>, the field itself (<c>invalid</c>: an older reader
    /// checks the fields before the version; this bridge already validated the hello with the same rules as a current Folio, so a
    /// current Folio does not refuse it as invalid). The retry is the session's own hello; a session that said a version with
    /// <c>root</c> is sent at the version before it, without <c>root</c> (the root is display data, and the session is welcomed at
    /// the older version, so it can tell).
    /// </summary>
    internal static SessionHello? RetryHello(SessionHello session, SessionHello sent, SessionError refusal)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(sent);
        ArgumentNullException.ThrowIfNull(refusal);
        bool olderFolio = refusal.Code == SessionBridgeProtocol.ErrorCodes.UnsupportedProtocol
            || (refusal.Code == SessionBridgeProtocol.ErrorCodes.Invalid && sent.Root is not null);
        if (!olderFolio)
        {
            return null;
        }

        SessionHello older = SessionBridgeProtocol.VersionOf(session) >= SessionBridgeProtocol.RootVersion
            ? session with { Protocol = SessionBridgeProtocol.RootVersion - 1, Root = null }
            : session;
        return older == sent ? null : older;
    }
}
