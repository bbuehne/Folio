using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Folio.Core.SessionBridge;

/// <summary>The outcome of <see cref="SessionBridgeCodec.Parse(ReadOnlySpan{byte}, SessionBridgeDirection)"/>: exactly one of
/// <see cref="Message"/> and <see cref="Error"/> is set.</summary>
public sealed record SessionParseResult(SessionMessage? Message, SessionError? Error)
{
    /// <summary>True when the line was a valid message.</summary>
    public bool IsValid => Message is not null;
}

/// <summary>
/// Reads and writes session bridge messages (ADR 0840) as single-line JSON objects. <see cref="Parse(ReadOnlySpan{byte}, SessionBridgeDirection)"/>
/// is strict (see <see cref="SessionBridgeProtocol"/>) and never throws for bad input: it returns an <c>error</c> message to send
/// back instead. <see cref="Serialize"/> writes one line without the line end, and refuses (throws) a message that its own
/// parser would refuse, so nothing invalid is ever written.
/// </summary>
public static partial class SessionBridgeCodec
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    // Fields each type allows (besides "type"); required ones are checked per type below.
    private static readonly Dictionary<string, string[]> AllowedFields = new(StringComparer.Ordinal)
    {
        [SessionBridgeProtocol.MessageTypes.Hello] = ["session", "name", "cwd", "client", "protocol", "root"],
        [SessionBridgeProtocol.MessageTypes.Welcome] = ["protocol"],
        [SessionBridgeProtocol.MessageTypes.ItemAdd] =
            ["session", "id", "kind", "title", "body", "options", "recommend", "because", "priority", "multiSelect", "status", "assumption"],
        [SessionBridgeProtocol.MessageTypes.ItemUpdate] =
            ["session", "id", "kind", "title", "body", "options", "recommend", "because", "priority", "multiSelect", "status", "assumption"],
        [SessionBridgeProtocol.MessageTypes.ItemRemove] = ["session", "id", "reason"],
        [SessionBridgeProtocol.MessageTypes.Answer] = ["session", "id", "text", "choices", "asCorrection"],
        [SessionBridgeProtocol.MessageTypes.AnswerDelivered] = ["id", "session"],
        [SessionBridgeProtocol.MessageTypes.AnswerFailed] = ["id", "reason", "session"],
        [SessionBridgeProtocol.MessageTypes.Bye] = ["session"],
        [SessionBridgeProtocol.MessageTypes.Error] = ["code", "message", "id"],
        [SessionBridgeProtocol.MessageTypes.Waiting] = ["reason", "message"],
        [SessionBridgeProtocol.MessageTypes.SessionStatus] = ["session", "state", "report", "at"],
    };

    /// <summary>The direction a message type travels in, or null for a type that does not exist.</summary>
    public static SessionBridgeDirection? DirectionOf(string type) => type switch
    {
        SessionBridgeProtocol.MessageTypes.Hello or SessionBridgeProtocol.MessageTypes.ItemAdd or SessionBridgeProtocol.MessageTypes.ItemUpdate
            or SessionBridgeProtocol.MessageTypes.ItemRemove or SessionBridgeProtocol.MessageTypes.AnswerDelivered
            or SessionBridgeProtocol.MessageTypes.AnswerFailed or SessionBridgeProtocol.MessageTypes.Bye
            or SessionBridgeProtocol.MessageTypes.SessionStatus => SessionBridgeDirection.ToFolio,
        SessionBridgeProtocol.MessageTypes.Welcome or SessionBridgeProtocol.MessageTypes.Answer or SessionBridgeProtocol.MessageTypes.Error
            or SessionBridgeProtocol.MessageTypes.Waiting
            => SessionBridgeDirection.ToSession,
        _ => null,
    };

    /// <summary>Parses one line (UTF-8, without the line end) travelling in <paramref name="direction"/>.</summary>
    public static SessionParseResult Parse(ReadOnlySpan<byte> utf8Line, SessionBridgeDirection direction)
    {
        if (utf8Line.Length > SessionBridgeProtocol.MaxLineBytes)
        {
            return Fail(SessionBridgeProtocol.ErrorCodes.LineTooLong, $"The line is longer than {SessionBridgeProtocol.MaxLineBytes} bytes.");
        }

        try
        {
            StrictUtf8.GetCharCount(utf8Line);
        }
        catch (DecoderFallbackException)
        {
            return Fail(SessionBridgeProtocol.ErrorCodes.Malformed, "The line is not valid UTF-8.");
        }

        SessionWire? wire;
        try
        {
            wire = JsonSerializer.Deserialize(utf8Line, SessionWireContext.Default.SessionWire);
        }
        catch (JsonException ex)
        {
            return Fail(SessionBridgeProtocol.ErrorCodes.Malformed, "The line is not a valid message: " + OneLine(ex.Message, 300));
        }

        if (wire is null)
        {
            return Fail(SessionBridgeProtocol.ErrorCodes.Malformed, "The line is not a JSON object.");
        }

        return Validate(wire, direction);
    }

    /// <summary>Parses one line given as text.</summary>
    public static SessionParseResult Parse(string line, SessionBridgeDirection direction)
    {
        ArgumentNullException.ThrowIfNull(line);
        return Parse(Encoding.UTF8.GetBytes(line), direction);
    }

    // Towards Folio the text is written as it is (folio-0pk): escaped, a line within the limit could grow past it on the way through
    // the relay. Only characters outside the basic plane (emoji) and a few separators are still escaped. Towards the session every
    // non-ASCII character stays escaped, so a reader that splits standard output anywhere never cuts one in two.
    private static readonly SessionWireContext ToFolioContext = new(new JsonSerializerOptions(SessionWireContext.Default.Options)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    /// <summary>Writes <paramref name="message"/> as one line of JSON (no line end). A message to the session has non-ASCII and
    /// HTML-sensitive characters escaped; one to Folio keeps them.</summary>
    /// <exception cref="ArgumentException">The message is not valid (it would be refused by <see cref="Parse(ReadOnlySpan{byte}, SessionBridgeDirection)"/>).</exception>
    public static string Serialize(SessionMessage message) => Encoding.UTF8.GetString(SerializeToUtf8(message));

    /// <summary><see cref="Serialize"/> as UTF-8 bytes.</summary>
    /// <exception cref="ArgumentException">The message is not valid.</exception>
    /// <exception cref="SessionMessageTooLongException">The line would be longer than the protocol allows.</exception>
    public static byte[] SerializeToUtf8(SessionMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        SessionBridgeDirection direction = DirectionOf(message.Type)!.Value;
        SessionWireContext context = direction == SessionBridgeDirection.ToFolio ? ToFolioContext : SessionWireContext.Default;
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(ToWire(message), context.SessionWire);
        if (bytes.Length > SessionBridgeProtocol.MaxLineBytes)
        {
            throw new SessionMessageTooLongException(
                $"The '{message.Type}' message is longer than {SessionBridgeProtocol.MaxLineBytes} bytes.", nameof(message));
        }

        SessionParseResult check = Parse(bytes, direction);
        return check.IsValid
            ? bytes
            : throw new ArgumentException($"The '{message.Type}' message is not valid: {check.Error!.Message}", nameof(message));
    }

    /// <summary>An <c>error</c> message whose text is made safe to send: one line, cut to the allowed length; the id is kept only
    /// when it is a valid id.</summary>
    public static SessionError Error(string code, string message, string? id = null) =>
        new(code, OneLine(message, SessionBridgeProtocol.MaxMessageLength), id is not null && IsId(id) ? id : null);

    /// <summary>True when <paramref name="value"/> is a valid session or item id.</summary>
    public static bool IsId(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > SessionBridgeProtocol.MaxIdLength)
        {
            return false;
        }

        foreach (char c in value)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or ':' or '-'))
            {
                return false;
            }
        }

        return true;
    }

    private static SessionParseResult Validate(SessionWire w, SessionBridgeDirection direction)
    {
        if (w.Type is null)
        {
            return Fail(SessionBridgeProtocol.ErrorCodes.Invalid, "The message has no 'type'.", w.Id);
        }

        if (DirectionOf(w.Type) is not { } typeDirection || typeDirection != direction)
        {
            return Fail(
                SessionBridgeProtocol.ErrorCodes.UnknownType,
                $"The type '{OneLine(w.Type, 64)}' is not accepted here.",
                w.Id);
        }

        string[] allowed = AllowedFields[w.Type];
        foreach ((string name, bool present) in Present(w))
        {
            if (present && Array.IndexOf(allowed, name) < 0)
            {
                return Fail(SessionBridgeProtocol.ErrorCodes.Invalid, $"The field '{name}' is not allowed in '{w.Type}'.", w.Id);
            }
        }

        try
        {
            SessionMessage message = w.Type switch
            {
                SessionBridgeProtocol.MessageTypes.Hello => Hello(w),
                SessionBridgeProtocol.MessageTypes.Welcome => new SessionWelcome(
                    w.Protocol is { } wp and >= 1 ? wp : throw new FieldException("'protocol' is required and must be 1 or greater.")),
                SessionBridgeProtocol.MessageTypes.ItemAdd => ItemAdd(w),
                SessionBridgeProtocol.MessageTypes.ItemUpdate => ItemUpdate(w),
                SessionBridgeProtocol.MessageTypes.ItemRemove => new SessionItemRemove(
                    RequiredId(w.Session, "session"),
                    RequiredId(w.Id, "id"),
                    RequiredText(w.Reason, "reason", SessionBridgeProtocol.MaxReasonLength)),
                SessionBridgeProtocol.MessageTypes.Answer => Answer(w),
                SessionBridgeProtocol.MessageTypes.AnswerDelivered => new SessionAnswerDelivered(
                    RequiredId(w.Id, "id"),
                    w.Session is null ? null : RequiredId(w.Session, "session")),
                SessionBridgeProtocol.MessageTypes.AnswerFailed => new SessionAnswerFailed(
                    RequiredId(w.Id, "id"),
                    RequiredText(w.Reason, "reason", SessionBridgeProtocol.MaxReasonLength),
                    w.Session is null ? null : RequiredId(w.Session, "session")),
                SessionBridgeProtocol.MessageTypes.Bye => new SessionBye(RequiredId(w.Session, "session")),
                SessionBridgeProtocol.MessageTypes.Error => new SessionError(
                    RequiredCode(w.Code),
                    RequiredText(w.Message, "message", SessionBridgeProtocol.MaxMessageLength),
                    w.Id is null ? null : RequiredId(w.Id, "id")),
                SessionBridgeProtocol.MessageTypes.Waiting => new SessionWaiting(
                    RequiredCode(w.Reason, "reason"),
                    RequiredText(w.Message, "message", SessionBridgeProtocol.MaxMessageLength)),
                SessionBridgeProtocol.MessageTypes.SessionStatus => new SessionStatus(
                    RequiredId(w.Session, "session"),
                    w.State is null ? throw new FieldException("'state' is required.") : ParseState(w.State),
                    OptionalBlock(w.Report, "report", SessionBridgeProtocol.MaxReportLength),
                    w.At is null ? null : ParseTimestamp(w.At)),
                _ => throw new FieldException($"The type '{w.Type}' is not known."),
            };
            return new SessionParseResult(message, null);
        }
        catch (FieldException ex)
        {
            return Fail(SessionBridgeProtocol.ErrorCodes.Invalid, $"'{w.Type}': {ex.Message}", w.Id);
        }
    }

    private static SessionHello Hello(SessionWire w)
    {
        int? protocol = w.Protocol is { } p ? (p >= 1 ? p : throw new FieldException("'protocol' must be 1 or greater.")) : null;
        return new SessionHello(
            RequiredId(w.Session, "session"),
            RequiredText(w.Name, "name", SessionBridgeProtocol.MaxNameLength),
            RequiredText(w.Cwd, "cwd", SessionBridgeProtocol.MaxCwdLength),
            RequiredText(w.Client, "client", SessionBridgeProtocol.MaxClientLength),
            protocol,
            Root(w.Root, protocol ?? SessionBridgeProtocol.MinVersion));
    }

    // The session's project root (ADR 0847): single-line text that is a fully qualified path, and only in a hello of the version
    // that has it (an older reader would refuse the field, so a session that said an older version must not send it).
    private static string? Root(string? value, int version)
    {
        if (value is null)
        {
            return null;
        }

        if (version < SessionBridgeProtocol.RootVersion)
        {
            throw new FieldException($"'root' needs protocol {SessionBridgeProtocol.RootVersion} or later; the hello said {version}.");
        }

        string root = RequiredText(value, "root", SessionBridgeProtocol.MaxRootLength);
        return Path.IsPathFullyQualified(root) ? root : throw new FieldException("'root' must be a fully qualified path.");
    }

    private static SessionItemAdd ItemAdd(SessionWire w)
    {
        InboxItemStatus status = w.Status is null ? InboxItemStatus.Open : ParseStatus(w.Status);
        return new SessionItemAdd(
            RequiredId(w.Session, "session"),
            RequiredId(w.Id, "id"),
            w.Kind is null ? throw new FieldException("'kind' is required.") : ParseKind(w.Kind),
            RequiredText(w.Title, "title", SessionBridgeProtocol.MaxTitleLength),
            OptionalBlock(w.Body, "body", SessionBridgeProtocol.MaxBodyLength),
            Options(w.Options, "options", SessionBridgeProtocol.MaxOptionLength) ?? [],
            OptionalBlock(w.Recommend, "recommend", SessionBridgeProtocol.MaxNoteLength),
            OptionalBlock(w.Because, "because", SessionBridgeProtocol.MaxNoteLength),
            w.Priority is null ? InboxPriority.Medium : ParsePriority(w.Priority),
            w.MultiSelect ?? false,
            status,
            Assumption(w.Assumption, status));
    }

    private static SessionItemUpdate ItemUpdate(SessionWire w)
    {
        InboxItemStatus? status = w.Status is null ? null : ParseStatus(w.Status);
        return new SessionItemUpdate(
            RequiredId(w.Session, "session"),
            RequiredId(w.Id, "id"),
            w.Kind is null ? null : ParseKind(w.Kind),
            w.Title is null ? null : RequiredText(w.Title, "title", SessionBridgeProtocol.MaxTitleLength),
            OptionalBlock(w.Body, "body", SessionBridgeProtocol.MaxBodyLength),
            Options(w.Options, "options", SessionBridgeProtocol.MaxOptionLength),
            OptionalBlock(w.Recommend, "recommend", SessionBridgeProtocol.MaxNoteLength),
            OptionalBlock(w.Because, "because", SessionBridgeProtocol.MaxNoteLength),
            w.Priority is null ? null : ParsePriority(w.Priority),
            w.MultiSelect,
            status,
            Assumption(w.Assumption, status));
    }

    // What the session went ahead with: single-line display text, and only on an item that is (add) or stays or becomes (update)
    // assumed. An open item has no assumption, so "status: open" with one is a contradiction and refused.
    private static string? Assumption(string? value, InboxItemStatus? status)
    {
        if (value is null)
        {
            return null;
        }

        if (status is InboxItemStatus.Open)
        {
            throw new FieldException("'assumption' is allowed only with 'status' assumed.");
        }

        return RequiredText(value, "assumption", SessionBridgeProtocol.MaxAssumptionLength);
    }

    private static SessionAnswer Answer(SessionWire w)
    {
        string? text = OptionalBlock(w.Text, "text", SessionBridgeProtocol.MaxBodyLength);
        IReadOnlyList<string> choices = Options(w.Choices, "choices", SessionBridgeProtocol.MaxOptionLength) ?? [];
        if (string.IsNullOrWhiteSpace(text) && choices.Count == 0)
        {
            throw new FieldException("an answer needs 'text' or at least one of 'choices'.");
        }

        // The flag is either there and true or absent: "false" would be a second way to say "not a correction".
        if (w.AsCorrection is false)
        {
            throw new FieldException("'asCorrection' is either true or absent.");
        }

        return new SessionAnswer(
            RequiredId(w.Session, "session"), RequiredId(w.Id, "id"), string.IsNullOrEmpty(text) ? null : text, choices, w.AsCorrection is true);
    }

    private static IEnumerable<(string Name, bool Present)> Present(SessionWire w) =>
    [
        ("session", w.Session is not null),
        ("name", w.Name is not null),
        ("cwd", w.Cwd is not null),
        ("client", w.Client is not null),
        ("protocol", w.Protocol is not null),
        ("root", w.Root is not null),
        ("id", w.Id is not null),
        ("kind", w.Kind is not null),
        ("title", w.Title is not null),
        ("body", w.Body is not null),
        ("options", w.Options is not null),
        ("recommend", w.Recommend is not null),
        ("because", w.Because is not null),
        ("priority", w.Priority is not null),
        ("multiSelect", w.MultiSelect is not null),
        ("text", w.Text is not null),
        ("choices", w.Choices is not null),
        ("reason", w.Reason is not null),
        ("code", w.Code is not null),
        ("message", w.Message is not null),
        ("state", w.State is not null),
        ("report", w.Report is not null),
        ("at", w.At is not null),
        ("status", w.Status is not null),
        ("assumption", w.Assumption is not null),
        ("asCorrection", w.AsCorrection is not null),
    ];

    private static string RequiredId(string? value, string field) =>
        value is null ? throw new FieldException($"'{field}' is required.")
        : IsId(value) ? value
        : throw new FieldException($"'{field}' must be 1 to {SessionBridgeProtocol.MaxIdLength} of the characters A-Z a-z 0-9 . _ : -");

    private static string RequiredCode(string? value, string field = "code") =>
        value is { Length: > 0 and <= SessionBridgeProtocol.MaxCodeLength } && value.All(char.IsAsciiLetterOrDigit)
            ? value
            : throw new FieldException($"'{field}' is required: 1 to {SessionBridgeProtocol.MaxCodeLength} ASCII letters or digits.");

    // A single-line display string: not empty or blank, no control or bidirectional override characters, at most max chars.
    private static string RequiredText(string? value, string field, int max)
    {
        if (value is null)
        {
            throw new FieldException($"'{field}' is required.");
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new FieldException($"'{field}' must not be empty.");
        }

        CheckText(value, field, max, multiLine: false);
        return value;
    }

    // A multi-line display string (line breaks and tabs allowed); null stays null.
    private static string? OptionalBlock(string? value, string field, int max)
    {
        if (value is not null)
        {
            CheckText(value, field, max, multiLine: true);
        }

        return value;
    }

    private static string[]? Options(string?[]? values, string field, int maxLength)
    {
        if (values is null)
        {
            return null;
        }

        if (values.Length > SessionBridgeProtocol.MaxOptions)
        {
            throw new FieldException($"'{field}' has more than {SessionBridgeProtocol.MaxOptions} entries.");
        }

        var result = new string[values.Length];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < values.Length; i++)
        {
            result[i] = RequiredText(values[i], $"{field}[{i}]", maxLength);
            if (!seen.Add(result[i]))
            {
                throw new FieldException($"'{field}' lists '{OneLine(result[i], 60)}' twice.");
            }
        }

        return result;
    }

    private static void CheckText(string value, string field, int max, bool multiLine)
    {
        if (value.Length > max)
        {
            throw new FieldException($"'{field}' is longer than {max} characters.");
        }

        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    i++;
                    continue;
                }

                throw new FieldException($"'{field}' holds a broken surrogate pair.");
            }

            if (char.IsLowSurrogate(c))
            {
                throw new FieldException($"'{field}' holds a broken surrogate pair.");
            }

            if (char.IsControl(c) && !(multiLine && c is '\n' or '\r' or '\t'))
            {
                throw new FieldException($"'{field}' holds a control character (U+{(int)c:X4}).");
            }

            if (IsBidiControl(c))
            {
                throw new FieldException($"'{field}' holds a bidirectional formatting character (U+{(int)c:X4}).");
            }
        }
    }

    // Embedding, override and isolate controls: they can make shown text read differently from what it is.
    private static bool IsBidiControl(char c) => c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069';

    private static InboxItemKind ParseKind(string value) => value switch
    {
        "question" => InboxItemKind.Question,
        "task" => InboxItemKind.Task,
        "note" => InboxItemKind.Note,
        _ => throw new FieldException($"'kind' must be question, task or note, not '{OneLine(value, 40)}'."),
    };

    private static InboxPriority ParsePriority(string value) => value switch
    {
        "low" => InboxPriority.Low,
        "medium" => InboxPriority.Medium,
        "high" => InboxPriority.High,
        _ => throw new FieldException($"'priority' must be low, medium or high, not '{OneLine(value, 40)}'."),
    };

    private static InboxItemStatus ParseStatus(string value) => value switch
    {
        "open" => InboxItemStatus.Open,
        "assumed" => InboxItemStatus.Assumed,
        _ => throw new FieldException($"'status' must be open or assumed, not '{OneLine(value, 40)}'."),
    };

    private static string ToWire(InboxItemStatus status) => status switch
    {
        InboxItemStatus.Open => "open",
        InboxItemStatus.Assumed => "assumed",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    private static SessionState ParseState(string value) => value switch
    {
        "working" => SessionState.Working,
        "waitingOnYou" => SessionState.WaitingOnYou,
        "idle" => SessionState.Idle,
        _ => throw new FieldException($"'state' must be working, waitingOnYou or idle, not '{OneLine(value, 40)}'."),
    };

    // ISO 8601 date and time in the Gregorian calendar, with seconds, at most 7 fraction digits, and Z or an offset: a time
    // without a zone would be read in Folio's zone, not the session's, so it is refused.
    private static DateTimeOffset ParseTimestamp(string value)
    {
        if (value.Length > SessionBridgeProtocol.MaxTimestampLength || !TimestampPattern().IsMatch(value)
            || !DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset at))
        {
            throw new FieldException("'at' must be an ISO 8601 date and time with Z or an offset, e.g. 2026-12-18T10:15:00Z.");
        }

        return at;
    }

    [GeneratedRegex(@"\A[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,7})?(Z|[+-][0-9]{2}:[0-9]{2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex TimestampPattern();

    private static string ToWire(DateTimeOffset at) =>
        at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture);

    private static string ToWire(SessionState state) => state switch
    {
        SessionState.Working => "working",
        SessionState.WaitingOnYou => "waitingOnYou",
        SessionState.Idle => "idle",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, null),
    };

    private static string ToWire(InboxItemKind kind) => kind switch
    {
        InboxItemKind.Question => "question",
        InboxItemKind.Task => "task",
        InboxItemKind.Note => "note",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private static string ToWire(InboxPriority priority) => priority switch
    {
        InboxPriority.Low => "low",
        InboxPriority.Medium => "medium",
        InboxPriority.High => "high",
        _ => throw new ArgumentOutOfRangeException(nameof(priority), priority, null),
    };

    private static SessionWire ToWire(SessionMessage message) => message switch
    {
        SessionHello m => new SessionWire { Type = m.Type, Session = m.Session, Name = m.Name, Cwd = m.Cwd, Client = m.Client, Protocol = m.Protocol, Root = m.Root },
        SessionWelcome m => new SessionWire { Type = m.Type, Protocol = m.Protocol },
        SessionItemAdd m => new SessionWire
        {
            Type = m.Type, Session = m.Session, Id = m.Id, Kind = ToWire(m.Kind), Title = m.Title, Body = m.Body,
            Options = m.Options is { Count: > 0 } o ? [.. o] : null, Recommend = m.Recommend, Because = m.Because,
            Priority = ToWire(m.Priority), MultiSelect = m.MultiSelect ? true : null,
            // "open" is the default and is left out, so an open item reads the same as in protocol 1.
            Status = m.Status is InboxItemStatus.Open ? null : ToWire(m.Status), Assumption = m.Assumption,
        },
        SessionItemUpdate m => new SessionWire
        {
            Type = m.Type, Session = m.Session, Id = m.Id, Kind = m.Kind is { } k ? ToWire(k) : null, Title = m.Title, Body = m.Body,
            Options = m.Options is { } o ? [.. o] : null, Recommend = m.Recommend, Because = m.Because,
            Priority = m.Priority is { } p ? ToWire(p) : null, MultiSelect = m.MultiSelect,
            Status = m.Status is { } s ? ToWire(s) : null, Assumption = m.Assumption,
        },
        SessionItemRemove m => new SessionWire { Type = m.Type, Session = m.Session, Id = m.Id, Reason = m.Reason },
        SessionAnswer m => new SessionWire
        {
            Type = m.Type, Session = m.Session, Id = m.Id, Text = m.Text, Choices = m.Choices is { Count: > 0 } c ? [.. c] : null,
            AsCorrection = m.AsCorrection ? true : null,
        },
        SessionAnswerDelivered m => new SessionWire { Type = m.Type, Id = m.Id, Session = m.Session },
        SessionAnswerFailed m => new SessionWire { Type = m.Type, Id = m.Id, Reason = m.Reason, Session = m.Session },
        SessionBye m => new SessionWire { Type = m.Type, Session = m.Session },
        SessionError m => new SessionWire { Type = m.Type, Code = m.Code, Message = m.Message, Id = m.Id },
        SessionWaiting m => new SessionWire { Type = m.Type, Reason = m.Reason, Message = m.Message },
        SessionStatus m => new SessionWire
        {
            Type = m.Type, Session = m.Session, State = ToWire(m.State), Report = m.Report, At = m.At is { } at ? ToWire(at) : null,
        },
        _ => throw new ArgumentException($"Unknown message type {message.GetType().Name}.", nameof(message)),
    };

    private static SessionParseResult Fail(string code, string message, string? id = null) => new(null, Error(code, message, id));

    // Text of our own error messages, made single-line and short: control characters become spaces.
    private static string OneLine(string text, int max)
    {
        var builder = new StringBuilder(Math.Min(text.Length, max + 1));
        foreach (char c in text)
        {
            if (builder.Length >= max - 1)
            {
                builder.Append('…');
                break;
            }

            builder.Append(char.IsControl(c) || IsBidiControl(c) || char.IsSurrogate(c) ? ' ' : c);
        }

        string result = builder.ToString().Trim();
        return result.Length == 0 ? "(no message)" : result;
    }

    private sealed class FieldException(string message) : Exception(message);
}

/// <summary>The flat wire shape of every message (one optional property per field name).</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class SessionWire
{
    public string? Type { get; init; }

    public string? Session { get; init; }

    public string? Name { get; init; }

    public string? Cwd { get; init; }

    public string? Client { get; init; }

    public int? Protocol { get; init; }

    public string? Root { get; init; }

    public string? Id { get; init; }

    public string? Kind { get; init; }

    public string? Title { get; init; }

    public string? Body { get; init; }

    public string?[]? Options { get; init; }

    public string? Recommend { get; init; }

    public string? Because { get; init; }

    public string? Priority { get; init; }

    public bool? MultiSelect { get; init; }

    public string? Text { get; init; }

    public string?[]? Choices { get; init; }

    public string? Reason { get; init; }

    public string? Code { get; init; }

    public string? Message { get; init; }

    public string? State { get; init; }

    public string? Report { get; init; }

    public string? At { get; init; }

    public string? Status { get; init; }

    public string? Assumption { get; init; }

    public bool? AsCorrection { get; init; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    AllowDuplicateProperties = false,
    MaxDepth = 4)]
[JsonSerializable(typeof(SessionWire))]
internal sealed partial class SessionWireContext : JsonSerializerContext;
