using CoreGraphics;
using Foundation;
using Microsoft.Extensions.Logging;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>
/// A box to type in, and the lines that fit: Go to File and the command palette. It lies over the whole window, so a click beside the panel
/// comes here and closes it. What is listed and chosen is the matter of the view model behind it. Main thread.
/// </summary>
internal abstract class ChoicePanel : UIView
{
    private const string KeyAction = "folioChoiceKey:";
    private const int PageRows = 8;

    private readonly ILogger _log;
    private readonly UIView _edge = new() { BackgroundColor = UIColor.Separator };
    private readonly UIView _box = new() { BackgroundColor = UIColor.SystemBackground };
    private readonly UITextField _query = new() { Font = UIFont.SystemFontOfSize(17)!, BorderStyle = UITextBorderStyle.RoundedRect };
    private readonly UITableView _lines = new(CGRect.Empty, UITableViewStyle.Plain);
    private readonly UILabel _status = new() { Font = UIFont.SystemFontOfSize(13)!, TextColor = UIColor.SecondaryLabel, Lines = 2 };
    private readonly UIButton? _button;
    private bool _closed;

    /// <param name="id">The panel's name for automation.</param>
    /// <param name="prompt">What the box is for.</param>
    /// <param name="hint">How to use it, for VoiceOver.</param>
    /// <param name="listed">What the lines are, for VoiceOver.</param>
    /// <param name="button">The title of a button at the foot, or null for none; <see cref="ButtonPressed"/> answers it.</param>
    /// <param name="log">For what goes wrong.</param>
    protected ChoicePanel(string id, string prompt, string hint, string listed, string? button, ILogger log)
        : base(CGRect.Empty)
    {
        _log = log;
        AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
        AccessibilityViewIsModal = true;
        AccessibilityIdentifier = id;

        _box.Layer.CornerRadius = 10;
        // A shadow cannot be seen in the dark theme; the edge can, and its color follows the theme.
        _edge.Layer.CornerRadius = 11;
        _edge.Layer.ShadowOpacity = 0.3f;
        _edge.Layer.ShadowRadius = 20;
        _edge.Layer.ShadowOffset = new CGSize(0, 6);

        _query.Placeholder = prompt;
        _query.AccessibilityLabel = prompt;
        _query.AccessibilityHint = hint;
        _query.AutocorrectionType = UITextAutocorrectionType.No;
        _query.AutocapitalizationType = UITextAutocapitalizationType.None;
        _query.SpellCheckingType = UITextSpellCheckingType.No;
        _query.SmartQuotesType = UITextSmartQuotesType.No;
        _query.SmartDashesType = UITextSmartDashesType.No;
        _query.InlinePredictionType = UITextInlinePredictionType.No;
        _query.EditingChanged += (_, _) => Search(_query.Text ?? string.Empty);
        _query.EditingDidEnd += (_, _) => Close(); // the keyboard went elsewhere, as when a file from Finder opens
        _query.ShouldReturn = _ =>
        {
            Choose();
            return false;
        };

        _lines.AccessibilityLabel = listed;
        _lines.BackgroundColor = UIColor.Clear;
        _lines.RowHeight = 44;
        _lines.SeparatorStyle = UITableViewCellSeparatorStyle.None;
        _lines.AddGestureRecognizer(new UITapGestureRecognizer(OnDoubleClick) { NumberOfTapsRequired = 2, CancelsTouchesInView = false, ShouldRecognizeSimultaneously = (_, _) => true });

        _box.AddSubviews(_query, _lines, _status);
        if (button is not null)
        {
            _button = new UIButton(UIButtonType.System);
            _button.SetTitle(button, UIControlState.Normal);
            _button.TouchUpInside += (_, _) => ButtonPressed();
            _box.AddSubview(_button);
        }

        AddSubviews(_edge, _box);
    }

    /// <summary>The panel is gone. Raised once.</summary>
    public event Action? Closed;

    public override UIKeyCommand[] KeyCommands =>
        [KeyOf(UIKeyCommand.UpArrow), KeyOf(UIKeyCommand.DownArrow), KeyOf(UIKeyCommand.PageUp), KeyOf(UIKeyCommand.PageDown), KeyOf(UIKeyCommand.Escape)];

    protected UITableView Table => _lines;

