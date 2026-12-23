using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Comments;
using Folio.Core.Documents;
using Microsoft.Extensions.Logging;
using TabViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.ViewModels.Editor;

/// <summary>
/// Review comments in the editor page (folio-d64.6.2, ADR 0869): the passage of the selection (<c>comments.passage</c>), the marks
/// (<c>comments.marks</c>) and a mark the person activated (<c>comments.activated</c>). The comments themselves and where they are
/// belong to <see cref="CommentStore"/> and <see cref="CommentAnchors"/>; this only carries places over the bridge.
/// </summary>
public sealed partial class BridgeSession
{
    /// <summary>How long <see cref="GetCommentPassageAsync"/> asks again while the page or Core is catching up.</summary>
    private static readonly TimeSpan PassagePatience = TimeSpan.FromSeconds(3);

    private static readonly TimeSpan PassageRetryDelay = TimeSpan.FromMilliseconds(50);

    /// <summary>The set last given to <see cref="SetCommentMarks"/> and the text it belongs to; null once the text moved on before it was sent.</summary>
    private (TextDocument Document, IReadOnlyList<CommentMark> Marks)? _commentMarks;

    /// <summary>False while <see cref="_commentMarks"/> waits for the page: it is loading, or an edit is in flight.</summary>
    private bool _commentMarksSent;

    /// <summary>The comments the page may name: those of the last set.</summary>
    private HashSet<string> _commentIds = new(StringComparer.Ordinal);

    /// <summary>
    /// Raised on the UI thread when the person clicked a comment mark in the page, or pressed Enter on it. Holds only ids of the last
    /// <see cref="SetCommentMarks"/>.
    /// </summary>
    public event EventHandler<CommentsActivatedEventArgs>? CommentsActivated;

    /// <summary>
    /// Shows <paramref name="comments"/> as marks in the source view and the rendered Markdown, in place of the ones before; an empty
    /// list removes them (UI thread). The places are those in <paramref name="document"/>. When the tab holds another text by now, they
    /// are of no use: nothing changes and the result is false. When the page is loading or an edit is in flight they wait, and are
    /// dropped if the text changes meanwhile. After a page was loaded again they are sent again while the text is still the same.
    /// So: find the passages in the tab's document and call this after the comments or the text changed. Until then the page
    /// moves the marks with the text itself. Lost comments and places outside the text are left out; at most
    /// <see cref="CommentLimits.MaxCommentsPerFile"/> are shown.
    /// </summary>
    public bool SetCommentMarks(TextDocument document, IReadOnlyList<PlacedComment> comments)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(comments);
        if (_disposed || (comments.Count > 0 && !IsSameText(document, _tab.Document)))
        {
            return false;
        }

        var marks = new List<CommentMark>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (PlacedComment comment in comments)
        {
            if (marks.Count == CommentLimits.MaxCommentsPerFile)
            {
                _log.LogWarning("{Title} has more than {Max} comments to show; the rest get no mark", _tab.Title, CommentLimits.MaxCommentsPerFile);
                break;
            }

            if (comment.Match is not { State: not AnchorState.Lost, Range: { } range } match || !IsIn(document, range) || !ids.Add(comment.Id))
            {
                continue;
            }

            marks.Add(new CommentMark
            {
                Id = comment.Id,
                Range = new TextRange { StartLine = range.StartLine, StartColumn = range.StartColumn, EndLine = range.EndLine, EndColumn = range.EndColumn },
                Kind = match.State == AnchorState.Found ? CommentMarkKind.Found : CommentMarkKind.Changed,
                Uncertain = match.Uncertain,
            });
        }

