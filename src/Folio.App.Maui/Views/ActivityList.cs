using System.Collections.Specialized;
using System.ComponentModel;
using CoreGraphics;
using Folio.ViewModels.Activity;
using Folio.ViewModels.Shell;
using Foundation;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>The list of the Activity panel, drawn by a native table: the files that changed, newest first.</summary>
internal sealed class ActivityList : View
{
    public required ActivityFeedViewModel Model { get; init; }

    public new required IUiDispatcher Dispatcher { get; init; }

    public required Action<ActivityRowViewModel> Open { get; init; }

    public required Action<ActivityRowViewModel> ShowChanges { get; init; }

    public required Action Close { get; init; }

    public required Action TookKeyboard { get; init; }

    public required Action ToText { get; init; }

    public required Action ToFilter { get; init; }

    public bool HasKeyboard => Table?.IsFirstResponder == true;

    private ActivityTable? Table => (Handler as ActivityListHandler)?.PlatformView;

    public void TakeKeyboard()
    {
        if (Table is not { } table) return;
        table.TakeKeyboard();
        KeyboardFrame.Draw(table);
    }
}

internal sealed class ActivityListHandler() : ViewHandler<ActivityList, ActivityTable>(Mapper)
{
    public static readonly PropertyMapper<ActivityList, ActivityListHandler> Mapper = new(ViewMapper);

    protected override ActivityTable CreatePlatformView() => new(VirtualView);

    protected override void DisconnectHandler(ActivityTable platformView)
    {
        platformView.End();
        base.DisconnectHandler(platformView);
    }
}

/// <summary>
/// The order changes while the user looks at it, whenever a program writes. So the chosen row is kept as an object and not as a place, one
/// click only chooses, and the order stands still while a button is held down and until a second click could have come.
/// </summary>
internal sealed class ActivityTable : UITableView
{
    private const string KeyAction = "folioActivityKey:";
    private const int PageRows = 5;

    private static readonly TimeSpan DoubleClick = TimeSpan.FromMilliseconds(500);

    private readonly ActivityList _view;
    private ActivityRowViewModel[] _rows = [];
    private ActivityRowViewModel? _selected;
    private bool _stale;
    private int _still;
    private bool _ended;

    public ActivityTable(ActivityList view)
        : base(CGRect.Empty, UITableViewStyle.Plain)
    {
        _view = view;
        RowHeight = AutomaticDimension;
        EstimatedRowHeight = 104;
        SeparatorStyle = UITableViewCellSeparatorStyle.SingleLine;
        SeparatorInset = UIEdgeInsets.Zero;
        BackgroundColor = UIColor.Clear;
        AllowsFocus = false; // the arrow keys are the list's, not the Mac's way of going from control to control
        AllowsKeyboardScrolling = false; // else the arrow keys scroll a long list and never move the selection
        DelaysContentTouches = false; // a button knows at once that it is held down
        AccessibilityIdentifier = "ActivityList";
        AccessibilityLabel = "Changed files, newest first";
        RegisterClassForCellReuse(typeof(ActivityRow), ActivityRow.Key);
        Source = new Lines(this);
        AddGestureRecognizer(Tap(OnClick, 1));
        AddGestureRecognizer(Tap(OnDoubleClick, 2));
        ((INotifyCollectionChanged)view.Model.Rows).CollectionChanged += OnRowsChanged;
        Read();
        ReloadData();
    }

    public override bool CanBecomeFirstResponder => true;

    public override UIKeyCommand[] KeyCommands => [
        KeyOf(UIKeyCommand.UpArrow), KeyOf(UIKeyCommand.DownArrow), KeyOf(UIKeyCommand.Home), KeyOf(UIKeyCommand.End), KeyOf(UIKeyCommand.PageUp), KeyOf(UIKeyCommand.PageDown),
        KeyOf(new NSString("\r")), KeyOf(new NSString("\r"), UIKeyModifierFlags.Command), KeyOf(new NSString("\t")), KeyOf(new NSString("\t"), UIKeyModifierFlags.Shift), KeyOf(UIKeyCommand.Escape),
    ];

    private int SelectedIndex => _selected is null ? -1 : Array.IndexOf(_rows, _selected);

    public void End()
    {
        _ended = true;
        ((INotifyCollectionChanged)_view.Model.Rows).CollectionChanged -= OnRowsChanged;
        foreach (ActivityRowViewModel row in _rows) row.PropertyChanged -= OnRowChanged;
    }

