using System.Globalization;
using Folio.Core.Settings;

namespace Folio.ViewModels.Settings;

/// <summary>The minus and plus buttons beside a number.</summary>
public static class NumberSteps
{
    /// <summary>
    /// <paramref name="text"/> changed by <paramref name="step"/> and kept within the range, or null when it is not a number.
    /// </summary>
    public static string? Next(string text, double step, double minimum, double maximum) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out double value) && double.IsFinite(value)
            ? Math.Clamp(Math.Round(value + step, 6), minimum, maximum).ToString("0.######", CultureInfo.CurrentCulture)
            : null;

    /// <summary>The next larger or smaller zoom as text ("110%"), or null when <paramref name="text"/> is not a percentage.</summary>
    public static string? NextZoom(string text, bool larger) =>
        double.TryParse(text.Trim().TrimEnd('%'), NumberStyles.Float, CultureInfo.CurrentCulture, out double percent) && double.IsFinite(percent)
            ? ZoomLevels.Percent(larger ? ZoomLevels.StepIn(percent / 100) : ZoomLevels.StepOut(percent / 100))
            : null;
}
