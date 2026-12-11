using System.Globalization;

namespace Folio.Core.Settings;

/// <summary>
/// Content zoom steps and the effective interface scale (folio-4x5.16, ADR 0734). The editor page has the same steps in
/// <c>src/Folio.Web/src/editor/keyboard.ts</c> (<c>ZOOM_STEPS</c>); both are tested against the same list.
/// </summary>
public static class ZoomLevels
{
    /// <summary>Two zoom factors closer than this are the same zoom (factors are kept to two decimals).</summary>
    public const double Tolerance = 0.005;

    /// <summary>The largest effective interface scale: a 200% interface size with a 225% Windows text size would be 450%.</summary>
    public const double MaxEffectiveInterfaceScale = 3.0;

    /// <summary>The range of the Windows text size (Settings &gt; Accessibility &gt; Text size: 100% to 225%).</summary>
    public const double MinWindowsTextScale = 1.0;

    /// <inheritdoc cref="MinWindowsTextScale"/>
    public const double MaxWindowsTextScale = 2.25;

    /// <summary>
    /// The content zoom steps of Ctrl+=, Ctrl+- and Ctrl+wheel: Chromium's preset zoom factors (the steps the isolated HTML
    /// view's own Ctrl+wheel zoom takes), rounded to two decimals. 25% to 500%, the range of <c>editor.zoom</c>.
    /// </summary>
    public static IReadOnlyList<double> Steps { get; } = [0.25, 0.33, 0.5, 0.67, 0.75, 0.8, 0.9, 1.0, 1.1, 1.25, 1.5, 1.75, 2.0, 2.5, 3.0, 4.0, 5.0];

    /// <summary>The interface sizes the Settings window offers (any value in range can be written in the file).</summary>
    public static IReadOnlyList<double> InterfaceScaleSteps { get; } = [1.0, 1.25, 1.5, 1.75, 2.0];

    /// <summary>A zoom factor clamped to 0.25..5 and rounded to two decimals; NaN and infinities become 1.</summary>
    public static double Normalize(double zoom) =>
        double.IsFinite(zoom) ? Math.Round(Math.Clamp(zoom, EditorSettings.MinZoom, EditorSettings.MaxZoom), 2) : 1.0;

    /// <summary>True when both are the same zoom within <see cref="Tolerance"/>.</summary>
    public static bool Same(double a, double b) => Math.Abs(a - b) < Tolerance;

    /// <summary>The next step above <paramref name="zoom"/> (a factor between steps goes to the next one), at most 5.</summary>
    public static double StepIn(double zoom)
    {
        double z = Normalize(zoom);
        foreach (double step in Steps)
        {
            if (step > z + Tolerance)
            {
                return step;
            }
        }

        return Steps[^1];
    }

    /// <summary>The next step below <paramref name="zoom"/>, at least 0.25.</summary>
    public static double StepOut(double zoom)
    {
        double z = Normalize(zoom);
        for (int i = Steps.Count - 1; i >= 0; i--)
        {
            if (Steps[i] < z - Tolerance)
            {
                return Steps[i];
            }
        }

        return Steps[0];
    }

    /// <summary>A Windows text scale factor clamped to its range (1 to 2.25); anything unreadable is 1.</summary>
    public static double NormalizeWindowsTextScale(double factor) =>
        double.IsFinite(factor) ? Math.Clamp(factor, MinWindowsTextScale, MaxWindowsTextScale) : 1.0;

    /// <summary>
    /// The scale Folio's interface is drawn at: <c>display.interfaceScale</c>, times the Windows text size when
    /// <c>display.followWindowsTextSize</c> is on, at most <see cref="MaxEffectiveInterfaceScale"/>, rounded to four decimals.
    /// </summary>
    public static double EffectiveInterfaceScale(DisplaySettings display, double windowsTextScale)
    {
        ArgumentNullException.ThrowIfNull(display);
        double scale = double.IsFinite(display.InterfaceScale)
            ? Math.Clamp(display.InterfaceScale, DisplaySettings.MinInterfaceScale, DisplaySettings.MaxInterfaceScale)
            : 1.0;
        if (display.FollowWindowsTextSize)
        {
            scale *= NormalizeWindowsTextScale(windowsTextScale);
        }

        return Math.Round(Math.Min(scale, MaxEffectiveInterfaceScale), 4);
    }

    /// <summary>A factor as a whole percentage, for example <c>150%</c> (invariant digits).</summary>
    public static string Percent(double factor) =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Round(factor * 100, MidpointRounding.AwayFromZero):0}%");
}
