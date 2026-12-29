using System.ComponentModel;
using CoreGraphics;
using Folio.ViewModels.Comments;
using Folio.ViewModels.Shell;
using Foundation;
using Microsoft.Maui.Handlers;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>
/// The review comments on the document in front (ADR 0869, 0900), beside the text. The tab's <see cref="CommentsPanelViewModel"/> does the
/// work; this draws it and passes clicks and keys on. The keyboard comes into the panel only when the user asked for that.
/// </summary>
internal sealed class CommentsPanel : Grid, IDisposable
{
    private readonly Label _note = TextOf("CommentsNote");
    private readonly Label _status = TextOf("CommentsStatus");
    private readonly Label _empty = TextOf("CommentsEmpty");
    private readonly CommentList? _list;

    /// <param name="model">The comments of the tab in front; null without a tab.</param>
    /// <param name="close">The user closes the panel.</param>
    /// <param name="tookKeyboard">The user went from the document to the panel.</param>
    /// <param name="toText">The user goes back to the document.</param>
    /// <param name="typed">The user writes a comment or a reply.</param>
    public CommentsPanel(CommentsPanelViewModel? model, Action close, Action tookKeyboard, Action toText, Action typed, IUiDispatcher dispatcher)
    {
        Model = model;
        var title = new Label { Text = "Comments", FontSize = 14, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
        FolioWindowPage.SetTextColor(title);
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level2);
        Button hide = FolioWindowPage.MakeButton("✕", close);
        ToolTipProperties.SetText(hide, "Close (Escape)");
        SemanticProperties.SetDescription(hide, "Close Comments");

        RowSpacing = 6;
        ColumnSpacing = 6;
        Padding = new Thickness(10, 8);
        RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star)];
        ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)];
        this.Add(title, 0, 0);
        this.Add(hide, 1, 0);
        AddWide(_note, 1);
        AddWide(_status, 2);
        AddWide(_empty, 3);
        _note.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#fff4ce"), Color.FromArgb("#433519"));
        _note.Padding = new Thickness(8, 6);
        this.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#e9e9e9"), Color.FromArgb("#2a2a2a"));
        AutomationId = "CommentsPanel";
        if (model is not null)
        {
            _list = new CommentList { Model = model, Dispatcher = dispatcher, Close = close, TookKeyboard = tookKeyboard, ToText = toText, Typed = typed };
            AddWide(_list, 4);
            model.PropertyChanged += OnModelChanged;
        }

        Draw();
    }

    public CommentsPanelViewModel? Model { get; }

    /// <summary>A part of the panel, not the document, has the keyboard.</summary>
    public bool HasKeyboard => _list?.Native?.HasKeyboard == true;

    /// <summary>The new comment gets the keyboard, else the first comment. False without a document.</summary>
    public bool TakeKeyboard()
    {
        if (_list?.Native is not { } native) return false;
        native.TakeKeyboard();
        return true;
    }

    public void Dispose()
    {
        if (Model is not null) Model.PropertyChanged -= OnModelChanged;
        _list?.Handler?.DisconnectHandler();
    }

    internal static void Announce(string text)
    {
        if (text.Length > 0 && UIAccessibility.IsVoiceOverRunning) UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, new NSString(text));
    }

    private static Label TextOf(string id)
    {
        var label = new Label { FontSize = 13, LineBreakMode = LineBreakMode.WordWrap, AutomationId = id };
        FolioWindowPage.SetTextColor(label);
        return label;
    }

    private static void Say(Label label, string text)
    {
        label.Text = text;
        label.IsVisible = text.Length > 0;
    }

    private void AddWide(View view, int row)
    {
        this.Add(view, 0, row);
        this.SetColumnSpan(view, 2);
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        Draw();
        if (e.PropertyName is nameof(CommentsPanelViewModel.StatusText)) Announce(Model!.StatusText);
        else if (e.PropertyName is nameof(CommentsPanelViewModel.NoteText)) Announce(Model!.NoteText);
    }

    private void Draw()
    {
        Say(_note, Model?.NoteText ?? string.Empty);
        Say(_status, Model?.StatusText ?? string.Empty);
        Say(_empty, Model is null ? "No document is open." : Model.HasComments ? string.Empty : Model.EmptyText);
    }
}

