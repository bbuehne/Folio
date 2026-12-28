using CoreGraphics;
using Folio.ViewModels.Shell;
using Foundation;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>What a row of the Problems panel says. An empty text takes no room.</summary>
/// <param name="File">The file with the link.</param>
/// <param name="Line">"Line 12".</param>
/// <param name="Kind">"Broken link", "Note"; empty for a backlink.</param>
/// <param name="IsError">A broken link, not a note.</param>
/// <param name="Message">What is wrong, or the heading that a backlink names.</param>
/// <param name="Folder">The file's folder in the open one.</param>
/// <param name="Context">The line of the file with the link.</param>
/// <param name="Name">All of it, as VoiceOver says it.</param>
internal sealed record LinkLine(string File, string Line, string Kind, bool IsError, string Message, string Folder, string Context, string Name);

/// <summary>One of the two lists of the Problems panel, drawn by a native table. A click or Return opens the file at the link.</summary>
internal sealed class LinkList : View
{
    public required string Name { get; init; }

    public new required IUiDispatcher Dispatcher { get; init; }

    public required IReadOnlyList<object> Rows { get; init; }

    public required Func<object?> Selected { get; init; }

    public required Action<object> Select { get; init; }

    public required Func<object, LinkLine> Read { get; init; }

    public required Action<object> Open { get; init; }

    public required Action Close { get; init; }

    public required Action TookKeyboard { get; init; }

    public required Action ToText { get; init; }

    public bool HasKeyboard => Table?.IsFirstResponder == true;

    private LinkTable? Table => (Handler as LinkListHandler)?.PlatformView;

    public void TakeKeyboard()
    {
        if (Table is not { } table) return;
        table.TakeKeyboard();
        KeyboardFrame.Draw(table);
    }

    public void Refresh() => Table?.Refresh();

    public void DrawSelection() => Table?.DrawSelection();
}

internal sealed class LinkListHandler() : ViewHandler<LinkList, LinkTable>(Mapper)
{
    public static readonly PropertyMapper<LinkList, LinkListHandler> Mapper = new(ViewMapper);

    protected override LinkTable CreatePlatformView() => new(VirtualView);
}

internal sealed class LinkTable : UITableView
{
    private const string KeyAction = "folioLinkKey:";
    private const int PageRows = 5;

    private readonly LinkList _view;
    private bool _stale;

    public LinkTable(LinkList view)
        : base(CGRect.Empty, UITableViewStyle.Plain)
    {
        _view = view;
        RowHeight = AutomaticDimension; // a message can need two lines
        EstimatedRowHeight = 76;
        SeparatorStyle = UITableViewCellSeparatorStyle.SingleLine;
        SeparatorInset = UIEdgeInsets.Zero;
        BackgroundColor = UIColor.Clear;
        AllowsFocus = false; // the arrow keys are the list's, not the Mac's way of going from control to control
        AllowsKeyboardScrolling = false; // else the arrow keys scroll a long list and never move the selection
        AccessibilityLabel = view.Name;
        RegisterClassForCellReuse(typeof(LinkRow), LinkRow.Key);
        Source = new Lines(this);
        AddGestureRecognizer(new UITapGestureRecognizer(OnClick) { CancelsTouchesInView = false, ShouldRecognizeSimultaneously = (_, _) => true });
        DrawSelection();
    }

    public override bool CanBecomeFirstResponder => true;

    public override UIKeyCommand[] KeyCommands => [
        KeyOf(UIKeyCommand.UpArrow), KeyOf(UIKeyCommand.DownArrow), KeyOf(UIKeyCommand.Home), KeyOf(UIKeyCommand.End), KeyOf(UIKeyCommand.PageUp), KeyOf(UIKeyCommand.PageDown),
        KeyOf(new NSString("\r")), KeyOf(new NSString("\t")), KeyOf(UIKeyCommand.Escape),
    ];

    private int SelectedIndex
    {
        get
        {
            object? selected = _view.Selected();
            for (int i = 0; selected is not null && i < _view.Rows.Count; i++)
            {
                if (ReferenceEquals(_view.Rows[i], selected)) return i;
            }

            return -1;
        }
    }

    /// <summary>By a key or a command: the user must see where the keyboard is, so a row is chosen.</summary>
    public void TakeKeyboard()
    {
        if (SelectedIndex < 0) Choose(0);
        HoldKeyboard();
    }

    private void HoldKeyboard()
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

    /// <summary>VoiceOver's own way to leave a panel.</summary>
    public override bool AccessibilityPerformEscape()
    {
        _view.Close();
        return true;
    }

    /// <summary>An update changes many rows one by one: the table reads them once, when all are in.</summary>
    public void Refresh()
    {
        if (_stale) return;
        _stale = true;
        _view.Dispatcher.Post(() =>
        {
            _stale = false;
            ReloadData();
            DrawSelection();
            // The keyboard came while the folder was still being checked.
            if (IsFirstResponder && SelectedIndex < 0) Choose(0);
        });
    }

    public void DrawSelection()
    {
        if (_stale) return;
        int index = SelectedIndex;
        if (index >= 0 && index < NumberOfRowsInSection(0)) SelectRow(NSIndexPath.FromRowSection(index, 0), false, UITableViewScrollPosition.None);
        else if (IndexPathForSelectedRow is { } old) DeselectRow(old, false);
    }

