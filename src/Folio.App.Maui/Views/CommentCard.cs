using System.ComponentModel;
using CoreGraphics;
using Folio.ViewModels.Comments;
using Foundation;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>A frame with the parts of one comment, or of the new one, below each other.</summary>
internal abstract class CommentFrame : UIView
{
    private static readonly UIColor Paper = ProblemRow.Themed(UIColor.White, UIColor.FromRGB(0x1c, 0x1c, 0x1c));

    protected CommentFrame(ICommentKeys keys)
    {
        Keys = keys;
        BackgroundColor = Paper;
        Layer.CornerRadius = 6;
        TranslatesAutoresizingMaskIntoConstraints = false;
        AddSubview(Parts);
        NSLayoutConstraint.ActivateConstraints([
            Parts.LeadingAnchor.ConstraintEqualTo(LeadingAnchor, 10),
            Parts.TrailingAnchor.ConstraintEqualTo(TrailingAnchor, -10),
            Parts.TopAnchor.ConstraintEqualTo(TopAnchor, 8),
            Parts.BottomAnchor.ConstraintEqualTo(BottomAnchor, -8),
        ]);
    }

    /// <summary>VoiceOver says the name when it comes to the comment, and goes on to the parts in it.</summary>
    [Export("accessibilityContainerType")]
    public UIAccessibilityContainerType ContainerType => UIAccessibilityContainerType.SemanticGroup;

    protected ICommentKeys Keys { get; }

    protected UIStackView Parts { get; } = new() { Axis = UILayoutConstraintAxis.Vertical, Spacing = 6, TranslatesAutoresizingMaskIntoConstraints = false };

    /// <summary>Where Tab stops, in the order of the panel.</summary>
    public abstract IEnumerable<UIView> Stops { get; }

    protected static UILabel SmallText(bool bold = false) => new()
    {
        Font = bold ? UIFont.BoldSystemFontOfSize(13)! : UIFont.SystemFontOfSize(13)!,
        TextColor = bold ? UIColor.Label : ProblemRow.QuietColor,
        Lines = 0,
        LineBreakMode = UILineBreakMode.WordWrap,
    };

    protected static UILabel ErrorText() => new() { Font = UIFont.BoldSystemFontOfSize(13)!, TextColor = ProblemRow.ErrorColor, Lines = 0, LineBreakMode = UILineBreakMode.WordWrap };

    /// <summary>
    /// Two texts in one line: the first gets what the second leaves. The second never wraps: a label that may wrap
    /// keeps the narrow width of the first layout of a panel that is just opening.
    /// </summary>
    protected static UIStackView Line(UILabel first, UILabel second)
    {
        second.Lines = 1;
        first.SetContentHuggingPriority((float)UILayoutPriority.DefaultLow, UILayoutConstraintAxis.Horizontal);
        first.SetContentCompressionResistancePriority((float)UILayoutPriority.DefaultLow, UILayoutConstraintAxis.Horizontal);
        second.SetContentHuggingPriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
        second.SetContentCompressionResistancePriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
        return new UIStackView([first, second]) { Axis = UILayoutConstraintAxis.Horizontal, Alignment = UIStackViewAlignment.FirstBaseline, Spacing = 8 };
    }

    protected static void Say(UILabel label, string text)
    {
        label.Text = text;
        SetHidden(label, text.Length == 0);
    }

    /// <summary>A stack view counts how often a part was hidden, so the same answer is not given twice.</summary>
    protected static void SetHidden(UIView view, bool hidden)
    {
        if (view.Hidden != hidden) view.Hidden = hidden;
    }

    protected static void SayError(UILabel label, string text) => SayNews(label, text);

    /// <summary>VoiceOver also says it when it is new.</summary>
    protected static void SayNews(UILabel label, string text)
    {
        bool news = text.Length > 0 && label.Text != text;
        Say(label, text);
        if (news) CommentsPanel.Announce(text);
    }
}

/// <summary>A card that can have the keyboard itself: the arrow keys go from one to the next.</summary>
internal abstract class PanelCard : CommentFrame
{
    protected PanelCard(ICommentKeys keys)
        : base(keys)
    {
        // A click beside the text and the buttons.
        AddGestureRecognizer(new UITapGestureRecognizer(() => BecomeFirstResponder())
        {
            CancelsTouchesInView = false,
            ShouldReceiveTouch = (_, touch) => touch.View is not (UIControl or UITextView),
        });
    }

    public override bool CanBecomeFirstResponder => true;

    // Only for itself: macOS also asks the views around the one with the keyboard, and Return in a box is a new line.
    public override UIKeyCommand[] KeyCommands => IsFirstResponder ? CommentKeys.OfPart : [];

