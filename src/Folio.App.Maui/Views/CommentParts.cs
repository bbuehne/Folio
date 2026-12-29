using System.Windows.Input;
using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>
/// What a part of the Comments or the Inbox panel tells the panel. macOS lets the Tab key stop at boxes and lists only, so each part takes the keyboard
/// itself and passes the keys that go from part to part on to the panel.
/// </summary>
internal interface ICommentKeys
{
    /// <summary>A part got the keyboard.</summary>
    void Took(UIView part);

    /// <summary>The user writes.</summary>
    void Typed();

    /// <summary>A key of <see cref="CommentKeys"/> in <paramref name="part"/>.</summary>
    void Press(UIView part, UIKeyCommand key);
}

/// <summary>The keys of the panel's parts.</summary>
internal static class CommentKeys
{
    public const string Action = "folioCommentKey:";

    private static readonly NSString Tab = new("\t");
    private static readonly NSString Return = new("\r");

    /// <summary>Of a comment and of a button.</summary>
    public static UIKeyCommand[] OfPart { get; } =
    [
        Of(UIKeyCommand.UpArrow), Of(UIKeyCommand.DownArrow), Of(UIKeyCommand.Home), Of(UIKeyCommand.End),
        Of(Return), Of(new NSString(" ")), Of(Tab), Of(Tab, UIKeyModifierFlags.Shift), Of(UIKeyCommand.Escape),
    ];

    /// <summary>Of a box to write in: every other key is the text's.</summary>
    public static UIKeyCommand[] OfBox { get; } = [Of(Return, UIKeyModifierFlags.Command), Of(Tab), Of(Tab, UIKeyModifierFlags.Shift), Of(UIKeyCommand.Escape)];

    /// <summary>Of a text that can be selected and copied but not changed.</summary>
    public static UIKeyCommand[] OfText { get; } = [Of(Tab), Of(Tab, UIKeyModifierFlags.Shift), Of(UIKeyCommand.Escape)];

    private static UIKeyCommand Of(NSString input, UIKeyModifierFlags modifiers = 0)
    {
        UIKeyCommand key = UIKeyCommand.Create(input, modifiers, new Selector(Action));
        key.WantsPriorityOverSystemBehavior = true;
        return key;
    }
}

/// <summary>A button of the panel. Tab stops at it, and Return or Space presses it.</summary>
internal sealed class CommentButton : UIButton
{
    private static readonly UIColor Fill = ProblemRow.Themed(UIColor.FromRGB(0xe4, 0xe4, 0xe4), UIColor.FromRGB(0x3d, 0x3d, 0x3d));
    private static readonly UIColor ChosenFill = UIColor.FromRGB(0x0b, 0x57, 0xa4);

    private readonly ICommentKeys _keys;
    private readonly Action _press;
    private bool _isChosen;

    public CommentButton(string title, string? tip, ICommentKeys keys, Action press)
        : base(CGRect.Empty)
    {
        _keys = keys;
        _press = press;
        PreferredBehavioralStyle = UIBehavioralStyle.Pad;
        UIButtonConfiguration look = UIButtonConfiguration.FilledButtonConfiguration;
        look.AttributedTitle = new NSAttributedString(title, UIFont.SystemFontOfSize(13));
        look.BaseBackgroundColor = Fill;
        look.BaseForegroundColor = UIColor.Label;
        look.ContentInsets = new NSDirectionalEdgeInsets(5, 9, 5, 9);
        Configuration = look;
        Layer.CornerRadius = 6;
        if (tip is not null) AddInteraction(new UIToolTipInteraction(tip));
        TouchUpInside += (_, _) => Press();
    }

    public override bool CanBecomeFirstResponder => true;

    public override UIKeyCommand[] KeyCommands => CommentKeys.OfPart;

    /// <summary>For one of several answers: dark while it is chosen. VoiceOver says "selected".</summary>
    public bool IsChosen
    {
        get => _isChosen;
        set
        {
            if (_isChosen == value) return;
            _isChosen = value;
            UIButtonConfiguration look = Configuration!;
            look.BaseBackgroundColor = value ? ChosenFill : Fill;
            look.BaseForegroundColor = value ? UIColor.White : UIColor.Label;
            Configuration = look;
            if (value) AccessibilityTraits |= UIAccessibilityTrait.Selected;
            else AccessibilityTraits &= ~UIAccessibilityTrait.Selected;
        }
    }

