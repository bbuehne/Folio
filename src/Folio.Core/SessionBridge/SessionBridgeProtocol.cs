namespace Folio.Core.SessionBridge;

/// <summary>
/// The Claude session bridge protocol (ADR 0840, concept docs/design/claude-session-bridge.md section 5): JSON lines between a
/// session's <c>folio-link</c> mod and <c>folio bridge</c> (one object per line, UTF-8, <c>\n</c> or <c>\r\n</c> ends a line), and the
/// same objects carried on Folio's instance pipe under the <c>inbox</c> capability (<see cref="Ipc.InboxProtocol"/>).
/// <para>Every object has a <c>type</c>. The set of types is closed: a session can add, change and remove items (questions,
/// tasks, notes) and acknowledge answers; Folio can only welcome, answer with what the person typed or chose, and report errors.
/// There is no type that approves a permission prompt, changes a mode or runs a command (concept section 6).</para>
/// <para>Validation is strict: unknown types and unknown or misplaced fields are rejected, sizes are capped, identifiers use a
/// small character set, and display text may not hold control characters (single-line fields) or bidirectional override
/// characters. Every string from a session is display data for Folio: never a path to open, a link to follow or a command.</para>
/// </summary>
public static class SessionBridgeProtocol
{
    /// <summary>The newest protocol version this build speaks. Version 2 is version 1 plus the Folio -> session message
    /// <see cref="MessageTypes.Waiting"/> (ADR 0844 amendment, folio-ltg.13) and the session -> Folio message
    /// <see cref="MessageTypes.SessionStatus"/> (ADR 0840 amendment, folio-ltg.11), and the item fields <c>status</c> and
    /// <c>assumption</c> with the answer field <c>asCorrection</c> (ADR 0840 amendment, folio-ltg.14); all were added before
    /// version 2 was released, so version 2 has always had them. Version 3 is version 2 plus the optional <c>hello</c> field
    /// <c>root</c>, the session's project root (ADR 0847, folio-ltg.15); it is a new version because version 2 was already on
    /// <c>origin/main</c> when <c>root</c> was added.</summary>
    public const int Version = 3;

    /// <summary>The oldest protocol version this build still speaks. A <c>hello</c> without <c>protocol</c> means this version.
    /// A session is welcomed with the version it said (<c>welcome {protocol}</c>) and is sent only that version's messages.</summary>
    public const int MinVersion = 1;

    /// <summary>The first version that has <see cref="MessageTypes.Waiting"/>.</summary>
    public const int WaitingVersion = 2;

    /// <summary>The first version that has <see cref="MessageTypes.SessionStatus"/>. A session whose hello said an older version
    /// gets <see cref="ErrorCodes.UnknownType"/> for it (from the bridge, or from Folio's endpoint).</summary>
    public const int StatusVersion = 2;

    /// <summary>The first version that has the item fields <c>status</c> and <c>assumption</c> (<see cref="MessageTypes.ItemAdd"/>,
    /// <see cref="MessageTypes.ItemUpdate"/>) and the answer field <c>asCorrection</c> (<see cref="MessageTypes.Answer"/>), ADR 0840
    /// amendment (folio-ltg.14). A session whose hello said an older version gets <see cref="ErrorCodes.Invalid"/> for an item that
    /// carries them, and is never sent an answer that carries <c>asCorrection</c>.</summary>
    public const int CorrectionVersion = 2;

    /// <summary>The first version whose <c>hello</c> may carry <c>root</c> (ADR 0847). A hello that says an older version (or
    /// none) and carries <c>root</c> is <see cref="ErrorCodes.Invalid"/>.</summary>
    public const int RootVersion = 3;

    /// <summary>Longest <c>hello</c> <c>root</c> (single line, a fully qualified path; display and grouping only, never opened).</summary>
    public const int MaxRootLength = 1024;

    /// <summary>Longest item <c>assumption</c> (single line: what the session went ahead with when it did not wait for the answer).</summary>
    public const int MaxAssumptionLength = 500;

