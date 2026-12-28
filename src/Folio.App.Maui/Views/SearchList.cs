using CoreGraphics;
using Folio.ViewModels.Search;
using Foundation;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>
/// The found files and matches, the preview of a replace or its summary, drawn by a native table (ADR 0896). A click selects, a double click
/// or Return opens, Space ticks.
/// </summary>
internal sealed class SearchList : View
{
    public required SearchRows Rows { get; init; }

    /// <summary>What the list holds, for VoiceOver.</summary>
    public required string Name { get; init; }

    public required Action<object> Open { get; init; }

    public required Action Escape { get; init; }

    /// <summary>The user went from the document to the list.</summary>
    public required Action TookKeyboard { get; init; }

    private SearchTable? Table => (Handler as SearchListHandler)?.PlatformView;

    public bool HasKeyboard => Table?.IsFirstResponder == true;

    public void TakeKeyboard() => Table?.TakeKeyboard();

    public void GiveUpKeyboard() => Table?.ResignFirstResponder();
}

internal sealed class SearchListHandler() : ViewHandler<SearchList, SearchTable>(Mapper)
{
    public static readonly PropertyMapper<SearchList, SearchListHandler> Mapper = new(ViewMapper);

    protected override SearchTable CreatePlatformView() => new(VirtualView);

    protected override void DisconnectHandler(SearchTable platformView)
    {
        platformView.End();
        base.DisconnectHandler(platformView);
    }
}

internal sealed class SearchTable : UITableView
{
    private const string KeyAction = "folioSearchKey:";
    private const int PageRows = 10;

    private readonly SearchList _view;
    private CGSize _room;

    public SearchTable(SearchList view)
        : base(CGRect.Empty, UITableViewStyle.Plain)
    {
        _view = view;
        RowHeight = SearchRow.Line;
        EstimatedRowHeight = 0;
        SeparatorStyle = UITableViewCellSeparatorStyle.None;
        BackgroundColor = UIColor.Clear;
        AllowsFocus = false; // the arrow keys are the list's, not the Mac's way of going from control to control
        AllowsKeyboardScrolling = false; // else the arrow keys scroll a long list and never move the selection
        AccessibilityLabel = view.Name;
        RegisterClassForCellReuse(typeof(SearchRow), SearchRow.Key);
        Source = new Lines(this);
        AddGestureRecognizer(new UITapGestureRecognizer(g => OnClick(g, twice: false)) { CancelsTouchesInView = false, ShouldRecognizeSimultaneously = (_, _) => true });
        AddGestureRecognizer(new UITapGestureRecognizer(g => OnClick(g, twice: true)) { NumberOfTapsRequired = 2, CancelsTouchesInView = false, ShouldRecognizeSimultaneously = (_, _) => true });
        view.Rows.Changed += OnRowsChanged;
        view.Rows.SelectionChanged += OnSelectionChanged;
        DrawSelection(scroll: true);
    }

    public override bool CanBecomeFirstResponder => true;

    public override UIKeyCommand[] KeyCommands => [
        KeyOf(UIKeyCommand.UpArrow), KeyOf(UIKeyCommand.DownArrow), KeyOf(UIKeyCommand.LeftArrow), KeyOf(UIKeyCommand.RightArrow),
        KeyOf(UIKeyCommand.Home), KeyOf(UIKeyCommand.End), KeyOf(UIKeyCommand.PageUp), KeyOf(UIKeyCommand.PageDown),
        KeyOf(new NSString("\r")), KeyOf(new NSString(" ")), KeyOf(UIKeyCommand.Escape),
    ];

    /// <summary>A list that was hidden has no room yet, and the height of a row depends on its width.</summary>
    public override void LayoutSubviews()
    {
        CGSize before = _room;
        _room = Bounds.Size;
        if (before.Width != _room.Width) ReloadData();
        base.LayoutSubviews();
        if (before.Width != _room.Width || (before.Height < SearchRow.Line && _room.Height >= SearchRow.Line)) DrawSelection(scroll: true);
    }

    public void End()
    {
        _view.Rows.Changed -= OnRowsChanged;
        _view.Rows.SelectionChanged -= OnSelectionChanged;
    }

    public void TakeKeyboard()
    {
        if (IsFirstResponder) return;
        BecomeFirstResponder();
        _view.TookKeyboard();
    }

