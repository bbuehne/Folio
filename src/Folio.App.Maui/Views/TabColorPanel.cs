using System.ComponentModel;
using CoreGraphics;
using Folio.Core.TabColors;
using Folio.ViewModels.TabColors;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>
/// Tab Color (ADR 0823, 0907): the folders above the file and the file itself, one of which gets the color, and every color with its name.
/// Which place and color are chosen, and what Apply does, is the matter of the view model.
/// </summary>
internal sealed class TabColorPanel : OverlayPanel
{
    private const string Return = "\r";
    private const int Pad = 16;
    private const int LevelHeight = 30;
    private const int SwatchHeight = 34;
    private const int SwatchWidth = 92;
    private const int Title = 26;
    private const int Heading = 24;
    private const int Gap = 10;
    private const int SummaryHeight = 40;
    private const int HintHeight = 20;
    private const int ButtonHeight = 32;
    private const int ButtonWidth = 90;

    private readonly TabColorDialogViewModel _model;
    private readonly UILabel _title = Text(17, bold: true);
    private readonly UIScrollView _body = new() { AlwaysBounceVertical = false };
    private readonly UILabel _placeHeading = Text(14, bold: true);
    private readonly UILabel _colorHeading = Text(14, bold: true);
    private readonly ColorChoice _higher;
    private readonly List<(TabColorSegmentViewModel Level, ColorChoice View)> _levels = [];
    private readonly List<(TabColorSwatchViewModel Swatch, ColorChoice View)> _swatches = [];
    private readonly UILabel _summary = Text(14);
    private readonly UILabel _hint = Text(13);
    private readonly UIButton _apply = new(UIButtonType.System);
    private readonly UIButton _cancel = new(UIButtonType.System);

    public TabColorPanel(TabColorDialogViewModel model)
        : base("TabColor")
    {
        _model = model;
        _title.Text = model.Title;
        _title.LineBreakMode = UILineBreakMode.MiddleTruncation;
        _title.AccessibilityTraits = UIAccessibilityTrait.Header;
        _placeHeading.Text = "Apply to";
        _placeHeading.Hidden = !model.HasPath;
        _placeHeading.AccessibilityTraits = UIAccessibilityTrait.Header;
        _colorHeading.Text = "Color";
        _colorHeading.AccessibilityTraits = UIAccessibilityTrait.Header;
        _summary.Lines = 2;
        _summary.AccessibilityIdentifier = "TabColorSummary";
        _hint.Text = model.HasPath
            ? "Up and Down choose the place, Left and Right the color. Return applies."
            : "Left and Right choose the color. Return applies.";
        _hint.AdjustsFontSizeToFitWidth = true;
        _hint.MinimumScaleFactor = 0.8f;
        _higher = new ColorChoice("TabColorExpand", ShowHigher);
        _higher.Show(model.ExpandName + "…", null, null, hasMark: false, chosen: false, model.ExpandName);
        _body.AddSubviews(_placeHeading, _higher, _colorHeading);
        foreach (TabColorSegmentViewModel level in model.Segments)
        {
            var view = new ColorChoice($"TabColorSegment_{level.Level}", () => model.SelectSegment(level));
            _levels.Add((level, view));
            _body.AddSubview(view);
        }

        foreach (TabColorSwatchViewModel swatch in model.AllSwatches)
        {
            var view = new ColorChoice(swatch.AutomationId, () => model.SelectSwatch(swatch));
            _swatches.Add((swatch, view));
            _body.AddSubview(view);
        }

        SetUp(_apply, "Apply", "TabColorApply", Apply);
        SetUp(_cancel, "Cancel", "TabColorCancel", Close);
        Box.AddSubviews(_title, _body, _summary, _hint, _cancel, _apply);
        model.PropertyChanged += OnModelChanged;
        Draw();
    }

    public override bool CanBecomeFirstResponder => true;

    public override UIKeyCommand[] KeyCommands =>
        IsFirstResponder
            ? [KeyOf(UIKeyCommand.UpArrow), KeyOf(UIKeyCommand.DownArrow), KeyOf(UIKeyCommand.LeftArrow), KeyOf(UIKeyCommand.RightArrow), KeyOf(Return), KeyOf(UIKeyCommand.Escape)]
            : [];

