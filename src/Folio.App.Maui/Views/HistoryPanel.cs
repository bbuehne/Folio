using System.ComponentModel;
using CoreGraphics;
using Folio.Core.History;
using Folio.ViewModels.History;
using Folio.ViewModels.Shell;
using Foundation;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>
/// The versions of a tab's file that Folio kept (ADR 0833, 0890), next to the text. One selected version is shown in place of the text,
/// two are compared. The tab's <see cref="HistoryPanelViewModel"/> does the work.
/// </summary>
internal sealed class HistoryPanel : Grid, IDisposable
{
    private readonly HistoryPanelViewModel _model;
    private readonly HistoryList _list;
    private readonly Label _note = TextOf("HistoryNote");
    private readonly Label _view = TextOf("HistoryViewStatus");
    private readonly Label _status = TextOf("HistoryStatus");
    private readonly Label _empty = TextOf("HistoryEmpty");
    private readonly Button _compareCurrent;
    private readonly Button _comparePrevious;
    private readonly Button _restore;
    private readonly Button _clear;

    /// <param name="model">The tab's history.</param>
    /// <param name="tookKeyboard">The user went from the document to the list.</param>
    /// <param name="toText">The user goes back to the document, which stays as it is.</param>
    public HistoryPanel(HistoryPanelViewModel model, Action tookKeyboard, Action toText)
    {
        _model = model;
        _list = new HistoryList { Model = model, TookKeyboard = tookKeyboard, ToText = toText };
        _compareCurrent = Act("Compare with Current", "Shows the selected version against the text in the tab, saved or not. You can put single changes back.", () => _ = model.CompareWithCurrentAsync());
        _comparePrevious = Act("Compare with Previous", "Shows what changed from the version before the selected one.", () => _ = model.CompareWithPreviousAsync());
        _restore = Act("Restore", "Puts the selected version into the tab as an unsaved change. Command+Z undoes it; the file changes only when you save.", () => _ = model.RestoreAsync());
        _clear = Act("Clear This File's History...", "Removes every version of this file that Folio kept, after asking. The file itself is not changed.", () => _ = model.ClearFileHistoryAsync());
        _clear.HorizontalOptions = LayoutOptions.Start;

        var title = new Label { Text = "History", FontSize = 14, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
        FolioWindowPage.SetTextColor(title);
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level2);
        Button close = Act("✕", "Close (Escape)", model.Close);
        SemanticProperties.SetDescription(close, "Close History");
        close.HorizontalOptions = LayoutOptions.End;

        RowSpacing = 6;
        ColumnSpacing = 6;
        Padding = new Thickness(10, 8);
        RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)];
        ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)];
        this.Add(title, 0, 0);
        this.Add(close, 1, 0);
        AddWide(_note, 1);
        this.Add(_compareCurrent, 0, 2);
        this.Add(_restore, 1, 2);
        this.Add(_comparePrevious, 0, 3);
        AddWide(_view, 4);
        AddWide(_status, 5);
        AddWide(_list, 6);
        AddWide(_empty, 6);
        AddWide(_clear, 7);
        _empty.VerticalOptions = LayoutOptions.Start;
        _empty.InputTransparent = true;
        _note.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#fff4ce"), Color.FromArgb("#433519"));
        _note.Padding = new Thickness(8, 6);
        this.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#e9e9e9"), Color.FromArgb("#2a2a2a"));
        AutomationId = "HistoryPanel";
        model.PropertyChanged += OnModelChanged;
        Draw();
    }

    /// <summary>The list, not the document, has the keyboard.</summary>
    public bool HasKeyboard => (_list.Handler as HistoryListHandler)?.PlatformView.IsFirstResponder == true;

    public void TakeKeyboard()
    {
        if (_list.Handler is not HistoryListHandler { PlatformView: { } table }) return;
        table.TakeKeyboard();
        KeyboardFrame.Draw(table);
    }

    public void Dispose()
    {
        _model.PropertyChanged -= OnModelChanged;
        _list.Handler?.DisconnectHandler();
    }

    private static Label TextOf(string id)
    {
        var label = new Label { FontSize = 13, LineBreakMode = LineBreakMode.WordWrap, AutomationId = id };
        FolioWindowPage.SetTextColor(label);
        return label;
    }

    private static Button Act(string title, string tip, Action act)
    {
        Button button = FolioWindowPage.MakeButton(title, act);
        ToolTipProperties.SetText(button, tip);
        return button;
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
        string? news = e.PropertyName switch
        {
            nameof(HistoryPanelViewModel.NoteText) => _model.NoteText,
            nameof(HistoryPanelViewModel.ViewStatusText) => _model.ViewStatusText,
            nameof(HistoryPanelViewModel.StatusText) => _model.StatusText,
            _ => null,
        };
        if (news is { Length: > 0 } && UIAccessibility.IsVoiceOverRunning) UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, new NSString(news));
    }

    private void Draw()
    {
        Say(_note, _model.NoteText);
        Say(_view, _model.ViewStatusText);
        Say(_status, _model.StatusText);
        Say(_empty, _model.HasItems ? string.Empty : _model.IsLoading ? "Reading the history..." : _model.EmptyText);
        _compareCurrent.IsEnabled = _model.CanCompareWithCurrent;
        _comparePrevious.IsEnabled = _model.CanCompareWithPrevious;
        _restore.IsEnabled = _model.CanRestore;
        _clear.IsEnabled = _model.CanClear;
    }
}