/// <summary>The new comment and the comments themselves, drawn by views of the Mac.</summary>
internal sealed class CommentList : View
{
    public required CommentsPanelViewModel Model { get; init; }

    public new required IUiDispatcher Dispatcher { get; init; }

    public required Action Close { get; init; }

    public required Action TookKeyboard { get; init; }

    public required Action ToText { get; init; }

    /// <summary>The user writes in one of the boxes.</summary>
    public required Action Typed { get; init; }

    public CommentStack? Native => (Handler as CommentListHandler)?.PlatformView;
}

internal sealed class CommentListHandler() : ViewHandler<CommentList, CommentStack>(Mapper)
{
    public static readonly PropertyMapper<CommentList, CommentListHandler> Mapper = new(ViewMapper);

    protected override CommentStack CreatePlatformView() => new(VirtualView);

    protected override void DisconnectHandler(CommentStack platformView)
    {
        platformView.End();
        base.DisconnectHandler(platformView);
    }
}

/// <summary>
/// The new comment, which stays in sight, and below it the comments, which scroll. A comment keeps its view as long as it is there, also when
/// it is resolved or opened again: so a refresh takes neither the keyboard nor the cursor from a reply that is being written.
/// </summary>
internal sealed class CommentStack : UIView, ICommentKeys
{
    private readonly CommentList _view;
    private readonly CommentsPanelViewModel _model;
    private readonly CommentDraft _draft;
    private readonly CommentButton _resolved;
    private readonly UIScrollView _scroll = new() { AllowsKeyboardScrolling = false, AlwaysBounceVertical = false, TranslatesAutoresizingMaskIntoConstraints = false };
    private readonly UIStackView _rows = new() { Axis = UILayoutConstraintAxis.Vertical, Spacing = 8, TranslatesAutoresizingMaskIntoConstraints = false };
    private readonly Dictionary<CommentItemViewModel, CommentCard> _cards = [];
    private bool _hadKeyboard;
    private CGSize _size;

    public CommentStack(CommentList view)
        : base(CGRect.Empty)
    {
        _view = view;
        _model = view.Model;
        Layer.CornerRadius = 6;
        AccessibilityLabel = "Comments";
        _draft = new CommentDraft(_model, this);
        _resolved = new CommentButton(string.Empty, null, this, () => _model.IsResolvedExpanded = !_model.IsResolvedExpanded);
        var all = new UIStackView([_draft, _scroll]) { Axis = UILayoutConstraintAxis.Vertical, Spacing = 8, TranslatesAutoresizingMaskIntoConstraints = false };
        AddSubview(all);
        _scroll.AddSubview(_rows);
        NSLayoutConstraint.ActivateConstraints([
            all.LeadingAnchor.ConstraintEqualTo(LeadingAnchor),
            all.TrailingAnchor.ConstraintEqualTo(TrailingAnchor),
            all.TopAnchor.ConstraintEqualTo(TopAnchor),
            all.BottomAnchor.ConstraintEqualTo(BottomAnchor),
            _rows.LeadingAnchor.ConstraintEqualTo(_scroll.ContentLayoutGuide.LeadingAnchor),
            _rows.TrailingAnchor.ConstraintEqualTo(_scroll.ContentLayoutGuide.TrailingAnchor),
            _rows.TopAnchor.ConstraintEqualTo(_scroll.ContentLayoutGuide.TopAnchor),
            _rows.BottomAnchor.ConstraintEqualTo(_scroll.ContentLayoutGuide.BottomAnchor),
            _rows.WidthAnchor.ConstraintEqualTo(_scroll.FrameLayoutGuide.WidthAnchor),
        ]);
        _model.PropertyChanged += OnModelChanged;
        _model.FocusRequested += OnFocusRequested;
        _model.Refreshing += OnRefreshing;
        _model.Refreshed += OnRefreshed;
        DrawRows();
    }

    public override bool CanBecomeFirstResponder => true;

    // Only for itself: macOS also asks the views around the one with the keyboard, and Return in a box is a new line.
    public override UIKeyCommand[] KeyCommands => IsFirstResponder ? CommentKeys.OfPart : [];

    public bool HasKeyboard => Holder(this) is not null;

    /// <summary>Nothing has the keyboard: what had it is gone.</summary>
    private bool KeyboardIsNowhere => Window is { IsKeyWindow: true } window && Holder(window) is null;