    /// <summary>By a key or a command: the user must see where the keyboard is, so a row is chosen.</summary>
    public void TakeKeyboard()
    {
        Choose(Math.Max(0, SelectedIndex));
        HoldKeyboard();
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

    [Export(KeyAction)]
    public void OnKey(UIKeyCommand key)
    {
        string? input = key.Input?.ToString();
        int last = _rows.Length - 1;
        int at = SelectedIndex;
        if (input == UIKeyCommand.UpArrow) Choose(at < 0 ? last : at - 1);
        else if (input == UIKeyCommand.DownArrow) Choose(at + 1);
        else if (input == UIKeyCommand.Home) Choose(0);
        else if (input == UIKeyCommand.End) Choose(last);
        else if (input == UIKeyCommand.PageUp) Choose(Math.Max(0, at - PageRows));
        else if (input == UIKeyCommand.PageDown) Choose(Math.Min(last, at + PageRows));
        else if (input == UIKeyCommand.Escape) _view.Close();
        else if (input == "\t" && key.ModifierFlags.HasFlag(UIKeyModifierFlags.Shift)) _view.ToFilter();
        else if (input == "\t") _view.ToText();
        else if (at < 0) return;
        else if (!key.ModifierFlags.HasFlag(UIKeyModifierFlags.Command)) _view.Open(_selected!);
        else if (_selected!.CanShowChanges) _view.ShowChanges(_selected);
    }

    /// <summary>A button of a row is held down: the rows stay where they are until <see cref="Move"/>.</summary>
    internal void StandStill() => _still++;

    internal void Move()
    {
        if (--_still == 0) Refresh();
    }

    internal void Press(ActivityRowViewModel row, Action<ActivityRowViewModel> act)
    {
        Select(row);
        act(row);
    }

    private static UIKeyCommand KeyOf(NSString input, UIKeyModifierFlags modifiers = 0)
    {
        UIKeyCommand key = UIKeyCommand.Create(input, modifiers, new Selector(KeyAction));
        key.WantsPriorityOverSystemBehavior = true;
        return key;
    }

    /// <summary>The buttons of a row take their own clicks.</summary>
    private static UITapGestureRecognizer Tap(Action<UITapGestureRecognizer> act, nuint times) => new(act)
    {
        NumberOfTapsRequired = times, CancelsTouchesInView = false, ShouldRecognizeSimultaneously = (_, _) => true, ShouldReceiveTouch = (_, touch) => touch.View is not UIButton,
    };

    private void HoldKeyboard()
    {
        if (IsFirstResponder) return;
        BecomeFirstResponder();
        _view.TookKeyboard();
    }

    private async void OnClick(UITapGestureRecognizer gesture)
    {
        NSIndexPath? path = IndexPathForRowAtPoint(gesture.LocationInView(this));
        HoldKeyboard();
        if (path is null) return;
        Select(_rows[path.Row]);
        StandStill();
        await Task.Delay(DoubleClick).ConfigureAwait(true);
        Move();
    }

    private void OnDoubleClick(UITapGestureRecognizer gesture)
    {
        if (IndexPathForRowAtPoint(gesture.LocationInView(this)) is { } path) Press(_rows[path.Row], _view.Open);
    }

    private void Select(ActivityRowViewModel row)
    {
        _selected = row;
        DrawSelection();
    }

    private void Choose(int index)
    {
        if (index < 0 || index >= _rows.Length) return;
        Select(_rows[index]);
        ScrollToRow(NSIndexPath.FromRowSection(index, 0), UITableViewScrollPosition.None, false);
    }

    private void DrawSelection()
    {
        int index = SelectedIndex;
        if (index >= 0) SelectRow(NSIndexPath.FromRowSection(index, 0), false, UITableViewScrollPosition.None);
        else if (IndexPathForSelectedRow is { } old) DeselectRow(old, false);
    }

    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Refresh();

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    /// <summary>One write changes much of a row and moves others: the table reads them once, when all is in.</summary>
    private void Refresh()
    {
        if (_stale || _still > 0 || _ended) return;
        _stale = true;
        _view.Dispatcher.Post(() =>
        {
            _stale = false;
            if (_ended || _still > 0) return; // Move comes back here
            int before = SelectedIndex;
            if (Read())
            {
                ReloadData();
                if (_selected is not null && SelectedIndex < 0) _selected = null; // filtered out, or its folder was closed
                if (IsFirstResponder && _selected is null) Choose(Math.Clamp(before, 0, Math.Max(0, _rows.Length - 1)));
            }
            else
            {
                foreach (UITableViewCell cell in VisibleCells) ((ActivityRow)cell).Draw();
                PerformBatchUpdates(null, null); // a row can be higher now
            }

            DrawSelection();
        });
    }

    /// <summary>True when there are other rows, or in another order.</summary>
    private bool Read()
    {
        ActivityRowViewModel[] now = [.. _view.Model.Rows];
        if (now.SequenceEqual(_rows)) return false;
        foreach (ActivityRowViewModel row in _rows) row.PropertyChanged -= OnRowChanged;
        foreach (ActivityRowViewModel row in now) row.PropertyChanged += OnRowChanged;
        _rows = now;
        return true;
    }

    private sealed class Lines(ActivityTable table) : UITableViewSource
    {
        public override nint RowsInSection(UITableView tableview, nint section) => table._rows.Length;

        public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
        {
            var cell = (ActivityRow)tableView.DequeueReusableCell(ActivityRow.Key, indexPath);
            cell.Show(table._rows[indexPath.Row], table, table._view);
            return cell;
        }

        // Only the clicks and the keys select.
        public override NSIndexPath? WillSelectRow(UITableView tableView, NSIndexPath indexPath) => null;

        public override NSIndexPath? WillDeselectRow(UITableView tableView, NSIndexPath indexPath) => null;
    }
}

/// <summary>A changed file: its name, when, its folder, what happened, how its tab follows it, and the buttons.</summary>
internal sealed class ActivityRow : UITableViewCell
{
    public static readonly NSString Key = new(nameof(ActivityRow));