    [Export(KeyAction)]
    public void OnKey(UIKeyCommand key)
    {
        string? input = key.Input?.ToString();
        SearchRows rows = _view.Rows;
        if (input == UIKeyCommand.UpArrow) rows.Move(-1);
        else if (input == UIKeyCommand.DownArrow) rows.Move(1);
        else if (input == UIKeyCommand.LeftArrow) rows.StepOut();
        else if (input == UIKeyCommand.RightArrow) rows.StepIn();
        else if (input == UIKeyCommand.Home) rows.MoveToEdge(last: false);
        else if (input == UIKeyCommand.End) rows.MoveToEdge(last: true);
        else if (input == UIKeyCommand.PageUp) rows.Move(-PageRows);
        else if (input == UIKeyCommand.PageDown) rows.Move(PageRows);
        else if (input == UIKeyCommand.Escape) _view.Escape();
        else if (rows.Selected is not { } row) return;
        else if (input == " ") rows.Tick(row);
        else OpenOrFold(row);
    }

    /// <summary>VoiceOver's way to press Escape.</summary>
    public override bool AccessibilityPerformEscape()
    {
        _view.Escape();
        return true;
    }

    private static UIKeyCommand KeyOf(NSString input)
    {
        UIKeyCommand key = UIKeyCommand.Create(input, 0, new Selector(KeyAction));
        key.WantsPriorityOverSystemBehavior = true;
        return key;
    }

    private void OnClick(UITapGestureRecognizer gesture, bool twice)
    {
        CGPoint at = gesture.LocationInView(this);
        TakeKeyboard();
        if (IndexPathForRowAtPoint(at) is not { } path || RowAt(path) is not { } row) return;
        if (!twice) _view.Rows.Select(row);
        // The arrow and the box answer to every click, the rest of a row to the second one.
        switch (SearchRow.PartAt(row, at.X))
        {
            case SearchRow.Part.Arrow:
                if (!twice) _view.Rows.Fold(row);
                break;
            case SearchRow.Part.Box:
                if (!twice) _view.Rows.Tick(row);
                break;
            default:
                if (twice) OpenOrFold(row);
                break;
        }
    }

    private void OpenOrFold(object row)
    {
        if (SearchRows.MatchesOf(row).Count > 0) _view.Rows.Fold(row);
        else _view.Open(row);
    }

    /// <summary>VoiceOver and other helpers press a row: a replacement of the preview is ticked, everything else opens.</summary>
    private void Press(object row)
    {
        TakeKeyboard();
        _view.Rows.Select(row);
        if (row is ReplacePreviewMatchViewModel) _view.Rows.Tick(row);
        else OpenOrFold(row);
    }

    private object? RowAt(NSIndexPath path) => path.Row < _view.Rows.Rows.Count ? _view.Rows.Rows[path.Row] : null;

    private void OnRowsChanged(object? sender, EventArgs e)
    {
        ReloadData();
        DrawSelection(scroll: false);
    }

    private void OnSelectionChanged(object? sender, EventArgs e) => DrawSelection(scroll: true);

    private void DrawSelection(bool scroll)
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
        if (scroll && _room.Height >= SearchRow.Line) ScrollToRow(path, UITableViewScrollPosition.None, false);
    }

    private sealed class Lines(SearchTable table) : UITableViewSource
    {
        public override nint RowsInSection(UITableView tableview, nint section) => table._view.Rows.Rows.Count;

        public override nfloat GetHeightForRow(UITableView tableView, NSIndexPath indexPath) => table.RowAt(indexPath) is { } row ? SearchRow.HeightOf(row, table.Bounds.Width) : SearchRow.Line;

        public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
        {
            var cell = (SearchRow)tableView.DequeueReusableCell(SearchRow.Key, indexPath);
            if (table.RowAt(indexPath) is { } row) cell.Show(row, table.Press);
            return cell;
        }

        // Only OnClick and the keys select: the rows' own list knows what is selected.
        public override NSIndexPath? WillSelectRow(UITableView tableView, NSIndexPath indexPath) => null;

        public override NSIndexPath? WillDeselectRow(UITableView tableView, NSIndexPath indexPath) => null;
    }
}

/// <summary>One row: a file with its number of matches, a match, a replacement with its box, or a file of the summary.</summary>
internal sealed class SearchRow : UITableViewCell
{
    public static readonly NSString Key = new(nameof(SearchRow));

    /// <summary>The height of a row with one line.</summary>
    public const int Line = 26;

    private const int MoreTop = Line - 4;
    private const int MoreEnd = 6;
    private const int Edge = 6;
    private const int Arrow = 18;
    private const int Box = 24;
    private const int Number = 44;

    private static readonly UIColor Found = UIColor.FromDynamicProvider(traits =>
        traits.UserInterfaceStyle == UIUserInterfaceStyle.Dark ? UIColor.FromRGB(0x6b, 0x55, 0x10) : UIColor.FromRGB(0xff, 0xe0, 0x82));

