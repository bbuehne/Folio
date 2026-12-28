using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>
/// The frame of a native list that a command gave the keyboard to, like the frame the editor page draws round its own parts. The chosen row
/// alone does not say it: it has the same color without the keyboard, and the history can have no chosen row.
/// </summary>
internal static class KeyboardFrame
{
    public static void Draw(UIView view)
    {
        view.Layer.BorderColor = UIColor.SystemBlue.GetResolvedColor(view.TraitCollection).CGColor;
        view.Layer.BorderWidth = 2;
    }

    public static void Remove(UIView view) => view.Layer.BorderWidth = 0;
}
