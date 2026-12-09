using Folio.Core.Paths;

namespace Folio.Core.CommandLine;

/// <summary>
/// The rule that keeps the automation channel off real user profiles (ADR 0110): <c>--automation</c> is accepted
/// only when the data directory is overridden by <c>--data-dir</c> or <c>FOLIO_DATA_DIR</c>. The parser cannot
/// check this alone because the environment variable is not part of the command line.
/// </summary>
public static class AutomationLaunchPolicy
{
    /// <summary>Returns null when <paramref name="options"/> may run with <paramref name="paths"/>, otherwise the
    /// error to print (exit code <see cref="ExitCodes.UsageError"/>).</summary>
    public static string? Validate(LaunchOptions options, AppPaths paths)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(paths);
        if (options.Automation && !paths.IsOverridden)
        {
            return $"{CommandLineParser.AutomationOption} needs a separate data directory (--data-dir PATH or {AppPaths.DataDirEnvironmentVariable}); " +
                "it is never enabled for the real user profile.";
        }

        return null;
    }

    /// <summary>Environment variable that turns on <see cref="NoActivate"/> for test runs (value <c>1</c>).</summary>
    public const string NoActivateEnvironmentVariable = "FOLIO_NO_ACTIVATE";

    /// <summary>
    /// True when the shell must never take the foreground (ADR 0114): windows are shown without activation and
    /// nothing calls Activate, SetForegroundWindow or AllowSetForegroundWindow. On with <c>--automation</c>, or with
    /// <c>FOLIO_NO_ACTIVATE=1</c>; both only when the data directory is overridden, so a real profile is never affected.
    /// </summary>
    public static bool NoActivate(LaunchOptions options, AppPaths paths, Func<string, string?> getEnvironmentVariable)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);
        if (!paths.IsOverridden)
        {
            return false;
        }

        return options.Automation || getEnvironmentVariable(NoActivateEnvironmentVariable) == "1";
    }
}
