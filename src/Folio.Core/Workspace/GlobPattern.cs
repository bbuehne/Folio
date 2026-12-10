using System.Text;
using System.Text.RegularExpressions;

namespace Folio.Core.Workspace;

/// <summary>
/// One compiled wildcard pattern in gitignore syntax, matched against a '/'-separated relative path (or a single name).
/// Case-insensitive, as git is on Windows (core.ignorecase) and as NTFS names are (ADR 0500).
/// </summary>
/// <remarks>
/// Supported, from the gitignore documentation (https://git-scm.com/docs/gitignore, "PATTERN FORMAT"):
/// <c>*</c> matches anything except '/'; <c>?</c> one character except '/'; <c>[a-z]</c>, <c>[!a-z]</c> and <c>[^a-z]</c>
/// bracket expressions (never matching '/'); a backslash escapes the next character; a leading <c>**/</c> matches in all
/// directories; a trailing <c>/**</c> matches everything inside; <c>/**/</c> matches zero or more directories; any other
/// <c>**</c> is an ordinary <c>*</c>. Not supported: POSIX classes such as <c>[[:alpha:]]</c> (the bracket is read as a set of
/// the characters written).
/// </remarks>
internal sealed class GlobPattern
{
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);

    private readonly string? _literal;
    private readonly Regex? _regex;

    private GlobPattern(string source, string? literal, Regex? regex)
    {
        Source = source;
        _literal = literal;
        _regex = regex;
    }

    /// <summary>The pattern as given (after the caller's own cleanup of '!', trailing '/' and leading '/').</summary>
    public string Source { get; }

    /// <summary>Compiles <paramref name="pattern"/>; the whole input must match (anchored at both ends).</summary>
    public static GlobPattern Compile(string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        if (pattern.AsSpan().IndexOfAny("*?[\\") < 0)
        {
            return new GlobPattern(pattern, pattern, null);
        }

        string regex = "^" + ToRegex(pattern) + "$";
        return new GlobPattern(pattern, null, new Regex(regex, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, MatchTimeout));
    }

    /// <summary>True when the whole of <paramref name="input"/> matches.</summary>
    public bool IsMatch(string input) =>
        _literal is not null ? string.Equals(_literal, input, StringComparison.OrdinalIgnoreCase) : _regex!.IsMatch(input);

    /// <summary>Translates gitignore wildcard syntax to a .NET regular expression body (no anchors).</summary>
    internal static string ToRegex(string pattern)
    {
        var sb = new StringBuilder(pattern.Length * 2);
        int i = 0;
        while (i < pattern.Length)
        {
            char c = pattern[i];
            if (c == '*')
            {
                int run = i;
                while (run < pattern.Length && pattern[run] == '*')
                {
                    run++;
                }

                bool startsSegment = i == 0 || pattern[i - 1] == '/';
                bool endsSegment = run == pattern.Length || pattern[run] == '/';
                if (run - i == 2 && startsSegment && endsSegment)
                {
                    if (run == pattern.Length)
                    {
                        // "a/**" (or "**" alone): everything inside.
                        sb.Append(".*");
                        i = run;
                    }
                    else
                    {
                        // "**/" at the start or "/**/" in the middle: zero or more directories.
                        sb.Append("(?:.*/)?");
                        i = run + 1;
                    }
                }
                else
                {
                    sb.Append("[^/]*");
                    i = run;
                }

                continue;
            }

            if (c == '?')
            {
                sb.Append("[^/]");
                i++;
                continue;
            }

            if (c == '[' && TryBracket(pattern, i, sb, out int next))
            {
                i = next;
                continue;
            }

            if (c == '\\' && i + 1 < pattern.Length)
            {
                sb.Append(Regex.Escape(pattern[i + 1].ToString()));
                i += 2;
                continue;
            }

            sb.Append(Regex.Escape(c.ToString()));
            i++;
        }

        return sb.ToString();
    }

    /// <summary>Translates a bracket expression starting at <paramref name="start"/>; false when it is not closed (then '[' is literal).</summary>
    private static bool TryBracket(string pattern, int start, StringBuilder sb, out int next)
    {
        int j = start + 1;
        bool negate = false;
        if (j < pattern.Length && pattern[j] is '!' or '^')
        {
            negate = true;
            j++;
        }

        var body = new StringBuilder();
        bool first = true;
        while (j < pattern.Length)
        {
            char c = pattern[j];
            if (c == ']' && !first)
            {
                break;
            }

            if (c == '\\' && j + 1 < pattern.Length)
            {
                AppendClassLiteral(body, pattern[j + 1]);
                j += 2;
            }
            else
            {
                if (c == '-')
                {
                    body.Append('-');
                }
                else
                {
                    AppendClassLiteral(body, c);
                }

                j++;
            }

            first = false;
        }

        if (j >= pattern.Length)
        {
            next = start;
            return false;
        }

        // A bracket expression never matches '/' (gitignore: wildmatch with WM_PATHNAME).
        sb.Append(negate ? "[^/" : "(?!/)[").Append(body).Append(']');
        next = j + 1;
        return true;
    }

    private static void AppendClassLiteral(StringBuilder body, char c)
    {
        if (c is '\\' or '[' or ']' or '^' or '-')
        {
            body.Append('\\');
        }

        body.Append(c);
    }
}
