using System.ComponentModel;
using CoreGraphics;
using Folio.ViewModels.QuickOpen;
using Foundation;
using Microsoft.Extensions.Logging;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>
/// Go to File: a box for part of a name, and the files that fit. It lies over the whole window, so a click beside the panel comes here and
/// closes it. What is listed, chosen and opened is the view model's matter; it is disposed when the panel closes. Main thread.
/// </summary>
internal sealed class QuickOpenPanel : UIView
{
    private const string KeyAction = "folioQuickOpenKey:";
    private const int PageRows = 8;

    private readonly QuickOpenViewModel _model;
    private readonly Func<Func<Task>, string, Task> _open;
    private readonly ILogger _log;
    private readonly UIView _edge = new() { BackgroundColor = UIColor.Separator };
    private readonly UIView _box = new() { BackgroundColor = UIColor.SystemBackground };
    private readonly UITextField _query = new() { Font = UIFont.SystemFontOfSize(17)!, Placeholder = "Go to file", BorderStyle = UITextBorderStyle.RoundedRect };
    private readonly UITableView _files = new(CGRect.Empty, UITableViewStyle.Plain);
    private readonly UILabel _status = new() { Font = UIFont.SystemFontOfSize(13)!, TextColor = UIColor.SecondaryLabel, Lines = 2 };
    private readonly UIButton _openFolder = new(UIButtonType.System);
    private bool _closed;

    /// <param name="model">What is listed.</param>
    /// <param name="open">Runs the opening of a file (its path), and sees to what is typed meanwhile.</param>
    /// <param name="log">For what goes wrong.</param>
    public QuickOpenPanel(QuickOpenViewModel model, Func<Func<Task>, string, Task> open, ILogger log)
        : base(CGRect.Empty)
    {
        _model = model;
        _open = open;
        _log = log;
        AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
        AccessibilityViewIsModal = true;
        AccessibilityIdentifier = "QuickOpen";

        _box.Layer.CornerRadius = 10;
        // A shadow cannot be seen in the dark theme; the edge can, and its color follows the theme.
        _edge.Layer.CornerRadius = 11;
        _edge.Layer.ShadowOpacity = 0.3f;
        _edge.Layer.ShadowRadius = 20;
        _edge.Layer.ShadowOffset = new CGSize(0, 6);

        _query.AccessibilityLabel = "Go to file";
        _query.AccessibilityHint = "Type part of a file name or path. Up and Down choose, Return opens, Escape closes.";
        _query.AutocorrectionType = UITextAutocorrectionType.No;
        _query.AutocapitalizationType = UITextAutocapitalizationType.None;
        _query.SpellCheckingType = UITextSpellCheckingType.No;
        _query.SmartQuotesType = UITextSmartQuotesType.No;
        _query.SmartDashesType = UITextSmartDashesType.No;
        _query.InlinePredictionType = UITextInlinePredictionType.No;
        _query.EditingChanged += (_, _) => _model.Query = _query.Text ?? string.Empty;
        _query.EditingDidEnd += (_, _) => Close(); // the keyboard went elsewhere, as when a file from Finder opens
        _query.ShouldReturn = _ =>
        {
            Open();
            return false;
        };

        _files.AccessibilityLabel = "Files";
        _files.BackgroundColor = UIColor.Clear;
        _files.RowHeight = 44;
        _files.SeparatorStyle = UITableViewCellSeparatorStyle.None;
        _files.RegisterClassForCellReuse(typeof(QuickOpenRow), QuickOpenRow.Key);
        _files.Source = new Lines(this);
        _files.AddGestureRecognizer(new UITapGestureRecognizer(OnDoubleClick) { NumberOfTapsRequired = 2, CancelsTouchesInView = false, ShouldRecognizeSimultaneously = (_, _) => true });

        _openFolder.SetTitle("Open Folder…", UIControlState.Normal);
        _openFolder.Hidden = !model.CanOpenFolder;
        _openFolder.TouchUpInside += (_, _) => Run(_model.OpenFolderAsync, "Open Folder from Go to File failed");

        _box.AddSubviews(_query, _files, _status, _openFolder);
        AddSubviews(_edge, _box);
        model.CloseRequested += OnCloseRequested;
        model.PropertyChanged += OnModelChanged;
    }

