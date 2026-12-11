using System.Globalization;
using System.Text;

namespace Folio.Core.Export;

/// <summary>
/// Finds the URLs a stylesheet loads and puts others in their place (folio-u6y.5, ADR 0630): every <c>url(...)</c> token and
/// every <c>@import</c> rule. A scanner over CSS's tokens, not a regex and not a CSS object model: comments and strings are
/// copied as they are (a <c>url(</c> inside a comment or a string is not a URL), and everything that is not a URL is copied
/// byte for byte, so declarations the export does not understand survive unchanged.
/// </summary>
/// <remarks>
/// Not handled (the URL stays as written, and the export's CSP stops it from loading anything): URLs written as bare strings
/// inside <c>image-set()</c> and <c>src()</c>.
/// </remarks>
internal static class ExportCss
{
    /// <summary>What a URL that could not be embedded becomes: an empty <c>data:</c> URL, which loads nothing and requests nothing.</summary>
    public const string EmptyUrl = "data:,";

    /// <summary>
    /// Rewrites <paramref name="css"/>. <paramref name="replace"/> gets each URL (CSS escapes resolved) and whether it is an
    /// <c>@import</c>, and returns what to write instead, or null: an <c>@import</c> is then dropped whole and a <c>url()</c>
    /// becomes <see cref="EmptyUrl"/>.
    /// </summary>
    public static async Task<string> RewriteAsync(string css, Func<string, bool, Task<string?>> replace)
    {
        ArgumentNullException.ThrowIfNull(css);
        ArgumentNullException.ThrowIfNull(replace);
        var output = new StringBuilder(css.Length);
        int i = 0;
        while (i < css.Length)
        {
            char c = css[i];
            if (c == '/' && At(css, i + 1) == '*')
            {
                int end = SkipComment(css, i);
                output.Append(css, i, end - i);
                i = end;
            }
            else if (c is '"' or '\'')
            {
                int end = SkipString(css, i, out _);
                output.Append(css, i, end - i);
                i = end;
            }
            else if (c == '\\')
            {
                int end = Math.Min(css.Length, i + 2);
                output.Append(css, i, end - i);
                i = end;
            }
            else if (c == '@' && MatchesWord(css, i + 1, "import"))
            {
                int afterKeyword = i + 1 + "import".Length;
                int at = SkipWhitespaceAndComments(css, afterKeyword);
                string? url = null;
                int urlEnd = at;
                if (At(css, at) is '"' or '\'')
                {
                    urlEnd = SkipString(css, at, out url);
                }
                else if (MatchesFunction(css, at, "url"))
                {
                    (url, urlEnd) = ReadUrlToken(css, at);
                }

                if (url is null)
                {
                    output.Append(c);
                    i++;
                    continue;
                }

                int ruleEnd = FindRuleEnd(css, urlEnd);
                string rest = css[urlEnd..ruleEnd];
                bool hasSemicolon = At(css, ruleEnd) == ';';
                string? replacement = await replace(url, true).ConfigureAwait(false);
                if (replacement is not null)
                {
                    output.Append("@import url(").Append(Quote(replacement)).Append(')').Append(rest).Append(';');
                }

                i = hasSemicolon ? ruleEnd + 1 : ruleEnd;
            }
            else if ((c is 'u' or 'U') && MatchesFunction(css, i, "url") && !IsNameChar(At(css, i - 1)))
            {
                (string? url, int end) = ReadUrlToken(css, i);
                if (url is null)
                {
                    output.Append(c);
                    i++;
                    continue;
                }

                string? replacement = await replace(url, false).ConfigureAwait(false);
                output.Append("url(").Append(Quote(replacement ?? EmptyUrl)).Append(')');
                i = end;
            }
            else
            {
                output.Append(c);
                i++;
            }
        }

        return output.ToString();
    }

    /// <summary>Makes stylesheet text safe inside an HTML <c>&lt;style&gt;</c> element: <c>&lt;/style</c> cannot end it early.</summary>
    public static string ForStyleElement(string css) =>
        css.Replace("</style", "<\\/style", StringComparison.OrdinalIgnoreCase);