    /// <summary>Longest <c>session.status</c> <c>report</c> (multi-line, the character rules of an item body).</summary>
    public const int MaxReportLength = 2_000;

    /// <summary>Longest <c>session.status</c> <c>at</c> (an ISO 8601 date and time with <c>Z</c> or an offset).</summary>
    public const int MaxTimestampLength = 40;

    /// <summary>The shortest time between two <c>session.status</c> messages of one session that Folio passes on to the Inbox.
    /// Statuses that arrive faster are coalesced: the latest one waits for the end of the interval and replaces any that waited
    /// before it (latest wins), so a chatty session costs Folio at most one status update per interval.</summary>
    public static readonly TimeSpan StatusMinInterval = TimeSpan.FromSeconds(1);

    /// <summary>How long a session's hello waits for the person's answer while the connector is off (ADR 0844 amendment, owner
    /// answer q52); then it is refused with <see cref="ErrorCodes.ConnectorOff"/>, "not answered".</summary>
    public static readonly TimeSpan PermissionAnswerTimeout = TimeSpan.FromMinutes(2);

    /// <summary>True when this build speaks <paramref name="version"/>.</summary>
    public static bool IsSupported(int version) => version is >= MinVersion and <= Version;

    /// <summary>The version a hello asks for: its <c>protocol</c>, or <see cref="MinVersion"/> without one.</summary>
    public static int VersionOf(SessionHello hello)
    {
        ArgumentNullException.ThrowIfNull(hello);
        return hello.Protocol ?? MinVersion;
    }

    /// <summary>Values of <c>waiting.reason</c>.</summary>
    public static class WaitReasons
    {
        /// <summary>The Claude sessions connector is off and Folio asks the person whether this session may connect.</summary>
        public const string Permission = "permission";
    }

    /// <summary>Largest line, in UTF-8 bytes without the line end. A longer line is discarded up to its end and answered with
    /// <see cref="ErrorCodes.LineTooLong"/>.</summary>
    public const int MaxLineBytes = 64 * 1024;

    /// <summary>Longest <c>session</c> and item <c>id</c>: 1..128 of <c>A-Z a-z 0-9 . _ : -</c>.</summary>
    public const int MaxIdLength = 128;

    /// <summary>Longest session <c>name</c> (single line).</summary>
    public const int MaxNameLength = 200;

    /// <summary>Longest <c>cwd</c> (single line; shown only, never opened or resolved).</summary>
    public const int MaxCwdLength = 1024;

    /// <summary>Longest <c>client</c> (single line).</summary>
    public const int MaxClientLength = 100;

    /// <summary>Longest item <c>title</c> (single line).</summary>
    public const int MaxTitleLength = 500;

    /// <summary>Longest item <c>body</c> and answer <c>text</c> (multi-line: <c>\n</c>, <c>\r</c> and <c>\t</c> allowed).</summary>
    public const int MaxBodyLength = 20_000;

    /// <summary>Most <c>options</c> of an item and <c>choices</c> of an answer.</summary>
    public const int MaxOptions = 12;

    /// <summary>Longest option label (single line).</summary>
    public const int MaxOptionLength = 300;

    /// <summary>Longest <c>recommend</c> and <c>because</c> (multi-line).</summary>
    public const int MaxNoteLength = 2_000;

    /// <summary>Longest <c>reason</c> (single line).</summary>
    public const int MaxReasonLength = 500;

    /// <summary>Longest error <c>code</c>.</summary>
    public const int MaxCodeLength = 64;

    /// <summary>Longest error <c>message</c> (single line).</summary>
    public const int MaxMessageLength = 2_000;

