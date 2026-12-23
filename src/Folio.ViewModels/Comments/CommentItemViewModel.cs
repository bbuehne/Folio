using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.Comments;

namespace Folio.ViewModels.Comments;

/// <summary>One reply in the Comments panel. The text is shown as it is: an agent's reply has no links and no formatting.</summary>
public sealed class CommentReplyViewModel
{
    internal CommentReplyViewModel(CommentReply reply, DateTimeOffset now)
    {
        Reply = reply;
        AuthorText = CommentsText.Author(reply.Author);
        TimeText = CommentsText.Time(reply.Time, now);
    }

    internal CommentReply Reply { get; }

    /// <summary>"You" or "Agent (name)".</summary>
    public string AuthorText { get; }

    /// <summary>When it was written.</summary>
    public string TimeText { get; }

    /// <summary>What was written.</summary>
    public string Text => Reply.Text;

    /// <summary>What a screen reader says for the reply.</summary>
    public string AccessibleName => $"Reply from {AuthorText}, {TimeText}: {Text}";
}

/// <summary>
/// One comment in the Comments panel (ADR 0869, third addendum). The same object stands for the comment as long as the tab is open, also
/// when it is resolved or opened again, so a reply being written is never lost by a refresh. UI thread only.
/// </summary>
public sealed class CommentItemViewModel : ObservableObject
{
    private readonly CommentsPanelViewModel _owner;
    private readonly ObservableCollection<CommentReplyViewModel> _replies = [];
    private AnchorMatch? _match;
    private bool _isGone;
    private bool _isReplying;
    private bool _isSending;
    private string _replyText = string.Empty;
    private string _replyError = string.Empty;
    private string _timeText = string.Empty;

    internal CommentItemViewModel(CommentsPanelViewModel owner, ReviewComment comment, DateTimeOffset now)
    {
        _owner = owner;
        Comment = comment;
        Replies = new ReadOnlyObservableCollection<CommentReplyViewModel>(_replies);
        GoToCommand = new AsyncRelayCommand(() => _owner.GoToAsync(this), () => CanGoTo);
        ReplyCommand = new RelayCommand(() => _owner.StartReply(this), () => !_isGone);
        SendReplyCommand = new AsyncRelayCommand(() => _owner.SendReplyAsync(this), () => CanSendReply);
        CancelReplyCommand = new RelayCommand(() => _owner.CancelReply(this), () => !_isSending);
        ResolveCommand = new AsyncRelayCommand(() => _owner.ResolveAsync(this), () => IsOpen && !_isGone);
        ReopenCommand = new AsyncRelayCommand(() => _owner.ReopenAsync(this), () => !IsOpen && !_isGone);
        DeleteCommand = new AsyncRelayCommand(() => _owner.DeleteAsync(this));
        Take(comment, now);
    }

    internal ReviewComment Comment { get; private set; }

    /// <summary>The comment's id in the store.</summary>
    public string Id => Comment.Id;

    /// <summary>The commented passage as it was.</summary>
    public string Quote => Comment.Anchor.DisplayQuote;

    /// <summary>What the person wrote.</summary>
    public string Text => Comment.Text;

    /// <summary>When it was written.</summary>
    public string TimeText
    {
        get => _timeText;
        private set => SetProperty(ref _timeText, value);
    }

    /// <summary>False once somebody resolved it.</summary>
    public bool IsOpen => Comment.IsOpen;

    /// <summary>The comment was deleted somewhere else while a reply was being written; it is only here so that text can be copied.</summary>
    public bool IsGone => _isGone;

    /// <summary>True while Resolve applies.</summary>
    public bool CanResolve => IsOpen && !_isGone;

    /// <summary>True while Reopen applies.</summary>
    public bool CanReopen => !IsOpen && !_isGone;

    /// <summary>"Resolved by you, 14:02"; empty while open.</summary>
    public string ResolutionText { get; private set; } = string.Empty;

    /// <summary>The replies, oldest first.</summary>
    public ReadOnlyObservableCollection<CommentReplyViewModel> Replies { get; }

    /// <summary>Where the passage is in the tab's text; null until it was looked for.</summary>
    internal AnchorMatch? Match => _match;

    /// <summary>Go to applies: the passage, or what stands in its place, is in the text.</summary>
    public bool CanGoTo => !_isGone && _match is { State: not AnchorState.Lost, Range: not null };

    /// <summary>The place, and whether the text there is still the passage: always in words, never only by colour.</summary>
    public string StateText => _isGone
        ? "Deleted somewhere else"
        : _match switch
        {
            null => CommentsText.Lines(Comment.Anchor.StartLine, Comment.Anchor.EndLine),
            { State: AnchorState.Lost } or { Range: null } => "Passage not found",
            { State: AnchorState.Changed, Uncertain: true, Range: { } r } => CommentsText.Lines(r) + ", text changed, place not certain",
            { State: AnchorState.Changed, Range: { } r } => CommentsText.Lines(r) + ", text changed",
            { Uncertain: true, Range: { } r } => CommentsText.Lines(r) + ", place not certain",
            { Range: { } r } => CommentsText.Lines(r),
        };

    /// <summary>True when the state needs a look: changed, not certain, not found or deleted.</summary>
    public bool NeedsAttention => _isGone || _match is { } match && (match.State != AnchorState.Found || match.Uncertain);

