namespace Folio.Core.Updates;

/// <summary>Whether this process may contact the update feed at all, and if not, why (ADR 0702).</summary>
public enum UpdateAvailability
{
    /// <summary>An installed build on the user's real profile: checks are allowed.</summary>
    Allowed = 0,

    /// <summary>Not a Velopack install (a dev build, <c>dotnet run</c>, a test run from <c>bin\</c>): nothing to update.</summary>
    NotInstalled,

    /// <summary><c>--data-dir</c> or <c>FOLIO_DATA_DIR</c> is in effect: a test, Folio.Snap or a scratch profile. Never updates.</summary>
    DataDirectoryOverridden,

    /// <summary><c>--automation</c> (Folio.Snap, ADR 0110). Never updates.</summary>
    AutomationMode,

    /// <summary><c>FOLIO_DISABLE_UPDATES</c> is set to a true value (machines that manage Folio themselves, CI).</summary>
    DisabledByEnvironment,
}

/// <summary>What the update policy needs to know about this process. Every field comes from the shell at startup.</summary>
/// <param name="IsInstalled">True when the exe runs from a Velopack install layout (<see cref="InstallLayout.Detect"/>).</param>
/// <param name="DataDirectoryOverridden"><see cref="Paths.AppPaths.IsOverridden"/>.</param>
/// <param name="AutomationMode">The <c>--automation</c> flag.</param>
/// <param name="DisableVariable">The value of <see cref="UpdatePolicy.DisableEnvironmentVariable"/>, or null.</param>
public sealed record UpdateEnvironment(bool IsInstalled, bool DataDirectoryOverridden, bool AutomationMode, string? DisableVariable);

/// <summary>
/// The rules for when Folio may check for, download or apply an update (ADR 0702). Pure functions: the shell evaluates
/// them once at startup and the view models only ever see the result. The order of the checks matters only for the
/// reason reported: any reason other than <see cref="UpdateAvailability.Allowed"/> means no network call is made.
/// </summary>
public static class UpdatePolicy
{
    /// <summary>Set to <c>1</c> or <c>true</c> to turn every update check off in this process.</summary>
    public const string DisableEnvironmentVariable = "FOLIO_DISABLE_UPDATES";

    /// <summary>Evaluates the rules. Test and automation modes win over "installed", so an installed Folio started with
    /// <c>--data-dir</c> still never updates.</summary>
    public static UpdateAvailability Evaluate(UpdateEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        if (environment.DataDirectoryOverridden)
        {
            return UpdateAvailability.DataDirectoryOverridden;
        }

        if (environment.AutomationMode)
        {
            return UpdateAvailability.AutomationMode;
        }

        if (IsTrue(environment.DisableVariable))
        {
            return UpdateAvailability.DisabledByEnvironment;
        }

        return environment.IsInstalled ? UpdateAvailability.Allowed : UpdateAvailability.NotInstalled;
    }

    /// <summary>
    /// True when Folio should check once in the background after startup: only when allowed and the user turned the
    /// <c>updates.checkOnStartup</c> setting on (it is off by default: no network call without the user's action).
    /// </summary>
    public static bool ShouldCheckAtStartup(UpdateAvailability availability, bool checkOnStartupSetting) =>
        availability == UpdateAvailability.Allowed && checkOnStartupSetting;

    /// <summary>A sentence for the user saying why updates are unavailable, or null when they are allowed.</summary>
    public static string? Explain(UpdateAvailability availability) => availability switch
    {
        UpdateAvailability.Allowed => null,
        UpdateAvailability.NotInstalled =>
            "This copy of Folio was not installed with Folio's installer (for example a development build), so it cannot update itself.",
        UpdateAvailability.DataDirectoryOverridden =>
            "Folio was started with a separate data folder (--data-dir or FOLIO_DATA_DIR), which is used for tests; updates are off.",
        UpdateAvailability.AutomationMode => "Folio was started for automation (--automation); updates are off.",
        UpdateAvailability.DisabledByEnvironment => $"Updates are turned off by the {DisableEnvironmentVariable} environment variable.",
        _ => throw new ArgumentOutOfRangeException(nameof(availability), availability, null),
    };

    private static bool IsTrue(string? value) =>
        value is not null && (value.Trim() == "1" || string.Equals(value.Trim(), "true", StringComparison.OrdinalIgnoreCase));
}