    /// <summary>The panel is gone. Raised once.</summary>
    public event Action? Closed;

    public override UIKeyCommand[] KeyCommands =>
        [KeyOf(UIKeyCommand.UpArrow), KeyOf(UIKeyCommand.DownArrow), KeyOf(UIKeyCommand.PageUp), KeyOf(UIKeyCommand.PageDown), KeyOf(UIKeyCommand.Escape)];

    public void ShowIn(UIView room)
    {
        Frame = room.Bounds;
        room.AddSubview(this);
        LayoutIfNeeded();
        _files.ReloadData();
        SelectCurrent();
        _status.Text = _model.StatusText;
        _query.BecomeFirstResponder();
    }

    public void Close()
    {
        if (_closed) return;
        _closed = true;
        _model.CloseRequested -= OnCloseRequested;
        _model.PropertyChanged -= OnModelChanged;
        _model.Dispose();
        _query.ResignFirstResponder();
        RemoveFromSuperview();
        Closed?.Invoke();
    }

    /// <summary>The window went away with the panel in it.</summary>
    public override void MovedToWindow()
    {
        base.MovedToWindow();
        if (Window is null) Close();
    }

    public override void TouchesBegan(NSSet touches, UIEvent? evt)
    {
        if (touches.AnyObject is UITouch touch && !_box.Frame.Contains(touch.LocationInView(this))) Close();
    }

    public override bool AccessibilityPerformEscape()
    {
        Close();
        return true;
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        const int Edge = 12;
        nfloat width = NMath.Min(640, Bounds.Width - 40), height = NMath.Min(440, Bounds.Height - 80);
        _box.Frame = new CGRect((Bounds.Width - width) / 2, NMath.Min(60, (Bounds.Height - height) / 2), width, height);
        _edge.Frame = _box.Frame.Inset(-1, -1);
        _query.Frame = new CGRect(Edge, Edge, width - (2 * Edge), 36);
        nfloat button = _openFolder.Hidden ? 0 : 130;
        const int Foot = 40;
        _files.Frame = new CGRect(0, 56, width, height - 56 - Foot);
        _status.Frame = new CGRect(Edge, height - Foot, width - (2 * Edge) - button, Foot);
        _openFolder.Frame = new CGRect(width - Edge - button, height - Foot, button, Foot);
    }

    [Export(KeyAction)]
    public void OnKey(UIKeyCommand key)
    {
        string? input = key.Input?.ToString();
        if (input == UIKeyCommand.Escape) Close();
        else if (input == UIKeyCommand.UpArrow) Move(-1);
        else if (input == UIKeyCommand.DownArrow) Move(1);
        else if (input == UIKeyCommand.PageUp) Move(-PageRows);
        else if (input == UIKeyCommand.PageDown) Move(PageRows);
    }

    private static UIKeyCommand KeyOf(NSString input)
    {
        UIKeyCommand key = UIKeyCommand.Create(input, 0, new Selector(KeyAction));
        key.WantsPriorityOverSystemBehavior = true;
        return key;
    }

