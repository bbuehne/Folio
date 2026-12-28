using System.Collections.Specialized;
using System.ComponentModel;
using CoreGraphics;
using Folio.ViewModels.Latex;
using Foundation;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>
/// The errors and warnings of the newest LaTeX compile (ADR 0203, 0861). A click or Return goes to the line in the text; a problem that is in
/// no file on this Mac is grey and stays. Escape and Tab go back to the PDF.
/// </summary>
internal sealed class ProblemList : View
{
    public const int RowHeight = 34;
    public const int MostRows = 5;

    public required LatexPreviewSession Session { get; init; }

    public required Action TookKeyboard { get; init; }

    public required Action ToDocument { get; init; }
}

internal sealed class ProblemListHandler() : ViewHandler<ProblemList, ProblemTable>(Mapper)
{
    public static readonly PropertyMapper<ProblemList, ProblemListHandler> Mapper = new(ViewMapper);

    protected override ProblemTable CreatePlatformView() => new(VirtualView);

    protected override void DisconnectHandler(ProblemTable platformView)
    {
        platformView.End();
        base.DisconnectHandler(platformView);
    }
}

internal sealed class ProblemTable : UITableView
{
    private const string KeyAction = "folioProblemKey:";

    private readonly ProblemList _view;
    private readonly LatexPreviewSession _session;
    private bool _stale;

    public ProblemTable(ProblemList view)
        : base(CGRect.Empty, UITableViewStyle.Plain)
    {
        _view = view;
        _session = view.Session;
        RowHeight = ProblemList.RowHeight;
        SeparatorStyle = UITableViewCellSeparatorStyle.None;
        BackgroundColor = UIColor.Clear;
        AllowsFocus = false; // the arrow keys are the list's, not the Mac's way of going from control to control
        AllowsKeyboardScrolling = false; // else the arrow keys scroll a long list and never move the selection
        AccessibilityIdentifier = "LatexProblems";
        AccessibilityLabel = "LaTeX errors and warnings";
        RegisterClassForCellReuse(typeof(ProblemRow), ProblemRow.Key);
        Source = new Lines(this);
        AddGestureRecognizer(new UITapGestureRecognizer(OnClick) { CancelsTouchesInView = false, ShouldRecognizeSimultaneously = (_, _) => true });
        _session.Diagnostics.CollectionChanged += OnProblemsChanged;
        _session.PropertyChanged += OnSessionChanged;
    }

    public override bool CanBecomeFirstResponder => true;

    public override UIKeyCommand[] KeyCommands =>
        [KeyOf(UIKeyCommand.UpArrow), KeyOf(UIKeyCommand.DownArrow), KeyOf(UIKeyCommand.Home), KeyOf(UIKeyCommand.End), KeyOf(new NSString("\r")), KeyOf(new NSString("\t")), KeyOf(UIKeyCommand.Escape)];

    public void End()
    {
        _session.Diagnostics.CollectionChanged -= OnProblemsChanged;
        _session.PropertyChanged -= OnSessionChanged;
    }

    [Export(KeyAction)]
    public void OnKey(UIKeyCommand key)
    {
        string? input = key.Input?.ToString();
        int count = _session.Diagnostics.Count;
        int at = _session.SelectedDiagnostic is { } selected ? _session.Diagnostics.IndexOf(selected) : -1;
        if (input == UIKeyCommand.UpArrow) Choose(at < 0 ? count - 1 : at - 1);
        else if (input == UIKeyCommand.DownArrow) Choose(at + 1);
        else if (input == UIKeyCommand.Home) Choose(0);
        else if (input == UIKeyCommand.End) Choose(count - 1);
        else if (input == "\r") Open(_session.SelectedDiagnostic);
        else _view.ToDocument();
    }

    private static UIKeyCommand KeyOf(NSString input)
    {
        UIKeyCommand key = UIKeyCommand.Create(input, 0, new Selector(KeyAction));
        key.WantsPriorityOverSystemBehavior = true;
        return key;
    }

    private void OnClick(UITapGestureRecognizer gesture)
    {
        if (IndexPathForRowAtPoint(gesture.LocationInView(this)) is { } path && ItemAt(path) is { } item) Press(item);
    }

    private void Press(LatexDiagnosticItem item)
    {
        BecomeFirstResponder();
        _view.TookKeyboard();
        _session.SelectedDiagnostic = item;
        Open(item);
    }

    private void Open(LatexDiagnosticItem? item)
    {
        if (item is { CanJump: true }) _session.JumpCommand.Execute(item);
    }