    /// <summary>Wire names of the message types.</summary>
    public static class MessageTypes
    {
        /// <summary>Session -> Folio, first: <c>{session, name, cwd, client, protocol?, root?}</c>. <c>root</c> (protocol 3) is the
        /// session's project root (ADR 0847: the main working tree of its git repository, else its Beads project folder), a fully
        /// qualified path; Folio shows it and groups by it, and never opens, resolves or follows it.</summary>
        public const string Hello = "hello";

        /// <summary>Folio -> session, the answer to <see cref="Hello"/>: <c>{protocol}</c>.</summary>
        public const string Welcome = "welcome";

        /// <summary>Session -> Folio: <c>{session, id, kind, title, body?, options?, recommend?, because?, priority?, multiSelect?,
        /// status?, assumption?}</c>. <c>status</c> (protocol 2) is <c>open</c> (the default) or <c>assumed</c>: the session went
        /// ahead on a guess, given in <c>assumption</c> (single line, at most <see cref="MaxAssumptionLength"/>; only with
        /// <c>assumed</c>).</summary>
        public const string ItemAdd = "item.add";

        /// <summary>Session -> Folio: <c>{session, id}</c> plus any of the fields of <see cref="ItemAdd"/> that changed.</summary>
        public const string ItemUpdate = "item.update";

        /// <summary>Session -> Folio: <c>{session, id, reason}</c>.</summary>
        public const string ItemRemove = "item.remove";

        /// <summary>Folio -> session: <c>{session, id, text?, choices?, asCorrection?}</c>, only what the person typed or chose.
        /// <c>asCorrection: true</c> (protocol 2; absent otherwise, never <c>false</c>) says the person confirmed that this answer
        /// corrects a guess the session already went ahead with (an item whose <c>status</c> was <c>assumed</c>); only the person's
        /// "Send as a correction" sets it.</summary>
        public const string Answer = "answer";

        /// <summary>Session -> Folio: <c>{id, session?}</c>, the answer reached the session.</summary>
        public const string AnswerDelivered = "answer.delivered";

        /// <summary>Session -> Folio: <c>{id, reason, session?}</c>, the answer could not be given to the session.</summary>
        public const string AnswerFailed = "answer.failed";

        /// <summary>Session -> Folio: <c>{session}</c>, the session ends.</summary>
        public const string Bye = "bye";

        /// <summary>Folio or the bridge -> session: <c>{code, message, id?}</c>.</summary>
        public const string Error = "error";

        /// <summary>Folio -> session, protocol 2 and later, only before <see cref="Welcome"/>: <c>{reason, message}</c>. The hello
        /// is held (for example <c>reason: "permission"</c>: Folio asks the person whether this session may connect); a
        /// <c>welcome</c> or an <c>error</c> follows. Sent at most once per hello.</summary>
        public const string Waiting = "waiting";

        /// <summary>Session -> Folio, protocol 2 and later: <c>{session, state, report?, at?}</c>. What the session is doing now
        /// (<c>state</c>: <c>working</c>, <c>waitingOnYou</c> or <c>idle</c>) and its last report (multi-line display text, at
        /// most <see cref="MaxReportLength"/>), as of <c>at</c> (ISO 8601 with <c>Z</c> or an offset). Each one replaces the
        /// previous one; Folio shows the text only (never interprets it, follows it or passes it on) and passes on at most one per
        /// <see cref="StatusMinInterval"/> (latest wins).</summary>
        public const string SessionStatus = "session.status";
    }

    /// <summary>Values of <c>error.code</c>. A receiver that does not know a code treats it as a refusal of the message it names.</summary>
    public static class ErrorCodes
    {
        /// <summary>The line is not one JSON object of the expected shape (bad JSON, bad UTF-8, a wrong value type, a duplicate field).</summary>
        public const string Malformed = "malformed";

        /// <summary>The line is longer than <see cref="MaxLineBytes"/>.</summary>
        public const string LineTooLong = "lineTooLong";

        /// <summary>The <c>type</c> is not one this side accepts.</summary>
        public const string UnknownType = "unknownType";

