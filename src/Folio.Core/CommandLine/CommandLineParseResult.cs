namespace Folio.Core.CommandLine;

/// <summary>What the launch should do after parsing.</summary>
public enum CommandLineAction
{
    /// <summary>Run Folio with <see cref="CommandLineParseResult.Options"/>.</summary>
    Run,

    /// <summary>Print <see cref="CommandLineParser.HelpText"/> and exit with <see cref="ExitCodes.Success"/>.</summary>
    ShowHelp,

    /// <summary>Print the application version and exit with <see cref="ExitCodes.Success"/>.</summary>
    ShowVersion,

    /// <summary>Print <see cref="CommandLineParseResult.Error"/> (and a hint to use <c>--help</c>) to
    /// standard error and exit with <see cref="CommandLineParseResult.ExitCode"/>.</summary>
    Error,
}

/// <summary>Outcome of <see cref="CommandLineParser.Parse"/>.</summary>
public sealed class CommandLineParseResult
{
    private CommandLineParseResult(CommandLineAction action, LaunchOptions? options, string? error, int exitCode)
    {
        Action = action;
        Options = options;
        Error = error;
        ExitCode = exitCode;
    }

    public CommandLineAction Action { get; }

    /// <summary>Set only when <see cref="Action"/> is <see cref="CommandLineAction.Run"/>.</summary>
    public LaunchOptions? Options { get; }

    /// <summary>Human-readable reason, set only when <see cref="Action"/> is <see cref="CommandLineAction.Error"/>.</summary>
    public string? Error { get; }

    /// <summary>The exit code to use if the process ends now: <see cref="ExitCodes.Success"/> for
    /// run/help/version, <see cref="ExitCodes.UsageError"/> for errors.</summary>
    public int ExitCode { get; }

    internal static CommandLineParseResult Run(LaunchOptions options) =>
        new(CommandLineAction.Run, options, null, ExitCodes.Success);

    internal static CommandLineParseResult Help() =>
        new(CommandLineAction.ShowHelp, null, null, ExitCodes.Success);

    internal static CommandLineParseResult Version() =>
        new(CommandLineAction.ShowVersion, null, null, ExitCodes.Success);

    internal static CommandLineParseResult Fail(string error) =>
        new(CommandLineAction.Error, null, error, ExitCodes.UsageError);
}
