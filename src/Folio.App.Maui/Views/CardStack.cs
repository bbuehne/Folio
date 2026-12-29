using CoreGraphics;
using Folio.ViewModels.Shell;
using Foundation;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>Where a panel of cards tells its window what the user does in it.</summary>
internal abstract class CardList : View
{
    public new required IUiDispatcher Dispatcher { get; init; }

    public required Action Close { get; init; }

    public required Action TookKeyboard { get; init; }

    public required Action ToText { get; init; }

    /// <summary>The user writes in one of the boxes.</summary>
    public required Action Typed { get; init; }
}

/// <summary>
/// The cards of the Comments and the Inbox panel, which scroll, and how the keyboard goes through them: macOS lets the Tab key stop at boxes
/// and lists only. A card keeps its view as long as it is there, so a refresh takes neither the keyboard nor the cursor from what is being written.
/// </summary>
internal abstract class CardStack : UIView, ICommentKeys
{
    private readonly CardList _view;
    private CGSize _size;

    protected CardStack(CardList view, string name)
        : base(CGRect.Empty)
    {
        _view = view;
        Layer.CornerRadius = 6;
        AccessibilityLabel = name;
    }

    public override bool CanBecomeFirstResponder => true;

    // Only for itself: macOS also asks the views around the one with the keyboard, and Return in a box is a new line.
    public override UIKeyCommand[] KeyCommands => IsFirstResponder ? CommentKeys.OfPart : [];

    public bool HasKeyboard => Holder(this) is not null;

    /// <summary>Nothing has the keyboard: what had it is gone.</summary>
    protected bool KeyboardIsNowhere => Window is { IsKeyWindow: true } window && Holder(window) is null;

    /// <summary>The cards that are shown, in their order.</summary>
    protected abstract IEnumerable<PanelCard> Cards { get; }

    /// <summary>Where Tab may stop, in the order of the panel. Hidden and disabled ones are left out later.</summary>
    protected abstract IEnumerable<UIView> Stops { get; }

    protected UIScrollView Scroll { get; } = new() { AllowsKeyboardScrolling = false, AlwaysBounceVertical = false, TranslatesAutoresizingMaskIntoConstraints = false };

    protected UIStackView Rows { get; } = new() { Axis = UILayoutConstraintAxis.Vertical, Spacing = 8, TranslatesAutoresizingMaskIntoConstraints = false };

    /// <summary>The user came to the panel by a key or a command.</summary>
    public abstract void TakeKeyboard();

    public abstract void End();

