using System.Text;

namespace Folio.Setup;

/// <summary>Exit codes of Folio-Setup.exe. Setup's own exit code is passed through unchanged; these are the bootstrapper's own.</summary>
internal static class ExitCodes
{
    public const int Success = 0;

    /// <summary>ERROR_INVALID_PARAMETER: the command line could not be read.</summary>
    public const int InvalidArguments = 87;

    /// <summary>ERROR_INSTALL_USER_EXIT (the Windows Installer convention): the user chose Cancel.</summary>
    public const int Cancelled = 1602;

    /// <summary>ERROR_INSTALL_FAILURE: the embedded installer is missing or damaged, or could not be written or started.</summary>
    public const int Failed = 1603;
}

/// <summary>The command line Folio-Setup.exe gives Velopack's Setup.</summary>
internal static class SetupCommandLine
{
    /// <summary>Arguments for Velopack's Setup (1.2.161: <c>--silent</c>, <c>--installto DIR</c>, <c>--log FILE</c>).</summary>
    public static IReadOnlyList<string> ArgumentsFor(SetupOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var args = new List<string>();
        if (options.Silent)
        {
            args.Add("--silent");
        }

        if (options.InstallTo is not null)
        {
            args.Add("--installto");
            args.Add(Path.GetFullPath(options.InstallTo));
        }

        if (options.LogFile is not null)
        {
            args.Add("--log");
            args.Add(Path.GetFullPath(options.LogFile));
        }

        return args;
    }

    /// <summary>The full command line: the program, always quoted, then each argument quoted only when needed.</summary>
    public static string For(string program, IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(arguments);
        if (program.Contains('"', StringComparison.Ordinal))
        {
            throw new ArgumentException("A program path cannot contain a quote.", nameof(program));
        }

        var line = new StringBuilder().Append('"').Append(program).Append('"');
        foreach (string argument in arguments)
        {
            line.Append(' ');
            AppendQuoted(line, argument);
        }

        return line.ToString();
    }

    /// <summary>
    /// Quotes one argument so CommandLineToArgvW and the Microsoft C runtime (and Rust's std::env::args) read it back unchanged:
    /// backslashes are literal except before a quote, where they are doubled, and a quote is written as \".
    /// </summary>
    public static void AppendQuoted(StringBuilder line, string argument)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(argument);
        if (argument.Length > 0 && argument.AsSpan().IndexOfAny(" \t\n\v\"") < 0)
        {
            line.Append(argument);
            return;
        }

        line.Append('"');
        int backslashes = 0;
        foreach (char c in argument)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }

            if (c == '"')
            {
                line.Append('\\', (backslashes * 2) + 1).Append('"');
            }
            else
            {
                line.Append('\\', backslashes).Append(c);
            }

            backslashes = 0;
        }

        line.Append('\\', backslashes * 2).Append('"');
    }
}