    private void Choose(int index)
    {
        if (index < 0 || index >= _session.Diagnostics.Count) return;
        _session.SelectedDiagnostic = _session.Diagnostics[index];
        ScrollToRow(NSIndexPath.FromRowSection(index, 0), UITableViewScrollPosition.None, false);
    }

    private LatexDiagnosticItem? ItemAt(NSIndexPath path) => path.Row < _session.Diagnostics.Count ? _session.Diagnostics[path.Row] : null;

    private void OnProblemsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Refresh();

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LatexPreviewSession.SelectedDiagnostic)) DrawSelection();
        else if (e.PropertyName == nameof(LatexPreviewSession.Status)) Refresh(); // a row that stayed can have another line number
    }

    /// <summary>A compile changes many rows one by one: the table reads them once, when all are in.</summary>
    private void Refresh()
    {
        if (_stale) return;
        _stale = true;
        BeginInvokeOnMainThread(() =>
        {
            _stale = false;
            ReloadData();
            DrawSelection();
        });
    }

    private void DrawSelection()
    {
        if (_stale) return;
        int index = _session.SelectedDiagnostic is { } selected ? _session.Diagnostics.IndexOf(selected) : -1;
        if (index >= 0 && index < NumberOfRowsInSection(0)) SelectRow(NSIndexPath.FromRowSection(index, 0), false, UITableViewScrollPosition.None);
        else if (IndexPathForSelectedRow is { } old) DeselectRow(old, false);
    }

    private sealed class Lines(ProblemTable table) : UITableViewSource
    {
        public override nint RowsInSection(UITableView tableview, nint section) => table._session.Diagnostics.Count;

        public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
        {
            var cell = (ProblemRow)tableView.DequeueReusableCell(ProblemRow.Key, indexPath);
            if (table.ItemAt(indexPath) is { } item) cell.Show(item, table.Press);
            return cell;
        }

        // Only OnClick and the keys select.
        public override NSIndexPath? WillSelectRow(UITableView tableView, NSIndexPath indexPath) => null;

        public override NSIndexPath? WillDeselectRow(UITableView tableView, NSIndexPath indexPath) => null;
    }
}

/// <summary>One problem: what it is, where, and what TeX says.</summary>
internal sealed class ProblemRow : UITableViewCell
{
    public static readonly NSString Key = new(nameof(ProblemRow));

    // The system's red and its second text colour are too light to read well on the grey behind the list.
    private static readonly UIColor ErrorColor = Themed(UIColor.FromRGB(0xA8, 0x1C, 0x14), UIColor.FromRGB(0xFF, 0x9B, 0x93));
    private static readonly UIColor QuietColor = Themed(UIColor.FromRGB(0x55, 0x55, 0x55), UIColor.FromRGB(0xC4, 0xC4, 0xC4));

    private readonly UILabel _text = new() { LineBreakMode = UILineBreakMode.TailTruncation };
    private readonly UIToolTipInteraction _tip = new();
    private LatexDiagnosticItem? _item;
    private Action<LatexDiagnosticItem>? _press;

    public ProblemRow(NativeHandle handle)
        : base(handle)
    {
        BackgroundColor = UIColor.Clear;
        ContentView.AddSubview(_text);
        AddInteraction(_tip);
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
    }

    public void Show(LatexDiagnosticItem item, Action<LatexDiagnosticItem> press)
    {
        _item = item;
        _press = press;
        UIColor color = item.CanJump ? UIColor.Label : QuietColor;
        var text = new NSMutableAttributedString(item.SeverityText + "  ", UIFont.BoldSystemFontOfSize(14), item.IsError ? ErrorColor : color);
        text.Append(new NSAttributedString(item.Location + "  ", UIFont.BoldSystemFontOfSize(14), color));
        text.Append(new NSAttributedString(item.Message, UIFont.SystemFontOfSize(14), color));
        _text.AttributedText = text;
        _tip.DefaultToolTip = item.Detail is { Length: > 0 } detail ? $"{item.Message}\n{detail}" : item.Message;
        AccessibilityLabel = item.AutomationName;
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        _text.Frame = ContentView.Bounds.Inset(12, 2);
    }

    private static UIColor Themed(UIColor light, UIColor dark) =>
        UIColor.FromDynamicProvider(traits => traits.UserInterfaceStyle == UIUserInterfaceStyle.Dark ? dark : light);

    /// <summary>VoiceOver and other helpers press a row.</summary>
    public override bool AccessibilityActivate()
    {
        if (_item is not { } item) return false;
        _press?.Invoke(item);
        return true;
    }
}