    private void Move(int rows)
    {
        _model.MoveSelection(rows);
        // The keyboard stays in the box, so VoiceOver would not say what is chosen.
        if (UIAccessibility.IsVoiceOverRunning && _model.SelectedItem is { } item) UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, new NSString(item.AccessibleName));
    }

    private void Open()
    {
        if (_model.SelectedItem is not { } item) return;
        Run(() => _open(_model.OpenSelectedAsync, item.FullPath), "Opening a file from Go to File failed");
    }

    private async void Run(Func<Task> action, string failure)
    {
        try
        {
            await action().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "{Failure}", failure); // the model tells the user about a file that does not open
        }
    }

    private void OnDoubleClick(UITapGestureRecognizer gesture)
    {
        if (_files.IndexPathForRowAtPoint(gesture.LocationInView(_files)) is not { } path || path.Row >= _model.Items.Count) return;
        Press(_model.Items[path.Row]);
    }

    private void Press(QuickOpenItem item)
    {
        _model.SelectedItem = item;
        Open();
    }

    private void OnCloseRequested(object? sender, EventArgs e) => Close();

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(QuickOpenViewModel.Items):
                _files.ReloadData();
                break;
            case nameof(QuickOpenViewModel.SelectedItem):
                SelectCurrent();
                break;
            case nameof(QuickOpenViewModel.StatusText):
                _status.Text = _model.StatusText;
                break;
        }
    }

    private void SelectCurrent()
    {
        for (int i = 0; _model.SelectedItem is { } item && i < _model.Items.Count; i++)
        {
            if (!ReferenceEquals(_model.Items[i], item)) continue;
            NSIndexPath path = NSIndexPath.FromRowSection(i, 0);
            _files.SelectRow(path, false, UITableViewScrollPosition.None);
            _files.ScrollToRow(path, UITableViewScrollPosition.None, false);
            return;
        }

        if (_files.IndexPathForSelectedRow is { } old) _files.DeselectRow(old, false);
    }

    private sealed class Lines(QuickOpenPanel panel) : UITableViewSource
    {
        public override nint RowsInSection(UITableView tableview, nint section) => panel._model.Items.Count;

        public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
        {
            var cell = (QuickOpenRow)tableView.DequeueReusableCell(QuickOpenRow.Key, indexPath);
            cell.Show(panel._model.Items[indexPath.Row], panel.Press);
            return cell;
        }

        public override void RowSelected(UITableView tableView, NSIndexPath indexPath) => panel._model.SelectedItem = panel._model.Items[indexPath.Row];
    }
}

/// <summary>One file: its name over its folder, the matched letters bold.</summary>
internal sealed class QuickOpenRow : UITableViewCell
{
    public static readonly NSString Key = new(nameof(QuickOpenRow));

    private readonly UILabel _name = new() { TextColor = UIColor.Label, LineBreakMode = UILineBreakMode.MiddleTruncation };
    private readonly UILabel _directory = new() { TextColor = UIColor.SecondaryLabel, LineBreakMode = UILineBreakMode.MiddleTruncation };
    private QuickOpenItem? _item;
    private Action<QuickOpenItem>? _press;

    [Export("initWithStyle:reuseIdentifier:")]
    public QuickOpenRow(UITableViewCellStyle style, NSString key)
        : base(style, key)
    {
        BackgroundColor = UIColor.Clear;
        SelectedBackgroundView = new UIView { BackgroundColor = FolderRow.Chosen };
        ContentView.AddSubviews(_name, _directory);
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
    }

    public void Show(QuickOpenItem item, Action<QuickOpenItem> press)
    {
        _item = item;
        _press = press;
        _name.AttributedText = Marked(item.NameSegments, 14);
        _directory.AttributedText = Marked(item.DirectorySegments, 12);
        _directory.Hidden = item.Directory.Length == 0;
        AccessibilityLabel = item.AccessibleName;
        SetNeedsLayout();
    }

    public override bool AccessibilityActivate()
    {
        if (_item is not { } item || _press is not { } press) return false;
        press(item);
        return true;
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        CGRect room = ContentView.Bounds.Inset(16, 4);
        nfloat name = _directory.Hidden ? room.Height : 20;
        _name.Frame = new CGRect(room.X, room.Y, room.Width, name);
        _directory.Frame = new CGRect(room.X, room.Y + 20, room.Width, room.Height - 20);
    }

    private static NSAttributedString Marked(IReadOnlyList<TextSegment> segments, nfloat size)
    {
        var text = new NSMutableAttributedString();
        foreach (TextSegment segment in segments)
        {
            text.Append(new NSAttributedString(segment.Text, font: segment.IsMatch ? UIFont.BoldSystemFontOfSize(size) : UIFont.SystemFontOfSize(size)));
        }

        return text;
    }
}
