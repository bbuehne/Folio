using System.Text.Json.Serialization;

namespace Folio.Core.Comments;

/// <summary>The limits of review comments (ADR 0869). Lengths are UTF-16 code units, line ends counted as one.</summary>
public static class CommentLimits
{
    /// <summary>Longest text of a comment or a reply.</summary>
    public const int MaxTextLength = 4000;

    /// <summary>Longest passage an anchor keeps whole; of a longer one it keeps the first and the last half of this.</summary>
    public const int MaxQuoteLength = 2000;

    /// <summary>Longest text kept before and after the passage.</summary>
    public const int ContextLength = 200;

    /// <summary>Most comments for one document.</summary>
    public const int MaxCommentsPerFile = 200;

    /// <summary>Most replies to one comment.</summary>
    public const int MaxRepliesPerComment = 50;

    /// <summary>Longest name of an agent (<see cref="Ipc.ScreenshotConsent.CleanClientName"/> gives at most this, "…" included).</summary>
    public const int MaxAgentNameLength = Ipc.ScreenshotConsent.MaxClientNameLength + 1;
}

/// <summary>Who wrote a reply or resolved a comment.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CommentAuthorKind>))]
public enum CommentAuthorKind
{
    /// <summary>The person, in Folio.</summary>
    [JsonStringEnumMemberName("you")]
    You,

    /// <summary>An agent, through <c>folio mcp</c>.</summary>
    [JsonStringEnumMemberName("agent")]
    Agent,
}

/// <summary>The author of a reply or of a resolution.</summary>
/// <param name="Kind">The person or an agent.</param>
/// <param name="Name">The agent's MCP client name as the client gave it: a claim, not checked. Null for the person.</param>
public sealed record CommentAuthor(CommentAuthorKind Kind, string? Name = null)
{
    /// <summary>The person.</summary>
    public static CommentAuthor You { get; } = new(CommentAuthorKind.You);

    /// <summary>An agent that calls itself <paramref name="name"/>.</summary>
    public static CommentAuthor Agent(string name) => new(CommentAuthorKind.Agent, name);
}

/// <summary>
/// Where a comment belongs: the passage's own text and what stood around it, with line ends as <c>\n</c> (ADR 0869). Made by
/// <see cref="CommentAnchors.Create"/> and looked up by <see cref="CommentAnchors.Find"/>.
/// </summary>
public sealed record CommentAnchor
{
    /// <summary>The passage, or its first part when it is longer than <see cref="CommentLimits.MaxQuoteLength"/>.</summary>
    public required string Quote { get; init; }

    /// <summary>The last part of a passage too long to keep whole; otherwise null.</summary>
    public string? QuoteEnd { get; init; }

    /// <summary>SHA-256 of the whole passage when it is too long to keep whole, so a change in its middle is noticed; otherwise null.</summary>
    public string? Hash { get; init; }

    /// <summary>Length of the whole passage.</summary>
    public required int Length { get; init; }

    /// <summary>Up to <see cref="CommentLimits.ContextLength"/> characters before the passage. Shorter only at the start of the text.</summary>
    public required string Before { get; init; }

    /// <summary>Up to <see cref="CommentLimits.ContextLength"/> characters after the passage. Shorter only at the end of the text.</summary>
    public required string After { get; init; }

    /// <summary>First line of the passage when it was last known, 1-based.</summary>
    public required int StartLine { get; init; }

    /// <summary>Last line of the passage when it was last known, 1-based.</summary>
    public required int EndLine { get; init; }

    /// <summary>True when only the first and last part of the passage are kept.</summary>
    [JsonIgnore]
    public bool IsShortened => QuoteEnd is not null;

    /// <summary>The passage for display; the part left out of a long one is shown as "…" on a line of its own.</summary>
    [JsonIgnore]
    public string DisplayQuote => QuoteEnd is null ? Quote : Quote + "\n…\n" + QuoteEnd;
}

/// <summary>A reply to a comment. An agent's text is untrusted: show it as plain text, without links.</summary>
public sealed record CommentReply(CommentAuthor Author, string Text, DateTimeOffset Time);

/// <summary>Who resolved a comment, and when.</summary>
public sealed record CommentResolution(CommentAuthor By, DateTimeOffset Time);

/// <summary>A person's comment on a passage of a document.</summary>
public sealed record ReviewComment
{
    /// <summary>Folio's id: 12 lowercase hex characters, unique within the document.</summary>
    public required string Id { get; init; }

    /// <summary>What the person wrote.</summary>
    public required string Text { get; init; }

    /// <summary>When it was written (UTC).</summary>
    public required DateTimeOffset Time { get; init; }

    /// <summary>The passage.</summary>
    public required CommentAnchor Anchor { get; init; }

    /// <summary>Set when the comment is resolved; null while it is open.</summary>
    public CommentResolution? Resolution { get; init; }

    /// <summary>The replies, oldest first.</summary>
    public IReadOnlyList<CommentReply> Replies { get; init; } = [];

