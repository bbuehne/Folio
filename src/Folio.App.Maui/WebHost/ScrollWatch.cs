using UIKit;

namespace Folio.App.Maui.WebHost;

/// <summary>
/// Sees the wheel and the trackpad scroll over a view and everything in it, and takes nothing. Follow Changes waits while the user reads
/// (ADR 0835, 0901); the pages of the user's HTML files and PDFs do not tell that themselves.
/// </summary>
internal sealed class ScrollWatch : UIPanGestureRecognizer
{
    public ScrollWatch(Action scrolled)
        : base(scrolled)
    {
        AllowedScrollTypesMask = UIScrollTypeMask.All;
        AllowedTouchTypes = []; // a drag selects text: InputWatch sees that
        CancelsTouchesInView = false;
        DelaysTouchesBegan = false;
        DelaysTouchesEnded = false;
        ShouldRecognizeSimultaneously = (_, _) => true;
    }
}
