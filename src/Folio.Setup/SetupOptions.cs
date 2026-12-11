namespace Folio.Setup;

/// <summary>What the user (or a script) asked Folio-Setup.exe to do.</summary>
internal sealed record SetupOptions
{
    /// <summary>Skip the confirm screen and run Velopack's Setup (its own progress window still shows).</summary>
    public bool Yes { get; init; }

    /// <summary>Skip the confirm screen and run Velopack's Setup with <c>--silent</c>: no windows, Folio is not started.</summary>
    public bool Silent { get; init; }

    /// <summary>Show nothing and install nothing: print the confirm text and the Setup command, check the payload, clean up.</summary>
    public bool DryRun { get; init; }

    /// <summary>Print the usage text.</summary>
    public bool Help { get; init; }

    /// <summary>Passed to Velopack's Setup as <c>--installto</c>; null for the default <c>%LOCALAPPDATA%\FolioApp</c>.</summary>
    public string? InstallTo { get; init; }

    /// <summary>Passed to Velopack's Setup as <c>--log</c>.</summary>
    public string? LogFile { get; init; }

    /// <summary>True when no confirm screen is shown.</summary>
    public bool Unattended => Yes || Silent;
}

/// <summary>The result of reading the command line: options, or a message saying what is wrong.</summary>
internal readonly record struct ParseResult(SetupOptions? Options, string? Error);

/// <summary>Reads Folio-Setup.exe's arguments. Accepts the GNU style and the Windows installer style (<c>/S</c>, <c>/?</c>).</summary>
internal static class SetupArguments
{
    public const string Usage =
        """
        Folio-Setup.exe installs Folio for the current user (no administrator rights).

        Usage: Folio-Setup.exe [options]

          (no options)          Show what will be installed and ask Install or Cancel.
          -y, --yes             Install without asking. Setup's progress window still shows.
          -s, --silent, /S      Install without asking and without any window. Folio is not started.
          -t, --installto DIR   Install into DIR instead of %LOCALAPPDATA%\FolioApp.
          -l, --log FILE        Ask Velopack's Setup to write its log to FILE.
              --dry-run         Install nothing: print the confirm text and the Setup command,
                                check the embedded installer, then clean up.
          -h, --help, /?        Show this text.

        Exit codes: Setup's own exit code (0 = installed); 1602 = cancelled;
        1603 = the installer could not be prepared or started; 87 = invalid arguments.
        """;

    public static ParseResult Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var options = new SetupOptions();
        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            switch (arg.ToLowerInvariant())
            {
                case "-y":
                case "--yes":
                case "/yes":
                    options = options with { Yes = true };
                    break;
                case "-s":
                case "--silent":
                case "/s":
                case "/silent":
                    options = options with { Silent = true };
                    break;
                case "--dry-run":
                    options = options with { DryRun = true };
                    break;
                case "-h":
                case "--help":
                case "/?":
                case "/h":
                case "/help":
                    options = options with { Help = true };
                    break;
                case "-t":
                case "--installto":
                    if (!TryValue(args, ref i, out string? dir, out string? error))
                    {
                        return new ParseResult(null, error);
                    }

                    options = options with { InstallTo = dir };
                    break;
                case "-l":
                case "--log":
                    if (!TryValue(args, ref i, out string? file, out error))
                    {
                        return new ParseResult(null, error);
                    }

                    options = options with { LogFile = file };
                    break;
                default:
                    return new ParseResult(null, $"Unknown argument '{arg}'.");
            }
        }

        return new ParseResult(options, null);
    }

    private static bool TryValue(IReadOnlyList<string> args, ref int i, out string? value, out string? error)
    {
        string name = args[i];
        if (i + 1 >= args.Count || string.IsNullOrWhiteSpace(args[i + 1]) || args[i + 1].StartsWith('-'))
        {
            value = null;
            error = $"'{name}' needs a value.";
            return false;
        }

        value = args[++i];
        error = null;
        return true;
    }
}
