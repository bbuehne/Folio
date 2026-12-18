namespace Folio.Core.SessionBridge;

/// <summary>
/// The receiving side of the <c>inbox</c> pipe capability (ADR 0840) inside Folio: the Inbox model. One
/// <see cref="AttachAsync"/> per session connection; the endpoint has already checked the pipe's caller (current user, same
/// elevation), the protocol version and every message's shape and session before anything reaches the host.
/// </summary>
public interface IInboxHost
{
    /// <summary>A session said <c>hello</c>. Returns where its later messages go, or a refusal (sent to the session as an
    /// <c>error</c>; the connection then ends). Must not throw for ordinary refusals.</summary>
    /// <param name="hello">The session's validated hello.</param>
    /// <param name="peer">The way back to this session only.</param>
    Task<InboxAttachResult> AttachAsync(SessionHello hello, IInboxSessionPeer peer, CancellationToken cancellationToken);
}

/// <summary>The result of <see cref="IInboxHost.AttachAsync"/>: a sink, or an error to refuse the session with.</summary>
public sealed record InboxAttachResult(IInboxSessionSink? Sink, SessionError? Refusal)
{
    public static InboxAttachResult Accept(IInboxSessionSink sink) => new(sink ?? throw new ArgumentNullException(nameof(sink)), null);

    public static InboxAttachResult Refuse(SessionError refusal) => new(null, refusal ?? throw new ArgumentNullException(nameof(refusal)));
}

/// <summary>Receives one session's messages, in order, one call at a time. Called from the connection's thread, or for a
/// <c>session.status</c> that waited for its interval from a timer thread (<see cref="SessionStatusCoalescer"/>); implementations
/// marshal as they need.</summary>
public interface IInboxSessionSink
{
    /// <summary>A validated <c>item.add</c>, <c>item.update</c>, <c>item.remove</c>, <c>answer.delivered</c>, <c>answer.failed</c>
    /// or (protocol 2, at most one per <see cref="SessionBridgeProtocol.StatusMinInterval"/>, the latest) <c>session.status</c>
    /// whose session is this one.</summary>
    void Receive(SessionMessage message);

    /// <summary>The session's connection ended. Called exactly once, last.</summary>
    void End(InboxSessionEnd reason);
}

/// <summary>Why a session's connection ended.</summary>
public enum InboxSessionEnd
{
    /// <summary>The session said <c>bye</c>.</summary>
    Bye,

    /// <summary>The pipe closed or broke (the bridge exited, the session crashed) or carried something unreadable.</summary>
    ConnectionLost,

    /// <summary>Folio is shutting down.</summary>
    FolioShuttingDown,

    /// <summary>The person switched the connector off (<see cref="InboxGate"/>, ADR 0844); the session was told
    /// (<c>error connectorOff</c>) and its connection closed.</summary>
    SwitchedOff,
}

/// <summary>The way back to one session. Only an <see cref="SessionAnswer"/> (what the person typed or chose) or an
/// <see cref="SessionError"/> can be sent; the protocol has nothing else.</summary>
public interface IInboxSessionPeer
{
    /// <summary>Sends an answer to this session.</summary>
    /// <exception cref="ArgumentException">The answer names another session, or is not valid.</exception>
    /// <exception cref="Ipc.IpcConnectionLostException">The session's connection is gone.</exception>
    Task SendAnswerAsync(SessionAnswer answer, CancellationToken cancellationToken);

    /// <summary>Tells this session that one of its messages was refused.</summary>
    /// <exception cref="Ipc.IpcConnectionLostException">The session's connection is gone.</exception>
    Task ReportAsync(SessionError error, CancellationToken cancellationToken);
}