        _commentMarks = (document, marks);
        _commentMarksSent = false;
        _commentIds = ids;
        SendCommentMarks();
        return true;
    }

    /// <summary>
    /// The passage a new comment would be about, in the view the person used last (UI thread). In the source view: the exact selection,
    /// or the caret's line. In the rendered Markdown: the source lines of the blocks the selection touches. The range is in the
    /// returned document, the tab's text when the answer was taken: make the anchor from exactly that text.
    /// Never throws for a page that is gone or refuses; waits up to 3 seconds for a page that is catching up.
    /// </summary>
    public async Task<CommentPassage> GetCommentPassageAsync(CancellationToken cancellationToken = default)
    {
        if (_tab.Format.HasIsolatedRenderedView && _tab.ViewMode == TabViewMode.Rendered)
        {
            return new CommentPassage(CommentPassageStatus.IsolatedView, EditPane.Preview);
        }

        EditPane view = EditPane.Editor;
        long started = Environment.TickCount64;
        do
        {
            if (_disposed || !_documentOpen || _endpoint is not { IsReady: true } endpoint)
            {
                return new CommentPassage(CommentPassageStatus.NotReady, view);
            }

            CommentsPassageResult? answer = await RequestPassageAsync(endpoint, cancellationToken).ConfigureAwait(true);
            if (answer is null)
            {
                return new CommentPassage(CommentPassageStatus.NotReady, view);
            }

            view = answer.View;
            if (answer is { Range: null, None: not (null or CommentPassageNone.Pending) })
            {
                return new CommentPassage(StatusOf(answer.None.Value), view);
            }

            if (answer.Range is { } range)
            {
                // The page answers after every edit it sent, but Core takes those on the UI thread.
                await WaitForVersionAsync(answer.Version, cancellationToken, PassagePatience).ConfigureAwait(true);
                if (!_disposed && _version == answer.Version && IsIdleForHostEdit)
                {
                    TextDocument document = _tab.Document;
                    if (ToCommentRange(range) is { } passage && IsIn(document, passage) && (passage.StartLine, passage.StartColumn) != (passage.EndLine, passage.EndColumn))
                    {
                        return new CommentPassage(CommentPassageStatus.Found, view, document, passage);
                    }

                    _log.LogWarning("The editor of {Title} named a passage that is not in the document", _tab.Title);
                    return new CommentPassage(CommentPassageStatus.NotReady, view);
                }
            }

            await Task.Delay(PassageRetryDelay, cancellationToken).ConfigureAwait(true); // the text moved on, or is not rendered yet
        }
        while (Environment.TickCount64 - started < PassagePatience.TotalMilliseconds);

        return new CommentPassage(CommentPassageStatus.NotReady, view);
    }

    private async Task<CommentsPassageResult?> RequestPassageAsync(BridgeEndpoint endpoint, CancellationToken cancellationToken)
    {
        try
        {
            return await endpoint.RequestAsync(BridgeMessages.CommentsPassage, new CommentsPassagePayload { DocId = DocId }, cancellationToken).ConfigureAwait(true);
        }
        catch (BridgeException e)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _log.LogInformation("The editor of {Title} named no passage for a comment: {Code} {Message}", _tab.Title, e.Code, e.Message);
            return null;
        }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException)
        {
            return null; // the page closed or reloaded
        }
    }

    /// <summary>
    /// Sends the waiting set when the page shows the text it belongs to. Called when it is given and whenever nothing is in flight
    /// any more; a set whose text is gone is dropped.
    /// </summary>
    private void SendCommentMarks()
    {
        if (_commentMarksSent || _disposed || _commentMarks is not { } set || !IsIdleForHostEdit)
        {
            return;
        }

        if (set.Marks.Count > 0 && !IsSameText(set.Document, _tab.Document))
        {
            _commentMarks = null;
            return;
        }

        _commentMarksSent = true;
        Send(BridgeMessages.CommentsMarks, new CommentsMarksPayload { DocId = DocId, Version = _version, Marks = set.Marks });
    }

    private void OnCommentsActivated(CommentsActivatedPayload payload)
    {
        if (_disposed || !string.Equals(payload.DocId, DocId, StringComparison.Ordinal))
        {
            return;
        }

        string[] ids = [.. payload.Ids.Where(_commentIds.Contains).Distinct(StringComparer.Ordinal)];
        if (ids.Length > 0)
        {
            CommentsActivated?.Invoke(this, new CommentsActivatedEventArgs(ids));
            _tab.NoteCommentsActivated(ids); // the window opens the Comments panel there (folio-d64.6.3)
        }
    }

    /// <summary>The same lines: a save or a change of the encoding makes a new document of the same text.</summary>
    private static bool IsSameText(TextDocument a, TextDocument b) =>
        ReferenceEquals(a, b) || string.Equals(LfText.Of(a), LfText.Of(b), StringComparison.Ordinal);

    private static bool IsIn(TextDocument document, CommentRange range)
    {
        return Inside(range.StartLine, range.StartColumn)
            && Inside(range.EndLine, range.EndColumn)
            && (range.StartLine, range.StartColumn).CompareTo((range.EndLine, range.EndColumn)) <= 0;

        bool Inside(int line, int column) =>
            line >= 1 && line <= document.LineCount && column >= 1 && column <= document.GetLineContent(line).Length + 1;
    }

    private static CommentRange? ToCommentRange(TextRange range)
    {
        long[] all = [range.StartLine, range.StartColumn, range.EndLine, range.EndColumn];
        return all.All(n => n is >= 1 and <= int.MaxValue)
            ? new CommentRange((int)range.StartLine, (int)range.StartColumn, (int)range.EndLine, (int)range.EndColumn)
            : null;
    }

    private static CommentPassageStatus StatusOf(CommentPassageNone none) => none switch
    {
        CommentPassageNone.NoSelection => CommentPassageStatus.NoSelection,
        CommentPassageNone.EmptyLine => CommentPassageStatus.EmptyLine,
        CommentPassageNone.NoSource => CommentPassageStatus.NoSource,
        CommentPassageNone.DiffOpen => CommentPassageStatus.DiffOpen,
        CommentPassageNone.VersionOpen => CommentPassageStatus.VersionOpen,
        CommentPassageNone.Pending => CommentPassageStatus.NotReady,
        _ => CommentPassageStatus.NotSupported,
    };
}
