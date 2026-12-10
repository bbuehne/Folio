using System.Globalization;
using Folio.Core.Session;

namespace Folio.Core.CommandLine;

/// <summary>
/// Which monitor test-launched Folio windows open on (ADR 0377), so UI tests and Folio.Snap stay off the screens the
/// person at the machine is using. Read from <see cref="EnvironmentVariable"/>, and honoured only in no-activate mode
/// (<see cref="AutomationLaunchPolicy.NoActivate"/>), which itself needs an overridden data directory: a real profile
/// is never affected.
/// </summary>
public static class TestMonitor
{
    /// <summary>
    /// Environment variable naming the monitor: a 1-based number counting monitors left to right (then top to bottom),
    /// or <c>last</c> for the right-most one. Empty, <c>0</c>, <c>off</c> or anything else leaves placement alone.
    /// </summary>
    public const string EnvironmentVariable = "FOLIO_TEST_MONITOR";

    /// <summary>What the test harnesses pass when the variable is not set: the right-most monitor.</summary>
    public const string HarnessDefault = "last";

    /// <summary>
    /// The work area named by <paramref name="value"/> among <paramref name="monitors"/> (any order, any unit), or null
    /// when the value is empty, unrecognised or out of range, or there are no monitors.
    /// </summary>
    public static PlacementRect? Choose(string? value, IReadOnlyList<PlacementRect> monitors)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        string text = value?.Trim() ?? string.Empty;
        if (text.Length == 0 || monitors.Count == 0)
        {
            return null;
        }

        PlacementRect[] ordered = [.. monitors.OrderBy(m => m.Left).ThenBy(m => m.Top)];
        if (string.Equals(text, HarnessDefault, StringComparison.OrdinalIgnoreCase))
        {
            return ordered[^1];
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number >= 1 && number <= ordered.Length
            ? ordered[number - 1]
            : null;
    }

    /// <summary>
    /// The top-left corner that centres a window of <paramref name="width"/> x <paramref name="height"/> in
    /// <paramref name="area"/>; a window larger than the area is aligned to the area's top-left corner instead.
    /// </summary>
    public static (double Left, double Top) CentreIn(PlacementRect area, double width, double height)
    {
        double left = area.Left + Math.Max(0, (area.Width - width) / 2);
        double top = area.Top + Math.Max(0, (area.Height - height) / 2);
        return (left, top);
    }
}
