namespace Folio.Core.Ipc;

/// <summary>
/// The <c>inbox</c> capability (ADR 0840), an additive extension of pipe protocol v1 (ADR 0041) like <see cref="DisplayProtocol"/>:
/// accepted when the primary was given an <see cref="InboxEndpoint"/>, then announced as <see cref="Capability"/> in
/// <c>welcome</c>; otherwise the type gets <c>error unknownType</c> as on an older build.
/// <para>Unlike the other v1 requests, an inbox connection is a long conversation: after <c>hello</c>/<c>welcome</c> both sides
/// send envelopes of type <see cref="MessageTypes.Inbox"/> whose payload is one session bridge message
/// (<see cref="SessionBridge.SessionBridgeProtocol"/>), the same JSON objects <c>folio bridge</c> reads and writes as lines. The
/// first one must be the session's <c>hello</c>, answered by <c>welcome</c> or an <c>error</c>. The connection lives as long as
/// the session: <c>bye</c>, or the pipe closing, ends it. The pipe's own checks (current user only, same elevation) apply
/// unchanged.</para>
/// </summary>
public static class InboxProtocol
{
    /// <summary>Capability announced in <c>welcome</c> when session connections are accepted.</summary>
    public const string Capability = "inbox";

    /// <summary>Request type names.</summary>
    public static class MessageTypes
    {
        /// <summary>One session bridge message, in either direction.</summary>
        public const string Inbox = "inbox";

        internal static bool IsRequest(string type) => type is Inbox;
    }
}