    private static readonly UIColor Removed = UIColor.FromDynamicProvider(traits =>
        traits.UserInterfaceStyle == UIUserInterfaceStyle.Dark ? UIColor.FromRGB(0x6e, 0x2a, 0x2a) : UIColor.FromRGB(0xff, 0xcd, 0xcd));

    private static readonly UIColor Inserted = UIColor.FromDynamicProvider(traits =>
        traits.UserInterfaceStyle == UIUserInterfaceStyle.Dark ? UIColor.FromRGB(0x23, 0x55, 0x2f) : UIColor.FromRGB(0xc3, 0xec, 0xc9));

    private static readonly UIFont MoreFont = UIFont.SystemFontOfSize(13)!;

    private readonly UIImageView _arrow = new() { ContentMode = UIViewContentMode.Center, TintColor = UIColor.SecondaryLabel };
    private readonly UIImageView _box = new() { ContentMode = UIViewContentMode.Center };
    private readonly UILabel _side = new() { Font = UIFont.SystemFontOfSize(13)!, TextColor = UIColor.SecondaryLabel, TextAlignment = UITextAlignment.Right };
    private readonly UILabel _text = new() { TextColor = UIColor.Label };
    private readonly UILabel _more = new() { Font = MoreFont, TextColor = UIColor.SecondaryLabel, Lines = 0 };
    private readonly UIToolTipInteraction _tip = new();
    private object? _row;
    private Action<object>? _press;

    [Export("initWithStyle:reuseIdentifier:")]
    public SearchRow(UITableViewCellStyle style, NSString key)
        : base(style, key)
    {
        BackgroundColor = UIColor.Clear;
        SelectedBackgroundView = new UIView { BackgroundColor = FolderRow.Chosen };
        ContentView.AddSubviews(_arrow, _box, _side, _text, _more);
        AddInteraction(_tip);
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
    }

    public enum Part
    {
        Text = 0,
        Arrow,
        Box,
    }

    /// <summary>A row is as high as its text needs in a list of this width.</summary>
    public static nfloat HeightOf(object row, nfloat width)
    {
        string more = More(row);
        if (more.Length == 0) return Line;
        var room = new CGSize(NMath.Max(1, width - Edge - TextStart(row)), nfloat.MaxValue);
        CGRect needed = new NSAttributedString(more, font: MoreFont).GetBoundingRect(room, NSStringDrawingOptions.UsesLineFragmentOrigin | NSStringDrawingOptions.UsesFontLeading, null);
        return MoreTop + NMath.Ceiling(needed.Height) + MoreEnd;
    }

    /// <summary>What a click at <paramref name="x"/> hits.</summary>
    public static Part PartAt(object row, nfloat x) => row switch
    {
        FindInFilesFileViewModel when x < Edge + Arrow => Part.Arrow,
        ReplacePreviewFileViewModel { CanReplace: true } when x < Edge + Arrow => Part.Arrow,
        ReplacePreviewFileViewModel { CanReplace: true } when x < Edge + Arrow + Box => Part.Box,
        ReplacePreviewMatchViewModel when x >= Edge + Arrow && x < Edge + Arrow + Box => Part.Box,
        _ => Part.Text,
    };

    public override bool AccessibilityActivate()
    {
        if (_row is not { } row || _press is not { } press) return false;
        press(row);
        return true;
    }