    private readonly UILabel _name = new() { Font = UIFont.BoldSystemFontOfSize(14)!, LineBreakMode = UILineBreakMode.MiddleTruncation };
    private readonly UILabel _time = new() { Font = UIFont.SystemFontOfSize(13)!, TextColor = ProblemRow.QuietColor, TextAlignment = UITextAlignment.Right };
    private readonly UILabel _folder = new() { Font = UIFont.SystemFontOfSize(13)!, TextColor = ProblemRow.QuietColor, LineBreakMode = UILineBreakMode.MiddleTruncation };
    private readonly UILabel _what = new() { Font = UIFont.SystemFontOfSize(13)!, TextColor = UIColor.Label, Lines = 0, LineBreakMode = UILineBreakMode.WordWrap };
    private readonly UILabel _tab = new() { Font = UIFont.SystemFontOfSize(13)!, TextColor = ProblemRow.QuietColor, LineBreakMode = UILineBreakMode.TailTruncation };
    private readonly RowButton _open = new();
    private readonly RowButton _changes = new();
    private readonly UIToolTipInteraction _tip = new();
    private ActivityRowViewModel? _row;
    private ActivityTable? _table;
    private ActivityList? _view;

    public ActivityRow(NativeHandle handle)
        : base(handle)
    {
        BackgroundColor = UIColor.Clear;
        SelectedBackgroundView = new UIView { BackgroundColor = FolderRow.Chosen };
        _changes.Title = "Show Changes";
        _changes.AddInteraction(new UIToolTipInteraction("What the last write by another program changed (Command+Return)"));
        var head = new UIStackView([_name, _time]) { Axis = UILayoutConstraintAxis.Horizontal, Spacing = 8 };
        _name.SetContentHuggingPriority((float)UILayoutPriority.DefaultLow, UILayoutConstraintAxis.Horizontal);
        _name.SetContentCompressionResistancePriority((float)UILayoutPriority.DefaultLow, UILayoutConstraintAxis.Horizontal);
        _time.SetContentCompressionResistancePriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
        _time.SetContentHuggingPriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
        var room = new UIView();
        room.SetContentHuggingPriority(1, UILayoutConstraintAxis.Horizontal);
        var buttons = new UIStackView([_open, _changes, room]) { Axis = UILayoutConstraintAxis.Horizontal, Spacing = 6 };
        var all = new UIStackView([head, _folder, _what, _tab, buttons]) { Axis = UILayoutConstraintAxis.Vertical, Spacing = 2, TranslatesAutoresizingMaskIntoConstraints = false };
        all.SetCustomSpacing(5, _tab);
        all.SetCustomSpacing(5, _what);
        ContentView.AddSubview(all);
        NSLayoutConstraint bottom = all.BottomAnchor.ConstraintEqualTo(ContentView.BottomAnchor, -7);
        bottom.Priority = (float)UILayoutPriority.DefaultHigh; // while the table still has its estimated height
        NSLayoutConstraint.ActivateConstraints([
            all.TopAnchor.ConstraintEqualTo(ContentView.TopAnchor, 6),
            all.LeadingAnchor.ConstraintEqualTo(ContentView.LeadingAnchor, 8),
            all.TrailingAnchor.ConstraintEqualTo(ContentView.TrailingAnchor, -8),
            bottom,
        ]);
        AddInteraction(_tip);
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
    }

