using CoreGraphics;
using UIKit;

namespace Folio.App.Maui.WebHost;

/// <summary>
/// Has the keyboard of an editor page that is still opening its document, and keeps what is typed until the page can take it (ADR 0850).
/// A text view of the Mac's own, so Backspace, accents and input methods work in it. It is not to be seen or clicked. Main thread.
/// </summary>
internal sealed class EarlyKeys : UITextView
{
    private bool _wanted;

    public EarlyKeys()
        : base(new CGRect(0, 0, 1, 1))
    {
        Alpha = 0.01f; // a view that is hidden, or clear altogether, may not have the keyboard
        AccessibilityElementsHidden = true;
        ScrollsToTop = false;
        // The text is the user's own, as the editor would have it.
        AutocorrectionType = UITextAutocorrectionType.No;
        AutocapitalizationType = UITextAutocapitalizationType.None;
        SpellCheckingType = UITextSpellCheckingType.No;
        SmartQuotesType = UITextSmartQuotesType.No;
        SmartDashesType = UITextSmartDashesType.No;
        SmartInsertDeleteType = UITextSmartInsertDeleteType.No;
        InlinePredictionType = UITextInlinePredictionType.No;
    }

    /// <summary>An accent or a word of an input method is not finished yet.</summary>
    public bool IsComposing => MarkedTextRange is not null;

    /// <summary>Takes the keyboard, now or as soon as it is in a window.</summary>
    public void Take()
    {
        _wanted = true;
        if (Window is not null) BecomeFirstResponder();
    }

    /// <summary>Gives the keyboard up, and does not take it when it comes into a window later. What was typed stays.</summary>
    public void Release()
    {
        _wanted = false;
        if (IsFirstResponder) ResignFirstResponder();
    }

    /// <summary>What was typed since the last call.</summary>
    public string TakeText()
    {
        string text = Text ?? string.Empty;
        if (text.Length > 0) Text = string.Empty;
        return text;
    }

    /// <summary>What was typed before all that is here.</summary>
    public void Prepend(string text) => Text = text + Text;

    /// <summary>The page has its document, and takes keys itself.</summary>
    public void End()
    {
        _wanted = false;
        RemoveFromSuperview();
    }

    /// <summary>The page opens its document, for the first time or again after it was lost.</summary>
    public void Begin(UIView page)
    {
        if (Superview is null) page.AddSubview(this);
    }

    public override void MovedToWindow()
    {
        base.MovedToWindow();
        if (_wanted && Window is not null) BecomeFirstResponder();
    }
}
