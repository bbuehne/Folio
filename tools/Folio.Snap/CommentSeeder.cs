using Folio.Core.Comments;
using Folio.Core.Documents;
using Folio.Core.Paths;

namespace Folio.Snap;

/// <summary>
/// Writes the review comments of a <see cref="SnapShot.Comments"/> shot into its data directory through Core's own
/// <see cref="CommentStore"/>, for the shot's copied files, before Folio starts (folio-d64.6.3, ADR 0869). An agent's reply is
/// stored as <c>folio mcp</c> stores it. The files are only read.
/// </summary>
internal static class CommentSeeder
{
    /// <exception cref="SnapException">A comment could not be stored: its quote is not in the file exactly once, or the store refused it.</exception>
    public static async Task SeedAsync(IReadOnlyList<SnapComment> comments, IReadOnlyList<string> inputs, string dataDirectory, string where, CancellationToken cancellationToken)
    {
        CommentStore store = CommentStore.For(AppPaths.FromEnvironment(dataDirectory));
        foreach (SnapComment comment in comments)
        {
            string path = comment.File is null
                ? inputs[0]
                : inputs.Single(p => string.Equals(Path.GetFileName(p), comment.File, StringComparison.OrdinalIgnoreCase));
            DocumentLoadResult loaded = await DocumentFile.LoadAsync(path, cancellationToken: cancellationToken).ConfigureAwait(false);
            string text = loaded.Document?.Text ?? throw new SnapException($"{where}: '{path}' cannot be read ({loaded.Status}).");
            CommentAnchor anchor = CommentAnchors.Create(text, RangeOf(text, comment.Quote, where))
                ?? throw new SnapException($"{where}: no comment can be made about '{comment.Quote}'.");
            string id = Check(await store.AddAsync(path, anchor, comment.Text, [], cancellationToken).ConfigureAwait(false), where);
            foreach (SnapCommentReply reply in comment.Replies)
            {
                CommentAuthor author = reply.Agent is null ? CommentAuthor.You : CommentAuthor.Agent(reply.Agent);
                Check(await store.ReplyAsync(path, id, reply.Text, author, cancellationToken: cancellationToken).ConfigureAwait(false), where);
            }

            if (comment.Resolved)
            {
                Check(await store.ResolveAsync(path, id, CommentAuthor.You, cancellationToken).ConfigureAwait(false), where);
            }
        }
    }

    private static string Check(CommentChangeResult result, string where) =>
        result.Succeeded ? result.Comment!.Id : throw new SnapException($"{where}: a comment could not be stored ({result.Status}): {result.Reason}");

    private static CommentRange RangeOf(string text, string quote, string where)
    {
        int start = text.IndexOf(quote, StringComparison.Ordinal);
        if (start < 0 || text.IndexOf(quote, start + 1, StringComparison.Ordinal) >= 0)
        {
            throw new SnapException($"{where}: the quote '{quote}' must occur exactly once in the file.");
        }

        int line = text.AsSpan(0, start).Count('\n') + 1;
        int column = start - text.AsSpan(0, start).LastIndexOf('\n');
        return new CommentRange(line, column, line, column + quote.Length);
    }
}
