using System.Text;

namespace Folio.Core.CommandLine;

/// <summary>
/// What a <c>--wait</c> launch passes to the background primary it starts when no Folio is running (ADR 0150): the
/// command line and the environment. Pure; the shell does the actual process creation.
/// </summary>
public static class BackgroundPrimaryLaunch
{
    /// <summary>
    /// Variables git sets for the one command it is running (which index, repository and work tree it addresses).
    /// The background primary outlives that command and keeps serving later launches, so it must not inherit them.
    /// Compared case-insensitively, as Windows does.
    /// </summary>
    public static IReadOnlyCollection<string> CommandScopedVariables { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "GIT_INDEX_FILE",
        "GIT_DIR",
        "GIT_WORK_TREE",
        "GIT_PREFIX",
        "GIT_COMMON_DIR",
        "GIT_OBJECT_DIRECTORY",
        "GIT_ALTERNATE_OBJECT_DIRECTORIES",
        "GIT_REFLOG_ACTION",
    };

    /// <summary>
    /// <see cref="CommandLineParser.BackgroundPrimaryOption"/> plus the launch's <c>--data-dir</c>, so the new primary
    /// serves the same identity. Nothing else: the waiting launch forwards its own paths and flags afterwards.
    /// (<c>FOLIO_DATA_DIR</c> and <c>FOLIO_NO_ACTIVATE</c> reach it through the environment.) A <c>folio mcp</c> launch
    /// (<see cref="LaunchOptions.Mcp"/>) adds <see cref="CommandLineParser.QuietStartOption"/>: a primary started for a
    /// display command never takes the foreground (ADR 0714 amendment, folio-cat). So does a <c>folio bridge</c> launch
    /// (<see cref="LaunchOptions.SessionBridge"/>, ADR 0840): a Claude session starting must never bring Folio forward.
    /// </summary>
    public static IReadOnlyList<string> Arguments(LaunchOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var arguments = new List<string>(4) { CommandLineParser.BackgroundPrimaryOption };
        if (options.Mcp || options.SessionBridge)
        {
            arguments.Add(CommandLineParser.QuietStartOption);
        }

        if (options.DataDir is { } dataDir)
        {
            arguments.Add(CommandLineParser.DataDirOption);
            arguments.Add(dataDir);
        }

        return arguments;
    }

    /// <summary>
    /// The launching process's environment without <see cref="CommandScopedVariables"/>, as a Windows Unicode
    /// environment block (<c>NAME=value\0...\0\0</c>, sorted by name case-insensitively as <c>CreateProcess</c> asks).
    /// Names that are empty or contain <c>=</c> or NUL, and values with NUL, cannot be expressed and are skipped.
    /// </summary>
    public static string EnvironmentBlock(IEnumerable<KeyValuePair<string, string>> environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var builder = new StringBuilder();
        foreach (KeyValuePair<string, string> variable in environment
            .Where(v => v.Key.Length > 0 && !v.Key.Contains('=', StringComparison.Ordinal) && !v.Key.Contains('\0', StringComparison.Ordinal))
            .Where(v => v.Value is not null && !v.Value.Contains('\0', StringComparison.Ordinal))
            .Where(v => !CommandScopedVariables.Contains(v.Key))
            .OrderBy(v => v.Key, StringComparer.OrdinalIgnoreCase))
        {
            builder.Append(variable.Key).Append('=').Append(variable.Value).Append('\0');
        }

        if (builder.Length == 0)
        {
            builder.Append('\0'); // an empty block is still two NULs
        }

        return builder.Append('\0').ToString();
    }
}
