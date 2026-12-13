using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Folio.Core.TabColors;

namespace Folio.App.Wpf;

/// <summary>
/// Brushes for tab colors (folio-7s4, ADR 0823). The palette's light or dark value is picked from the luminance of the background the
/// stripe sits on (the window's <c>ApplicationBackgroundBrush</c>), so every window, torn-off ones included, follows its theme live.
/// In Windows high contrast the stripe uses the system highlight color instead: the person's high contrast colors win, and the color
/// name in the tooltip and UI Automation item status tells colors apart.
/// </summary>
public static class TabColorBrushes
{
    private static readonly Dictionary<(TabColor, bool), SolidColorBrush> Cache = [];

    /// <summary>The frozen stripe brush of <paramref name="color"/> for a light (<paramref name="dark"/> false) or dark background.</summary>
    public static SolidColorBrush For(TabColor color, bool dark)
    {
        if (!Cache.TryGetValue((color, dark), out SolidColorBrush? brush))
        {
            TabColorInfo info = TabColorPalette.Get(color);
            (byte r, byte g, byte b) = TabColorPalette.ParseHex(dark ? info.DarkHex : info.LightHex);
            brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            Cache[(color, dark)] = brush;
        }

        return brush;
    }

    /// <summary>The brush to draw <paramref name="color"/> with on <paramref name="background"/>, honoring high contrast.</summary>
    public static Brush For(TabColor color, Brush? background, bool highContrast) =>
        highContrast ? SystemColors.HighlightBrush : For(color, IsDark(background));

    /// <summary>True when <paramref name="background"/> is a solid color darker than mid grey (WCAG relative luminance below 0.2).</summary>
    public static bool IsDark(Brush? background)
    {
        if (background is not SolidColorBrush { Color: var c })
        {
            return false;
        }

        return TabColorPalette.RelativeLuminance($"#{c.R:X2}{c.G:X2}{c.B:X2}") < 0.2;
    }
}

/// <summary>
/// Converts (a <see cref="TabColor"/>, the background brush) to the stripe brush, or null without a color. With the parameter
/// <c>swatch</c> high contrast does not replace the color (the Tab Color dialog's swatches).
/// </summary>
public sealed class TabColorBrushConverter : IMultiValueConverter
{
    public object? Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Length == 0 || values[0] is not TabColor color)
        {
            return null;
        }

        Brush? background = values.Length > 1 ? values[1] as Brush : null;
        // "swatch": the Tab Color dialog's swatches show the color itself even in high contrast (it is the thing being chosen; its name is beside it).
        bool swatch = parameter is "swatch";
        return TabColorBrushes.For(color, background, SystemParameters.HighContrast && !swatch);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
