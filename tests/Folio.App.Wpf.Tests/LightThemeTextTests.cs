using System.Windows;
using System.Windows.Media;
using Folio.App.Wpf.Services;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>The grey text of the light theme (ADR 0071, addendum 2026-12-23).</summary>
public sealed class LightThemeTextTests
{
    // The darkest light background of the shell is the status bar's.
    private static readonly Color StatusBar = Color.FromRgb(0xEE, 0xEE, 0xEE);

    [Fact]
    public void Every_colour_is_opaque_and_readable_on_the_darkest_light_background()
    {
        foreach ((string key, Color color) in LightThemeText.Colors)
        {
            Assert.Equal(0xFF, color.A);
            Assert.True(Contrast(color, StatusBar) >= 4.5, $"{key}: {Contrast(color, StatusBar):F2}");
        }
    }

    [Fact]
    public void Only_the_light_theme_without_a_contrast_theme_has_them()
    {
        var resources = new ResourceDictionary();
        LightThemeText.Apply(resources, isLight: true, isContrastThemeOn: false);
        Assert.All(LightThemeText.Colors, c => Assert.Equal(c.Value, Assert.IsType<SolidColorBrush>(resources[c.Key]).Color));

        LightThemeText.Apply(resources, isLight: false, isContrastThemeOn: false);
        Assert.Empty(resources.Keys);

        LightThemeText.Apply(resources, isLight: true, isContrastThemeOn: false);
        LightThemeText.Apply(resources, isLight: true, isContrastThemeOn: true);
        Assert.Empty(resources.Keys);
    }

    private static double Contrast(Color a, Color b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static double Luminance(Color c) => (0.2126 * Linear(c.R)) + (0.7152 * Linear(c.G)) + (0.0722 * Linear(c.B));

    private static double Linear(byte channel)
    {
        double v = channel / 255.0;
        return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }
}
