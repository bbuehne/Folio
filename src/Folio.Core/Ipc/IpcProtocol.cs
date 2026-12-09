namespace Folio.Core.Ipc;

/// <summary>
/// Constants of the single-instance pipe protocol (ARCHITECTURE 9, ADR 0041).
/// <para>Framing: each message is a 4-byte little-endian unsigned length followed by that many bytes of
/// UTF-8 JSON. Lengths of 0 or above <see cref="MaxMessageBytes"/> are protocol errors.</para>
/// <para>Envelope: <c>{"v": version, "type": "...", "payload": {...}}</c>. The envelope shape is frozen
/// for all versions; <c>v</c> is the protocol version the sender speaks for that message.</para>
/// <para>Conversation: client <c>hello</c> -> server <c>welcome</c> (or <c>error</c>) -> client <c>open</c>
/// -> server <c>opened</c> (or <c>error</c>); with <c>wait</c>, later server <c>completed</c> (or
/// <c>error</c> <c>shuttingDown</c>). New request types are added as new <c>type</c> values announced in
/// <c>welcome.capabilities</c>; a server answers any type it does not know with <c>error unknownType</c>.</para>
/// </summary>
public static class IpcProtocol
{
    /// <summary>Lowest protocol version this build speaks.</summary>
    public const int MinVersion = 1;

    /// <summary>Highest protocol version this build speaks.</summary>
    public const int MaxVersion = 1;

    /// <summary>Largest accepted frame body: 1 MiB. A Windows command line is at most 32,767
    /// characters, so a real open request is far below this.</summary>
    public const int MaxMessageBytes = 1024 * 1024;

    /// <summary>Capability announced in <c>welcome</c> for the <c>open</c> request.</summary>
    public const string OpenCapability = "open";

    /// <summary>Message type names.</summary>
    public static class MessageTypes
    {
        public const string Hello = "hello";
        public const string Welcome = "welcome";
        public const string Open = "open";
        public const string Opened = "opened";
        public const string Completed = "completed";
        public const string Error = "error";
    }

    /// <summary>Values of <c>error.code</c>.</summary>
    public static class ErrorCodes
    {
        /// <summary>The frame was not valid UTF-8 JSON of the expected shape.</summary>
        public const string Malformed = "malformed";

        /// <summary>The frame length was 0 or above <see cref="MaxMessageBytes"/>.</summary>
        public const string MessageTooLarge = "messageTooLarge";

        /// <summary>The message type is not known to the receiver.</summary>
        public const string UnknownType = "unknownType";

        /// <summary>A known message arrived out of order or with the wrong version.</summary>
        public const string ProtocolViolation = "protocolViolation";

        /// <summary>No protocol version in common; <c>error.supportedMin/MaxVersion</c> tell the range.</summary>
        public const string UnsupportedVersion = "unsupportedVersion";

        /// <summary>The request was well-formed JSON but its content is invalid.</summary>
        public const string InvalidRequest = "invalidRequest";

        /// <summary>The shell failed to accept the request.</summary>
        public const string Rejected = "rejected";

        /// <summary>The peer did not send the next message in time.</summary>
        public const string Timeout = "timeout";

        /// <summary>The primary is shutting down; a pending wait will never complete.</summary>
        public const string ShuttingDown = "shuttingDown";
    }
}