        /// <summary>A field is missing, not allowed for the type, too long, or holds characters that are not allowed.</summary>
        public const string Invalid = "invalid";

        /// <summary>A message arrived before <c>hello</c>, or a second <c>hello</c> arrived.</summary>
        public const string HelloFirst = "helloFirst";

        /// <summary>The message names another session than the connection's <c>hello</c>.</summary>
        public const string WrongSession = "wrongSession";

        /// <summary><c>hello.protocol</c> is not a version this build speaks.</summary>
        public const string UnsupportedProtocol = "unsupportedProtocol";

        /// <summary>No Folio could be reached or started.</summary>
        public const string FolioUnavailable = "folioUnavailable";

        /// <summary>The running Folio does not accept sessions (too old, or the Inbox is not available in it).</summary>
        public const string InboxUnavailable = "inboxUnavailable";

        /// <summary>The connection to Folio was lost; the bridge exits.</summary>
        public const string Disconnected = "disconnected";

        /// <summary>Another live connection already uses this session id.</summary>
        public const string SessionInUse = "sessionInUse";

        /// <summary>Folio holds as many sessions as it accepts.</summary>
        public const string TooManySessions = "tooManySessions";

        /// <summary>The session holds as many items as Folio accepts.</summary>
        public const string TooManyItems = "tooManyItems";

        /// <summary><c>item.add</c> used an id that is open already.</summary>
        public const string DuplicateItem = "duplicateItem";

        /// <summary>The message names an item (or an answer) Folio does not have.</summary>
        public const string UnknownItem = "unknownItem";

        /// <summary>The person switched this connector off in Folio (Settings > Connections, ADR 0841, 0844): Folio refuses the
        /// session's hello, and a live session gets this error before its connection is closed.</summary>
        public const string ConnectorOff = "connectorOff";
    }
}

/// <summary>What an item is (<c>kind</c>): <c>question</c>, <c>task</c> or <c>note</c>.</summary>
public enum InboxItemKind
{
    /// <summary>Something the session asks the person; it can be answered.</summary>
    Question,

    /// <summary>Something only the person can do; it can be answered (done, cannot do, a remark).</summary>
    Task,

    /// <summary>Information only; it can still be answered with a remark.</summary>
    Note,
}

/// <summary>How urgent an item is (<c>priority</c>); <c>medium</c> when not given.</summary>
public enum InboxPriority
{
    /// <summary><c>low</c>.</summary>
    Low,

    /// <summary><c>medium</c> (the default).</summary>
    Medium,

    /// <summary><c>high</c>.</summary>
    High,
}

/// <summary>Whether an item still waits for its answer (<c>status</c>, protocol 2): <c>open</c> (the default) or <c>assumed</c>.</summary>
public enum InboxItemStatus
{
    /// <summary><c>open</c>: the session has not gone ahead without the answer.</summary>
    Open,

    /// <summary><c>assumed</c>: the session did not wait and went ahead on a guess (the item's <c>assumption</c>); an answer to it is
    /// a correction the session must reconcile, so the person confirms before it is sent.</summary>
    Assumed,
}

/// <summary>What a session is doing (<c>session.status</c> <c>state</c>).</summary>
public enum SessionState
{
    /// <summary><c>working</c>: the session is busy on its task.</summary>
    Working,

    /// <summary><c>waitingOnYou</c>: the session cannot go on until the person does or answers something.</summary>
    WaitingOnYou,

    /// <summary><c>idle</c>: the session has nothing to do.</summary>
    Idle,
}

/// <summary>Which way a message travels; each direction accepts its own closed set of types.</summary>
public enum SessionBridgeDirection
{
    /// <summary>From a session (the mod, through the bridge) to Folio: hello, item.add, item.update, item.remove,
    /// answer.delivered, answer.failed, session.status (protocol 2), bye.</summary>
    ToFolio,

    /// <summary>From Folio (or the bridge itself) to a session: welcome, answer, error, waiting.</summary>
    ToSession,
}
