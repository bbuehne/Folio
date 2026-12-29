using System.ComponentModel;
using CoreGraphics;
using Folio.App.Maui.Services;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Workspace;
using Foundation;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>The files of the open folder, drawn by a native table (ADR 0886). A click selects, a double click or Return opens.</summary>
internal sealed class FolderTree : View
{
    public required WorkspaceViewModel Workspace { get; init; }

    public required WorkspaceTreeRows Rows { get; init; }

    public required ICommandRegistry Commands { get; init; }

    /// <summary>Runs a command on the selected row.</summary>
    public required Action<string> Run { get; init; }

    /// <summary>Opens a file, or opens or closes a folder.</summary>
    public required Action<WorkspaceItemViewModel> Open { get; init; }

    /// <summary>The user went from the document to the tree.</summary>
    public required Action TookKeyboard { get; init; }

    /// <summary>Gives the tree the keyboard, with a row selected so that the user sees where it is.</summary>
    public void TakeKeyboard()
    {
        if (Rows.SelectedIndex < 0) Rows.SelectEdge(last: false);
        if (Handler is not FolderTreeHandler { PlatformView: { } table }) return;
        table.TakeKeyboard();
        KeyboardFrame.Draw(table);
    }
}

internal sealed class FolderTreeHandler() : ViewHandler<FolderTree, FolderTable>(Mapper)
{
    public static readonly PropertyMapper<FolderTree, FolderTreeHandler> Mapper = new(ViewMapper);

    protected override FolderTable CreatePlatformView() => new(VirtualView);

    protected override void DisconnectHandler(FolderTable platformView)
    {
        platformView.End();
        base.DisconnectHandler(platformView);
    }
}

internal sealed class FolderTable : UITableView
{
    private const string KeyAction = "folioTreeKey:";
    private const int PageRows = 10;

    private readonly FolderTree _view;

    public FolderTable(FolderTree view)
        : base(CGRect.Empty, UITableViewStyle.Plain)
    {
        _view = view;
        RowHeight = 26;
        SeparatorStyle = UITableViewCellSeparatorStyle.None;
        BackgroundColor = UIColor.Clear;
        AllowsFocus = false; // the arrow keys are the tree's, not the Mac's way of going from control to control
        AllowsKeyboardScrolling = false; // else the arrow keys scroll a long list and never move the selection
        AccessibilityIdentifier = "WorkspaceTree";
        AccessibilityLabel = "Files";
        RegisterClassForCellReuse(typeof(FolderRow), FolderRow.Key);
        Source = new Lines(this);
        var click = new UITapGestureRecognizer(g => OnClick(g, twice: false)) { CancelsTouchesInView = false, ShouldRecognizeSimultaneously = (_, _) => true };
        var doubleClick = new UITapGestureRecognizer(g => OnClick(g, twice: true)) { NumberOfTapsRequired = 2, CancelsTouchesInView = false, ShouldRecognizeSimultaneously = (_, _) => true };
        AddGestureRecognizer(click);
        AddGestureRecognizer(doubleClick);
        view.Rows.Changed += OnRowsChanged;
        view.Workspace.PropertyChanged += OnWorkspaceChanged;
        SelectCurrent(scroll: true);
    }

    public override bool CanBecomeFirstResponder => true;

    public override UIKeyCommand[] KeyCommands => [
        KeyOf(UIKeyCommand.UpArrow), KeyOf(UIKeyCommand.DownArrow), KeyOf(UIKeyCommand.LeftArrow), KeyOf(UIKeyCommand.RightArrow),
        KeyOf(UIKeyCommand.Home), KeyOf(UIKeyCommand.End), KeyOf(UIKeyCommand.PageUp), KeyOf(UIKeyCommand.PageDown),
        KeyOf(new NSString("\r")), KeyOf(UIKeyCommand.F2), KeyOf(new NSString("\b"), UIKeyModifierFlags.Command),
    ];

    public void End()
    {
        _view.Rows.Changed -= OnRowsChanged;
        _view.Workspace.PropertyChanged -= OnWorkspaceChanged;
    }

    [Export(KeyAction)]
    public void OnKey(UIKeyCommand key)
    {
        string? input = key.Input?.ToString();
        WorkspaceTreeRows rows = _view.Rows;
        if (input == UIKeyCommand.UpArrow) rows.MoveSelection(-1);
        else if (input == UIKeyCommand.DownArrow) rows.MoveSelection(1);
        else if (input == UIKeyCommand.LeftArrow) rows.StepOut();
        else if (input == UIKeyCommand.RightArrow) rows.StepIn();
        else if (input == UIKeyCommand.Home) rows.SelectEdge(last: false);
        else if (input == UIKeyCommand.End) rows.SelectEdge(last: true);
        else if (input == UIKeyCommand.PageUp) rows.MoveSelection(-PageRows);
        else if (input == UIKeyCommand.PageDown) rows.MoveSelection(PageRows);
        else if (input == UIKeyCommand.F2) RunScoped("F2");
        else if (input == "\b") RunScoped("Ctrl+Backspace");
        else if (_view.Workspace.SelectedItem is { } item) _view.Open(item);
    }

