using System.Collections.Specialized;
using System.ComponentModel;
using CoreGraphics;
using Folio.ViewModels.Settings;
using Foundation;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>The commands and their shortcuts on the Keyboard page, drawn by a native table.</summary>
internal sealed class ShortcutList : View
{
    public required ShortcutEditorViewModel Model { get; init; }
}

internal sealed class ShortcutListHandler() : ViewHandler<ShortcutList, ShortcutTable>(Mapper)
{
    public static readonly PropertyMapper<ShortcutList, ShortcutListHandler> Mapper = new(ViewMapper);

    protected override ShortcutTable CreatePlatformView() => new(VirtualView.Model);

    protected override void DisconnectHandler(ShortcutTable platformView)
    {
        platformView.End();
        base.DisconnectHandler(platformView);
    }
}

internal sealed class ShortcutTable : UITableView
{
    private const string KeyAction = "folioShortcutKey:";
    private const int PageRows = 8;

    private readonly ShortcutEditorViewModel _model;
    private bool _stale;

    public ShortcutTable(ShortcutEditorViewModel model)
        : base(CGRect.Empty, UITableViewStyle.Plain)
    {
        _model = model;
        RowHeight = 34;
        SeparatorStyle = UITableViewCellSeparatorStyle.None;
        BackgroundColor = UIColor.Clear;
        AllowsFocus = false; // the arrow keys are the list's, not the Mac's way of going from control to control
        AllowsKeyboardScrolling = false; // else the arrow keys scroll a long list and never move the selection
        AccessibilityIdentifier = "ShortcutList";
        AccessibilityLabel = "Commands and their shortcuts";
        RegisterClassForCellReuse(typeof(ShortcutRow), ShortcutRow.Key);
        Source = new Lines(this);
        model.PropertyChanged += OnModelChanged;
        model.Rows.CollectionChanged += OnRowsChanged;
        Reload();
    }

    public override bool CanBecomeFirstResponder => true;

    public override UIKeyCommand[] KeyCommands => [
        KeyOf(UIKeyCommand.UpArrow), KeyOf(UIKeyCommand.DownArrow), KeyOf(UIKeyCommand.Home), KeyOf(UIKeyCommand.End),
        KeyOf(UIKeyCommand.PageUp), KeyOf(UIKeyCommand.PageDown), KeyOf(new NSString("\r")),
    ];

    public void End()
    {
        _model.PropertyChanged -= OnModelChanged;
        _model.Rows.CollectionChanged -= OnRowsChanged;
    }

    [Export(KeyAction)]
    public void OnKey(UIKeyCommand key)
    {
        string? input = key.Input?.ToString();
        if (input == "\r")
        {
            if (_model.ChangeCommand.CanExecute(null)) _model.ChangeCommand.Execute(null);
            return;
        }

        int last = _model.Rows.Count - 1;
        if (last < 0) return;
        int now = _model.SelectedRow is { } row ? _model.Rows.IndexOf(row) : -1;
        int next = input == UIKeyCommand.UpArrow ? now - 1
            : input == UIKeyCommand.DownArrow ? now + 1
            : input == UIKeyCommand.Home ? 0
            : input == UIKeyCommand.End ? last
            : input == UIKeyCommand.PageUp ? now - PageRows
            : now + PageRows;
        Choose(_model.Rows[Math.Clamp(next, 0, last)]);
        ScrollToRow(NSIndexPath.FromRowSection(Math.Clamp(next, 0, last), 0), UITableViewScrollPosition.None, false);
    }

    private static UIKeyCommand KeyOf(NSString input)
    {
        UIKeyCommand key = UIKeyCommand.Create(input, 0, new Selector(KeyAction));
        key.WantsPriorityOverSystemBehavior = true;
        return key;
    }

    private void Choose(ShortcutRowViewModel row)
    {
        BecomeFirstResponder();
        if (!_model.IsBusy) _model.SelectedRow = row; // while a key is chosen, the choice is for the row it began with
        DrawSelection();
    }

    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e) => QueueReload();

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShortcutEditorViewModel.SelectedRow)) DrawSelection();
        else if (e.PropertyName == nameof(ShortcutEditorViewModel.Summary)) QueueReload(); // a shortcut changed
    }

    /// <summary>The model fills its list row by row; the table reads it once it is whole.</summary>
    private void QueueReload()
    {
        if (_stale) return;
        _stale = true;
        BeginInvokeOnMainThread(Reload);
    }

    private void Reload()
    {
        _stale = false;
        ReloadData();
        DrawSelection();
    }

    private void DrawSelection()
    {
        if (_stale) return;
        int index = _model.SelectedRow is { } row ? _model.Rows.IndexOf(row) : -1;
        if (index >= 0) SelectRow(NSIndexPath.FromRowSection(index, 0), false, UITableViewScrollPosition.None);
        else if (IndexPathForSelectedRow is { } selected) DeselectRow(selected, false);
    }

    private sealed class Lines(ShortcutTable table) : UITableViewSource
    {
        public override nint RowsInSection(UITableView tableview, nint section) => table._model.Rows.Count;

        public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
        {
            var cell = (ShortcutRow)tableView.DequeueReusableCell(ShortcutRow.Key, indexPath);
            if (indexPath.Row < table._model.Rows.Count) cell.Show(table._model.Rows[indexPath.Row], table.Choose);
            return cell;
        }

        public override void RowSelected(UITableView tableView, NSIndexPath indexPath)
        {
            if (indexPath.Row < table._model.Rows.Count) table.Choose(table._model.Rows[indexPath.Row]);
        }
    }
}

/// <summary>One command: its menu, its name, a note, and its shortcut at the right.</summary>
internal sealed class ShortcutRow : UITableViewCell
{
    public static readonly NSString Key = new(nameof(ShortcutRow));

    private const int Edge = 10;

    private readonly UILabel _name = new() { Font = UIFont.SystemFontOfSize(15)!, LineBreakMode = UILineBreakMode.TailTruncation };
    private readonly UILabel _keys = new() { Font = UIFont.SystemFontOfSize(16)!, TextAlignment = UITextAlignment.Right };
    private ShortcutRowViewModel? _row;
    private Action<ShortcutRowViewModel>? _choose;

    [Export("initWithStyle:reuseIdentifier:")]
    public ShortcutRow(UITableViewCellStyle style, NSString key)
        : base(style, key)
    {
        BackgroundColor = UIColor.Clear;
        SelectedBackgroundView = new UIView { BackgroundColor = FolderRow.Chosen };
        ContentView.AddSubviews(_name, _keys);
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
    }

    public override bool AccessibilityActivate()
    {
        if (_row is not { } row || _choose is not { } choose) return false;
        choose(row);
        return true;
    }

    public void Show(ShortcutRowViewModel row, Action<ShortcutRowViewModel> choose)
    {
        _row = row;
        _choose = choose;
        _name.Text = $"{row.Category}: {row.Name}" + (row.HasNote ? $"  ({row.Note})" : string.Empty);
        _keys.Text = row.ShortcutText;
        AccessibilityLabel = row.AccessibleName;
        SetNeedsLayout();
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        CGRect room = ContentView.Bounds;
        nfloat keys = NMath.Ceiling(_keys.IntrinsicContentSize.Width);
        _keys.Frame = new CGRect(room.Width - Edge - keys, 0, keys, room.Height);
        _name.Frame = new CGRect(Edge, 0, NMath.Max(0, room.Width - 3 * Edge - keys), room.Height);
    }
}