/// <summary>The list of versions in the panel, drawn by a native table.</summary>
internal sealed class HistoryList : View
{
    public required HistoryPanelViewModel Model { get; init; }

    public required Action TookKeyboard { get; init; }

    public required Action ToText { get; init; }
}

internal sealed class HistoryListHandler() : ViewHandler<HistoryList, HistoryTable>(Mapper)
{
    public static readonly PropertyMapper<HistoryList, HistoryListHandler> Mapper = new(ViewMapper);

    protected override HistoryTable CreatePlatformView() => new(VirtualView);

    protected override void DisconnectHandler(HistoryTable platformView)
    {
        platformView.End();
        base.DisconnectHandler(platformView);
    }
}

internal sealed class HistoryTable : UITableView
{
    private const string KeyAction = "folioHistoryKey:";
    private const int PageRows = 8;

    private readonly HistoryList _view;
    private readonly RowSelection<HistoryItemViewModel> _selection;

    public HistoryTable(HistoryList view)
        : base(CGRect.Empty, UITableViewStyle.Plain)
    {
        _view = view;
        _selection = new RowSelection<HistoryItemViewModel>(() => view.Model.Items);
        RowHeight = 46;
        SeparatorStyle = UITableViewCellSeparatorStyle.None;
        BackgroundColor = UIColor.Clear;
        AllowsMultipleSelection = true;
        AllowsFocus = false; // the arrow keys are the list's, not the Mac's way of going from control to control
        AllowsKeyboardScrolling = false; // else the arrow keys scroll a long list and never move the selection
        AccessibilityIdentifier = "HistoryList";
        AccessibilityLabel = "Versions, newest first";
        RegisterClassForCellReuse(typeof(HistoryRow), HistoryRow.Key);
        Source = new Lines(this);
        AddGestureRecognizer(new UITapGestureRecognizer(OnClick) { CancelsTouchesInView = false, ShouldRecognizeSimultaneously = (_, _) => true });
        _selection.Adopt(view.Model.Selected); // the user came back to a tab whose versions were open
        DrawSelection();
        _selection.Changed += OnSelected;
        view.Model.PropertyChanged += OnModelChanged;
    }

    public override bool CanBecomeFirstResponder => true;