    /// <summary>A CSS string literal for <paramref name="value"/>.</summary>
    internal static string Quote(string value)
    {
        var builder = new StringBuilder(value.Length + 2).Append('"');
        foreach (char c in value)
        {
            if (c is '"' or '\\')
            {
                builder.Append('\\').Append(c);
            }
            else if (c < 0x20 || c == 0x7F)
            {
                builder.Append('\\').Append(((int)c).ToString("x", CultureInfo.InvariantCulture)).Append(' ');
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.Append('"').ToString();
    }

    private static char At(string s, int i) => i >= 0 && i < s.Length ? s[i] : '\0';

    private static bool IsNameChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' || c > 0x7F;

    private static bool MatchesWord(string s, int i, string word) =>
        i + word.Length <= s.Length && string.Compare(s, i, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) == 0
        && !IsNameChar(At(s, i + word.Length));

    private static bool MatchesFunction(string s, int i, string name) =>
        i + name.Length < s.Length && string.Compare(s, i, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) == 0
        && s[i + name.Length] == '(';

    private static int SkipComment(string s, int i)
    {
        int end = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
        return end < 0 ? s.Length : end + 2;
    }

    private static int SkipWhitespaceAndComments(string s, int i)
    {
        while (i < s.Length)
        {
            if (char.IsWhiteSpace(s[i]))
            {
                i++;
            }
            else if (s[i] == '/' && At(s, i + 1) == '*')
            {
                i = SkipComment(s, i);
            }
            else
            {
                break;
            }
        }

        return i;
    }

    /// <summary>Skips the string starting at <paramref name="i"/> (its quote); <paramref name="value"/> is its value, escapes resolved.</summary>
    private static int SkipString(string s, int i, out string value)
    {
        char quote = s[i];
        var builder = new StringBuilder();
        int j = i + 1;
        while (j < s.Length)
        {
            char c = s[j];
            if (c == quote)
            {
                value = builder.ToString();
                return j + 1;
            }

            if (c == '\n')
            {
                break; // an unclosed string ends at the line (a bad string; its value is not used)
            }

            if (c == '\\')
            {
                j = ReadEscape(s, j, builder, inString: true);
                continue;
            }

            builder.Append(c);
            j++;
        }

        value = builder.ToString();
        return j;
    }

    /// <summary>Reads <c>url(...)</c> starting at <paramref name="i"/>: the URL (escapes resolved) and the index after <c>)</c>, or null.</summary>
    private static (string? Url, int End) ReadUrlToken(string s, int i)
    {
        int j = i + 4; // after "url("
        while (j < s.Length && char.IsWhiteSpace(s[j]))
        {
            j++;
        }

        if (At(s, j) is '"' or '\'')
        {
            j = SkipString(s, j, out string quoted);
            j = SkipWhitespaceAndComments(s, j);
            return At(s, j) == ')' ? (quoted, j + 1) : (null, i);
        }

        var builder = new StringBuilder();
        while (j < s.Length)
        {
            char c = s[j];
            if (c == ')')
            {
                return (builder.ToString(), j + 1);
            }

            if (char.IsWhiteSpace(c))
            {
                int k = j;
                while (k < s.Length && char.IsWhiteSpace(s[k]))
                {
                    k++;
                }

                return At(s, k) == ')' ? (builder.ToString(), k + 1) : (null, i);
            }

            if (c is '"' or '\'' or '(')
            {
                return (null, i);
            }

            if (c == '\\')
            {
                j = ReadEscape(s, j, builder, inString: false);
                continue;
            }

            builder.Append(c);
            j++;
        }

        return (null, i);
    }

    /// <summary>Resolves the CSS escape at <paramref name="i"/> (a backslash) into <paramref name="builder"/>; returns the index after it.</summary>
    private static int ReadEscape(string s, int i, StringBuilder builder, bool inString)
    {
        int j = i + 1;
        if (j >= s.Length)
        {
            return j;
        }

        if (s[j] == '\n' && inString)
        {
            return j + 1; // an escaped newline continues the string
        }

        int digits = 0;
        int code = 0;
        while (digits < 6 && j < s.Length && char.IsAsciiHexDigit(s[j]))
        {
            code = (code * 16) + Convert.ToInt32(s[j].ToString(), 16);
            digits++;
            j++;
        }

        if (digits == 0)
        {
            builder.Append(s[j]);
            return j + 1;
        }

        if (j < s.Length && char.IsWhiteSpace(s[j]))
        {
            j++;
        }

        builder.Append(code == 0 || code > 0x10FFFF || (code >= 0xD800 && code <= 0xDFFF) ? "�" : char.ConvertFromUtf32(code));
        return j;
    }

    /// <summary>The index of the <c>;</c> that ends the at-rule after <paramref name="i"/>, or of a <c>{</c>/<c>}</c> or the end.</summary>
    private static int FindRuleEnd(string s, int i)
    {
        int depth = 0;
        int j = i;
        while (j < s.Length)
        {
            char c = s[j];
            if (c == '/' && At(s, j + 1) == '*')
            {
                j = SkipComment(s, j);
                continue;
            }

            if (c is '"' or '\'')
            {
                j = SkipString(s, j, out _);
                continue;
            }

            if (c == '(')
            {
                depth++;
            }
            else if (c == ')')
            {
                depth = Math.Max(0, depth - 1);
            }
            else if (depth == 0 && c is ';' or '{' or '}')
            {
                return j;
            }

            j++;
        }

        return j;
    }
}

/// <summary>Reads and rewrites a <c>srcset</c> attribute (HTML's "parse a srcset attribute", without the descriptor checks).</summary>
internal static class ExportSrcSet
{
    /// <summary>The candidates of <paramref name="srcset"/>: each URL and its descriptors as written.</summary>
    public static IReadOnlyList<(string Url, string Descriptors)> Parse(string srcset)
    {
        ArgumentNullException.ThrowIfNull(srcset);
        var candidates = new List<(string, string)>();
        int i = 0;
        while (i < srcset.Length)
        {
            while (i < srcset.Length && (IsSpace(srcset[i]) || srcset[i] == ','))
            {
                i++;
            }

            if (i >= srcset.Length)
            {
                break;
            }

            int start = i;
            while (i < srcset.Length && !IsSpace(srcset[i]))
            {
                i++;
            }

            string url = srcset[start..i];
            string descriptors = string.Empty;
            if (url.EndsWith(','))
            {
                url = url.TrimEnd(',');
            }
            else
            {
                int descriptorStart = i;
                int depth = 0;
                while (i < srcset.Length && !(srcset[i] == ',' && depth == 0))
                {
                    depth += srcset[i] switch { '(' => 1, ')' => depth > 0 ? -1 : 0, _ => 0 };
                    i++;
                }

                descriptors = srcset[descriptorStart..i].Trim();
            }

            if (url.Length > 0)
            {
                candidates.Add((url, descriptors));
            }
        }

        return candidates;
    }

    /// <summary>Writes candidates back as a <c>srcset</c> value.</summary>
    public static string Format(IEnumerable<(string Url, string Descriptors)> candidates) =>
        string.Join(", ", candidates.Select(c => c.Descriptors.Length == 0 ? c.Url : c.Url + " " + c.Descriptors));

    private static bool IsSpace(char c) => c is ' ' or '\t' or '\n' or '\f' or '\r';
}