    public void SetTitle(string title)
    {
        UIButtonConfiguration look = Configuration!;
        if (look.AttributedTitle?.Value == title) return;
        look.AttributedTitle = new NSAttributedString(title, UIFont.SystemFontOfSize(13));
        Configuration = look;
        Superview?.SetNeedsLayout();
    }

    /// <summary>The keyboard comes along, as with a button on Windows: what the button does says where it goes next.</summary>
    public void Press()
    {
        if (!Enabled) return;
        BecomeFirstResponder();
        _press();
    }

    [Export(CommentKeys.Action)]
    public void OnKey(UIKeyCommand key) => _keys.Press(this, key);

    public override bool BecomeFirstResponder()
    {
        if (IsFirstResponder) return true;
        if (!base.BecomeFirstResponder()) return false;
        KeyboardFrame.Draw(this);
        _keys.Took(this);
        return true;
    }

    public override bool ResignFirstResponder()
    {
        KeyboardFrame.Remove(this);
        return base.ResignFirstResponder();
    }

    public void Follow(ICommand command)
    {
        bool can = command.CanExecute(null);
        if (Enabled != can) Enabled = can;
    }
}

/// <summary>A box to write a comment, a reply or an answer in. Command+Return saves or sends; Return is a new line.</summary>
internal sealed class CommentBox : UITextView
{
    private const float BoxHeight = 84;

    private readonly ICommentKeys _keys;
    private readonly Action<string>? _write;
    private bool _showing;

    public CommentBox(ICommentKeys keys, string hint, Action<string> write, Action save)
        : base(CGRect.Empty)
    {
        _keys = keys;
        _write = write;
        Save = save;
        Font = UIFont.SystemFontOfSize(14)!;
        TextColor = UIColor.Label;
        BackgroundColor = UIColor.SystemBackground;
        Layer.BorderWidth = 1;
        Layer.CornerRadius = 5;
        TextContainerInset = new UIEdgeInsets(6, 3, 6, 3);
        AccessibilityHint = hint;
        // Comments quote code: nothing is put in place of what was typed.
        AutocorrectionType = UITextAutocorrectionType.No;
        AutocapitalizationType = UITextAutocapitalizationType.None;
        SmartQuotesType = UITextSmartQuotesType.No;
        SmartDashesType = UITextSmartDashesType.No;
        SmartInsertDeleteType = UITextSmartInsertDeleteType.No;
        InlinePredictionType = UITextInlinePredictionType.No;
        AllowsEditingTextAttributes = false;
        HeightAnchor.ConstraintEqualTo(BoxHeight).Active = true;
        Changed += (_, _) => Wrote();
        // Not Editable = false: that would take the keyboard away, and a save that fails gives the text back to go on with.
        ShouldChangeText = (_, _, _) => !IsLocked;
        DrawBorder();
        this.RegisterForTraitChanges([new Class(typeof(UITraitUserInterfaceStyle))], (_, _) => DrawBorder());
    }

    public Action Save { get; }

    /// <summary>What was typed is being saved.</summary>
    public bool IsLocked { get; set; }

    /// <summary>Also set by programs that write for the user, such as dictation or text snippets: UIKit reports no change for that.</summary>
    public override string? Text
    {
        get => base.Text;
        set
        {
            if (IsLocked && !_showing) return;
            base.Text = value;
            if (!_showing) Wrote();
        }
    }

    public override UIKeyCommand[] KeyCommands => CommentKeys.OfBox;

    [Export(CommentKeys.Action)]
    public void OnKey(UIKeyCommand key) => _keys.Press(this, key);

    /// <summary>The text changed elsewhere, as when it was saved.</summary>
    public void Show(string text)
    {
        if (Text == text) return;
        _showing = true;
        Text = text;
        _showing = false;
    }

    public override bool BecomeFirstResponder()
    {
        if (IsFirstResponder) return true;
        if (!base.BecomeFirstResponder()) return false;
        KeyboardFrame.Draw(this);
        _keys.Took(this);
        return true;
    }

    public override bool ResignFirstResponder()
    {
        DrawBorder();
        return base.ResignFirstResponder();
    }

    /// <summary>VoiceOver's way to press Escape: without this the box only gives the keyboard up.</summary>
    public override bool AccessibilityPerformEscape() => Superview?.AccessibilityPerformEscape() ?? false;

    private void Wrote()
    {
        _write?.Invoke(Text ?? string.Empty);
        _keys?.Typed();
    }

