using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace Folio.Architecture.Tests;

/// <summary>
/// Source check for the tab colors of the Mac (ADR 0907): the stripe under a tab can be seen on the ground it is drawn on, and the color is
/// never told by color alone. On Windows a test of the shell checks the palette against the real brushes; the Mac shell has no such tests.
/// </summary>
public partial class MacTabColorRulesTests
{
    private static readonly string Page = Source("src", "Folio.App.Maui", "Views", "FolioWindowPage.cs");

    [GeneratedRegex("""new\(TabColor\.(?<name>\w+), "\w+", "\w+", \d, "(?<light>#\w{6})", "(?<dark>#\w{6})"\)""")]
    private static partial Regex PaletteEntry();

    [GeneratedRegex("""this\.SetAppThemeColor\(BackgroundColorProperty, Color\.FromArgb\("(?<light>#\w{6})"\), Color\.FromArgb\("(?<dark>#\w{6})"\)\)""")]
    private static partial Regex Ground();

    [Fact]
    public void Every_color_can_be_seen_on_the_ground_of_the_window()
    {
        Match ground = Assert.Single(Ground().Matches(Page));
        MatchCollection colors = PaletteEntry().Matches(Source("src", "Folio.Core", "TabColors", "TabColorPalette.cs"));
        Assert.Equal(16, colors.Count);
        Assert.All(colors, color => Assert.All(new[] { "light", "dark" }, theme =>
        {
            double contrast = Contrast(color.Groups[theme].Value, ground.Groups[theme].Value);
            Assert.True(contrast >= 4, $"{color.Groups["name"].Value}, {theme}: {contrast:0.00}");
        }));
    }

    [Fact]
    public void The_color_is_also_said_in_words()
    {
        Assert.Contains("\", color \" + TabColorPalette.Get(said).Name", Page, StringComparison.Ordinal); // VoiceOver
        Assert.Contains("ToolTipProperties.SetText(open, tab.TabHoverText);", Page, StringComparison.Ordinal);
    }

    /// <summary>Colors change without the tab changing: by a rule set from another tab or window, or by the search for a repository.</summary>
    [Fact]
    public void The_tabs_are_drawn_again_when_only_a_color_changed()
    {
        Assert.Matches(@"nameof\(DocumentTabViewModel\.ColorResolution\)\) DrawTabs\(\);", Page);
    }

    private static double Contrast(string a, string b)
    {
        double first = Luminance(a), second = Luminance(b);
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    /// <summary>WCAG 2.x relative luminance.</summary>
    private static double Luminance(string hex)
    {
        double[] parts = [.. new[] { 1, 3, 5 }.Select(i => int.Parse(hex.AsSpan(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0)
            .Select(c => c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4))];
        return (0.2126 * parts[0]) + (0.7152 * parts[1]) + (0.0722 * parts[2]);
    }

    private static string Source(params string[] path) => File.ReadAllText(Path.Combine([ArchitectureRules.FindRepoRoot(), .. path]));
}
