using System.Globalization;

namespace Folio.Core.TabColors;

/// <summary>The named tab colors (folio-7s4, ADR 0823), in two sets of eight. "No color" is a null <see cref="TabColor"/>, never a member.</summary>
public enum TabColor
{
    Red = 1,
    Orange,
    Yellow,
    Green,
    Teal,
    Blue,
    Purple,
    Pink,

    // set 2
    Brown,
    Olive,
    Lime,
    Cyan,
    Indigo,
    Magenta,
    Slate,
    Coral,
}

/// <summary>One palette entry: its stable id, its name, its set and its light and dark stripe colors.</summary>
/// <param name="Color">The color.</param>
/// <param name="Id">Stable lowercase id used in the session and the rule file (for example <c>blue</c>); never localized.</param>
/// <param name="Name">The name people read and screen readers speak ("Blue").</param>
/// <param name="Set">1 or 2: the swatch set of the Tab Color dialog that shows it.</param>
/// <param name="LightHex">Stripe color on the light theme, <c>#RRGGBB</c>.</param>
/// <param name="DarkHex">Stripe color on the dark theme, <c>#RRGGBB</c>.</param>
public sealed record TabColorInfo(TabColor Color, string Id, string Name, int Set, string LightHex, string DarkHex);

/// <summary>
/// The tab color palette (ADR 0823). The light and dark values are chosen so the stripe has at least 4:1 contrast (WCAG 2.x
/// relative luminance) against every background a tab can have in that theme: the window, the selected tab and the hover
/// fill. WCAG 1.4.11 asks 3:1 for a graphical object; the measured ratios are in the ADR and checked by tests. In Windows high
/// contrast the shell draws the stripe with a system color instead (the user's high contrast colors win), so the color name
/// in the tab's tooltip and UI Automation text is the cue that tells colors apart there.
/// </summary>
public static class TabColorPalette
{
    /// <summary>The smallest contrast a stripe has against any tab background (the bar the palette is held to).</summary>
    public const double MinimumContrast = 4.0;

    private static readonly TabColorInfo[] Entries =
    [
        new(TabColor.Red, "red", "Red", 1, "#C42B1C", "#FF8A80"),
        new(TabColor.Orange, "orange", "Orange", 1, "#B84800", "#FFA45C"),
        new(TabColor.Yellow, "yellow", "Yellow", 1, "#8A6A00", "#F2D33D"),
        new(TabColor.Green, "green", "Green", 1, "#107C10", "#6CCB5F"),
        new(TabColor.Teal, "teal", "Teal", 1, "#007A7A", "#4CC9C0"),
        new(TabColor.Blue, "blue", "Blue", 1, "#0063B1", "#6CB8FF"),
        new(TabColor.Purple, "purple", "Purple", 1, "#7A4FB8", "#C3A6FF"),
        new(TabColor.Pink, "pink", "Pink", 1, "#B4126E", "#FF8AC4"),
        new(TabColor.Brown, "brown", "Brown", 2, "#8B4513", "#D9A273"),
        new(TabColor.Olive, "olive", "Olive", 2, "#6B6F00", "#C8CF5A"),
        new(TabColor.Lime, "lime", "Lime", 2, "#4A7A00", "#A6E05A"),
        new(TabColor.Cyan, "cyan", "Cyan", 2, "#00728E", "#5CD6F0"),
        new(TabColor.Indigo, "indigo", "Indigo", 2, "#4B4BC8", "#A8A8FF"),
        new(TabColor.Magenta, "magenta", "Magenta", 2, "#A0189D", "#F28CF0"),
        new(TabColor.Slate, "slate", "Slate", 2, "#56606C", "#AEB8C4"),
        new(TabColor.Coral, "coral", "Coral", 2, "#B0402C", "#FF9E85"),
    ];

    /// <summary>How many swatch sets there are.</summary>
    public const int SetCount = 2;

    /// <summary>Every color: set 1, then set 2.</summary>
    public static IReadOnlyList<TabColorInfo> All => Entries;

    /// <summary>
    /// The order automatic repository colors are given out in (ADR 0823): set 1, then set 2, each picked so that a color is as far
    /// as possible (CIEDE2000, the smaller of the light and dark values) from the colors already given in its set, and clearly
    /// different from the one given just before it. The smallest difference between neighbours is 29 (Coral, Slate in dark);
    /// palette order would have put Red next to Orange (10.6 in light), which read as one color on a tab stripe.
    /// </summary>
    public static IReadOnlyList<TabColor> AutomaticOrder { get; } =
    [
        TabColor.Blue, TabColor.Green, TabColor.Orange, TabColor.Pink, TabColor.Teal, TabColor.Yellow, TabColor.Purple, TabColor.Red,
        TabColor.Lime, TabColor.Magenta, TabColor.Cyan, TabColor.Brown, TabColor.Indigo, TabColor.Coral, TabColor.Slate, TabColor.Olive,
    ];

    /// <summary>The colors of swatch set <paramref name="set"/> (1 or 2), in order.</summary>
    public static IReadOnlyList<TabColorInfo> InSet(int set) => [.. Entries.Where(e => e.Set == set)];

    /// <summary>The entry of <paramref name="color"/>.</summary>
    public static TabColorInfo Get(TabColor color) =>
        Array.Find(Entries, e => e.Color == color) ?? throw new ArgumentOutOfRangeException(nameof(color), color, "Not a tab color.");

    /// <summary>The stable id of <paramref name="color"/> (<c>blue</c>).</summary>
    public static string ToId(TabColor color) => Get(color).Id;

    /// <summary>Parses a stable id or a name, ignoring case. Returns false for null, empty or unknown text.</summary>
    public static bool TryParse(string? text, out TabColor color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string trimmed = text.Trim();
        TabColorInfo? match = Array.Find(Entries, e =>
            string.Equals(e.Id, trimmed, StringComparison.OrdinalIgnoreCase) || string.Equals(e.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            return false;
        }

        color = match.Color;
        return true;
    }

    /// <summary>Like <see cref="TryParse"/>, returning null for unknown text.</summary>
    public static TabColor? ParseOrNull(string? text) => TryParse(text, out TabColor color) ? color : null;

    /// <summary>WCAG 2.x relative luminance of a <c>#RRGGBB</c> color (0 black to 1 white).</summary>
    public static double RelativeLuminance(string hex)
    {
        (byte r, byte g, byte b) = ParseHex(hex);
        return (0.2126 * Channel(r)) + (0.7152 * Channel(g)) + (0.0722 * Channel(b));

        static double Channel(byte value)
        {
            double c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
    }

    /// <summary>WCAG 2.x contrast ratio of two <c>#RRGGBB</c> colors (1 to 21).</summary>
    public static double ContrastRatio(string hexA, string hexB)
    {
        double a = RelativeLuminance(hexA);
        double b = RelativeLuminance(hexB);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>Splits <c>#RRGGBB</c> (or <c>RRGGBB</c>) into its channels.</summary>
    /// <exception cref="FormatException">Not a six-digit hex color.</exception>
    public static (byte R, byte G, byte B) ParseHex(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        string digits = hex.StartsWith('#') ? hex[1..] : hex;
        if (digits.Length != 6 || !int.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int value))
        {
            throw new FormatException($"'{hex}' is not a #RRGGBB color.");
        }

        return ((byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }
}
