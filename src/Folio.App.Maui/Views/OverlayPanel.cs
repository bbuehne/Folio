using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>
/// A box over the whole window: Go to File, the command palette, Tab Color. A click beside the box comes here and closes it. Main thread.
/// </summary>
internal abstract class OverlayPanel : UIView
{
    private const string KeyAction = "folioPanelKey:";

    private readonly UIView _edge = new() { BackgroundColor = UIColor.Separator };
    private bool _closed;

    /// <param name="id">The panel's name for automation.</param>
    protected OverlayPanel(string id)
        : base(CGRect.Empty)
    {
        AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
        AccessibilityViewIsModal = true;
        AccessibilityIdentifier = id;

        Box.Layer.CornerRadius = 10;
        // A shadow cannot be seen in the dark theme; the edge can, and its color follows the theme.
        _edge.Layer.CornerRadius = 11;
        _edge.Layer.ShadowOpacity = 0.3f;
        _edge.Layer.ShadowRadius = 20;
        _edge.Layer.ShadowOffset = new CGSize(0, 6);
        AddSubviews(_edge, Box);
    }

    /// <summary>The panel is gone. Raised once.</summary>
    public event Action? Closed;

    /// <summary>What the panel shows is in here.</summary>
    protected UIView Box { get; } = new() { BackgroundColor = UIColor.SystemBackground };

    public void ShowIn(UIView room)
    {
        Frame = room.Bounds;
        room.AddSubview(this);
        Appear();
    }

    public void Close()
    {
        if (_closed) return;
        _closed = true;
        Leave();
        GiveUpKeyboard();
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
        if (touches.AnyObject is UITouch touch && !Box.Frame.Contains(touch.LocationInView(this))) Close();
    }

    public override bool AccessibilityPerformEscape()
    {
        Close();
        return true;
    }

    [Export(KeyAction)]
    public void OnKey(UIKeyCommand key)
    {
        if (key.Input?.ToString() is not { } input) return;
        if (input == UIKeyCommand.Escape) Close();
        else Press(input);
    }

    /// <summary>The panel is in the window: fills itself and takes the keyboard.</summary>
    protected abstract void Appear();

    /// <summary>The panel closes: lets go of the view model.</summary>
    protected abstract void Leave();

    protected abstract void GiveUpKeyboard();

    /// <summary>One of the panel's own keys, Escape excepted.</summary>
    protected abstract void Press(string input);

    /// <summary>A key that acts on the panel, also where macOS would use it for something else.</summary>
    protected static UIKeyCommand KeyOf(string input)
    {
        UIKeyCommand key = UIKeyCommand.Create(new NSString(input), 0, new Selector(KeyAction));
        key.WantsPriorityOverSystemBehavior = true;
        return key;
    }

    protected void PlaceBox(CGRect frame)
    {
        Box.Frame = frame;
        _edge.Frame = frame.Inset(-1, -1);
    }

    protected static void Say(string text)
    {
        // The keyboard stays where it is, so VoiceOver would not say what changes elsewhere in the panel.
        if (UIAccessibility.IsVoiceOverRunning) UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, new NSString(text));
    }
}