    /// <summary>What a screen reader says for the comment.</summary>
    public string AccessibleName
    {
        get
        {
            string replies = _replies.Count switch { 0 => string.Empty, 1 => ", 1 reply", int n => $", {n} replies" };
            return $"{(IsOpen ? "Comment" : "Resolved comment")}, {StateText}, {TimeText}{replies}: {Text}";
        }
    }

    /// <summary>Names for the row's buttons, so each says which comment it is about.</summary>
    public string GoToName => "Go to comment: " + CommentsText.Short(Text);

    /// <summary>The name of the Reply button.</summary>
    public string ReplyName => "Reply to comment: " + CommentsText.Short(Text);

    /// <summary>The name of the Resolve button.</summary>
    public string ResolveName => "Resolve comment: " + CommentsText.Short(Text);

    /// <summary>The name of the Reopen button.</summary>
    public string ReopenName => "Reopen comment: " + CommentsText.Short(Text);

    /// <summary>The name of the Delete button.</summary>
    public string DeleteName => "Delete comment: " + CommentsText.Short(Text);

    /// <summary>The name of the reply box.</summary>
    public string ReplyBoxName => "Your reply to: " + CommentsText.Short(Text);

    /// <summary>True while the reply box is shown.</summary>
    public bool IsReplying
    {
        get => _isReplying;
        internal set => SetProperty(ref _isReplying, value);
    }

    /// <summary>The reply being written.</summary>
    public string ReplyText
    {
        get => _replyText;
        set
        {
            if (SetProperty(ref _replyText, value ?? string.Empty))
            {
                SendReplyCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>Why the reply was not saved; the text stays in the box. Empty when nothing went wrong.</summary>
    public string ReplyError
    {
        get => _replyError;
        internal set => SetProperty(ref _replyError, value);
    }

    /// <summary>True while the reply is being saved; the box is read-only then.</summary>
    public bool IsSending
    {
        get => _isSending;
        internal set
        {
            if (SetProperty(ref _isSending, value))
            {
                SendReplyCommand.NotifyCanExecuteChanged();
                CancelReplyCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>True while there is reply text that is not saved.</summary>
    internal bool HasDraft => _isReplying && !string.IsNullOrWhiteSpace(_replyText);

    private bool CanSendReply => !_isGone && !_isSending && !string.IsNullOrWhiteSpace(_replyText);

    /// <summary>Shows the passage in the editor.</summary>
    public IAsyncRelayCommand GoToCommand { get; }

    /// <summary>Opens the reply box.</summary>
    public IRelayCommand ReplyCommand { get; }

    /// <summary>Saves the reply.</summary>
    public IAsyncRelayCommand SendReplyCommand { get; }

    /// <summary>Closes the reply box and drops its text.</summary>
    public IRelayCommand CancelReplyCommand { get; }

    /// <summary>Marks the comment as done.</summary>
    public IAsyncRelayCommand ResolveCommand { get; }

    /// <summary>Opens a resolved comment again.</summary>
    public IAsyncRelayCommand ReopenCommand { get; }

    /// <summary>Deletes the comment and its replies, after a question.</summary>
    public IAsyncRelayCommand DeleteCommand { get; }

    /// <summary>The comment as it is stored now.</summary>
    internal void Take(ReviewComment comment, DateTimeOffset now)
    {
        Comment = comment;
        _isGone = false;
        ResolutionText = comment.Resolution is { } resolution
            ? $"Resolved by {(resolution.By.Kind == CommentAuthorKind.You ? "you" : CommentsText.Author(resolution.By))}, {CommentsText.Time(resolution.Time, now)}"
            : string.Empty;

        // Replies are only ever added, so the rows before stay as they are.
        int same = 0;
        while (same < _replies.Count && same < comment.Replies.Count && _replies[same].Reply == comment.Replies[same])
        {
            same++;
        }

        while (_replies.Count > same)
        {
            _replies.RemoveAt(_replies.Count - 1);
        }

        foreach (CommentReply reply in comment.Replies.Skip(same))
        {
            _replies.Add(new CommentReplyViewModel(reply, now));
        }

        RefreshTime(now);
        RaiseAll();
    }

    /// <summary>Where the passage is now.</summary>
    internal void Place(AnchorMatch? match)
    {
        if (_match == match)
        {
            return;
        }

        _match = match;
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(NeedsAttention));
        OnPropertyChanged(nameof(CanGoTo));
        OnPropertyChanged(nameof(AccessibleName));
        GoToCommand.NotifyCanExecuteChanged();
    }

    internal void MarkGone()
    {
        if (!_isGone)
        {
            _isGone = true;
            ReplyError = "This comment was deleted somewhere else. Copy your reply if you still need it.";
            RaiseAll();
        }
    }

    internal void RefreshTime(DateTimeOffset now) => TimeText = CommentsText.Time(Comment.Time, now);

    private void RaiseAll()
    {
        OnPropertyChanged(string.Empty);
        GoToCommand.NotifyCanExecuteChanged();
        ReplyCommand.NotifyCanExecuteChanged();
        SendReplyCommand.NotifyCanExecuteChanged();
        ResolveCommand.NotifyCanExecuteChanged();
        ReopenCommand.NotifyCanExecuteChanged();
    }
}