    [Export(KeyAction)]
    public void OnKey(UIKeyCommand key)
    {
        string? input = key.Input?.ToString();
        int last = _view.Rows.Count - 1;
        int at = SelectedIndex;
        if (input == UIKeyCommand.UpArrow) Choose(at < 0 ? last : at - 1);
        else if (input == UIKeyCommand.DownArrow) Choose(at + 1);
        else if (input == UIKeyCommand.Home) Choose(0);
        else if (input == UIKeyCommand.End) Choose(last);
        else if (input == UIKeyCommand.PageUp) Choose(Math.Max(0, at - PageRows));
        else if (input == UIKeyCommand.PageDown) Choose(Math.Min(last, at + PageRows));
        else if (input == UIKeyCommand.Escape) _view.Close();
        else if (input == "\t") _view.ToText();
        else if (_view.Selected() is { } row) _view.Open(row);
    }

    private static UIKeyCommand KeyOf(NSString input)
    {
        UIKeyCommand key = UIKeyCommand.Create(input, 0, new Selector(KeyAction));
        key.WantsPriorityOverSystemBehavior = true;
        return key;
    }

    private void OnClick(UITapGestureRecognizer gesture)
    {
        // The row first, and no other row chosen: that would scroll a long list away from under the pointer.
        NSIndexPath? path = IndexPathForRowAtPoint(gesture.LocationInView(this));
        HoldKeyboard();
        if (path is not null && ItemAt(path) is { } row) Press(row);
    }

    private void Press(object row)
    {
        _view.Select(row);
        _view.Open(row);
    }

    private void Choose(int index)
    {
        if (index < 0 || index >= _view.Rows.Count) return;
        _view.Select(_view.Rows[index]);
        if (index < NumberOfRowsInSection(0)) ScrollToRow(NSIndexPath.FromRowSection(index, 0), UITableViewScrollPosition.None, false);
    }

    private object? ItemAt(NSIndexPath path) => path.Row < _view.Rows.Count ? _view.Rows[path.Row] : null;

    private sealed class Lines(LinkTable table) : UITableViewSource
    {
        public override nint RowsInSection(UITableView tableview, nint section) => table._view.Rows.Count;

        public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
        {
            var cell = (LinkRow)tableView.DequeueReusableCell(LinkRow.Key, indexPath);
            if (table.ItemAt(indexPath) is { } row) cell.Show(table._view.Read(row), () => table.Press(row));
            return cell;
        }

        // Only OnClick and the keys select.
        public override NSIndexPath? WillSelectRow(UITableView tableView, NSIndexPath indexPath) => null;

        public override NSIndexPath? WillDeselectRow(UITableView tableView, NSIndexPath indexPath) => null;
    }
}

/// <summary>A link: its file and line, what is wrong with it, the folder, and the text around it.</summary>
internal sealed class LinkRow : UITableViewCell
{
    public static readonly NSString Key = new(nameof(LinkRow));

    private readonly UILabel _file = new() { Font = UIFont.BoldSystemFontOfSize(14)!, LineBreakMode = UILineBreakMode.MiddleTruncation };
    private readonly UILabel _line = new() { Font = UIFont.SystemFontOfSize(13)!, TextColor = ProblemRow.QuietColor, TextAlignment = UITextAlignment.Right };
    private readonly UILabel _message = new() { Lines = 0, LineBreakMode = UILineBreakMode.WordWrap };
    private readonly UILabel _folder = new() { Font = UIFont.SystemFontOfSize(13)!, TextColor = ProblemRow.QuietColor, LineBreakMode = UILineBreakMode.MiddleTruncation };
    private readonly UILabel _context = new() { Font = UIFont.GetMonospacedSystemFont(12, UIFontWeight.Regular)!, TextColor = ProblemRow.QuietColor, LineBreakMode = UILineBreakMode.TailTruncation };
    private readonly UIToolTipInteraction _tip = new();
    private Action? _press;

    public LinkRow(NativeHandle handle)
        : base(handle)
    {
        BackgroundColor = UIColor.Clear;
        SelectedBackgroundView = new UIView { BackgroundColor = FolderRow.Chosen };
        var head = new UIStackView([_file, _line]) { Axis = UILayoutConstraintAxis.Horizontal, Spacing = 8 };
        _file.SetContentHuggingPriority((float)UILayoutPriority.DefaultLow, UILayoutConstraintAxis.Horizontal);
        _file.SetContentCompressionResistancePriority((float)UILayoutPriority.DefaultLow, UILayoutConstraintAxis.Horizontal);
        _line.SetContentCompressionResistancePriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
        _line.SetContentHuggingPriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Horizontal);
        var all = new UIStackView([head, _message, _folder, _context]) { Axis = UILayoutConstraintAxis.Vertical, Spacing = 2, TranslatesAutoresizingMaskIntoConstraints = false };
        ContentView.AddSubview(all);
        NSLayoutConstraint bottom = all.BottomAnchor.ConstraintEqualTo(ContentView.BottomAnchor, -6);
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

    public void Show(LinkLine line, Action press)
    {
        _press = press;
        _file.Text = line.File;
        _line.Text = line.Line;
        var message = new NSMutableAttributedString(line.Kind.Length > 0 ? line.Kind + ": " : string.Empty, UIFont.BoldSystemFontOfSize(13), line.IsError ? ProblemRow.ErrorColor : UIColor.Label);
        message.Append(new NSAttributedString(line.Message, UIFont.SystemFontOfSize(13), UIColor.Label));
        _message.AttributedText = message;
        _message.Hidden = message.Length == 0;
        _folder.Text = line.Folder;
        _folder.Hidden = line.Folder.Length == 0;
        _context.Text = line.Context;
        _context.Hidden = line.Context.Length == 0;
        _tip.DefaultToolTip = line.Folder.Length == 0 ? $"{line.File}\n{line.Context}" : $"{line.Folder}/{line.File}\n{line.Context}";
        AccessibilityLabel = line.Name;
    }

    /// <summary>VoiceOver and other helpers press a row.</summary>
    public override bool AccessibilityActivate()
    {
        if (_press is not { } press) return false;
        press();
        return true;
    }
}
