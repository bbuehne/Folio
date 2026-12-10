using System.Text;

namespace Folio.Core.CommandLine;

/// <summary>
/// Builds a Windows command line (the single string <c>CreateProcess</c> takes) from separate arguments, quoted so that
/// the C runtime / <c>CommandLineToArgvW</c> rules split it back into exactly those arguments. Used to start the
/// background primary (ADR 0150), whose arguments include a user-chosen <c>--data-dir</c> path.
/// </summary>
public static class WindowsCommandLine
{
    /// <summary>Joins <paramref name="program"/> and <paramref name="arguments"/> into one quoted command line.</summary>
    /// <exception cref="ArgumentException">An argument contains a NUL character, or the program path contains a quote.</exception>
    public static string Build(string program, IEnumerable<string> arguments)
    {
        ArgumentException.ThrowIfNullOrEmpty(program);
        ArgumentNullException.ThrowIfNull(arguments);

        // argv[0] is parsed with simpler rules (no backslash escapes): quote it whole; a quote inside cannot be expressed.
        if (program.Contains('"', StringComparison.Ordinal))
        {
            throw new ArgumentException("The program path cannot contain a quote character.", nameof(program));
        }

        var builder = new StringBuilder();
        builder.Append('"').Append(program).Append('"');
        foreach (string argument in arguments)
        {
            ArgumentNullException.ThrowIfNull(argument, nameof(arguments));
            builder.Append(' ');
            AppendQuoted(builder, argument);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Joins <paramref name="arguments"/> into the argument part of a command line (no program), quoted like
    /// <see cref="Build"/>. For APIs that take the arguments separately, such as a jump list task.
    /// </summary>
    /// <exception cref="ArgumentException">An argument contains a NUL character.</exception>
    public static string BuildArguments(IEnumerable<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var builder = new StringBuilder();
        foreach (string argument in arguments)
        {
            ArgumentNullException.ThrowIfNull(argument, nameof(arguments));
            if (builder.Length > 0)
            {
                builder.Append(' ');
            }

            AppendQuoted(builder, argument);
        }

        return builder.ToString();
    }

    /// <summary>Appends one argument, quoted only when needed (empty, whitespace or a quote).</summary>
    private static void AppendQuoted(StringBuilder builder, string argument)
    {
        if (argument.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("A command-line argument cannot contain a NUL character.", nameof(argument));
        }

        if (argument.Length > 0 && argument.IndexOfAny([' ', '\t', '\n', '\v', '"']) < 0)
        {
            builder.Append(argument);
            return;
        }

        builder.Append('"');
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
                // Backslashes before a quote are escaped (doubled) and the quote itself gets one more.
                builder.Append('\\', (backslashes * 2) + 1).Append('"');
            }
            else
            {
                builder.Append('\\', backslashes).Append(c);
            }

            backslashes = 0;
        }

        // Backslashes before the closing quote are doubled so the quote still closes the argument ("C:\dir\").
        builder.Append('\\', backslashes * 2).Append('"');
    }
}
