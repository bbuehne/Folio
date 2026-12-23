namespace Folio.Core.Theming;

/// <summary>Tells a light system contrast theme from a dark one (ADR 0879). Shared by the app and the Explorer preview.</summary>
public static class ContrastTheme
{
    /// <summary>
    /// True when a window of this background colour is light: black text on it has at least the contrast white text has
    /// (WCAG relative luminance; the two are equal at about 0.179). It holds for custom contrast themes of any hue.
    /// </summary>
    public static bool IsLightBackground(byte red, byte green, byte blue)
    {
        double luminance = (0.2126 * Linear(red)) + (0.7152 * Linear(green)) + (0.0722 * Linear(blue));
        return (luminance + 0.05) / 0.05 >= 1.05 / (luminance + 0.05);
    }

    private static double Linear(byte channel)
    {
        double value = channel / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
}