    private IEnumerable<CommentCard> Cards => _model.Open.Concat(_model.IsResolvedExpanded ? _model.Resolved : []).Select(item => _cards.GetValueOrDefault(item)).OfType<CommentCard>();

    public void End()
    {
        _model.PropertyChanged -= OnModelChanged;
        _model.FocusRequested -= OnFocusRequested;
        _model.Refreshing -= OnRefreshing;
        _model.Refreshed -= OnRefreshed;
        _draft.End();
        foreach (CommentCard card in _cards.Values) card.End();
        _cards.Clear();
    }

    /// <summary>The list gets lower when a message appears above it: what has the keyboard stays in sight.</summary>
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        if (_size == Bounds.Size) return;
        _size = Bounds.Size;
        if (Holder(_scroll) is { } part) ShowLater(part);
    }

    /// <summary>The user came to the panel by a key or a command.</summary>
    public void TakeKeyboard()
    {
        if (_model.IsComposing) Give(_draft.Box);
        else Give(Cards.FirstOrDefault() ?? (UIView)this);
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
        if (input == UIKeyCommand.Escape) _view.Close(); // what is being written stays with the tab
        else if (input == "\t") Step(part, key.ModifierFlags.HasFlag(UIKeyModifierFlags.Shift) ? -1 : 1);
        else if (part is CommentBox box) box.Save();
        else if (input is "\r" or " ") Activate(part, input);
        else GoToCard(part, input);
    }

    private static void Activate(UIView part, string input)
    {
        if (part is CommentButton button) button.Press();
        else if (part is CommentCard card && input == "\r") card.GoTo();
    }

    /// <summary>Tab: to the next part, and after the last one to the text.</summary>
    private void Step(UIView part, int by)
    {
        UIView[] stops = [.. (_model.IsComposing ? _draft.Stops : []).Concat(_model.Open.SelectMany(StopsOf)).Concat(_model.HasResolved ? [_resolved] : [])
            .Concat(_model.IsResolvedExpanded ? _model.Resolved.SelectMany(StopsOf) : []).Where(CanStop)];
        // A text that is being selected is not a stop: its comment is.
        int at = Array.IndexOf(stops, part is CommentText ? CardOf(part) : part);
        int next = at < 0 ? (by > 0 ? 0 : -1) : at + by;
        if (next >= 0 && next < stops.Length) Give(stops[next]);
        else _view.ToText();

        IEnumerable<UIView> StopsOf(CommentItemViewModel item) => _cards.GetValueOrDefault(item)?.Stops ?? [];
    }

    private static bool CanStop(UIView view)
    {
        return view is not UIControl { Enabled: false } && IsShown(view);
    }

    private static bool IsShown(UIView view)
    {
        for (UIView? at = view; at is not null and not CommentStack; at = at.Superview)
        {
            if (at.Hidden) return false;
        }

        return true;
    }

    private void GoToCard(UIView part, string? input)
    {
        CommentCard[] cards = [.. Cards];
        if (cards.Length == 0) return;
        int at = Array.IndexOf(cards, CardOf(part));
        int next = input == UIKeyCommand.Home ? 0
            : input == UIKeyCommand.End ? cards.Length - 1
            : input == UIKeyCommand.DownArrow ? (at < 0 && ReferenceEquals(part, _resolved) ? _model.Open.Count : at + 1)
            : at < 0 && ReferenceEquals(part, _resolved) ? _model.Open.Count - 1
            : at - 1;
        if (next >= 0 && next < cards.Length) Give(cards[next]);
    }

    private static CommentCard? CardOf(UIView part)
    {
        for (UIView? at = part; at is not null; at = at.Superview)
        {
            if (at is CommentCard card) return card;
        }

        return null;
    }

    private void Give(UIView part)
    {
        Show(part);
        part.BecomeFirstResponder();
        ShowLater(part);
    }

    private void Show(UIView part)
    {
        LayoutIfNeeded();
        if (part.IsDescendantOfView(_scroll)) _scroll.ScrollRectToVisible(_scroll.ConvertRectFromView(part.Bounds, part), false);
    }

    /// <summary>A new comment has its full height only after its buttons have been laid out.</summary>
    private void ShowLater(UIView part) => _view.Dispatcher.Post(() =>
    {
        if (part.IsFirstResponder) Show(part);
    });

    private static UIView? Holder(UIView view)
    {
        if (view.IsFirstResponder) return view;
        foreach (UIView child in view.Subviews)
        {
            if (Holder(child) is { } found) return found;
        }

        return null;
    }

    // ---- what the model asks for ----

    private void OnFocusRequested(object? sender, CommentFocusEventArgs e)
    {
        // After something done in the panel the keyboard follows only if it is still here, or nowhere because its comment is gone.
        if (!e.Enters && !HasKeyboard && !KeyboardIsNowhere) return;
        _view.Dispatcher.Post(() =>
        {
            if (Window is null) return;
            CommentCard? card = e.Item is { } item && _cards.GetValueOrDefault(item) is { } found && CanStop(found) ? found : null;
            if (e.Target == CommentFocusTarget.Draft && _model.IsComposing) Give(_draft.Box);
            else if (e.Target == CommentFocusTarget.Reply && card is { Box.Hidden: false }) Give(card.Box);
            else if (card is not null) Give(card);
            else TakeKeyboard();
        });
    }

    private void OnRefreshing(object? sender, EventArgs e) => _hadKeyboard = HasKeyboard;

    private void OnRefreshed(object? sender, EventArgs e)
    {
        DrawRows();
        if (!_hadKeyboard || Holder(this) is { } holder && IsShown(holder)) return;
        // The comment with the keyboard is gone, or hidden: another program resolved it. After something the user did the model says next where to go; else the panel keeps it.
        _view.Dispatcher.Post(() =>
        {
            if (Window is not null && (Holder(this) is { } still ? !IsShown(still) : KeyboardIsNowhere)) TakeKeyboard();
        });
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(CommentsPanelViewModel.IsResolvedExpanded) or nameof(CommentsPanelViewModel.ResolvedHeading):
                DrawResolved();
                break;
            case nameof(CommentsPanelViewModel.IsComposing) or nameof(CommentsPanelViewModel.DraftText) or nameof(CommentsPanelViewModel.DraftError) or nameof(CommentsPanelViewModel.DraftQuote)
                or nameof(CommentsPanelViewModel.DraftPlace) or nameof(CommentsPanelViewModel.IsSavingDraft):
                _draft.Draw();
                break;
        }
    }

    /// <summary>The cards in their order. One that stays is only moved, which leaves the keyboard where it is.</summary>
    private void DrawRows()
    {
        CommentItemViewModel[] items = [.. _model.Open, .. _model.Resolved];
        foreach ((CommentItemViewModel item, CommentCard card) in _cards.Where(pair => !items.Contains(pair.Key)).ToArray())
        {
            _cards.Remove(item);
            card.End();
            card.RemoveFromSuperview();
        }

        int at = 0;
        foreach (CommentItemViewModel item in _model.Open) Place(CardFor(item));
        Place(_resolved);
        foreach (CommentItemViewModel item in _model.Resolved) Place(CardFor(item));
        DrawResolved();

        CommentCard CardFor(CommentItemViewModel item)
        {
            if (!_cards.TryGetValue(item, out CommentCard? card)) _cards[item] = card = new CommentCard(item, this);
            return card;
        }

        void Place(UIView view)
        {
            UIView[] now = _rows.ArrangedSubviews;
            if (at >= now.Length || !ReferenceEquals(now[at], view)) _rows.InsertArrangedSubview(view, (nuint)at);
            at++;
        }
    }

    private void DrawResolved()
    {
        bool shown = _model.IsResolvedExpanded;
        _resolved.Hidden = !_model.HasResolved;
        UIButtonConfiguration look = _resolved.Configuration!;
        look.AttributedTitle = new NSAttributedString((shown ? "Hide " : "Show ") + _model.ResolvedHeading, UIFont.BoldSystemFontOfSize(13));
        _resolved.Configuration = look;
        foreach (CommentItemViewModel item in _model.Open)
        {
            if (_cards.TryGetValue(item, out CommentCard? card) && card.Hidden) card.Hidden = false;
        }

        foreach (CommentItemViewModel item in _model.Resolved)
        {
            if (_cards.TryGetValue(item, out CommentCard? card) && card.Hidden == shown) card.Hidden = !shown;
        }
    }
}
