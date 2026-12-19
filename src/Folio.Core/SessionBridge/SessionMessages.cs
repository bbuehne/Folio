namespace Folio.Core.SessionBridge;

// The messages of the session bridge protocol (SessionBridgeProtocol, ADR 0840) as validated values. Instances read from the
// wire come only from SessionBridgeCodec.Parse, which has checked every field; instances built in code are checked again by
// SessionBridgeCodec.Serialize, so an invalid message never reaches the wire.

/// <summary>One message of the session bridge protocol.</summary>
public abstract record SessionMessage
{
    /// <summary>The wire <c>type</c>.</summary>
    public abstract string Type { get; }
}

/// <summary><c>hello</c>: a session introduces itself. All strings are display data (the folder is shown, never opened).</summary>
/// <param name="Session">The session's id (stable for the session's life).</param>
/// <param name="Name">A readable name for the session.</param>
/// <param name="Cwd">The session's working folder, as text.</param>
/// <param name="Client">What sent it, e.g. <c>folio-link/0.1</c>.</param>
/// <param name="Protocol">The protocol version the session speaks; null means <see cref="SessionBridgeProtocol.MinVersion"/> (1).</param>
/// <param name="Root">Protocol 3: the session's project root (ADR 0847), a fully qualified path as the session computed it, or null.
/// Display and grouping data only: never opened, resolved or followed.</param>
public sealed record SessionHello(string Session, string Name, string Cwd, string Client, int? Protocol = null, string? Root = null) : SessionMessage
{
    public override string Type => SessionBridgeProtocol.MessageTypes.Hello;
}

/// <summary><c>welcome</c>: Folio accepted the session.</summary>
public sealed record SessionWelcome(int Protocol) : SessionMessage
{
    public override string Type => SessionBridgeProtocol.MessageTypes.Welcome;
}

/// <summary><c>item.add</c>: a question, task or note for the person.</summary>
/// <param name="Status">Protocol 2: <see cref="InboxItemStatus.Assumed"/> when the session went ahead on a guess.</param>
/// <param name="Assumption">Protocol 2: what the session went ahead with (single line, display text only); only with
/// <see cref="InboxItemStatus.Assumed"/>, and optional there.</param>
public sealed record SessionItemAdd(
    string Session,
    string Id,
    InboxItemKind Kind,
    string Title,
    string? Body,
    IReadOnlyList<string> Options,
    string? Recommend,
    string? Because,
    InboxPriority Priority,
    bool MultiSelect,
    InboxItemStatus Status = InboxItemStatus.Open,
    string? Assumption = null) : SessionMessage
{
    public override string Type => SessionBridgeProtocol.MessageTypes.ItemAdd;
}

/// <summary><c>item.update</c>: the fields given (non-null) replace the item's; the others stay. A <c>Status</c> of
/// <see cref="InboxItemStatus.Open"/> also drops the item's assumption.</summary>
public sealed record SessionItemUpdate(
    string Session,
    string Id,
    InboxItemKind? Kind = null,
    string? Title = null,
    string? Body = null,
    IReadOnlyList<string>? Options = null,
    string? Recommend = null,
    string? Because = null,
    InboxPriority? Priority = null,
    bool? MultiSelect = null,
    InboxItemStatus? Status = null,
    string? Assumption = null) : SessionMessage
{
    public override string Type => SessionBridgeProtocol.MessageTypes.ItemUpdate;
}

/// <summary><c>item.remove</c>: the item is gone (resolved elsewhere, withdrawn, assumed).</summary>
public sealed record SessionItemRemove(string Session, string Id, string Reason) : SessionMessage
{
    public override string Type => SessionBridgeProtocol.MessageTypes.ItemRemove;
}

/// <summary><c>answer</c>: what the person typed (<paramref name="Text"/>) and the options they chose
/// (<paramref name="Choices"/>, labels of the item's own options). At least one is present.</summary>
/// <param name="AsCorrection">Protocol 2: the person confirmed that this answer corrects a guess the session already went ahead
/// with (<c>asCorrection: true</c> on the wire). In Folio only the Inbox item's "Send as a correction" sets it.</param>
public sealed record SessionAnswer(string Session, string Id, string? Text, IReadOnlyList<string> Choices, bool AsCorrection = false) : SessionMessage
{
    public override string Type => SessionBridgeProtocol.MessageTypes.Answer;
}

/// <summary><c>answer.delivered</c>: the session received the answer to item <paramref name="Id"/>.</summary>
public sealed record SessionAnswerDelivered(string Id, string? Session = null) : SessionMessage
{
    public override string Type => SessionBridgeProtocol.MessageTypes.AnswerDelivered;
}

/// <summary><c>answer.failed</c>: the answer to item <paramref name="Id"/> could not be given to the session.</summary>
public sealed record SessionAnswerFailed(string Id, string Reason, string? Session = null) : SessionMessage
{
    public override string Type => SessionBridgeProtocol.MessageTypes.AnswerFailed;
}

/// <summary><c>session.status</c> (protocol 2): what the session is doing and its last report. Display data only: the report is
/// shown as plain text, never interpreted, opened, followed or passed on.</summary>
/// <param name="Session">The session's id.</param>
/// <param name="State">What the session is doing.</param>
/// <param name="Report">The session's last report (multi-line, at most <see cref="SessionBridgeProtocol.MaxReportLength"/>), or null.</param>
/// <param name="At">When the session says this status became true, or null (Folio then uses when it received it).</param>
public sealed record SessionStatus(string Session, SessionState State, string? Report = null, DateTimeOffset? At = null) : SessionMessage
{
    public override string Type => SessionBridgeProtocol.MessageTypes.SessionStatus;
}

/// <summary><c>bye</c>: the session ends.</summary>
public sealed record SessionBye(string Session) : SessionMessage
{
    public override string Type => SessionBridgeProtocol.MessageTypes.Bye;
}

/// <summary><c>error</c>: a message was refused (<see cref="SessionBridgeProtocol.ErrorCodes"/>); <paramref name="Id"/> names
/// the item it concerned when known.</summary>
public sealed record SessionError(string Code, string Message, string? Id = null) : SessionMessage
{
    public override string Type => SessionBridgeProtocol.MessageTypes.Error;
}

/// <summary><c>waiting</c> (protocol 2): Folio holds the session's hello, for <paramref name="Reason"/> (a code such as
/// <see cref="SessionBridgeProtocol.WaitReasons.Permission"/>); <paramref name="Message"/> says so in words. A
/// <c>welcome</c> or an <c>error</c> follows.</summary>
public sealed record SessionWaiting(string Reason, string Message) : SessionMessage
{
    public override string Type => SessionBridgeProtocol.MessageTypes.Waiting;
}