    private static UIKeyCommand KeyOf(NSString input, UIKeyModifierFlags modifiers = 0)
    {
        UIKeyCommand key = UIKeyCommand.Create(input, modifiers, new Selector(KeyAction));
        key.WantsPriorityOverSystemBehavior = true;
        return key;
    }

    /// <summary>The tree's own shortcuts come from the registry, so a changed one no longer answers here.</summary>
    private void RunScoped(string gesture)
    {
        FolioCommand? command = _view.Commands.Commands.FirstOrDefault(c => c.GestureScope == FolioCommand.FolderTreeScope && c.ScopedGesture == gesture);
        if (command?.IsEnabled == true) _view.Run(command.Id);
    }

    private void OnClick(UITapGestureRecognizer gesture, bool twice)
    {
        CGPoint at = gesture.LocationInView(this);
        TakeKeyboard();
        if (IndexPathForRowAtPoint(at) is not { } path || RowAt(path) is not { } row || !row.Item.IsEntry) return;
        if (!twice) row.Item.IsSelected = true;
        bool onArrow = row.Item.IsFolder && at.X < FolderRow.NameStart(row.Depth);
        if (twice == onArrow) return; // the arrow answers to every click, the rest of a row to the second one
        _view.Open(row.Item);
    }

    /// <summary>VoiceOver and other helpers press a row to open it, as UI Automation does on Windows.</summary>
    private void Press(WorkspaceItemViewModel item)
    {
        if (!item.IsEntry) return;
        TakeKeyboard();
        item.IsSelected = true;
        _view.Open(item);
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

    private WorkspaceTreeRow? RowAt(NSIndexPath path) => path.Row < _view.Rows.Rows.Count ? _view.Rows.Rows[path.Row] : null;

    private void OnRowsChanged(object? sender, EventArgs e)
    {
        ReloadData();
        SelectCurrent(scroll: false);
    }

    private void OnWorkspaceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WorkspaceViewModel.SelectedItem)) SelectCurrent(scroll: true);
    }

    private void SelectCurrent(bool scroll)
    {
        int index = _view.Rows.SelectedIndex;
        if (index >= NumberOfRowsInSection(0)) return; // rows are on their way: OnRowsChanged comes back here
        if (index < 0)
        {
            if (IndexPathForSelectedRow is { } old) DeselectRow(old, false);
            return;
        }

        NSIndexPath path = NSIndexPath.FromRowSection(index, 0);
        if (IndexPathForSelectedRow?.Row != index) SelectRow(path, false, UITableViewScrollPosition.None);
        if (scroll) ScrollToRow(path, UITableViewScrollPosition.None, false);
    }

    private sealed class Lines(FolderTable table) : UITableViewSource
    {
        public override nint RowsInSection(UITableView tableview, nint section) => table._view.Rows.Rows.Count;

        public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
        {
            var cell = (FolderRow)tableView.DequeueReusableCell(FolderRow.Key, indexPath);
            if (table.RowAt(indexPath) is { } row) cell.Show(row, table.Press);
            return cell;
        }

        public override NSIndexPath? WillSelectRow(UITableView tableView, NSIndexPath indexPath) =>
            table.RowAt(indexPath) is { Item.IsEntry: true } ? indexPath : null;

        public override void RowSelected(UITableView tableView, NSIndexPath indexPath)
        {
            if (table.RowAt(indexPath) is { } row) row.Item.IsSelected = true;
        }

        /// <summary>The menu acts on the selection, so the row under the pointer is selected first.</summary>
        public override UIContextMenuConfiguration? GetContextMenuConfiguration(UITableView tableView, NSIndexPath indexPath, CGPoint point)
        {
            if (table.RowAt(indexPath) is not { Item: { IsEntry: true } item }) return null;
            item.IsSelected = true;
            table.TakeKeyboard();
            return UIContextMenuConfiguration.Create(null, null, _ => UIMenu.Create([.. MacMenus.FolderRow.Select(Group)]));
        }

        private UIMenuElement Group(string[] ids) =>
            UIMenu.Create(string.Empty, null, UIMenuIdentifier.None, UIMenuOptions.DisplayInline, [.. ids.Select(Item).OfType<UIMenuElement>()]);

        private UIAction? Item(string id)
        {
            if (!table._view.Commands.TryGet(id, out FolioCommand? command)) return null;
            UIAction action = UIAction.Create(command!.DisplayName, null, null, _ => table._view.Run(id));
            action.Attributes = command.IsEnabled ? 0 : UIMenuElementAttributes.Disabled;
            return action;
        }
    }
}