    public static void Run(System.Windows.Input.ICommand command)
    {
        if (command.CanExecute(null)) command.Execute(null);
    }

    /// <summary>Return on the card.</summary>
    public abstract void Open();

    [Export(CommentKeys.Action)]
    public void OnKey(UIKeyCommand key) => Keys.Press(this, key);

    public override bool BecomeFirstResponder()
    {
        if (IsFirstResponder) return true;
        if (!base.BecomeFirstResponder()) return false;
        KeyboardFrame.Draw(this);
        Keys.Took(this);
        return true;
    }

    public override bool ResignFirstResponder()
    {
        KeyboardFrame.Remove(this);
        return base.ResignFirstResponder();
    }
}

/// <summary>The new comment: the passage it is about and the box for its text.</summary>
internal sealed class CommentDraft : CommentFrame
{
    private readonly CommentsPanelViewModel _model;
    private readonly UILabel _place = SmallText(bold: true);
    private readonly CommentQuote _quote = new();
    private readonly UILabel _error = ErrorText();
    private readonly CommentButton _save;
    private readonly CommentButton _cancel;

    public CommentDraft(CommentsPanelViewModel model, ICommentKeys keys)
        : base(keys)
    {
        _model = model;
        Box = new CommentBox(keys, "Command+Return saves the comment.", text => model.DraftText = text, () => Run(model.SaveDraftCommand));
        _save = new CommentButton("Save comment", "Save the comment (Command+Return)", keys, () => Run(model.SaveDraftCommand));
        _cancel = new CommentButton("Cancel", null, keys, () => Run(model.CancelDraftCommand)) { AccessibilityLabel = "Cancel new comment" };
        Layer.BorderWidth = 1;
        Layer.BorderColor = UIColor.SystemBlue.CGColor;
        AccessibilityLabel = "New comment";
        foreach (UIView part in new UIView[] { _place, _quote, Box, _error, new CommentButtonRow(_save, _cancel) }) Parts.AddArrangedSubview(part);
        model.SaveDraftCommand.CanExecuteChanged += OnCommandChanged;
        model.CancelDraftCommand.CanExecuteChanged += OnCommandChanged;
        Draw();
    }

    public CommentBox Box { get; }

    public override IEnumerable<UIView> Stops => [Box, _save, _cancel];

    public void Draw()
    {
        SetHidden(this, !_model.IsComposing);
        _place.Text = "New comment, " + _model.DraftPlace;
        _quote.Show(_model.DraftQuote);
        Box.AccessibilityLabel = "Your comment on: " + _model.DraftQuote;
        Box.IsLocked = _model.IsSavingDraft;
        Box.Show(_model.DraftText);
        SayError(_error, _model.DraftError);
        _save.Follow(_model.SaveDraftCommand);
        _cancel.Follow(_model.CancelDraftCommand);
    }

    public void End()
    {
        _model.SaveDraftCommand.CanExecuteChanged -= OnCommandChanged;
        _model.CancelDraftCommand.CanExecuteChanged -= OnCommandChanged;
    }

    private void OnCommandChanged(object? sender, EventArgs e) => Draw();

    private static void Run(System.Windows.Input.ICommand command) => PanelCard.Run(command);
}

/// <summary>One comment, with its replies, what can be done to it, and the reply being written.</summary>
internal sealed class CommentCard : PanelCard
{
    private readonly UILabel _state = SmallText(bold: true);
    private readonly UILabel _time = SmallText();
    private readonly CommentQuote _quote = new();
    private readonly CommentText _text;
    private readonly UIStackView _replies = new() { Axis = UILayoutConstraintAxis.Vertical, Spacing = 6, LayoutMarginsRelativeArrangement = true, DirectionalLayoutMargins = new NSDirectionalEdgeInsets(0, 12, 0, 0) };
    private readonly UILabel _resolution = SmallText();
    private readonly UILabel _error = ErrorText();
    private readonly CommentButton _save;
    private readonly CommentButton _cancel;
    private readonly CommentButton _goTo;
    private readonly CommentButton _reply;
    private readonly CommentButton _resolve;
    private readonly CommentButton _reopen;
    private readonly CommentButton _delete;
    private readonly CommentButtonRow _writing;
    private readonly CommentButtonRow _actions;
    private CommentReplyViewModel[] _shownReplies = [];

