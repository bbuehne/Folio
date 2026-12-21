using System.Buffers;

namespace Folio.Core.Workspace;

/// <summary>
/// One compiled wildcard pattern in gitignore syntax, matched against a '/'-separated relative path (or a single name).
/// Case-insensitive, as git is on Windows (core.ignorecase) and as NTFS names are (ADR 0500).
/// </summary>
/// <remarks>
/// <para>Supported, from the gitignore documentation (https://git-scm.com/docs/gitignore, "PATTERN FORMAT") and, where it says nothing,
/// from git's <c>wildmatch.c</c>: <c>*</c> matches anything except '/'; <c>?</c> one character except '/'; <c>[a-z]</c>,
/// <c>[!a-z]</c>, <c>[^a-z]</c> and <c>[[:alpha:]]</c> bracket expressions (never matching '/'); a backslash escapes the next
/// character; a leading <c>**/</c> matches in all directories; a trailing <c>/**</c> matches everything inside; <c>/**/</c> matches
/// zero or more directories; any other <c>**</c> is an ordinary <c>*</c>. A pattern with an unknown class name matches nothing; a
/// bracket that is never closed is an ordinary character (git: matches nothing).</para>
/// <para>Compiling and matching never throw: patterns come from files anybody can write, and one bad line must not stop a folder from
/// being listed (folio-yzu.2). The matcher goes back only to the last <c>*</c> of the current folder and the last <c>**</c>, which is
/// enough because an earlier one could only have matched less, so stars do not multiply the work.</para>
/// </remarks>
internal sealed class GlobPattern
{
    private static readonly SearchValues<char> Special = SearchValues.Create("*?[\\");

    private readonly string? _literal;
    private readonly Token[]? _tokens;

    private GlobPattern(string source, string? literal, Token[]? tokens)
    {
        Source = source;
        _literal = literal;
        _tokens = tokens;
    }

    private enum Kind
    {
        /// <summary>The character itself, ignoring case.</summary>
        Literal,

        /// <summary><c>?</c>: any character but '/'.</summary>
        Any,

        /// <summary><c>[...]</c>.</summary>
        Class,

        /// <summary><c>*</c>: any characters but '/'.</summary>
        Star,

        /// <summary><c>**/</c>: zero or more folders.</summary>
        Folders,

        /// <summary><c>/**</c> at the end: everything.</summary>
        Everything,
    }

    private readonly record struct Token(Kind Kind, char Char = '\0', CharClass? Class = null)
    {
        /// <summary>For the kinds that stand for one character.</summary>
        public bool Matches(char c) => Kind switch
        {
            Kind.Literal => c == Char || char.ToUpperInvariant(c) == char.ToUpperInvariant(Char),
            Kind.Any => c != '/',
            Kind.Class => c != '/' && Class!.Contains(c),
            _ => false,
        };
    }

    /// <summary>The pattern as given (after the caller's own cleanup of '!', trailing '/' and leading '/').</summary>
    public string Source { get; }

    /// <summary>Compiles <paramref name="pattern"/>; the whole input must match (anchored at both ends). Never throws for content.</summary>
    public static GlobPattern Compile(string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return pattern.AsSpan().IndexOfAny(Special) < 0 ? new GlobPattern(pattern, pattern, null) : new GlobPattern(pattern, null, Tokens(pattern));
    }

    /// <summary>True when the whole of <paramref name="input"/> matches.</summary>
    public bool IsMatch(string input)
    {
        if (_literal is not null)
        {
            return string.Equals(_literal, input, StringComparison.OrdinalIgnoreCase);
        }

        if (_tokens is not { } tokens)
        {
            return false; // an unusable pattern
        }

        int token = 0;
        int at = 0;
        int star = -1; // the last '*' and where what follows it was last tried
        int starAt = 0;
        int folders = -1; // the same for the last '**/'
        int foldersAt = 0;
        while (true)
        {
            if (token == tokens.Length)
            {
                if (at == input.Length)
                {
                    return true;
                }
            }
            else
            {
                switch (tokens[token].Kind)
                {
                    case Kind.Everything:
                        return true;
                    case Kind.Star:
                        star = token++;
                        starAt = at;
                        continue;
                    case Kind.Folders:
                        folders = token++;
                        foldersAt = at;
                        star = -1;
                        continue;
                    default:
                        if (at < input.Length && tokens[token].Matches(input[at]))
                        {
                            token++;
                            at++;
                            continue;
                        }

                        break;
                }
            }

            if (star >= 0 && starAt < input.Length && input[starAt] != '/')
            {
                at = ++starAt;
                token = star + 1;
                continue;
            }

            int slash = folders >= 0 ? input.IndexOf('/', foldersAt) : -1;
            if (slash < 0)
            {
                return false;
            }

            at = foldersAt = slash + 1;
            token = folders + 1;
            star = -1;
        }
    }

