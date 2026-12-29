using System.Diagnostics;

namespace Folio.Core.CommandLine;

/// <summary>
/// The arguments of the program inside Folio.app (ADR 0902). <c>bridge</c> as the first argument, exactly this word, relays a Claude
/// session and shows nothing; the shared <see cref="CommandLineParser"/> reads the rest. Otherwise Folio starts, with the files and
/// folders that are given. macOS adds options of its own to a start, so unknown options are left out instead of refused. What Finder
/// opens does not come as an argument.
/// </summary>
public sealed class MacCommandLine
{
    private MacCommandLine(LaunchOptions? bridge, string? dataDir, IReadOnlyList<string> paths, bool isBackground, string? error)
    {
        Bridge = bridge;
        DataDir = dataDir;
        Paths = paths;
        IsBackground = isBackground;
        Error = error;
    }

    /// <summary>Set for <c>bridge</c> with valid options.</summary>
    public LaunchOptions? Bridge { get; }

    /// <summary>The folder after <c>--data-dir</c>, or null.</summary>
    public string? DataDir { get; }

    /// <summary>Every argument that is no option, as given. Whether it exists is not checked.</summary>
    public IReadOnlyList<string> Paths { get; }

    /// <summary>
    /// The bridge asked for this start (<see cref="CommandLineParser.BackgroundPrimaryOption"/>). If another Folio runs by now, this one ends
    /// and passes nothing on: that would bring the other one to the front.
    /// </summary>
    public bool IsBackground { get; }

    /// <summary>Why the arguments cannot be used, for standard error and <see cref="ExitCodes.UsageError"/>; else null.</summary>
    public string? Error { get; }

    public static MacCommandLine Parse(IReadOnlyList<string> args, string workingDirectory)
    {
        ArgumentNullException.ThrowIfNull(args);
        bool bridge = args.Count > 0 && args[0] == CommandLineParser.BridgeCommand;
        string? dataDir = null;
        bool background = false;
        var paths = new List<string>();
        for (int i = bridge ? 1 : 0; i < args.Count; i++)
        {
            string arg = args[i];
            string? value;
            if (arg == CommandLineParser.DataDirOption) value = ++i < args.Count ? args[i] : null;
            else if (arg.StartsWith(CommandLineParser.DataDirOption + "=", StringComparison.Ordinal)) value = arg[(CommandLineParser.DataDirOption.Length + 1)..];
            else
            {
                background |= arg == CommandLineParser.BackgroundPrimaryOption;
                if (!arg.StartsWith('-')) paths.Add(arg);
                continue;
            }

            // The app that macOS starts has another working directory than the bridge: a relative folder would be two folders.
            if (value is null || !Path.IsPathFullyQualified(value)) return Fail($"The option {CommandLineParser.DataDirOption} needs the full path of a folder.");
            if (dataDir is not null) return Fail($"{CommandLineParser.DataDirOption} was given more than once.");
            dataDir = Path.GetFullPath(value);
        }

        if (!bridge) return new MacCommandLine(null, dataDir, paths, background, null);
        CommandLineParseResult parsed = CommandLineParser.Parse(args, workingDirectory);
        return parsed.Options is { } options
            ? new MacCommandLine(options, options.DataDir, [], false, null)
            : Fail(parsed.Error ?? $"folio {CommandLineParser.BridgeCommand} is started by the folio-link mod of a Claude session.");
    }

    /// <summary>
    /// The arguments for <c>/usr/bin/open</c> that start <paramref name="bundle"/> behind the window in use (<c>-g</c>) and as a program of
    /// its own (<c>-n</c>): a running Folio with another data folder would otherwise only be woken. The environment does not go along
    /// (<see cref="OpenCommand"/>), so a data folder other than the default is an option.
    /// </summary>
    public static IReadOnlyList<string> OpenArguments(string bundle, string? dataDir)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bundle);
        string[] start = ["-g", "-n", bundle, "--args", CommandLineParser.BackgroundPrimaryOption];
        return dataDir is null ? start : [.. start, CommandLineParser.DataDirOption, dataDir];
    }

    /// <summary>
    /// How the bridge calls <c>/usr/bin/open</c> to start <paramref name="bundle"/>. <c>open</c> would hand its environment on to Folio. It gets
    /// an empty one, so Folio starts with only the variables that macOS itself adds (ADR 0902).
    /// </summary>
    public static ProcessStartInfo OpenCommand(string bundle, string? dataDir)
    {
        var open = new ProcessStartInfo("/usr/bin/open", OpenArguments(bundle, dataDir))
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        open.Environment.Clear();
        return open;
    }

    private static MacCommandLine Fail(string error) => new(null, null, [], false, error);
}