    /// <summary>The keyboard went elsewhere, as when a file from Finder opens.</summary>
    public override bool ResignFirstResponder()
    {
        bool gone = base.ResignFirstResponder();
        if (gone) Close();
        return gone;
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        nfloat width = NMath.Min(600, Bounds.Width - 40), inner = width - (2 * Pad);
        int columns = Math.Max(1, (int)(inner / SwatchWidth));
        nfloat body = LayOutBody(inner, columns);
        const int Foot = Gap + SummaryHeight + HintHeight + Gap + ButtonHeight;
        nfloat height = NMath.Min(Bounds.Height - 40, Pad + Title + Gap + body + Foot + Pad);
        PlaceBox(new CGRect((Bounds.Width - width) / 2, NMath.Min(60, (Bounds.Height - height) / 2), width, height));

        _title.Frame = new CGRect(Pad, Pad, inner, Title);
        nfloat top = Pad + Title + Gap, foot = height - Pad - Foot;
        _body.Frame = new CGRect(Pad, top, inner, foot - top);
        _body.ContentSize = new CGSize(inner, body);
        _summary.Frame = new CGRect(Pad, foot + Gap, inner, SummaryHeight);
        _hint.Frame = new CGRect(Pad, foot + Gap + SummaryHeight, inner, HintHeight);
        nfloat buttons = height - Pad - ButtonHeight;
        _apply.Frame = new CGRect(width - Pad - ButtonWidth, buttons, ButtonWidth, ButtonHeight);
        _cancel.Frame = new CGRect(width - Pad - (2 * ButtonWidth) - Gap, buttons, ButtonWidth, ButtonHeight);
    }

    protected override void Appear()
    {
        LayoutIfNeeded();
        ShowChosenLevel();
        BecomeFirstResponder();
    }

    protected override void Leave() => _model.PropertyChanged -= OnModelChanged;

    protected override void GiveUpKeyboard() => ResignFirstResponder();

    protected override void Press(string input)
    {
        if (input == Return) Apply();
        else if (input == UIKeyCommand.UpArrow) MoveLevel(-1);
        else if (input == UIKeyCommand.DownArrow) MoveLevel(1);
        else if (input == UIKeyCommand.LeftArrow) MoveSwatch(-1);
        else if (input == UIKeyCommand.RightArrow) MoveSwatch(1);
    }

    private void MoveLevel(int step)
    {
        _model.MoveSegment(step);
        ShowChosenLevel();
    }

    /// <summary>Through both sets: the Mac shows them together.</summary>
    private void MoveSwatch(int step)
    {
        int now = _swatches.FindIndex(s => s.Swatch.IsSelected);
        int next = Math.Clamp(now + step, 0, _swatches.Count - 1);
        _model.SelectSwatch(_swatches[next].Swatch);
        _body.ScrollRectToVisible(_swatches[next].View.Frame, false);
    }

    private void ShowHigher()
    {
        _model.Expand();
        ShowChosenLevel();
    }

    private void Apply()
    {
        _model.Apply();
        Close();
    }

    private void ShowChosenLevel()
    {
        LayoutIfNeeded();
        if (_levels.Find(l => l.Level.IsSelected).View is { } view) _body.ScrollRectToVisible(view.Frame, false);
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The summary changes last with every choice; the levels appear with IsExpanded.
        if (e.PropertyName is not (nameof(TabColorDialogViewModel.Summary) or nameof(TabColorDialogViewModel.IsExpanded))) return;
        Draw();
        if (e.PropertyName is nameof(TabColorDialogViewModel.Summary)) Say(_model.Summary);
    }

    private void Draw()
    {
        _higher.Hidden = !_model.CanExpand;
        foreach ((TabColorSegmentViewModel level, ColorChoice view) in _levels)
        {
            view.Hidden = level.IsHidden;
            view.Show(level.Label, NoteOf(level), level.DisplayColor, hasMark: true, level.IsSelected, level.AccessibleName);
        }

        foreach ((TabColorSwatchViewModel swatch, ColorChoice view) in _swatches)
        {
            view.Show(swatch.Name, null, swatch.Color, hasMark: true, swatch.IsSelected, swatch.Color is null ? "No color" : swatch.Name);
        }

        _summary.Text = _model.Summary;
        SetNeedsLayout();
    }