    public override UIKeyCommand[] KeyCommands => [
        KeyOf(UIKeyCommand.UpArrow), KeyOf(UIKeyCommand.DownArrow), KeyOf(UIKeyCommand.UpArrow, UIKeyModifierFlags.Shift), KeyOf(UIKeyCommand.DownArrow, UIKeyModifierFlags.Shift),
        KeyOf(UIKeyCommand.Home), KeyOf(UIKeyCommand.End), KeyOf(UIKeyCommand.Home, UIKeyModifierFlags.Shift), KeyOf(UIKeyCommand.End, UIKeyModifierFlags.Shift),
        KeyOf(UIKeyCommand.PageUp), KeyOf(UIKeyCommand.PageDown), KeyOf(UIKeyCommand.PageUp, UIKeyModifierFlags.Shift), KeyOf(UIKeyCommand.PageDown, UIKeyModifierFlags.Shift),
        KeyOf(new NSString("\r")), KeyOf(new NSString("\t")), KeyOf(UIKeyCommand.Escape),
    ];

    public void End()
    {
        _selection.Changed -= OnSelected;
        _view.Model.PropertyChanged -= OnModelChanged;
    }

    public void TakeKeyboard()
    {
        if (IsFirstResponder) return;
        BecomeFirstResponder();
        _view.TookKeyboard();
    }

    public override bool ResignFirstResponder()
    {
        KeyboardFrame.Remove(this);
        return base.ResignFirstResponder();
    }

    [Export(KeyAction)]
    public void OnKey(UIKeyCommand key)
    {
        string? input = key.Input?.ToString();
        bool extend = key.ModifierFlags.HasFlag(UIKeyModifierFlags.Shift);
        if (input == UIKeyCommand.UpArrow) _selection.Move(-1, extend);
        else if (input == UIKeyCommand.DownArrow) _selection.Move(1, extend);
        else if (input == UIKeyCommand.Home) _selection.MoveToEdge(last: false, extend);
        else if (input == UIKeyCommand.End) _selection.MoveToEdge(last: true, extend);
        else if (input == UIKeyCommand.PageUp) _selection.Move(-PageRows, extend);
        else if (input == UIKeyCommand.PageDown) _selection.Move(PageRows, extend);
        else if (input == UIKeyCommand.Escape) _view.Model.Close();
        else if (input == "\t") _view.ToText();
        else _ = _view.Model.CompareWithCurrentAsync();
        if (_selection.Current is { } current && _view.Model.Items.IndexOf(current) is >= 0 and int index)
        {
            ScrollToRow(NSIndexPath.FromRowSection(index, 0), UITableViewScrollPosition.None, false);
        }
    }

    private static UIKeyCommand KeyOf(NSString input, UIKeyModifierFlags modifiers = 0)
    {
        UIKeyCommand key = UIKeyCommand.Create(input, modifiers, new Selector(KeyAction));
        key.WantsPriorityOverSystemBehavior = true;
        return key;
    }

    private void OnClick(UITapGestureRecognizer gesture)
    {
        NSIndexPath? path = IndexPathForRowAtPoint(gesture.LocationInView(this)); // before anything can move the list
        TakeKeyboard();
        if (path is null || ItemAt(path) is not { } item) return;
        if (gesture.ModifierFlags.HasFlag(UIKeyModifierFlags.Command)) _selection.Toggle(item);
        else if (gesture.ModifierFlags.HasFlag(UIKeyModifierFlags.Shift)) _selection.ExtendTo(item);
        else _selection.Choose(item);
    }

    /// <summary>VoiceOver and other helpers press a row to see that version.</summary>
    private void Press(HistoryItemViewModel item)
    {
        TakeKeyboard();
        _selection.Choose(item);
    }

    private HistoryItemViewModel? ItemAt(NSIndexPath path) => path.Row < _view.Model.Items.Count ? _view.Model.Items[path.Row] : null;

    private void OnSelected(object? sender, EventArgs e)
    {
        DrawSelection();
        if (_selection.Selected is { Count: > 0 } selected) _ = _view.Model.SetSelectionAsync(selected);
    }