    /// <summary>The list gets lower when a message appears above it: what has the keyboard stays in sight.</summary>
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        if (_size == Bounds.Size) return;
        _size = Bounds.Size;
        if (Holder(Scroll) is { } part) ShowLater(part);
    }

    public override bool BecomeFirstResponder()
    {
        if (IsFirstResponder) return true;
        if (!base.BecomeFirstResponder()) return false;
        KeyboardFrame.Draw(this);
        Took(this);
        return true;
    }

    public override bool ResignFirstResponder()
    {
        KeyboardFrame.Remove(this);
        return base.ResignFirstResponder();
    }

    /// <summary>VoiceOver's own way to leave a panel.</summary>
    public override bool AccessibilityPerformEscape()
    {
        _view.Close();
        return true;
    }

    public void Took(UIView part) => _view.TookKeyboard();

    public void Typed() => _view.Typed();

    [Export(CommentKeys.Action)]
    public void OnKey(UIKeyCommand key) => Press(this, key);

    public void Press(UIView part, UIKeyCommand key)
    {
        string? input = key.Input?.ToString();
        if (input == UIKeyCommand.Escape) _view.Close(); // what is being written stays
        else if (input == "\t") Step(part, key.ModifierFlags.HasFlag(UIKeyModifierFlags.Shift) ? -1 : 1);
        else if (part is CommentBox box) box.Save();
        else if (input is "\r" or " ") Activate(part, input);
        else GoToCard(part, input);
    }

    /// <summary>What is above the cards and does not scroll, and the cards.</summary>
    protected void Build(params UIView[] above)
    {
        var all = new UIStackView([.. above, Scroll]) { Axis = UILayoutConstraintAxis.Vertical, Spacing = 8, TranslatesAutoresizingMaskIntoConstraints = false };
        AddSubview(all);
        Scroll.AddSubview(Rows);
        NSLayoutConstraint.ActivateConstraints([
            all.LeadingAnchor.ConstraintEqualTo(LeadingAnchor),
            all.TrailingAnchor.ConstraintEqualTo(TrailingAnchor),
            all.TopAnchor.ConstraintEqualTo(TopAnchor),
            all.BottomAnchor.ConstraintEqualTo(BottomAnchor),
            Rows.LeadingAnchor.ConstraintEqualTo(Scroll.ContentLayoutGuide.LeadingAnchor),
            Rows.TrailingAnchor.ConstraintEqualTo(Scroll.ContentLayoutGuide.TrailingAnchor),
            Rows.TopAnchor.ConstraintEqualTo(Scroll.ContentLayoutGuide.TopAnchor),
            Rows.BottomAnchor.ConstraintEqualTo(Scroll.ContentLayoutGuide.BottomAnchor),
            Rows.WidthAnchor.ConstraintEqualTo(Scroll.FrameLayoutGuide.WidthAnchor),
        ]);
    }

    /// <summary>The views in this order. One that stays is only moved, which leaves the keyboard where it is.</summary>
    protected void Place(IReadOnlyList<UIView> views)
    {
        for (int at = 0; at < views.Count; at++)
        {
            UIView[] now = Rows.ArrangedSubviews;
            if (at >= now.Length || !ReferenceEquals(now[at], views[at])) Rows.InsertArrangedSubview(views[at], (nuint)at);
        }
    }

    /// <summary>The place an arrow key starts from when a part that is in no card has the keyboard: before card 0 it is -1.</summary>
    protected virtual int PlaceOf(UIView part, bool down) => down ? -1 : 0;

    protected void Give(UIView part)
    {
        Show(part);
        part.BecomeFirstResponder();
        ShowLater(part);
    }

    /// <summary>A new card has its full height only after its buttons have been laid out.</summary>
    protected void ShowLater(UIView part) => _view.Dispatcher.Post(() =>
    {
        if (part.IsFirstResponder) Show(part);
    });

    protected static UIView? Holder(UIView view)
    {
        if (view.IsFirstResponder) return view;
        foreach (UIView child in view.Subviews)
        {
            if (Holder(child) is { } found) return found;
        }

        return null;
    }

    protected static bool CanStop(UIView view) => view is not UIControl { Enabled: false } && IsShown(view);

    protected static bool IsShown(UIView view)
    {
        for (UIView? at = view; at is not null and not CardStack; at = at.Superview)
        {
            if (at.Hidden) return false;
        }

        return true;
    }

    private static void Activate(UIView part, string input)
    {
        if (part is CommentButton button) button.Press();
        else if (part is PanelCard card && input == "\r") card.Open();
    }

    private static PanelCard? CardOf(UIView part)
    {
        for (UIView? at = part; at is not null; at = at.Superview)
        {
            if (at is PanelCard card) return card;
        }

        return null;
    }

    /// <summary>Tab: to the next part, and after the last one to the text.</summary>
    private void Step(UIView part, int by)
    {
        UIView[] stops = [.. Stops.Where(CanStop)];
        // A text that is being selected is not a stop: its card is.
        int at = Array.IndexOf(stops, part is CommentText ? CardOf(part) : part);
        int next = at < 0 ? (by > 0 ? 0 : -1) : at + by;
        if (next >= 0 && next < stops.Length) Give(stops[next]);
        else _view.ToText();
    }

    private void GoToCard(UIView part, string? input)
    {
        PanelCard[] cards = [.. Cards];
        bool down = input == UIKeyCommand.DownArrow;
        if (cards.Length == 0 || part is PanelCard { IsFirstResponder: true } tall && input != UIKeyCommand.Home && input != UIKeyCommand.End && ReadOn(tall, down)) return;
        int at = Array.IndexOf(cards, CardOf(part));
        if (at < 0) at = PlaceOf(part, down);
        int next = input == UIKeyCommand.Home ? 0 : input == UIKeyCommand.End ? cards.Length - 1 : down ? at + 1 : at - 1;
        if (next >= 0 && next < cards.Length) Give(cards[next]);
    }

    /// <summary>A card that is higher than the panel is read to its end before the arrow keys leave it.</summary>
    private bool ReadOn(PanelCard card, bool down)
    {
        CGRect place = Scroll.ConvertRectFromView(card.Bounds, card);
        nfloat top = Scroll.ContentOffset.Y, room = Scroll.Bounds.Height;
        nfloat left = down ? place.Bottom - (top + room) : top - place.Top;
        if (left <= 1) return false;
        nfloat step = (nfloat)Math.Min(left, room * 0.8);
        Scroll.SetContentOffset(new CGPoint(0, down ? top + step : top - step), false);
        return true;
    }

    private void Show(UIView part)
    {
        LayoutIfNeeded();
        if (!part.IsDescendantOfView(Scroll)) return;
        CGRect place = Scroll.ConvertRectFromView(part.Bounds, part);
        if (place.Height > Scroll.Bounds.Height) place.Height = Scroll.Bounds.Height; // of a high one the beginning
        Scroll.ScrollRectToVisible(place, false);
    }
}