    private static string NoteOf(TabColorSegmentViewModel level)
    {
        List<string> notes = [];
        if (level.IsRepositoryRoot) notes.Add("Git repository");
        if (level.IsFile) notes.Add("this file only");
        if (level.DisplayColor is { } color) notes.Add(TabColorPalette.Get(color).Name + (level.IsAutomatic && color == level.AutomaticColor ? " (automatic)" : string.Empty));
        return string.Join(", ", notes);
    }

    private nfloat LayOutBody(nfloat width, int columns)
    {
        nfloat y = 0;
        if (_model.HasPath)
        {
            _placeHeading.Frame = new CGRect(0, y, width, Heading);
            y += Heading;
            foreach (ColorChoice row in _levels.Select(l => l.View).Prepend(_higher).Where(v => !v.Hidden))
            {
                row.Frame = new CGRect(0, y, width, LevelHeight);
                y += LevelHeight;
            }

            y += Gap;
        }

        _colorHeading.Frame = new CGRect(0, y, width, Heading);
        y += Heading;
        nfloat column = width / columns;
        for (int i = 0; i < _swatches.Count; i++)
        {
            _swatches[i].View.Frame = new CGRect(i % columns * column, y + (i / columns * SwatchHeight), column, SwatchHeight);
        }

        return y + ((_swatches.Count + columns - 1) / columns * SwatchHeight);
    }

    private static void SetUp(UIButton button, string title, string id, Action act)
    {
        button.SetTitle(title, UIControlState.Normal);
        button.AccessibilityIdentifier = id;
        button.TouchUpInside += (_, _) => act();
    }

    private static UILabel Text(int size, bool bold = false) =>
        new() { Font = bold ? UIFont.BoldSystemFontOfSize(size)! : UIFont.SystemFontOfSize(size)!, TextColor = UIColor.Label };
}

/// <summary>A place or a color to choose: its color as a dot, and its name. The chosen one is bold on a filled ground.</summary>
internal sealed class ColorChoice : UIControl
{
    private const int Dot = 16;

    private readonly Action _choose;
    private readonly UIView _dot = new() { UserInteractionEnabled = false };
    private readonly UILabel _name = new() { TextColor = UIColor.Label, LineBreakMode = UILineBreakMode.MiddleTruncation };
    private readonly UILabel _note = new() { TextColor = UIColor.Label, Font = UIFont.SystemFontOfSize(13)!, TextAlignment = UITextAlignment.Right };

    public ColorChoice(string id, Action choose)
        : base(CGRect.Empty)
    {
        _choose = choose;
        AccessibilityIdentifier = id;
        IsAccessibilityElement = true;
        Layer.CornerRadius = 6;
        _dot.Layer.CornerRadius = Dot / 2;
        AddSubviews(_dot, _name, _note);
        TouchUpInside += (_, _) => choose();
    }

    public void Show(string name, string? note, TabColor? color, bool hasMark, bool chosen, string accessibleName)
    {
        _name.Text = name;
        _name.Font = chosen ? UIFont.BoldSystemFontOfSize(14)! : UIFont.SystemFontOfSize(14)!;
        _note.Text = note;
        _dot.Hidden = !hasMark;
        _dot.BackgroundColor = color is { } c ? TabColorPaint.Native(c) : UIColor.Clear;
        _dot.Layer.BorderWidth = color is null ? 1.5f : 0; // no color: an empty ring
        _dot.Layer.BorderColor = UIColor.Gray.CGColor;
        BackgroundColor = chosen ? FolderRow.Chosen : UIColor.Clear;
        AccessibilityLabel = accessibleName;
        AccessibilityTraits = UIAccessibilityTrait.Button | (chosen ? UIAccessibilityTrait.Selected : 0);
        SetNeedsLayout();
    }

    public override bool AccessibilityActivate()
    {
        _choose();
        return true;
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        const int Side = 8;
        nfloat x = Side, end = Bounds.Width - Side;
        if (!_dot.Hidden)
        {
            _dot.Frame = new CGRect(x, (Bounds.Height - Dot) / 2, Dot, Dot);
            x += Dot + 7;
        }

        nfloat note = string.IsNullOrEmpty(_note.Text) ? 0 : NMath.Min(_note.SizeThatFits(Bounds.Size).Width, (end - x) / 2);
        _note.Frame = new CGRect(end - note, 0, note, Bounds.Height);
        _name.Frame = new CGRect(x, 0, NMath.Max(0, end - x - (note > 0 ? note + Side : 0)), Bounds.Height);
    }
}
