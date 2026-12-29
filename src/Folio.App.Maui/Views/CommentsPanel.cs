using System.ComponentModel;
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
internal sealed class CommentList : CardList
{
    public required CommentsPanelViewModel Model { get; init; }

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

/// <summary>The new comment, which stays in sight, and below it the comments. A comment also keeps its view when it is resolved or opened again.</summary>
internal sealed class CommentStack : CardStack
{
    private readonly CommentList _view;
    private readonly CommentsPanelViewModel _model;
    private readonly CommentDraft _draft;
    private readonly CommentButton _resolved;
    private readonly Dictionary<CommentItemViewModel, CommentCard> _cards = [];
    private bool _hadKeyboard;

    public CommentStack(CommentList view)
        : base(view, "Comments")
    {
        _view = view;
        _model = view.Model;
        _draft = new CommentDraft(_model, this);
        _resolved = new CommentButton(string.Empty, null, this, () => _model.IsResolvedExpanded = !_model.IsResolvedExpanded);
        Build(_draft);
        _model.PropertyChanged += OnModelChanged;
        _model.FocusRequested += OnFocusRequested;
        _model.Refreshing += OnRefreshing;
        _model.Refreshed += OnRefreshed;
        DrawRows();
    }

    protected override IEnumerable<PanelCard> Cards =>
        _model.Open.Concat(_model.IsResolvedExpanded ? _model.Resolved : []).Select(item => _cards.GetValueOrDefault(item)).OfType<CommentCard>();

    protected override IEnumerable<UIView> Stops
    {
        get
        {
            return [.. _model.IsComposing ? _draft.Stops : [], .. _model.Open.SelectMany(StopsOf), .. _model.HasResolved ? [_resolved] : Array.Empty<UIView>(),
                .. _model.IsResolvedExpanded ? _model.Resolved.SelectMany(StopsOf) : []];

            IEnumerable<UIView> StopsOf(CommentItemViewModel item) => _cards.GetValueOrDefault(item)?.Stops ?? [];
        }
    }

    public override void End()
    {
        _model.PropertyChanged -= OnModelChanged;
        _model.FocusRequested -= OnFocusRequested;
        _model.Refreshing -= OnRefreshing;
        _model.Refreshed -= OnRefreshed;
        _draft.End();
        foreach (CommentCard card in _cards.Values) card.End();
        _cards.Clear();
    }

    public override void TakeKeyboard()
    {
        if (_model.IsComposing) Give(_draft.Box);
        else Give(Cards.FirstOrDefault() ?? (UIView)this);
    }

    /// <summary>The button for the resolved comments is between the open ones and them.</summary>
    protected override int PlaceOf(UIView part, bool down) => !ReferenceEquals(part, _resolved) ? base.PlaceOf(part, down) : down ? _model.Open.Count - 1 : _model.Open.Count;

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

    private void DrawRows()
    {
        CommentItemViewModel[] items = [.. _model.Open, .. _model.Resolved];
        foreach ((CommentItemViewModel item, CommentCard card) in _cards.Where(pair => !items.Contains(pair.Key)).ToArray())
        {
            _cards.Remove(item);
            card.End();
            card.RemoveFromSuperview();
        }

        Place([.. _model.Open.Select(CardFor), _resolved, .. _model.Resolved.Select(CardFor)]);
        DrawResolved();

        CommentCard CardFor(CommentItemViewModel item)
        {
            if (!_cards.TryGetValue(item, out CommentCard? card)) _cards[item] = card = new CommentCard(item, this);
            return card;
        }
    }

    private void DrawResolved()
    {
        bool shown = _model.IsResolvedExpanded;
        _resolved.Hidden = !_model.HasResolved;
        _resolved.SetTitle((shown ? "Hide " : "Show ") + _model.ResolvedHeading);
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