    /// <summary>True while nobody resolved it.</summary>
    [JsonIgnore]
    public bool IsOpen => Resolution is null;
}

/// <summary>How an operation of <see cref="CommentStore"/> ended.</summary>
public enum CommentStatus
{
    /// <summary>Done (also when there was nothing to change).</summary>
    Done = 0,

    /// <summary>No comment of that id for that file.</summary>
    NotFound,

    /// <summary>The path, anchor, text or name cannot be used; the reason says why.</summary>
    Invalid,

    /// <summary>The file usually holds secrets, or the user excluded it (<see cref="History.HistoryExclusions"/>): it takes no comments.</summary>
    Excluded,

    /// <summary>A limit of <see cref="CommentLimits"/> is reached.</summary>
    LimitReached,

    /// <summary>The stored comments are damaged. The file is left exactly as it is.</summary>
    Unreadable,

    /// <summary>The stored comments were written by a newer Folio. The file is left exactly as it is.</summary>
    NewerVersion,

    /// <summary>Another Folio process kept the comments busy for too long; nothing was changed. Try again.</summary>
    Busy,

    /// <summary>The file system refused (disk full, access denied), or the comments folder is a link. Nothing was changed.</summary>
    Failed,
}

/// <summary>One document's comments.</summary>
/// <param name="Status"><see cref="CommentStatus.Done"/>, also for a document without comments.</param>
/// <param name="Comments">In the order they were added.</param>
/// <param name="Revision">Changes whenever the stored comments change; empty when there are none. Compare for equality only.</param>
/// <param name="Reason">For a person, when <paramref name="Status"/> is not done.</param>
public sealed record CommentListResult(CommentStatus Status, IReadOnlyList<ReviewComment> Comments, string Revision, string? Reason);

/// <summary>A document that has comments.</summary>
public sealed record CommentedFile(string Path, IReadOnlyList<ReviewComment> Comments, string Revision);

/// <summary>The commented documents below a folder.</summary>
/// <param name="Status">Whether the store could be listed.</param>
/// <param name="Files">By path.</param>
/// <param name="Omitted">Documents below the folder left out because of the caller's limit.</param>
/// <param name="Unreadable">Comment files that could not be read. Which folder they belong to is not known.</param>
/// <param name="Reason">For a person, when <paramref name="Status"/> is not done.</param>
public sealed record CommentFolderResult(CommentStatus Status, IReadOnlyList<CommentedFile> Files, int Omitted, int Unreadable, string? Reason);

/// <summary>The outcome of a change to one comment.</summary>
/// <param name="Status">What happened.</param>
/// <param name="Comment">The comment as it is now stored (as it was, for a delete); null when the operation did not succeed.</param>
/// <param name="Reason">For a person or an agent, when <paramref name="Status"/> is not done.</param>
public sealed record CommentChangeResult(CommentStatus Status, ReviewComment? Comment, string? Reason)
{
    /// <summary>True when the operation was done.</summary>
    public bool Succeeded => Status == CommentStatus.Done;
}

/// <summary>The outcome of <see cref="CommentStore.DeleteAllAsync"/>.</summary>
/// <param name="Status"><see cref="CommentStatus.Failed"/> when something could not be deleted.</param>
/// <param name="FilesDeleted">Documents whose comments were deleted.</param>
/// <param name="Failures">Files that could not be deleted.</param>
/// <param name="Reason">For a person, when <paramref name="Status"/> is not done.</param>
public sealed record CommentDeleteAllResult(CommentStatus Status, int FilesDeleted, int Failures, string? Reason);

/// <summary>A range in a text: 1-based lines and columns, columns in UTF-16 code units, end exclusive (as the bridge's ranges, ADR 0015).</summary>
public readonly record struct CommentRange(int StartLine, int StartColumn, int EndLine, int EndColumn);

/// <summary>What <see cref="CommentAnchors.Find"/> found.</summary>
public enum AnchorState
{
    /// <summary>Neither the passage nor its surroundings can be placed. There is no range.</summary>
    Lost = 0,

    /// <summary>The passage is there, exactly.</summary>
    Found,

    /// <summary>The passage is gone, but the text around it is still there: the range is what stands between now, empty when it was deleted.</summary>
    Changed,
}

/// <summary>Where an anchor is in a text.</summary>
/// <param name="State">Found, changed or lost.</param>
/// <param name="Range">The place in the text as given (with its own line ends); null when lost.</param>
/// <param name="Start">Offset of the range's start in the text as given; -1 when lost.</param>
/// <param name="End">Offset of the range's end (exclusive) in the text as given; -1 when lost.</param>
/// <param name="Uncertain">The place is the best choice, but another one is possible.</param>
public sealed record AnchorMatch(AnchorState State, CommentRange? Range, int Start, int End, bool Uncertain)
{
    /// <summary>Nothing found.</summary>
    public static AnchorMatch Lost { get; } = new(AnchorState.Lost, null, -1, -1, false);
}
