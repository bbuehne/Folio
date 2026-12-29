using Folio.Core.TabColors;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>The palette's two values of a tab color (ADR 0823), for the light and the dark appearance of the view that shows it.</summary>
internal static class TabColorPaint
{
    public static UIColor Native(TabColor color)
    {
        TabColorInfo info = TabColorPalette.Get(color);
        UIColor light = Of(info.LightHex), dark = Of(info.DarkHex);
        return UIColor.FromDynamicProvider(traits => traits.UserInterfaceStyle == UIUserInterfaceStyle.Dark ? dark : light);
    }

    public static void Fill(VisualElement view, TabColor color)
    {
        TabColorInfo info = TabColorPalette.Get(color);
        view.SetAppThemeColor(VisualElement.BackgroundColorProperty, Color.FromArgb(info.LightHex), Color.FromArgb(info.DarkHex));
    }

    private static UIColor Of(string hex)
    {
        (byte r, byte g, byte b) = TabColorPalette.ParseHex(hex);
        return UIColor.FromRGB(r, g, b);
    }
}
