using Folio.ViewModels.Comments;

namespace Folio.ViewModels;

/// <summary>The tab's side of review comments (ADR 0869, third addendum).</summary>
public sealed partial class DocumentTabViewModel
{
    private CommentHub? _commentHub;
    private CommentsPanelViewModel? _comments;
    private string _commentNoticeText = string.Empty;
    private bool _commentNoticeIsReply;

    /// <summary>
    /// Set by <see cref="AppViewModel"/> while the tab is in a window and the comments are attached. Null for a lone tab (tests).
    /// </summary>
    internal CommentHub? CommentHub
    {
        get => _commentHub;
        set
        {
            if (ReferenceEquals(_commentHub, value))
            {
                return;
            }

            _commentHub = value;
            Comments.SetHub(value);
        }
    }

    /// <summary>The comments of the tab's document and what is being written about it.</summary>
    public CommentsPanelViewModel Comments => _comments ??= new CommentsPanelViewModel(this, _dialogs);

    /// <summary>
    /// What the status bar says about comments: why Add Comment did nothing, what was copied, or that an agent replied. Announced
    /// politely there, so it is heard also while the panel is closed. Empty when there is nothing to say.
    /// </summary>
    public string CommentNoticeText
    {
        get => _commentNoticeText;
        private set => SetProperty(ref _commentNoticeText, value);
    }

    /// <summary>Raised when the person activated a comment mark in the page: the window opens the panel.</summary>
    internal event EventHandler? CommentsRequested;

    /// <param name="text">What to say.</param>
    /// <param name="isReply">An agent's reply stays until the person does something with the comments; other notices go with the next edit.</param>
    internal void SetCommentNotice(string text, bool isReply = false)
    {
        _commentNoticeIsReply = isReply;
        CommentNoticeText = string.Empty; // the same words again are news too, and are announced again
        CommentNoticeText = text;
    }

    internal void ClearCommentNotice() => CommentNoticeText = string.Empty;

    /// <summary>The tab came to the front.</summary>
    internal void NoteCommentsShown() => _comments?.OnShown();

    /// <summary>The page says the person activated a mark; <paramref name="ids"/> are comments this tab gave it.</summary>
    internal void NoteCommentsActivated(IReadOnlyList<string> ids)
    {
        CommentsRequested?.Invoke(this, EventArgs.Empty);
        Comments.Show(ids);
    }

    internal void DropPassingCommentNotice()
    {
        if (!_commentNoticeIsReply)
        {
            ClearCommentNotice();
        }
    }
}