    /// <summary>The view model says this at the end of every reading of the list, also when only the times changed.</summary>
    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(HistoryPanelViewModel.HasItems)) return;
        _selection.Prune();
        ReloadData();
        DrawSelection();
    }

    private void DrawSelection()
    {
        for (int i = 0; i < _view.Model.Items.Count; i++)
        {
            NSIndexPath path = NSIndexPath.FromRowSection(i, 0);
            if (_selection.Contains(_view.Model.Items[i])) SelectRow(path, false, UITableViewScrollPosition.None);
            else DeselectRow(path, false);
        }
    }

    private sealed class Lines(HistoryTable table) : UITableViewSource
    {
        public override nint RowsInSection(UITableView tableview, nint section) => table._view.Model.Items.Count;

        public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
        {
            var cell = (HistoryRow)tableView.DequeueReusableCell(HistoryRow.Key, indexPath);
            if (table.ItemAt(indexPath) is { } item) cell.Show(item, table.Press);
            return cell;
        }

        // Only OnClick and the keys select: they know about Shift and Command.
        public override NSIndexPath? WillSelectRow(UITableView tableView, NSIndexPath indexPath) => null;

        public override NSIndexPath? WillDeselectRow(UITableView tableView, NSIndexPath indexPath) => null;
    }
}

/// <summary>One version: a picture and words for how it came about, when, its size and how much that changed.</summary>
internal sealed class HistoryRow : UITableViewCell
{
    public static readonly NSString Key = new(nameof(HistoryRow));

    private const int Picture = 30;
    private const int Edge = 8;

    private readonly UIImageView _picture = new() { ContentMode = UIViewContentMode.Center, TintColor = UIColor.SecondaryLabel };
    private readonly UILabel _kind = new() { Font = UIFont.BoldSystemFontOfSize(14)!, LineBreakMode = UILineBreakMode.TailTruncation };
    private readonly UILabel _time = new() { Font = UIFont.SystemFontOfSize(13)!, TextColor = UIColor.SecondaryLabel, TextAlignment = UITextAlignment.Right };
    private readonly UILabel _size = new() { Font = UIFont.SystemFontOfSize(13)!, TextColor = UIColor.SecondaryLabel, LineBreakMode = UILineBreakMode.TailTruncation };
    private readonly UIToolTipInteraction _tip = new();
    private HistoryItemViewModel? _item;
    private Action<HistoryItemViewModel>? _press;

    [Export("initWithStyle:reuseIdentifier:")]
    public HistoryRow(UITableViewCellStyle style, NSString key)
        : base(style, key)
    {
        BackgroundColor = UIColor.Clear;
        SelectedBackgroundView = new UIView { BackgroundColor = FolderRow.Chosen };
        ContentView.AddSubviews(_picture, _kind, _time, _size);
        AddInteraction(_tip);
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
    }

    public override bool AccessibilityActivate()
    {
        if (_item is not { } item || _press is not { } press) return false;
        press(item);
        return true;
    }

    public void Show(HistoryItemViewModel item, Action<HistoryItemViewModel> press)
    {
        _item = item;
        _press = press;
        _picture.Image = UIImage.GetSystemImage(item.Entry.Kind switch
        {
            HistoryVersionKind.External => "gearshape",
            HistoryVersionKind.Saved => "square.and.arrow.down",
            HistoryVersionKind.Restored => "clock.arrow.circlepath",
            HistoryVersionKind.Deleted => "trash",
            HistoryVersionKind.Renamed => "pencil",
            _ => "doc",
        }, UIImageSymbolConfiguration.Create(13));
        _kind.Text = item.KindText;
        _time.Text = item.TimeText;
        _size.Text = $"{item.SizeText}   {item.SizeChangeText}".Trim();
        _tip.DefaultToolTip = item.AbsoluteTimeText;
        AccessibilityLabel = item.Name;
        SetNeedsLayout();
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        CGRect room = ContentView.Bounds;
        nfloat right = room.Width - Edge;
        nfloat time = NMath.Ceiling(_time.IntrinsicContentSize.Width);
        _picture.Frame = new CGRect(0, 4, Picture, 20);
        _time.Frame = new CGRect(right - time, 4, time, 20);
        _kind.Frame = new CGRect(Picture, 4, NMath.Max(0, right - time - Edge - Picture), 20);
        _size.Frame = new CGRect(Picture, 23, NMath.Max(0, right - Picture), 18);
    }
}