    /// <summary>How many lines there are.</summary>
    protected abstract int Count { get; }

    /// <summary>The chosen line, or -1. Setting it is a click on the line.</summary>
    protected abstract int Chosen { get; set; }

    /// <summary>What VoiceOver says of the chosen line.</summary>
    protected abstract string? ChosenName { get; }

    /// <summary>The line under the list.</summary>
    protected abstract string Status { get; }

    public void ShowIn(UIView room)
    {
        Frame = room.Bounds;
        room.AddSubview(this);
        _lines.Source = new Lines(this);
        LayoutIfNeeded();
        ShowLines();
        ShowChosen();
        ShowStatus();
        _query.BecomeFirstResponder();
    }

    public void Close()
    {
        if (_closed) return;
        _closed = true;
        Leave();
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
        nfloat button = _button is null ? 0 : 130;
        const int Foot = 40;
        _lines.Frame = new CGRect(0, 56, width, height - 56 - Foot);
        _status.Frame = new CGRect(Edge, height - Foot, width - (2 * Edge) - button, Foot);
        if (_button is not null) _button.Frame = new CGRect(width - Edge - button, height - Foot, button, Foot);
    }

    [Export(KeyAction)]
    public void OnKey(UIKeyCommand key)
    {
        string? input = key.Input?.ToString();
        if (input == UIKeyCommand.Escape) Close();
        else if (input == UIKeyCommand.UpArrow) MoveAndSay(-1);
        else if (input == UIKeyCommand.DownArrow) MoveAndSay(1);
        else if (input == UIKeyCommand.PageUp) MoveAndSay(-PageRows);
        else if (input == UIKeyCommand.PageDown) MoveAndSay(PageRows);
    }

    /// <summary>The text in the box changed.</summary>
    protected abstract void Search(string text);

    /// <summary>Another line is chosen, <paramref name="rows"/> further down.</summary>
    protected abstract void Move(int rows);

    /// <summary>Return, or a double click: does what the chosen line stands for.</summary>
    protected abstract void Choose();

    protected abstract UITableViewCell CellFor(NSIndexPath path);

    /// <summary>The panel closes: lets go of the view model.</summary>
    protected abstract void Leave();

    protected virtual void ButtonPressed()
    {
    }

    protected void ShowLines() => _lines.ReloadData();

    protected void ShowStatus() => _status.Text = Status;

    protected void ShowChosen()
    {
        int row = Chosen;
        if (row >= 0 && row < Count)
        {
            NSIndexPath path = NSIndexPath.FromRowSection(row, 0);
            _lines.SelectRow(path, false, UITableViewScrollPosition.None);
            _lines.ScrollToRow(path, UITableViewScrollPosition.None, false);
        }
        else if (_lines.IndexPathForSelectedRow is { } old)
        {
            _lines.DeselectRow(old, false);
        }
    }

    protected static void Say(string text)
    {
        // The keyboard stays in the box, so VoiceOver would not say what happens in the list.
        if (UIAccessibility.IsVoiceOverRunning) UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, new NSString(text));
    }

    protected async void Run(Func<Task> action, string failure)
    {
        try
        {
            await action().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "{Failure}", failure); // the model tells the user what went wrong
        }
    }

    /// <summary>A line was pressed: by a double click or by VoiceOver.</summary>
    protected void Press(int row)
    {
        if (row < 0 || row >= Count) return;
        Chosen = row;
        Choose();
    }

    private static UIKeyCommand KeyOf(NSString input)
    {
        UIKeyCommand key = UIKeyCommand.Create(input, 0, new Selector(KeyAction));
        key.WantsPriorityOverSystemBehavior = true;
        return key;
    }

    private void MoveAndSay(int rows)
    {
        Move(rows);
        if (ChosenName is { } name) Say(name);
    }

    private void OnDoubleClick(UITapGestureRecognizer gesture)
    {
        if (_lines.IndexPathForRowAtPoint(gesture.LocationInView(_lines)) is { } path) Press(path.Row);
    }

    private sealed class Lines(ChoicePanel panel) : UITableViewSource
    {
        public override nint RowsInSection(UITableView tableview, nint section) => panel.Count;

        public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath) => panel.CellFor(indexPath);

        public override void RowSelected(UITableView tableView, NSIndexPath indexPath) => panel.Chosen = indexPath.Row;
    }
}
