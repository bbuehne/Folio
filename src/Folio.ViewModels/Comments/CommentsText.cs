using System.Globalization;
using System.Text;
using Folio.Core.Comments;

namespace Folio.ViewModels.Comments;

/// <summary>The words of review comments (ADR 0869, third addendum): places, authors, times, failures, and the text for the clipboard.</summary>
internal static class CommentsText
{
    private const int ShortLength = 60;

    /// <summary>"Line 12" or "Lines 12 to 14". A range that ends at the start of a line does not include that line.</summary>
    public static string Lines(CommentRange range)
    {
        int last = range.EndColumn == 1 && range.EndLine > range.StartLine ? range.EndLine - 1 : range.EndLine;
        return Lines(range.StartLine, last);
    }

    public static string Lines(int first, int last) => last > first ? $"Lines {first} to {last}" : $"Line {first}";

    /// <summary>"You" or "Agent (name)". The name is what the agent's program calls itself: a claim, so the word Agent always stays.</summary>
    public static string Author(CommentAuthor author) =>
        author.Kind == CommentAuthorKind.You ? "You" : string.IsNullOrWhiteSpace(author.Name) ? "Agent" : $"Agent ({author.Name})";

    /// <summary>"14:02" today, "22 Dec 14:02" before that, with the year when it is another one.</summary>
    public static string Time(DateTimeOffset time, DateTimeOffset now)
    {
        DateTimeOffset local = time.ToLocalTime();
        DateTimeOffset today = now.ToLocalTime();
        string format = local.Date == today.Date ? "HH:mm" : local.Year == today.Year ? "d MMM HH:mm" : "d MMM yyyy HH:mm";
        return local.ToString(format, CultureInfo.CurrentCulture);
    }

    /// <summary>The first words of a text on one line, for names and messages.</summary>
    public static string Short(string text)
    {
        string line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (line.Length <= ShortLength)
        {
            return line;
        }

        int cut = ShortLength - 1;
        if (char.IsHighSurrogate(line[cut - 1]))
        {
            cut--;
        }

        return line[..cut].TrimEnd() + "…";
    }

    /// <summary>Why the store did not do something, in plain words; empty when it did.</summary>
    public static string Explain(CommentStatus status, string? reason) => status switch
    {
        CommentStatus.Done => string.Empty,
        CommentStatus.NotFound => "This comment was deleted somewhere else, so nothing was saved.",
        _ when !string.IsNullOrWhiteSpace(reason) => reason,
        CommentStatus.Invalid => "This text or passage cannot be used.",
        CommentStatus.Excluded => "Files with this name take no comments, because they usually hold secrets.",
        CommentStatus.LimitReached => "This file cannot take more comments. Delete some that are done.",
        CommentStatus.Unreadable => "The stored comments of this file are damaged. They are left as they are.",
        CommentStatus.NewerVersion => "The comments of this file were written by a newer version of Folio. They are left as they are.",
        CommentStatus.Busy => "Another program is changing the comments of this file. Nothing was changed. Try again.",
        _ => "The comments could not be saved.",
    };

    /// <summary>
    /// Copy Open Comments: the open comments of one document as plain text, for an agent that has no <c>folio mcp</c>. Every line of a
    /// passage starts with "&gt; ", so it cannot be taken for the comment.
    /// </summary>
    /// <param name="path">The document.</param>
    /// <param name="hasUnsavedChanges">The lines are those of the text in Folio, which is not the file's.</param>
    /// <param name="comments">The comments in the order to write them, each with where it is now (null: not known).</param>
    public static string ForClipboard(string path, bool hasUnsavedChanges, IReadOnlyList<(ReviewComment Comment, AnchorMatch? Match)> comments)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Open review comments on {path} ({comments.Count})");
        if (hasUnsavedChanges)
        {
            text.AppendLine("The document has unsaved changes in Folio. The line numbers are those of the text in Folio.");
        }

        for (int i = 0; i < comments.Count; i++)
        {
            (ReviewComment comment, AnchorMatch? match) = comments[i];
            text.AppendLine();
            text.AppendLine(CultureInfo.InvariantCulture, $"{i + 1}. {Place(comment, match)}");
            text.AppendLine("Passage:");
            Block(text, comment.Anchor.DisplayQuote, "> ");
            text.AppendLine("Comment:");
            Block(text, comment.Text, "  ");
            foreach (CommentReply reply in comment.Replies)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"Reply from {Author(reply.Author)}, {reply.Time.ToLocalTime():yyyy-MM-dd HH:mm}:");
                Block(text, reply.Text, "  ");
            }
        }

        return text.ToString();
    }

    private static string Place(ReviewComment comment, AnchorMatch? match) => match switch
    {
        { State: AnchorState.Found, Range: { } range } => Lines(range) + (match.Uncertain ? " (the place is not certain)" : string.Empty),
        { State: AnchorState.Changed, Range: { } range } => Lines(range)
            + (match.Uncertain ? " (the text there has changed; the place is not certain)" : " (the text there has changed)"),
        _ => $"Passage not found; it was at {Lines(comment.Anchor.StartLine, comment.Anchor.EndLine).ToLowerInvariant()}",
    };

    private static void Block(StringBuilder text, string content, string prefix)
    {
        foreach (string line in content.ReplaceLineEndings("\n").Split('\n'))
        {
            text.Append(prefix).AppendLine(line);
        }
    }
}
