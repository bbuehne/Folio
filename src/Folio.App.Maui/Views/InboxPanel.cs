using System.Collections.Specialized;
using System.ComponentModel;
using CoreGraphics;
using Folio.ViewModels;
using Folio.ViewModels.Connections;
using Folio.ViewModels.Inbox;
using Folio.ViewModels.Notifications;
using Folio.ViewModels.Shell;
using Microsoft.Maui.Handlers;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>
/// What the connected Claude sessions ask, and the answers given (ADR 0844, 0903). One <see cref="InboxViewModel"/> does the work for the
/// panels of all windows. Every text of a session is shown as plain text beside the name of that session.
/// </summary>
internal sealed class InboxPanel : Grid, IDisposable
{
    private const string SwitchedOff = "Claude sessions are switched off, so Folio asks you before each one connects. To let sessions with the folio-link mod connect without asking, turn them on in Settings, Connections.";

    private readonly InboxViewModel _inbox;
    private readonly InboxNotifications _notifications;
    private readonly ConnectionsViewModel _connections;
    private readonly Label _title = new() { FontSize = 14, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
    private readonly Label _off = TextOf(SwitchedOff, "InboxConnectorOff");
    private readonly Label _empty = TextOf("No session has sent anything yet.", "InboxEmpty");
    private readonly InboxList _list;

    /// <param name="app">Its Inbox is attached before the first window.</param>
    /// <param name="close">The user closes the panel.</param>
    /// <param name="tookKeyboard">The user went from the document to the panel.</param>
    /// <param name="toText">The user goes back to the document.</param>
    /// <param name="typed">The user writes an answer.</param>
    public InboxPanel(AppViewModel app, Action close, Action tookKeyboard, Action toText, Action typed, IUiDispatcher dispatcher)
    {
        _inbox = app.Inbox!;
        _notifications = app.InboxNotifications!;
        _connections = app.Connections!;
        FolioWindowPage.SetTextColor(_title);
        SemanticProperties.SetHeadingLevel(_title, SemanticHeadingLevel.Level2);
        Button hide = FolioWindowPage.MakeButton("✕", close);
        ToolTipProperties.SetText(hide, "Close (Escape)");
        SemanticProperties.SetDescription(hide, "Close Inbox");
        _list = new InboxList { Model = _inbox, Dispatcher = dispatcher, Close = close, TookKeyboard = tookKeyboard, ToText = toText, Typed = typed };

        RowSpacing = 6;
        ColumnSpacing = 6;
        Padding = new Thickness(10, 8);
        RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star)];
        ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)];
        this.Add(_title, 0, 0);
        this.Add(hide, 1, 0);
        AddWide(_off, 1);
        AddWide(_empty, 2);
        AddWide(_list, 3);
        this.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#e9e9e9"), Color.FromArgb("#2a2a2a"));
        AutomationId = "InboxPanel";
        _notifications.PropertyChanged += OnModelChanged;
        _connections.PropertyChanged += OnModelChanged;
        ((INotifyCollectionChanged)_inbox.Sessions).CollectionChanged += OnSessionsChanged;
        Draw();
    }

    /// <summary>A part of the panel, not the document, has the keyboard.</summary>
    public bool HasKeyboard => _list.Native?.HasKeyboard == true;

    /// <summary>The first question that waits gets the keyboard, else the panel itself.</summary>
    public void TakeKeyboard() => _list.Native?.TakeKeyboard();

    /// <summary>The user clicked the notification of <paramref name="item"/>.</summary>
    public void TakeKeyboard(InboxItemViewModel item) => _list.Native?.TakeKeyboard(item);

    public void Dispose()
    {
        _notifications.PropertyChanged -= OnModelChanged;
        _connections.PropertyChanged -= OnModelChanged;
        ((INotifyCollectionChanged)_inbox.Sessions).CollectionChanged -= OnSessionsChanged;
        _list.Handler?.DisconnectHandler();
    }

    private static Label TextOf(string text, string id)
    {
        var label = new Label { Text = text, FontSize = 13, LineBreakMode = LineBreakMode.WordWrap, AutomationId = id };
        FolioWindowPage.SetTextColor(label);
        return label;
    }

    private void AddWide(View view, int row)
    {
        this.Add(view, 0, row);
        this.SetColumnSpan(view, 2);
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(InboxNotifications.Count) or nameof(ConnectionsViewModel.IsClaudeSessionsOn)) Draw();
    }

    private void OnSessionsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Draw();

    private void Draw()
    {
        _title.Text = _notifications.HasBadge ? $"Inbox ({_notifications.BadgeText})" : "Inbox";
        SemanticProperties.SetDescription(_title, "Inbox. " + _notifications.AccessibleText);
        _off.IsVisible = !_connections.IsClaudeSessionsOn;
        _empty.IsVisible = _inbox.Sessions.Count == 0;
    }
}

/// <summary>The sessions with their items and the answers given, drawn by views of the Mac.</summary>
internal sealed class InboxList : CardList
{
    public required InboxViewModel Model { get; init; }

