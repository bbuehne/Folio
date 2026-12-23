using Folio.Core.Bridge.Protocol;
using Folio.Core.Comments;
using Folio.Core.Documents;

namespace Folio.ViewModels.Editor;

/// <summary>Whether there is a passage for a new comment, and if not, why (ADR 0869).</summary>
public enum CommentPassageStatus
{
    /// <summary>The page could not answer: it is loading, was closed, or the text kept changing. Trying again may help.</summary>
    NotReady = 0,

    /// <summary>There is a passage.</summary>
    Found,

    /// <summary>Nothing is selected in the rendered view.</summary>
    NoSelection,

    /// <summary>The caret is on a line without text.</summary>
    EmptyLine,

    /// <summary>The selected text of the rendered view has no place in the source.</summary>
    NoSource,

    /// <summary>The view has no passages: the CSV table, or a notice instead of a rendering.</summary>
    NotSupported,

    /// <summary>The rendered view of an HTML or LaTeX document, which Folio does not look into.</summary>
    IsolatedView,

    /// <summary>A diff covers the document.</summary>
    DiffOpen,

    /// <summary>An older version covers the document.</summary>
    VersionOpen,
}

/// <summary>The passage a new comment would be about: the answer of <see cref="BridgeSession.GetCommentPassageAsync"/>.</summary>
/// <param name="Status">Found, or why there is none.</param>
/// <param name="View">The view the person used last.</param>
/// <param name="Document">The text <paramref name="Range"/> is in; null without a passage.</param>
/// <param name="Range">The passage, never empty; null without a passage.</param>
public sealed record CommentPassage(CommentPassageStatus Status, EditPane View, TextDocument? Document = null, CommentRange? Range = null)
{
    /// <summary>What to tell the person when there is no passage; empty when there is one.</summary>
    public string Message => Status switch
    {
        CommentPassageStatus.Found => string.Empty,
        CommentPassageStatus.NoSelection => "Select some text first.",
        CommentPassageStatus.EmptyLine => "This line is empty. Select some text first.",
        CommentPassageStatus.NoSource => "The selected text is not in the document's source. Select other text.",
        CommentPassageStatus.NotSupported => "This view cannot take comments. Use the source view.",
        CommentPassageStatus.IsolatedView => "The rendered view of this format cannot take comments. Use the source view.",
        CommentPassageStatus.DiffOpen => "Close the comparison first.",
        CommentPassageStatus.VersionOpen => "Close the older version first.",
        _ => "The document is still loading or changing. Try again.",
    };
}

/// <summary>One comment for <see cref="BridgeSession.SetCommentMarks"/>.</summary>
/// <param name="Id">The comment's id (<see cref="ReviewComment.Id"/>).</param>
/// <param name="Match">Where <see cref="CommentAnchors.Find"/> found its passage. A lost one gets no mark.</param>
public sealed record PlacedComment(string Id, AnchorMatch Match);

/// <summary>The person activated a comment mark in the page.</summary>
/// <param name="ids">The comments of the mark, in document order; never empty.</param>
public sealed class CommentsActivatedEventArgs(IReadOnlyList<string> ids) : EventArgs
{
    /// <summary>The comments of the mark, in document order; never empty.</summary>
    public IReadOnlyList<string> Ids { get; } = ids;
}