    public void Show(object row, Action<object> press)
    {
        _row = row;
        _press = press;
        _arrow.Image = SearchRows.MatchesOf(row).Count == 0 ? null : Symbol(SearchRows.IsOpen(row) ? "chevron.down" : "chevron.right", 10);
        _box.Image = null;
        _side.Text = null;
        _more.Text = More(row);
        _text.LineBreakMode = UILineBreakMode.TailTruncation;
        AccessibilityValue = null;
        switch (row)
        {
            case FindInFilesFileViewModel file:
                _text.AttributedText = File(file.FileName, file.Folder);
                _side.Text = file.TimedOut ? $"{file.MatchCount} ⚠" : $"{file.MatchCount}";
                _tip.DefaultToolTip = file.TimedOut ? "The regular expression timed out in this file; only the matches found before are listed." : file.FullPath;
                AccessibilityLabel = file.TimedOut ? file.Name + ", the regular expression timed out" : file.Name;
                AccessibilityValue = file.IsExpanded ? "open" : "closed";
                break;
            case FindInFilesMatchViewModel match:
                _side.Text = $"{match.Line}";
                _text.AttributedText = Join(Plain(match.PreviewBefore), Marked(match.PreviewMatch, Found), Plain(match.PreviewAfter));
                _tip.DefaultToolTip = match.Name;
                AccessibilityLabel = match.Name;
                break;
            case ReplacePreviewFileViewModel file:
                _text.AttributedText = File(file.FileName, file.Folder);
                if (file.CanReplace)
                {
                    DrawBox(file.IsChecked);
                    _side.Text = $"{file.CheckedCount} / {file.Matches.Count}";
                }

                _tip.DefaultToolTip = file.Reason is null ? file.FullPath : $"{file.FullPath}\n{file.Reason}";
                AccessibilityLabel = file.Name;
                break;
            case ReplacePreviewMatchViewModel match:
                DrawBox(match.IsChecked);
                _side.Text = $"{match.Line}";
                _text.AttributedText = Join(Plain(match.ShownPrefix), Struck(match.ShownRemoved), Marked(match.ShownInserted, Inserted), Plain(match.ShownSuffix));
                _tip.DefaultToolTip = match.Tooltip;
                AccessibilityLabel = match.Name;
                break;
            case ReplaceSummaryItem item:
                _text.AttributedText = Join(Bold(item.ResultText + "  "), Plain(item.RelativePath));
                _text.LineBreakMode = UILineBreakMode.MiddleTruncation;
                _tip.DefaultToolTip = $"{item.FullPath}\n{item.Detail}";
                AccessibilityLabel = item.Name;
                break;
        }

        SetNeedsLayout();
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        CGRect room = ContentView.Bounds;
        nfloat x = Edge, right = room.Width - Edge;
        bool file = _row is FindInFilesFileViewModel or ReplacePreviewFileViewModel;
        _arrow.Frame = new CGRect(x, 0, Arrow, Line);
        if (_row is not ReplaceSummaryItem) x += Arrow;
        _box.Frame = new CGRect(x, 0, Box, Line);
        if (_box.Image is not null) x += Box;
        if (file)
        {
            // The number of matches is at the right end, the line number of a match before its text.
            nfloat count = NMath.Ceiling(_side.IntrinsicContentSize.Width);
            _side.Frame = new CGRect(right - count, 0, count, Line);
            right -= count + Edge;
        }
        else if (_side.Text is not null)
        {
            _side.Frame = new CGRect(x, 0, Number, Line);
            x += Number + Edge;
        }

        _text.Frame = new CGRect(x, 0, NMath.Max(0, right - x), Line);
        _more.Frame = new CGRect(x, MoreTop, NMath.Max(0, room.Width - Edge - x), NMath.Max(0, room.Height - MoreTop - MoreEnd));
    }

    /// <summary>What stands under the row's first line.</summary>
    private static string More(object row) => row switch
    {
        ReplaceSummaryItem item => item.Detail,
        ReplacePreviewFileViewModel file => file.Reason ?? file.Note,
        _ => string.Empty,
    };

    private static nfloat TextStart(object row) => row switch
    {
        ReplaceSummaryItem => Edge,
        ReplacePreviewFileViewModel { CanReplace: true } => Edge + Arrow + Box,
        _ => Edge + Arrow,
    };

    private static NSAttributedString File(string name, string folder) =>
        Join(Bold(name), new NSAttributedString(folder.Length == 0 ? string.Empty : "  " + folder, font: UIFont.SystemFontOfSize(12), foregroundColor: UIColor.SecondaryLabel));

    private static NSAttributedString Plain(string text) => new(text, font: UIFont.SystemFontOfSize(14));

    private static NSAttributedString Bold(string text) => new(text, font: UIFont.BoldSystemFontOfSize(14));

    private static NSAttributedString Marked(string text, UIColor color) => new(text, font: UIFont.BoldSystemFontOfSize(14), backgroundColor: color);

    private static NSAttributedString Struck(string text) =>
        new(text, font: UIFont.SystemFontOfSize(14), backgroundColor: Removed, strikethroughStyle: NSUnderlineStyle.Single);

    private static NSAttributedString Join(params NSAttributedString[] parts)
    {
        var text = new NSMutableAttributedString();
        foreach (NSAttributedString part in parts) text.Append(part);
        return text;
    }

    private static UIImage? Symbol(string name, nfloat size) => UIImage.GetSystemImage(name, UIImageSymbolConfiguration.Create(size));

    private void DrawBox(bool? ticked)
    {
        _box.Image = Symbol(ticked switch { true => "checkmark.square.fill", false => "square", null => "minus.square.fill" }, 15);
        _box.TintColor = ticked == false ? UIColor.SecondaryLabel : UIColor.SystemBlue;
        AccessibilityValue = ticked switch { true => "ticked", false => "not ticked", null => "partly ticked" };
    }
}
