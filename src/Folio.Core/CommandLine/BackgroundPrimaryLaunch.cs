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
    /// The environment the background primary starts with (ADR 0150 amendment, folio-9pbd): <paramref name="user"/>, what
    /// Windows gives a program the person starts themselves, plus the caller's own Folio variables (<c>FOLIO_*</c>, such
    /// as the data folder of a test) and where the caller's .NET is (<c>DOTNET_ROOT*</c>, which a build that brings no
    /// runtime needs to start at all). Nothing else of the caller: the primary outlives it and serves later launches.
    /// </summary>
    public static IReadOnlyDictionary<string, string> StartEnvironment(
        IEnumerable<KeyValuePair<string, string>> user, IEnumerable<KeyValuePair<string, string>> caller)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(caller);
        var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> variable in user.Concat(caller.Where(v => IsForFolio(v.Key))))
        {
            environment[variable.Key] = variable.Value;
        }

        return environment;
    }

    /// <summary>The variables of a Windows Unicode environment block (<c>NAME=value\0...\0</c>).</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> ParseEnvironmentBlock(string block)
    {
        ArgumentNullException.ThrowIfNull(block);
        var variables = new List<KeyValuePair<string, string>>();
        foreach (string entry in block.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            // From the second character: Windows keeps each drive's folder under a name that begins with '=' (=C:).
            int separator = entry.IndexOf('=', 1);
            if (separator > 0)
            {
                variables.Add(new(entry[..separator], entry[(separator + 1)..]));
            }
        }

        return variables;
    }

    private static bool IsForFolio(string name) =>
        name.StartsWith("FOLIO_", StringComparison.OrdinalIgnoreCase) || name.StartsWith("DOTNET_ROOT", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// <paramref name="environment"/> without <see cref="CommandScopedVariables"/>, as a Windows Unicode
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