    private void DrawBorder()
    {
        Layer.BorderColor = UIColor.Separator.GetResolvedColor(TraitCollection).CGColor;
        Layer.BorderWidth = 1;
    }
}

/// <summary>What somebody wrote: it can be selected and copied, and is never taken for a link or anything else.</summary>
internal sealed class CommentText : UITextView
{
    private readonly ICommentKeys _keys;

    public CommentText(ICommentKeys keys, string text = "")
        : base(CGRect.Empty)
    {
        _keys = keys;
        Editable = false;
        ScrollEnabled = false; // as high as its text
        DataDetectorTypes = UIDataDetectorType.None;
        BackgroundColor = UIColor.Clear;
        TextColor = UIColor.Label;
        Font = UIFont.SystemFontOfSize(14)!;
        TextContainerInset = UIEdgeInsets.Zero;
        TextContainer.LineFragmentPadding = 0;
        SetContentCompressionResistancePriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Vertical);
        Text = text;
    }

    public override UIKeyCommand[] KeyCommands => CommentKeys.OfText;

    [Export(CommentKeys.Action)]
    public void OnKey(UIKeyCommand key) => _keys.Press(this, key);

    public void Show(string text)
    {
        if (Text != text) Text = text;
    }

    public override bool BecomeFirstResponder()
    {
        if (IsFirstResponder) return true;
        if (!base.BecomeFirstResponder()) return false;
        _keys.Took(this);
        return true;
    }
}

/// <summary>The commented passage: three lines at most, with a bar beside it. The pointer shows all of it.</summary>
internal sealed class CommentQuote : UIView
{
    private readonly UILabel _text = new()
    {
        Font = UIFont.SystemFontOfSize(13)!, TextColor = ProblemRow.QuietColor, Lines = 3, LineBreakMode = UILineBreakMode.TailTruncation, TranslatesAutoresizingMaskIntoConstraints = false,
    };

    private readonly UIToolTipInteraction _tip = new();

    public CommentQuote()
    {
        var bar = new UIView { BackgroundColor = UIColor.SystemBlue, TranslatesAutoresizingMaskIntoConstraints = false };
        AddSubview(bar);
        AddSubview(_text);
        NSLayoutConstraint.ActivateConstraints([
            bar.LeadingAnchor.ConstraintEqualTo(LeadingAnchor),
            bar.TopAnchor.ConstraintEqualTo(TopAnchor),
            bar.BottomAnchor.ConstraintEqualTo(BottomAnchor),
            bar.WidthAnchor.ConstraintEqualTo(3),
            _text.LeadingAnchor.ConstraintEqualTo(LeadingAnchor, 11),
            _text.TrailingAnchor.ConstraintEqualTo(TrailingAnchor),
            _text.TopAnchor.ConstraintEqualTo(TopAnchor),
            _text.BottomAnchor.ConstraintEqualTo(BottomAnchor),
        ]);
        AddInteraction(_tip);
    }

    public void Show(string passage)
    {
        _text.Text = passage;
        _text.AccessibilityLabel = "Passage: " + passage;
        _tip.DefaultToolTip = passage;
    }
}

/// <summary>Buttons beside each other, on the next line when the panel is narrow. Hidden ones take no room.</summary>
internal sealed class CommentButtonRow : UIView
{
    private const float Gap = 6;

    private nfloat _height;

    public CommentButtonRow(params CommentButton[] buttons)
    {
        Buttons = buttons;
        AddSubviews(buttons);
        SetContentHuggingPriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Vertical);
        SetContentCompressionResistancePriority((float)UILayoutPriority.Required, UILayoutConstraintAxis.Vertical);
    }

    public IReadOnlyList<CommentButton> Buttons { get; }

    public override CGSize IntrinsicContentSize => new(NoIntrinsicMetric, _height);

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        nfloat x = 0, y = 0, line = 0;
        foreach (CommentButton button in Buttons.Where(b => !b.Hidden))
        {
            CGSize size = button.SizeThatFits(new CGSize(Bounds.Width, nfloat.MaxValue));
            if (x > 0 && x + size.Width > Bounds.Width)
            {
                x = 0;
                y += line + Gap;
                line = 0;
            }

            button.Frame = new CGRect(x, y, size.Width, size.Height);
            x += size.Width + Gap;
            line = (nfloat)Math.Max(line, size.Height);
        }

        if (_height == y + line) return;
        _height = y + line;
        InvalidateIntrinsicContentSize();
    }
}
