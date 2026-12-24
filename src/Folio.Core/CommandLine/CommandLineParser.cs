using System.Globalization;
using Folio.Core.Paths;

namespace Folio.Core.CommandLine;

/// <summary>
/// Parses the Folio command line (SPEC 5.9, ARCHITECTURE 9, ADR 0040). Pure: no file system,
/// environment or console access; the caller passes the working directory.
/// <para>Grammar, left to right:</para>
/// <list type="bullet">
/// <item><c>--help</c>, <c>-h</c>, <c>-?</c>, <c>/?</c> anywhere before <c>--</c>: show help (wins over everything,
/// including errors elsewhere on the line). Otherwise <c>--version</c> anywhere before <c>--</c>: show the version.</item>
/// <item><c>--new-window</c>, <c>--wait</c>, <c>--automation</c> (hidden, ADR 0110): flags; repeating one is harmless.
/// <c>--automation</c> with <c>--wait</c> is an error. <c>--background-primary</c> (hidden, ADR 0150) is only
/// allowed without paths, <c>--wait</c> and <c>--new-window</c>.</item>
/// <item><c>--line N</c> or <c>--line=N</c>: N is a decimal integer from 1 to 2147483647. It applies to the
/// next path on the line. If no path follows it, it applies to the only path when exactly one path was
/// given; otherwise it is an error. Two <c>--line</c> options with no path between them are an error.</item>
/// <item><c>--data-dir PATH</c> or <c>--data-dir=PATH</c>: at most once; relative values resolve against
/// the working directory.</item>
/// <item><c>--</c>: every later argument is a path, even if it starts with <c>-</c>.</item>
/// <item>Any other argument starting with <c>-</c> is an unknown option (error). A lone <c>-</c> (stdin) is
/// not supported (error).</item>
/// <item>Everything else is a file or folder path, resolved against the working directory. Wildcards
/// and the characters <c>" &lt; &gt; |</c> and control characters are rejected.</item>
/// <item><c>--wait</c> needs at least one path.</item>
/// </list>
/// </summary>
public static class CommandLineParser
{
    public const string HelpText =
        """
        Usage: folio [options] [--] [path ...]
               folio mcp [--data-dir PATH]
               folio bridge [--data-dir PATH] [--no-start]
               folio --ask-open [--data-dir PATH]

        Opens files and folders in Folio. If Folio is already running for this user,
        the paths are sent to the running instance and open as tabs there.

        Options:
          --new-window      Open the paths in a new window instead of the most recent one.
          --line N          Reveal line N (1-based) in the next path. Placed after the
                            last path, it applies to that path only if it is the only one.
          --wait            Wait until the opened documents are closed (for use as
                            $EDITOR or the git editor). Needs at least one path.
                            Folio keeps running afterwards; if it was not running,
                            it is started first.
          --data-dir PATH   Keep all settings, state and caches under PATH. Instances with
                            different data directories are independent.
          --help, -h        Show this help and exit.
          --version         Show the version and exit.
          --                Treat every following argument as a path.

        folio mcp runs a Model Context Protocol server on standard input and output
        that lets an AI agent open, show and report on files in Folio (display only;
        it never edits or saves). Add it to Claude Code with:
          claude mcp add folio -- folio mcp
        To open a file named "mcp", use folio .\mcp or folio -- mcp.

        folio bridge relays one Claude session's questions and to-dos to Folio's
        Inbox as JSON lines on standard input and output, and the answers back
        (started by the folio-link plugin; it shows no window of its own). It starts
        Folio in the background when none runs; with --no-start it only connects to a
        running Folio and otherwise exits with 3.

        folio --ask-open passes one request to open a project file, a line of JSON on
        standard input, to a running Folio and writes a line of JSON back. Folio asks
        you first, and only takes requests when you allow them in Settings, Connections.

        Exit codes:
          0  success
          2  invalid command line
          3  no Folio instance could be reached or started
          4  the running instance rejected the request
          5  --wait: the running instance exited before the documents were closed
          6  --wait: stopped waiting (Ctrl+C); the documents stay open in Folio
          7  --ask-open: not now; Folio is asking about, or just refused, another file
        """;

