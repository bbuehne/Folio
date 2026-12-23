namespace Folio.ViewModels.Layout;

/// <summary>
/// The editor's share of the width in the Split view of an HTML or LaTeX tab, whose two sides the shell lays out (ADR 0406,
/// 0877). Same limits and key step as the divider of the other formats, which their page lays out (<c>viewLayout.ts</c>, ADR 0170).
/// </summary>
public static class SplitShare
{
    public const double Minimum = 0.15;
    public const double Maximum = 0.85;
    public const double Default = 0.5;

    /// <summary>How far one press of an arrow key moves the divider.</summary>
    public const double KeyStep = 0.02;

    /// <summary>The nearest allowed share, to a thousandth; <see cref="Default"/> for a value that is no number.</summary>
    public static double Clamp(double share) =>
        double.IsFinite(share) ? Math.Round(Math.Clamp(share, Minimum, Maximum), 3) : Default;

    /// <summary>The share for a divider whose left edge is at <paramref name="position"/> of <paramref name="available"/> (the width without the divider).</summary>
    public static double At(double position, double available) => available > 0 ? Clamp(position / available) : Default;
}
