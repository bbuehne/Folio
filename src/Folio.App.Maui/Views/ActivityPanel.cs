using System.ComponentModel;
using Folio.ViewModels.Activity;
using Folio.ViewModels.Shell;

namespace Folio.App.Maui.Views;

/// <summary>
/// The files that changed in this window's folder, and the switch of Follow Changes (ADR 0835, 0901), beside the text. The window's
/// <see cref="ActivityFeedViewModel"/> does the work; this draws it and passes clicks and keys on.
/// </summary>
internal sealed class ActivityPanel : Grid, IDisposable
{
    /// <summary>"12 s ago" is worked out again this often.</summary>
    private static readonly TimeSpan TimesInterval = TimeSpan.FromSeconds(15);

    private readonly ActivityFeedViewModel _model;
    private readonly Action _close;
    private readonly Action _toText;
    private readonly ActivityList _list;
    private readonly SearchField _filter;
    private readonly Button _follow;
    private readonly IDispatcherTimer _times;
    private readonly Label _following = TextOf("ActivityFollowStatus");
    private readonly Label _status = TextOf("ActivityStatus");
    private readonly Label _empty = TextOf("ActivityEmpty");

    /// <param name="model">The window's changed files.</param>
    /// <param name="open">Opens the file of a row, or goes to its tab.</param>
    /// <param name="showChanges">Shows what the last write from outside changed.</param>
    /// <param name="close">The user closes the panel.</param>
    /// <param name="tookKeyboard">The user went from the document to the panel.</param>
    /// <param name="toText">The user goes back to the document.</param>
    /// <param name="dispatcher">The main thread.</param>
    public ActivityPanel(
        ActivityFeedViewModel model, Action<ActivityRowViewModel> open, Action<ActivityRowViewModel> showChanges, Action close, Action tookKeyboard, Action toText, IUiDispatcher dispatcher)
    {
        _model = model;
        _close = close;
        _toText = toText;
        _list = new ActivityList
        {
            Model = model, Dispatcher = dispatcher, Open = open, ShowChanges = showChanges, Close = close, TookKeyboard = tookKeyboard, ToText = toText, ToFilter = () => _filter!.TakeKeyboard(),
        };
        _filter = new SearchField
        {
            Name = "Filter changed files",
            Hint = "Type part of a file name or folder. The Down key goes to the list. Escape clears the filter.",
            Prompt = "Filter by name",
            Read = () => model.FilterText,
            Write = text => model.FilterText = text,
            Return = GoToList,
            Escape = LeaveFilter,
            Down = GoToList,
            Step = (_, by) => Step(by),
            TookKeyboard = tookKeyboard,
            AutomationId = "ActivityFilter",
        };
        _follow = FolioWindowPage.MakeButton(string.Empty, () => model.Follow.IsOn = !model.Follow.IsOn);
        _follow.HorizontalOptions = LayoutOptions.Start;
        _follow.AutomationId = "ActivityFollow";
        ToolTipProperties.SetText(_follow, "Shows the file another program writes, in this window, without taking the keyboard");
        SemanticProperties.SetHint(_follow, "Shows the file another program writes in this window, in a new tab when it is not open. It waits while you scroll, type or change tabs.");

        var title = new Label { Text = "Activity", FontSize = 14, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
        FolioWindowPage.SetTextColor(title);
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level2);
        Button hide = FolioWindowPage.MakeButton("✕", close);
        ToolTipProperties.SetText(hide, "Close (Escape)");
        SemanticProperties.SetDescription(hide, "Close Activity");

        RowSpacing = 6;
        ColumnSpacing = 6;
        Padding = new Thickness(10, 8);
        RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star)];
        ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)];
        this.Add(title, 0, 0);
        this.Add(hide, 1, 0);
        AddWide(_follow, 1);
        AddWide(_following, 2);
        AddWide(_filter, 3);
        AddWide(_status, 4);
        AddWide(_list, 5);
        AddWide(_empty, 5);
        _empty.VerticalOptions = LayoutOptions.Start;
        _empty.InputTransparent = true;
        this.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#e9e9e9"), Color.FromArgb("#2a2a2a"));
        AutomationId = "ActivityPanel";

        model.PropertyChanged += OnModelChanged;
        model.Follow.PropertyChanged += OnModelChanged;
        _times = Dispatcher.CreateTimer();
        _times.Interval = TimesInterval;
        _times.Tick += (_, _) => model.RefreshTimes();
        _times.Start();
        Draw();
    }

    /// <summary>The list or the filter, not the document, has the keyboard.</summary>
    public bool HasKeyboard => _filter.HasKeyboard || _list.HasKeyboard;

    /// <summary>The list gets the keyboard with a row chosen, or the filter when there is no row.</summary>
    public void TakeKeyboard()
    {
        if (_model.IsEmpty) _filter.TakeKeyboard();
        else _list.TakeKeyboard();
    }

    public void Dispose()
    {
        _times.Stop();
        _model.PropertyChanged -= OnModelChanged;
        _model.Follow.PropertyChanged -= OnModelChanged;
        _list.Handler?.DisconnectHandler();
        _filter.Handler?.DisconnectHandler();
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

    private void GoToList()
    {
        if (!_model.IsEmpty) _list.TakeKeyboard();
    }

    private void Step(int by)
    {
        if (by > 0 && !_model.IsEmpty) _list.TakeKeyboard();
        else _toText();
    }

    /// <summary>The first Escape clears the filter, the next one closes the panel.</summary>
    private void LeaveFilter()
    {
        if (_model.FilterText.Length == 0)
        {
            _close();
            return;
        }

        _model.FilterText = string.Empty;
        _filter.Draw();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        Draw();
        if (e.PropertyName is nameof(ActivityFeedViewModel.StatusText)) CommentsPanel.Announce(_model.StatusText);
    }

    private void Draw()
    {
        bool on = _model.Follow.IsOn;
        _follow.Text = on ? "Follow Changes: On" : "Follow Changes: Off";
        SemanticProperties.SetDescription(_follow, _follow.Text);
        FolioWindowPage.SetSelected(_follow, on);
        Say(_following, _model.Follow.Announcement);
        Say(_status, _model.StatusText);
        Say(_empty, _model.IsEmpty ? _model.EmptyText : string.Empty);
    }
}