    public void Show(ActivityRowViewModel row, ActivityTable table, ActivityList view)
    {
        _row = row;
        _table = table;
        _view = view;
        Draw();
    }

    public void Draw()
    {
        if (_row is not { } row || _table is not { } table || _view is not { } view) return;
        _name.Text = row.Name;
        _time.Text = row.TimeText;
        _folder.Text = row.Folder;
        _folder.Hidden = row.Folder.Length == 0;
        _what.Text = string.Join(", ", new[] { row.KindText, row.CountText, row.SizeText }.Where(s => s.Length > 0));
        _tab.Text = row.WatchModeText;
        _tab.Hidden = row.WatchModeText.Length == 0;
        _open.Title = row.OpenText;
        _open.Set(row, table, view.Open);
        _changes.Set(row, table, view.ShowChanges);
        _changes.Hidden = !row.CanShowChanges;
        _tip.DefaultToolTip = string.Join('\n', new[] { row.FullPath, row.AbsoluteTimeText, row.ChangesNote }.Where(s => s.Length > 0));
        AccessibilityLabel = row.AccessibleName;
        AccessibilityHint = row.ChangesNote;
        AccessibilityCustomActions = !row.CanShowChanges ? [] : [new UIAccessibilityCustomAction("Show Changes", new Func<UIAccessibilityCustomAction, bool>(_ =>
        {
            table.Press(row, view.ShowChanges);
            return true;
        }))];
    }

    /// <summary>VoiceOver and other helpers press a row.</summary>
    public override bool AccessibilityActivate()
    {
        if (_row is not { } row || _table is not { } table) return false;
        table.Press(row, _view!.Open);
        return true;
    }

    /// <summary>It acts on the row that it stood in when it was pressed down.</summary>
    private sealed class RowButton : UIButton
    {
        private static readonly UIColor Fill = ProblemRow.Themed(UIColor.FromRGB(0xf6, 0xf6, 0xf6), UIColor.FromRGB(0x45, 0x45, 0x45));

        private ActivityRowViewModel? _row;
        private ActivityTable? _table;
        private Action<ActivityRowViewModel>? _act;
        private string _title = string.Empty;
        private bool _held;

        public RowButton()
            : base(CGRect.Empty)
        {
            PreferredBehavioralStyle = UIBehavioralStyle.Pad;
            UIButtonConfiguration look = UIButtonConfiguration.FilledButtonConfiguration;
            look.BaseBackgroundColor = Fill;
            look.BaseForegroundColor = UIColor.Label;
            look.ContentInsets = new NSDirectionalEdgeInsets(4, 9, 4, 9);
            Configuration = look;
            TouchDown += (_, _) =>
            {
                if (_held) return;
                _held = true;
                _table?.StandStill();
            };
            TouchUpInside += (_, _) =>
            {
                if (_row is { } row) _table?.Press(row, _act!);
                LetGo();
            };
            TouchUpOutside += (_, _) => LetGo();
            TouchCancel += (_, _) => LetGo();
        }

        public new string Title
        {
            get => _title;
            set
            {
                if (_title == value || Configuration is not { } look) return;
                _title = value;
                look.AttributedTitle = new NSAttributedString(value, UIFont.SystemFontOfSize(13));
                Configuration = look;
            }
        }

        public void Set(ActivityRowViewModel row, ActivityTable table, Action<ActivityRowViewModel> act) => (_row, _table, _act) = (row, table, act);

        private void LetGo()
        {
            if (!_held) return;
            _held = false;
            _table?.Move();
        }
    }
}
