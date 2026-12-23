using System.Windows;
using System.Windows.Media;

namespace Folio.App.Wpf.Services;

/// <summary>
/// Opaque colours for the grey text of the light theme (ADR 0071, addendum 2026-12-23). The Fluent theme draws it in see-through black,
/// which WPF puts on the screen lighter than the colour says: secondary text measured 3.15:1 instead of 6:1. An entry in the application's own
/// resources is found before the theme's. The dark theme does not need it: there the same effect makes text brighter.
/// </summary>
internal static class LightThemeText
{
    /// <summary>The theme's keys and what replaces them, at least 4.5:1 on every light background of the shell.</summary>
    internal static readonly IReadOnlyDictionary<string, Color> Colors = new Dictionary<string, Color>
    {
        ["TextFillColorSecondaryBrush"] = Color.FromRgb(0x5A, 0x5A, 0x5A),
        ["TextFillColorTertiaryBrush"] = Color.FromRgb(0x68, 0x68, 0x68),
    };

    /// <summary>Puts the colours into <paramref name="resources"/>, or takes them out: in the dark theme, and while a Windows contrast theme is
    /// on, whose own colours must win.</summary>
    public static void Apply(ResourceDictionary resources, bool isLight, bool isContrastThemeOn)
    {
        foreach ((string key, Color color) in Colors)
        {
            if (!isLight || isContrastThemeOn)
            {
                resources.Remove(key);
            }
            else if (!resources.Contains(key) || resources[key] is not SolidColorBrush brush || brush.Color != color)
            {
                var replacement = new SolidColorBrush(color);
                replacement.Freeze();
                resources[key] = replacement;
            }
        }
    }
}