    private const string LineOption = "--line";
    internal const string DataDirOption = "--data-dir";

    /// <summary>Hidden option (not in <see cref="HelpText"/>): enables the Folio.Snap automation channel (ADR 0110).</summary>
    public const string AutomationOption = "--automation";

    /// <summary>Hidden option (not in <see cref="HelpText"/>): start as the primary without a window of its own, for a
    /// <c>--wait</c> launch that found no running Folio (ADR 0150). See <see cref="LaunchOptions.BackgroundPrimary"/>.</summary>
    public const string BackgroundPrimaryOption = "--background-primary";

    /// <summary>Hidden option (not in <see cref="HelpText"/>), only with <see cref="BackgroundPrimaryOption"/>: the background
    /// primary was started for a display request (<c>folio mcp</c>), so nothing it shows may take the foreground until the
    /// person activates Folio (ADR 0714 amendment, folio-cat). See <see cref="LaunchOptions.QuietStart"/>.</summary>
    public const string QuietStartOption = "--quiet-start";

    /// <summary>The <c>folio mcp</c> subcommand (ADR 0710): only as the first argument, exactly this word.</summary>
    public const string McpCommand = "mcp";

    /// <summary>The <c>folio bridge</c> subcommand (ADR 0840): only as the first argument, exactly this word.</summary>
    public const string BridgeCommand = "bridge";

    /// <summary>Only after <c>folio bridge</c>: connect to a running Folio, never start one (ADR 0840 amendment, folio-ltg.7).
    /// See <see cref="LaunchOptions.NoStart"/>.</summary>
    public const string NoStartOption = "--no-start";

    /// <summary>First argument that passes on a connector's request (ADR 0881). An option and not a word: every older Folio refuses an
    /// unknown option without opening anything, but would take a word for a file's name.</summary>
    public const string AskOpenOption = "--ask-open";

    /// <param name="args">Arguments without the program name, as the OS split them.</param>
    /// <param name="workingDirectory">The launching process's working directory; must be fully qualified.</param>
    /// <exception cref="ArgumentException"><paramref name="workingDirectory"/> is not fully qualified.</exception>
    public static CommandLineParseResult Parse(IReadOnlyList<string> args, string workingDirectory)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(workingDirectory);
        if (!Path.IsPathFullyQualified(workingDirectory))
        {
            throw new ArgumentException(
                $"The working directory must be fully qualified, but was '{workingDirectory}'.", nameof(workingDirectory));
        }

        CommandLineAction? shortCircuit = FindHelpOrVersion(args);
        if (shortCircuit == CommandLineAction.ShowHelp)
        {
            return CommandLineParseResult.Help();
        }

        if (shortCircuit == CommandLineAction.ShowVersion)
        {
            return CommandLineParseResult.Version();
        }

        if (args.Count > 0 && args[0] is McpCommand or BridgeCommand or AskOpenOption)
        {
            return ParseSubcommand(args, workingDirectory);
        }