    public CommentCard(CommentItemViewModel item, ICommentKeys keys)
        : base(keys)
    {
        Item = item;
        _text = new CommentText(keys);
        Box = new CommentBox(keys, "Command+Return saves the reply.", text => item.ReplyText = text, () => Run(item.SendReplyCommand));
        _save = new CommentButton("Save reply", "Save the reply (Command+Return)", keys, () => Run(item.SendReplyCommand));
        _cancel = new CommentButton("Cancel", null, keys, () => Run(item.CancelReplyCommand)) { AccessibilityLabel = "Cancel reply" };
        _goTo = new CommentButton("Go to", "Show the passage in the source (Return)", keys, Open);
        _reply = new CommentButton("Reply", null, keys, () => Run(item.ReplyCommand));
        _resolve = new CommentButton("Resolve", "Mark as done", keys, () => Run(item.ResolveCommand));
        _reopen = new CommentButton("Reopen", null, keys, () => Run(item.ReopenCommand));
        _delete = new CommentButton("Delete", "Delete the comment and its replies (asks first)", keys, () => Run(item.DeleteCommand));
        _writing = new CommentButtonRow(_save, _cancel);
        _actions = new CommentButtonRow(_goTo, _reply, _resolve, _reopen, _delete);
        foreach (UIView part in new UIView[] { Line(_state, _time), _quote, _text, _replies, _resolution, Box, _error, _writing, _actions }) Parts.AddArrangedSubview(part);
        item.PropertyChanged += OnItemChanged;
        foreach (System.Windows.Input.ICommand command in Writes) command.CanExecuteChanged += OnCommandChanged;
        Draw();
    }

    public CommentItemViewModel Item { get; }

    public CommentBox Box { get; }

    public override IEnumerable<UIView> Stops => [this, Box, _save, _cancel, _goTo, _reply, _resolve, _reopen, _delete];

    private System.Windows.Input.ICommand[] Writes => [Item.SendReplyCommand, Item.CancelReplyCommand];

    public override void Open() => Run(Item.GoToCommand);

    public void End()
    {
        Item.PropertyChanged -= OnItemChanged;
        foreach (System.Windows.Input.ICommand command in Writes) command.CanExecuteChanged -= OnCommandChanged;
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e) => Draw();

    private void OnCommandChanged(object? sender, EventArgs e) => Draw();

    private void Draw()
    {
        AccessibilityLabel = Item.AccessibleName;
        _state.Text = Item.StateText;
        _time.Text = Item.TimeText;
        _quote.Show(Item.Quote);
        _text.Show(Item.Text);
        DrawReplies();
        Say(_resolution, Item.ResolutionText);

        Box.IsLocked = Item.IsSending;
        Box.AccessibilityLabel = Item.ReplyBoxName;
        Box.Show(Item.ReplyText);
        SetHidden(Box, !Item.IsReplying);
        SetHidden(_writing, !Item.IsReplying);
        SayError(_error, Item.IsReplying ? Item.ReplyError : string.Empty);
        _save.Follow(Item.SendReplyCommand);
        _cancel.Follow(Item.CancelReplyCommand);

        SetHidden(_goTo, !Item.CanGoTo);
        SetHidden(_reply, Item.IsReplying);
        SetHidden(_resolve, !Item.CanResolve);
        SetHidden(_reopen, !Item.CanReopen);
        SetHidden(_actions, Item.IsGone);
        _actions.SetNeedsLayout();
        _goTo.AccessibilityLabel = Item.GoToName;
        _reply.AccessibilityLabel = Item.ReplyName;
        _resolve.AccessibilityLabel = Item.ResolveName;
        _reopen.AccessibilityLabel = Item.ReopenName;
        _delete.AccessibilityLabel = Item.DeleteName;
    }

    /// <summary>A reply that is shown stays the same view, so that a selection in it stays too.</summary>
    private void DrawReplies()
    {
        CommentReplyViewModel[] replies = [.. Item.Replies];
        int same = 0;
        while (same < replies.Length && same < _shownReplies.Length && ReferenceEquals(replies[same], _shownReplies[same])) same++;
        foreach (UIView old in _replies.ArrangedSubviews.Skip(same)) old.RemoveFromSuperview();
        foreach (CommentReplyViewModel reply in replies.Skip(same))
        {
            UILabel author = SmallText(bold: true);
            author.Text = reply.AuthorText;
            UILabel time = SmallText();
            time.Text = reply.TimeText;
            _replies.AddArrangedSubview(new CommentAnswer([Line(author, time), new CommentText(Keys, reply.Text)]) { AccessibilityLabel = reply.AccessibleName });
        }

        _shownReplies = replies;
        SetHidden(_replies, replies.Length == 0);
    }
}

/// <summary>One reply or answer: who wrote it, when, and what.</summary>
internal sealed class CommentAnswer : UIStackView
{
    public CommentAnswer(UIView[] parts)
        : base(parts)
    {
        Axis = UILayoutConstraintAxis.Vertical;
        Spacing = 2;
    }

    [Export("accessibilityContainerType")]
    public UIAccessibilityContainerType ContainerType => UIAccessibilityContainerType.SemanticGroup;
}
