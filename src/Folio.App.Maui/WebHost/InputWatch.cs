using Foundation;
using UIKit;

namespace Folio.App.Maui.WebHost;

/// <summary>
/// Sees every tap, click and key press in a web view and takes none. WebKit does not say whether a person or a script followed a link, so a
/// link counts as followed by the user only when this saw input a moment before (ADR 0403).
/// </summary>
internal sealed class InputWatch : UIGestureRecognizer
{
    private static readonly TimeSpan Moment = TimeSpan.FromSeconds(1);

    private readonly Action _used;
    private long _last;

    public InputWatch(Action used)
    {
        _used = used;
        CancelsTouchesInView = false;
        DelaysTouchesBegan = false;
        DelaysTouchesEnded = false;
        ShouldRecognizeSimultaneously = (_, _) => true;
    }

    public bool JustUsed => _last != 0 && TimeProvider.System.GetElapsedTime(_last) < Moment;

    public override void TouchesBegan(NSSet touches, UIEvent evt) => Note();

    public override void TouchesEnded(NSSet touches, UIEvent evt)
    {
        Note();
        State = UIGestureRecognizerState.Failed;
    }

    public override void TouchesCancelled(NSSet touches, UIEvent evt) => State = UIGestureRecognizerState.Failed;

    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        Note();
        State = UIGestureRecognizerState.Failed;
    }

    private void Note()
    {
        _last = TimeProvider.System.GetTimestamp();
        _used();
    }
}