/// <summary>One row: an arrow for a folder, a picture, the name and the letter that says how it stands against Git (ADR 0906).</summary>
internal sealed class FolderRow : UITableViewCell
{
    public static readonly NSString Key = new(nameof(FolderRow));

    private const int Step = 16;
    private const int Arrow = 20;
    private const int Picture = 22;

    public static readonly UIColor Chosen = UIColor.FromDynamicProvider(traits =>
        traits.UserInterfaceStyle == UIUserInterfaceStyle.Dark ? UIColor.FromRGB(0x1f, 0x4b, 0x73) : UIColor.FromRGB(0xc7, 0xdf, 0xf5));

    private readonly UIImageView _arrow = new() { ContentMode = UIViewContentMode.Center, TintColor = UIColor.SecondaryLabel };
    private readonly UIImageView _picture = new() { ContentMode = UIViewContentMode.Center };
    private readonly UILabel _name = new() { Font = UIFont.SystemFontOfSize(14)!, LineBreakMode = UILineBreakMode.MiddleTruncation };
    private readonly UILabel _mark = new() { Font = UIFont.BoldSystemFontOfSize(14)!, TextColor = UIColor.Label };
    private readonly UIToolTipInteraction _tip = new();
    private WorkspaceItemViewModel? _item;
    private Action<WorkspaceItemViewModel>? _press;
    private int _depth;

    [Export("initWithStyle:reuseIdentifier:")]
    public FolderRow(UITableViewCellStyle style, NSString key)
        : base(style, key)
    {
        BackgroundColor = UIColor.Clear;
        SelectedBackgroundView = new UIView { BackgroundColor = Chosen };
        ContentView.AddSubviews(_arrow, _picture, _name, _mark);
        AddInteraction(_tip);
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
    }

    /// <summary>Where the arrow of a row ends.</summary>
    public static nfloat NameStart(int depth) => 6 + (depth * Step) + Arrow;

    public override bool AccessibilityActivate()
    {
        if (_item is not { } item || _press is not { } press) return false;
        press(item);
        return true;
    }

    public void Show(WorkspaceTreeRow row, Action<WorkspaceItemViewModel> press)
    {
        WorkspaceItemViewModel item = row.Item;
        _item = item;
        _press = press;
        _depth = row.Depth;
        _arrow.Image = item.IsFolder ? Symbol(item.IsExpanded ? "chevron.down" : "chevron.right", 10) : null;
        _picture.Image = item.Kind switch
        {
            WorkspaceItemKind.Folder => Symbol(item.Warning is null ? "folder" : "exclamationmark.triangle", 13),
            WorkspaceItemKind.File => Symbol("doc", 13),
            WorkspaceItemKind.Error => Symbol("exclamationmark.triangle", 13),
            _ => null,
        };
        _picture.TintColor = item.IsFolder ? UIColor.SystemBlue : UIColor.SecondaryLabel;
        _name.Text = item.Name;
        _name.TextColor = item.IsHidden || item.IsIgnored || !item.IsEntry ? UIColor.SecondaryLabel : UIColor.Label;
        _mark.Text = item.GitMark;
        _tip.DefaultToolTip = item.ToolTipText;
        AccessibilityLabel = item.AccessibleName;
        AccessibilityValue = item.IsFolder ? item.IsExpanded ? "folder, open" : "folder, closed" : null;
        SetNeedsLayout();
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        CGRect room = ContentView.Bounds;
        nfloat x = NameStart(_depth);
        _arrow.Frame = new CGRect(x - Arrow, 0, Arrow, room.Height);
        _picture.Frame = new CGRect(x, 0, Picture, room.Height);
        x += Picture + 4;
        // The mark follows the name. A long name gets shorter, so that the mark is always there.
        nfloat mark = string.IsNullOrEmpty(_mark.Text) ? 0 : NMath.Ceiling(_mark.IntrinsicContentSize.Width);
        nfloat gap = mark > 0 ? 8 : 0;
        nfloat name = NMath.Max(0, NMath.Min(NMath.Ceiling(_name.IntrinsicContentSize.Width), room.Width - x - 8 - mark - gap));
        _name.Frame = new CGRect(x, 0, name, room.Height);
        _mark.Frame = new CGRect(x + name + gap, 0, mark, room.Height);
    }

    private static UIImage? Symbol(string name, nfloat size) => UIImage.GetSystemImage(name, UIImageSymbolConfiguration.Create(size));
}