        var targets = new List<OpenTarget>();
        bool newWindow = false;
        bool wait = false;
        bool automation = false;
        bool backgroundPrimary = false;
        bool quietStart = false;
        string? dataDir = null;
        int? pendingLine = null;
        bool pathsOnly = false;

        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i] ?? string.Empty;

            if (!pathsOnly && arg.StartsWith('-'))
            {
                if (arg == "--")
                {
                    pathsOnly = true;
                    continue;
                }

                if (arg == "-")
                {
                    return CommandLineParseResult.Fail("Reading a document from standard input ('-') is not supported.");
                }

                (string name, string? inlineValue) = SplitOption(arg);
                switch (name)
                {
                    case "--new-window":
                    case "--wait":
                    case AutomationOption:
                    case BackgroundPrimaryOption:
                    case QuietStartOption:
                        if (inlineValue is not null)
                        {
                            return CommandLineParseResult.Fail($"The option {name} does not take a value.");
                        }

                        if (name == "--wait")
                        {
                            wait = true;
                        }
                        else if (name == AutomationOption)
                        {
                            automation = true;
                        }
                        else if (name == BackgroundPrimaryOption)
                        {
                            backgroundPrimary = true;
                        }
                        else if (name == QuietStartOption)
                        {
                            quietStart = true;
                        }
                        else
                        {
                            newWindow = true;
                        }

                        break;

                    case LineOption:
                    {
                        if (!TryTakeValue(args, ref i, inlineValue, out string? raw))
                        {
                            return CommandLineParseResult.Fail("The option --line needs a line number, for example --line 42.");
                        }

                        if (!TryParseLine(raw, out int line))
                        {
                            return CommandLineParseResult.Fail(
                                $"'{raw}' is not a valid line number for --line. Use a whole number from 1 to {int.MaxValue}.");
                        }

                        if (pendingLine is not null)
                        {
                            return CommandLineParseResult.Fail(
                                "--line was given twice with no path between them. Put each --line right before its path.");
                        }

                        pendingLine = line;
                        break;
                    }

                    case DataDirOption:
                    {
                        if (dataDir is not null)
                        {
                            return CommandLineParseResult.Fail("--data-dir was given more than once.");
                        }

                        if (!TryTakeValue(args, ref i, inlineValue, out string? raw) || string.IsNullOrWhiteSpace(raw))
                        {
                            return CommandLineParseResult.Fail("The option --data-dir needs a directory path.");
                        }

                        if (!TryResolvePath(raw, workingDirectory, out dataDir, out string? pathError))
                        {
                            return CommandLineParseResult.Fail($"Invalid --data-dir: {pathError}");
                        }

                        break;
                    }

                    default:
                        return CommandLineParseResult.Fail($"Unknown option '{arg}'. Use --help to see the options.");
                }

                continue;
            }

            if (!TryResolvePath(arg, workingDirectory, out string? fullPath, out string? error))
            {
                return CommandLineParseResult.Fail(error!);
            }

            targets.Add(new OpenTarget(fullPath!, pendingLine));
            pendingLine = null;
        }

        if (pendingLine is not null)
        {
            if (targets.Count == 1 && targets[0].Line is null)
            {
                targets[0] = targets[0] with { Line = pendingLine };
            }
            else if (targets.Count == 0)
            {
                return CommandLineParseResult.Fail("--line needs a path to apply to.");
            }
            else
            {
                return CommandLineParseResult.Fail(
                    "--line after the last path is only allowed when exactly one path is given. Put --line right before its path.");
            }
        }

        if (wait && targets.Count == 0)
        {
            return CommandLineParseResult.Fail("--wait needs at least one path to wait for.");
        }

        if (automation && wait)
        {
            return CommandLineParseResult.Fail("--automation cannot be combined with --wait.");
        }

        if (backgroundPrimary && (targets.Count > 0 || wait || newWindow))
        {
            return CommandLineParseResult.Fail($"{BackgroundPrimaryOption} cannot be combined with paths, --wait or --new-window.");
        }

        if (quietStart && !backgroundPrimary)
        {
            return CommandLineParseResult.Fail($"{QuietStartOption} is only valid with {BackgroundPrimaryOption}.");
        }

        return CommandLineParseResult.Run(new LaunchOptions(workingDirectory, targets, newWindow, wait, dataDir, automation, backgroundPrimary)
        {
            QuietStart = quietStart,
        });
    }

    // folio mcp [--data-dir PATH], folio bridge [--data-dir PATH] [--no-start]: nothing else, so a typo never turns into "open a file called --wait" or similar.
    private static CommandLineParseResult ParseSubcommand(IReadOnlyList<string> args, string workingDirectory)
    {
        string command = args[0];
        string? dataDir = null;
        bool noStart = false;
        for (int i = 1; i < args.Count; i++)
        {
            string arg = args[i] ?? string.Empty;
            if (command == BridgeCommand && arg == NoStartOption)
            {
                noStart = true;
                continue;
            }

            (string name, string? inlineValue) = SplitOption(arg);
            if (name != DataDirOption)
            {
                string allowed = command == BridgeCommand ? $"{NoStartOption} and {DataDirOption}" : DataDirOption;
                return CommandLineParseResult.Fail($"folio {command} takes no paths and no options other than {allowed}, but got '{arg}'.");
            }

            if (dataDir is not null)
            {
                return CommandLineParseResult.Fail("--data-dir was given more than once.");
            }

            if (!TryTakeValue(args, ref i, inlineValue, out string? raw) || string.IsNullOrWhiteSpace(raw))
            {
                return CommandLineParseResult.Fail("The option --data-dir needs a directory path.");
            }

            if (!TryResolvePath(raw, workingDirectory, out dataDir, out string? pathError))
            {
                return CommandLineParseResult.Fail($"Invalid --data-dir: {pathError}");
            }
        }

        if (command == AskOpenOption)
        {
            return CommandLineParseResult.Run(new LaunchOptions(workingDirectory, [], newWindow: false, wait: false, dataDir) { AskOpen = true });
        }

        return CommandLineParseResult.Run(command == McpCommand
            ? new LaunchOptions(workingDirectory, [], newWindow: false, wait: false, dataDir, mcp: true)
            : new LaunchOptions(workingDirectory, [], newWindow: false, wait: false, dataDir, sessionBridge: true) { NoStart = noStart });
    }

    private static CommandLineAction? FindHelpOrVersion(IReadOnlyList<string> args)
    {
        bool version = false;
        foreach (string arg in args)
        {
            if (arg == "--")
            {
                break;
            }

            switch (arg)
            {
                case "--help":
                case "-h":
                case "-?":
                case "/?":
                    return CommandLineAction.ShowHelp;
                case "--version":
                    version = true;
                    break;
            }
        }

        return version ? CommandLineAction.ShowVersion : null;
    }

    private static (string Name, string? InlineValue) SplitOption(string arg)
    {
        int equals = arg.IndexOf('=', StringComparison.Ordinal);
        return equals < 0 ? (arg, null) : (arg[..equals], arg[(equals + 1)..]);
    }

    private static bool TryTakeValue(IReadOnlyList<string> args, ref int index, string? inlineValue, out string? value)
    {
        if (inlineValue is not null)
        {
            value = inlineValue;
            return inlineValue.Length > 0;
        }

        // A following option (anything starting with "--") is never taken as a value, so
        // "--data-dir --wait" reports a missing value instead of using "--wait" as a directory.
        if (index + 1 < args.Count && args[index + 1] is { Length: > 0 } next && !next.StartsWith("--", StringComparison.Ordinal))
        {
            index++;
            value = next;
            return true;
        }

        value = null;
        return false;
    }

    private static bool TryParseLine(string? raw, out int line)
    {
        line = 0;
        if (string.IsNullOrEmpty(raw) || !raw.All(char.IsAsciiDigit))
        {
            return false;
        }

        return int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out line) && line >= 1;
    }

    // Shared with InstanceServer, which re-validates paths received over the pipe.
    internal static bool TryResolvePath(string raw, string workingDirectory, out string? fullPath, out string? error)
    {
        fullPath = null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            error = "An empty path was given.";
            return false;
        }

        // A drive root in quotes ("C:\") arrives as C:" (the backslash escapes the closing quote). That one form can only
        // mean the root, so it is read back as C:\: Explorer's "Open with Folio" on a drive's background passes "%V" =
        // "C:\" (ADR 0737), and folio "D:\" from a terminal works the same way. Longer paths keep the explained error.
        if (OperatingSystem.IsWindows() && raw.Length == 3 && char.IsAsciiLetter(raw[0]) && raw[1] == ':' && raw[2] == '"')
        {
            raw = raw[..2] + "\\";
        }

        if (PathCharacters.HasRefused(raw))
        {
            error = !OperatingSystem.IsWindows() ? $"The path '{raw}' contains a control character, which is not allowed."
                : raw.Contains('"', StringComparison.Ordinal)
                ? $"The path '{raw}' contains a quote character. A trailing backslash before a closing quote (\"C:\\dir\\\") escapes the quote; drop the trailing backslash."
                : $"The path '{raw}' contains a character that is not allowed in Windows paths (wildcards are not supported).";
            return false;
        }

        try
        {
            fullPath = Path.GetFullPath(raw, workingDirectory);
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            error = $"The path '{raw}' is not valid: {ex.Message}";
            return false;
        }
    }
}