    public InboxStack? Native => (Handler as InboxListHandler)?.PlatformView;
}

internal sealed class InboxListHandler() : ViewHandler<InboxList, InboxStack>(Mapper)
{
    public static readonly PropertyMapper<InboxList, InboxListHandler> Mapper = new(ViewMapper);

    protected override InboxStack CreatePlatformView() => new(VirtualView);

    protected override void DisconnectHandler(InboxStack platformView)
    {
        platformView.End();
        base.DisconnectHandler(platformView);
    }
}

/// <summary>For each session its name and state and then its items, as <see cref="InboxViewModel"/> orders them; at the end the answers given.</summary>
internal sealed class InboxStack : CardStack
{
    private readonly InboxViewModel _model;
    private readonly InboxHistory _history;
    private readonly Dictionary<InboxSessionViewModel, InboxSessionHeader> _sessions = [];
    private readonly Dictionary<InboxItemViewModel, InboxCard> _cards = [];

    public InboxStack(InboxList view)
        : base(view, "Inbox")
    {
        _model = view.Model;
        _history = new InboxHistory(_model.History, this);
        Build();
        ((INotifyCollectionChanged)_model.Sessions).CollectionChanged += OnListChanged;
        DrawRows();
    }

    protected override IEnumerable<PanelCard> Cards => _model.Sessions.SelectMany(s => s.Items).Select(item => _cards.GetValueOrDefault(item)).OfType<InboxCard>();

    protected override IEnumerable<UIView> Stops => _model.Sessions
        .SelectMany(s => (_sessions.GetValueOrDefault(s)?.Stops ?? []).Concat(s.Items.SelectMany(item => _cards.GetValueOrDefault(item)?.Stops ?? [])))
        .Concat(_history.Stops);

    public override void End()
    {
        ((INotifyCollectionChanged)_model.Sessions).CollectionChanged -= OnListChanged;
        foreach (InboxSessionViewModel session in _sessions.Keys.ToArray()) Drop(session);
        foreach (InboxCard card in _cards.Values) card.End();
        _cards.Clear();
        _history.End();
    }

    public override void TakeKeyboard()
    {
        if (_cards.Values.Any(c => c.Item.IsWaitingForPerson)) TakeKeyboard(_model.Sessions.SelectMany(s => s.Items).First(i => i.IsWaitingForPerson));
        else Give(Cards.FirstOrDefault() ?? (UIView)this);
    }

    /// <summary>
    /// The box for the answer; the card when nothing can be answered any more, or when it is so high that its question would be out of sight
    /// beside the box; the panel when the item is gone.
    /// </summary>
    public void TakeKeyboard(InboxItemViewModel item)
    {
        Window?.LayoutIfNeeded(); // a panel that just opened has no height yet
        if (!_cards.TryGetValue(item, out InboxCard? card)) Give(this);
        else Give(item.IsWaitingForPerson && card.Bounds.Height <= Scroll.Bounds.Height ? card.Box : card);
    }

    private void OnListChanged(object? sender, NotifyCollectionChangedEventArgs e) => DrawRows();

    private void DrawRows()
    {
        UIView? holder = Holder(this);
        InboxItemViewModel[] items = [.. _model.Sessions.SelectMany(s => s.Items)];
        foreach (InboxSessionViewModel gone in _sessions.Keys.Except(_model.Sessions).ToArray()) Drop(gone);
        foreach ((InboxItemViewModel item, InboxCard card) in _cards.Where(pair => !items.Contains(pair.Key)).ToArray())
        {
            _cards.Remove(item);
            card.End();
            card.RemoveFromSuperview();
        }

        List<UIView> rows = [];
        foreach (InboxSessionViewModel session in _model.Sessions)
        {
            rows.Add(HeaderOf(session));
            foreach (InboxItemViewModel item in session.Items)
            {
                if (!_cards.TryGetValue(item, out InboxCard? card)) _cards[item] = card = new InboxCard(item, session, this);
                rows.Add(card);
            }
        }

        Place([.. rows, _history]);
        if (holder is null) return;
        // An item that its session took back had the keyboard. It must not go to the box of another one: what the user types on would
        // be the answer to a question they have not read.
        if (holder.IsDescendantOfView(this)) ShowLater(holder);
        else BecomeFirstResponder();
    }

    private InboxSessionHeader HeaderOf(InboxSessionViewModel session)
    {
        if (_sessions.TryGetValue(session, out InboxSessionHeader? header)) return header;
        ((INotifyCollectionChanged)session.Items).CollectionChanged += OnListChanged;
        return _sessions[session] = new InboxSessionHeader(session, this);
    }

    private void Drop(InboxSessionViewModel session)
    {
        ((INotifyCollectionChanged)session.Items).CollectionChanged -= OnListChanged;
        if (!_sessions.Remove(session, out InboxSessionHeader? header)) return;
        header.End();
        header.RemoveFromSuperview();
    }
}