    /// <summary>The pattern's tokens, or null when it can never match (an unknown class name).</summary>
    private static Token[]? Tokens(string pattern)
    {
        var tokens = new List<Token>(pattern.Length);
        bool brackets = true; // false once a '[' was not closed: then no later one is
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
                if (run - i < 2 || !startsSegment || !endsSegment)
                {
                    tokens.Add(new Token(Kind.Star));
                    i = run;
                }
                else if (run == pattern.Length)
                {
                    tokens.Add(new Token(Kind.Everything)); // "a/**" (or "**" alone): everything inside
                    i = run;
                }
                else
                {
                    tokens.Add(new Token(Kind.Folders)); // "**/" at the start or "/**/" in the middle; takes its '/' along
                    i = run + 1;
                }

                continue;
            }

            if (c == '[' && brackets)
            {
                CharClass? set = CharClass.Parse(pattern, i, out int next);
                if (set is null)
                {
                    brackets = false;
                }
                else if (!set.IsUsable)
                {
                    return null;
                }
                else
                {
                    tokens.Add(new Token(Kind.Class, Class: set));
                    i = next;
                    continue;
                }
            }

            if (c == '\\' && i + 1 < pattern.Length)
            {
                c = pattern[++i];
            }
            else if (c == '?')
            {
                tokens.Add(new Token(Kind.Any));
                i++;
                continue;
            }

            tokens.Add(new Token(Kind.Literal, c));
            i++;
        }

        return [.. tokens];
    }

    /// <summary>A bracket expression, read as git reads it.</summary>
    private sealed class CharClass
    {
        private readonly List<(char Low, char High)> _ranges = [];
        private readonly List<Func<char, bool>> _named = [];
        private bool _negated;

        /// <summary>False when it names a class that does not exist: the pattern then matches nothing.</summary>
        public bool IsUsable { get; private set; } = true;

        /// <summary>Reads the expression at the '[' at <paramref name="start"/>; null when it is never closed.</summary>
        public static CharClass? Parse(string pattern, int start, out int next)
        {
            var set = new CharClass();
            next = start;
            int i = start + 1;
            if (i < pattern.Length && pattern[i] is '!' or '^')
            {
                set._negated = true;
                i++;
            }

            char? previous = null; // what a '-' after it makes a range from
            int close = -1; // the next ']' at or after the last place one was looked for
            for (bool first = true; i < pattern.Length; first = false)
            {
                char c = pattern[i];
                if (c == ']' && !first)
                {
                    next = i + 1;
                    return set;
                }

                if (c == '-' && previous is { } low && i + 1 < pattern.Length && pattern[i + 1] != ']')
                {
                    i += pattern[i + 1] == '\\' ? 2 : 1;
                    if (i >= pattern.Length)
                    {
                        return null;
                    }

                    set.Add(low, pattern[i++]); // backwards ("z-a"): holds nothing more than its first character, added before
                    previous = null;
                    continue;
                }

                if (c == '[' && i + 1 < pattern.Length && pattern[i + 1] == ':')
                {
                    int name = i + 2;
                    close = close < name ? pattern.IndexOf(']', name) : close;
                    if (close < 0)
                    {
                        return null;
                    }

                    if (close > name && pattern[close - 1] == ':')
                    {
                        set.AddNamed(pattern.AsSpan(name, close - 1 - name));
                        previous = null;
                        i = close + 1;
                        continue;
                    }
                }
                else if (c == '\\')
                {
                    if (++i >= pattern.Length)
                    {
                        return null;
                    }

                    c = pattern[i];
                }

                set.Add(c, c);
                previous = c;
                i++;
            }

            return null;
        }

        public bool Contains(char c) =>
            (Holds(c) || Holds(char.ToLowerInvariant(c)) || Holds(char.ToUpperInvariant(c))) != _negated;

        private bool Holds(char c)
        {
            foreach ((char low, char high) in _ranges)
            {
                if (c >= low && c <= high)
                {
                    return true;
                }
            }

            foreach (Func<char, bool> named in _named)
            {
                if (named(c))
                {
                    return true;
                }
            }

            return false;
        }

        private void Add(char low, char high)
        {
            if (low <= high)
            {
                _ranges.Add((low, high));
            }
        }

        private void AddNamed(ReadOnlySpan<char> name)
        {
            Func<char, bool>? test = name switch
            {
                "alnum" => char.IsAsciiLetterOrDigit,
                "alpha" => char.IsAsciiLetter,
                "blank" => c => c is ' ' or '\t',
                "cntrl" => c => c is < ' ' or '\x7f',
                "digit" => char.IsAsciiDigit,
                "graph" => c => c is > ' ' and < '\x7f',
                "lower" => char.IsAsciiLetterLower,
                "print" => c => c is >= ' ' and < '\x7f',
                "punct" => c => c is > ' ' and < '\x7f' && !char.IsAsciiLetterOrDigit(c),
                "space" => c => c is ' ' or (>= '\t' and <= '\r'),
                "upper" => char.IsAsciiLetterUpper,
                "xdigit" => char.IsAsciiHexDigit,
                _ => null,
            };
            if (test is null)
            {
                IsUsable = false;
            }
            else
            {
                _named.Add(test);
            }
        }
    }
}
