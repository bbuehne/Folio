namespace Folio.Cli;

/// <summary>
/// The command line the <c>folio</c> launcher gives Folio.exe: the launcher's own raw command line with only the program
/// name replaced. The arguments are copied character for character (never split and re-quoted), so quoting, spaces,
/// backslashes and empty arguments reach Folio.exe exactly as the caller (git, a shell, an MCP client) wrote them.
/// </summary>
internal static class LauncherCommandLine
{
    /// <summary>
    /// The part of <paramref name="commandLine"/> after the program name and the blanks that follow it. The program name is
    /// parsed the way <c>CommandLineToArgvW</c> and the C runtime parse it: if it starts with a quote it runs to the next quote
    /// (no escapes in the program name), otherwise to the first space or tab.
    /// </summary>
    public static string ArgumentsOf(string commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        int i = 0;
        if (commandLine.Length > 0 && commandLine[0] == '"')
        {
            int close = commandLine.IndexOf('"', 1);
            i = close < 0 ? commandLine.Length : close + 1;
        }

        // Unquoted name, or text glued to a closing quote ("C:\a b\folio.exe"x): runs to the first blank.
        while (i < commandLine.Length && commandLine[i] != ' ' && commandLine[i] != '\t')
        {
            i++;
        }

        while (i < commandLine.Length && (commandLine[i] == ' ' || commandLine[i] == '\t'))
        {
            i++;
        }

        return commandLine[i..];
    }

    /// <summary>
    /// <c>"&lt;target&gt;" &lt;arguments&gt;</c>. The target is always quoted (install paths often contain spaces); a Windows path
    /// cannot contain a quote, and it ends in <c>.exe</c>, so no backslash precedes the closing quote.
    /// </summary>
    public static string For(string targetExe, string arguments)
    {
        ArgumentException.ThrowIfNullOrEmpty(targetExe);
        ArgumentNullException.ThrowIfNull(arguments);
        if (targetExe.Contains('"', StringComparison.Ordinal))
        {
            throw new ArgumentException("A Windows path cannot contain a quote.", nameof(targetExe));
        }

        return arguments.Length == 0 ? $"\"{targetExe}\"" : $"\"{targetExe}\" {arguments}";
    }

    /// <summary>Folio.exe in the folder above the launcher's folder (<c>current\bin\folio.exe</c> starts <c>current\Folio.exe</c>).</summary>
    public static string TargetFor(string launcherDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(launcherDirectory);
        return Path.GetFullPath(Path.Combine(launcherDirectory, "..", TargetExeName));
    }

    /// <summary>The program the launcher starts.</summary>
    public const string TargetExeName = "Folio.exe";
}
