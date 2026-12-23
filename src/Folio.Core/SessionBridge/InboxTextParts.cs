using System.Globalization;
using System.Text;
using Folio.Core.Preview;

namespace Folio.Core.SessionBridge;

/// <summary>What an <see cref="InboxTextPart"/> is.</summary>
public enum InboxTextPartKind
{
    /// <summary>A web address (<c>http</c> or <c>https</c>) the person may click.</summary>
    Address,

    /// <summary>Text between backticks, or in a fenced block, that is meant to be pasted somewhere.</summary>
    Snippet,
}

/// <summary>One address or snippet found in an Inbox item's text.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Text">An address: <see cref="ExternalLink.Address"/>, the address that is shown, copied and opened. A snippet: the
/// text exactly as written between its backticks.</param>
/// <param name="Target">The address to open (built from <paramref name="Text"/>); null for a snippet.</param>
public sealed record InboxTextPart(InboxTextPartKind Kind, string Text, Uri? Target);

/// <summary>The addresses and snippets found in the texts of one item (ADR 0844 decision 2, amended).</summary>
/// <param name="Parts">At most <see cref="InboxTextParts.MaxParts"/>, in the order they are written (the texts in the order given),
/// each once.</param>
/// <param name="HasMore">True when more than <see cref="InboxTextParts.MaxParts"/> distinct ones exist; the rest are not listed.</param>
public sealed record InboxTextPartsResult(IReadOnlyList<InboxTextPart> Parts, bool HasMore);

/// <summary>
/// Finds the web addresses a person may click and the snippets a person may copy in text a session wrote (ADR 0844 decision 2,
/// amended). The text is untrusted: a text is never changed and never run. An address is listed only when what is written is,
/// apart from the case of the scheme and host, a default port and a trailing slash, exactly the address that will be opened
/// (<see cref="ExternalLink.Address"/>), so nothing can be shown as one site and open another. Linear in the text: no pattern
/// engine, each candidate address looks at most <see cref="MaxAddressLength"/> + 1 characters ahead, and the search ends at
/// <see cref="MaxParts"/> + 1 distinct parts.
/// </summary>
/// <remarks>
/// <para><b>An address</b> starts with <c>http://</c> or <c>https://</c> (any case) and runs over printable ASCII. It ends at a
/// quote, backtick, angle bracket, backslash, caret, brace or bar. Sentence punctuation (<c>. , ; : ! ? * _</c>) and a closing
/// bracket that was not opened inside the address are not part of it. It is not offered when: the host carries user information
/// (a name before <c>@</c>); the text goes on with an ellipsis (<c>…</c> or <c>...</c>), with a character that is not ASCII, not
/// white space and not a closing quote or bracket, which would mean the address was cut where it was written; it is longer than
/// <see cref="MaxAddressLength"/>; or <see cref="ExternalLink.From"/> refuses it.</para>
/// <para><b>A snippet</b> is the text between a pair of single (or double) backticks on a line or across lines, or between the
/// fences of a fenced block (three or more backticks; the rest of the opening line, the language, is left out, and so is the one
/// line break before the closing fence). It is kept exactly as written, with nothing trimmed or changed. A blank one is dropped,
/// and one that is only an address is listed as that address. One that holds a character that cannot be seen (a zero-width or
/// direction character, for example) is not offered: what is shown must be what is copied.</para>
/// </remarks>
public static class InboxTextParts
{
    /// <summary>The most parts one item lists.</summary>
    public const int MaxParts = 20;

    /// <summary>The longest address that is offered; a longer one is never a link.</summary>
    public const int MaxAddressLength = 2048;

    // Closing punctuation of other scripts and typography that may follow an address (a smart quote, a full stop of CJK text).
    private const string AcceptedFollowers = "\u201D\u2019\u00BB\u203A\u300D\u300F\uFF09\u3011\u3009\u300B\u3002\uFF0C\u3001\uFF1B\uFF1A\uFF01\uFF1F";

    /// <summary>The addresses and snippets in <paramref name="texts"/> (null entries are skipped), in order, each once.</summary>
    public static InboxTextPartsResult Find(IEnumerable<string?> texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        var found = new List<InboxTextPart>();
        var seen = new HashSet<(InboxTextPartKind, string)>();
        bool hasMore = false;
        foreach (string? text in texts)
        {
            if (string.IsNullOrEmpty(text))
            {
                continue;
            }

            foreach (InboxTextPart part in InOrder(text))
            {
                if (!seen.Add((part.Kind, part.Text)))
                {
                    continue;
                }

                if (found.Count == MaxParts)
                {
                    hasMore = true;
                    break;
                }

                found.Add(part);
            }

            if (hasMore)
            {
                break;
            }
        }

        return new InboxTextPartsResult(found, hasMore);
    }

    /// <summary>The address <paramref name="text"/> is, when it is nothing but one address (white space around it aside); else null.</summary>
    public static InboxTextPart? WholeAddress(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string trimmed = text.Trim();
        var first = Addresses(trimmed).FirstOrDefault();
        return first.Part is not null && first.Start == 0 && first.Length == trimmed.Length ? first.Part : null;
    }

    // Addresses and snippets of one text, by where they start.
    private static IEnumerable<InboxTextPart> InOrder(string text)
    {
        var all = new List<(int Start, InboxTextPart Part)>();
        foreach ((int start, _, InboxTextPart part) in Addresses(text))
        {
            all.Add((start, part));
        }

        foreach ((int start, string content) in Snippets(text))
        {
            if (string.IsNullOrWhiteSpace(content))
            {
                continue;
            }

            if (WholeAddress(content) is { } address)
            {
                all.Add((start, address));
            }
            else if (!HoldsUnseenCharacter(content))
            {
                all.Add((start, new InboxTextPart(InboxTextPartKind.Snippet, content, null)));
            }
        }

        // Stable: parts that start at the same place keep their order. Only the first MaxParts + 1 distinct ones are looked at later.
        return all.OrderBy(a => a.Start).Select(a => a.Part);
    }

    // The snippet as shown would not be the snippet as copied.
    private static bool HoldsUnseenCharacter(string content)
    {
        foreach (Rune rune in content.EnumerateRunes())
        {
            if (IsUnseen(rune))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// A format character (zero-width space or joiner, direction mark or override, soft hyphen, tag) or a control character other than a
    /// tab or line break. Also the rule for what an agent writes in a review comment (ADR 0869).
    /// </summary>
    internal static bool IsUnseen(Rune rune) =>
        Rune.GetUnicodeCategory(rune) is UnicodeCategory.Format
        || (Rune.IsControl(rune) && rune.Value is not ('\t' or '\n' or '\r'));

    // ---- Addresses -----------------------------------------------------------------------------------------------------

    private static IEnumerable<(int Start, int Length, InboxTextPart Part)> Addresses(string text)
    {
        int i = 0;
        while (i < text.Length)
        {
            int at = NextScheme(text, i);
            if (at < 0)
            {
                yield break;
            }

            int schemeLength = text[at + 4] is 's' or 'S' ? 8 : 7; // "https://" or "http://"
            int rawEnd = RawEnd(text, at);
            int next = Math.Max(at + schemeLength, rawEnd);
            if (TryAddress(text, at, rawEnd) is { } found)
            {
                yield return (at, found.Length, found.Part);
                i = at + found.Length;
            }
            else
            {
                // Not a link; an address written inside it may still be one.
                i = rawEnd - at > MaxAddressLength ? next : at + 4;
            }
        }
    }

    // The next "http://" or "https://" at or after from, any case; -1 when none.
    private static int NextScheme(string text, int from)
    {
        while (from < text.Length)
        {
            int h = text.IndexOf("http", from, StringComparison.OrdinalIgnoreCase);
            if (h < 0)
            {
                return -1;
            }

            int rest = text.Length - h;
            if (rest >= 8 && text[h + 4] is 's' or 'S' && IsColonSlashSlash(text, h + 5))
            {
                return h;
            }

            if (rest >= 7 && IsColonSlashSlash(text, h + 4))
            {
                return h;
            }

            from = h + 4;
        }

        return -1;
    }

    private static bool IsColonSlashSlash(string text, int at) => text[at] == ':' && text[at + 1] == '/' && text[at + 2] == '/';

    // Where the run of printable ASCII from at stops: at a character that ends an address (a bracket that was not opened inside it
    // does), or after MaxAddressLength + 1 characters.
    private static int RawEnd(string text, int at)
    {
        int limit = Math.Min(text.Length, at + MaxAddressLength + 1);
        int end = at;
        int parens = 0;
        int squares = 0;
        while (end < limit && text[end] is > ' ' and <= '~' && !IsCut(text[end]))
        {
            char c = text[end];
            if (c == '(')
            {
                parens++;
            }
            else if (c == '[')
            {
                squares++;
            }
            else if ((c == ')' && --parens < 0) || (c == ']' && --squares < 0))
            {
                break;
            }

            end++;
        }

        return end;
    }

    private static bool IsCut(char c) => c is '"' or '\'' or '`' or '<' or '>' or '\\' or '^' or '{' or '|' or '}';

    private static (int Length, InboxTextPart Part)? TryAddress(string text, int at, int rawEnd)
    {
        if (rawEnd - at > MaxAddressLength || !EndsCleanly(text, rawEnd))
        {
            return null;
        }

        // Closing punctuation of the sentence or of markup around the address is not part of it.
        int end = rawEnd;
        while (end > at && text[end - 1] is '.' or ',' or ';' or ':' or '!' or '?' or '*' or '_')
        {
            end--;
        }

        if (end < text.Length && EllipsisFollows(text, end))
        {
            return null;
        }

        string written = text[at..end];
        int authorityStart = written.IndexOf("://", StringComparison.Ordinal) + 3;
        int authorityEnd = authorityStart;
        while (authorityEnd < written.Length && written[authorityEnd] is not ('/' or '?' or '#'))
        {
            authorityEnd++;
        }

        if (authorityEnd == authorityStart || written.AsSpan(authorityStart, authorityEnd - authorityStart).Contains('@'))
        {
            return null;
        }

        if (!Uri.TryCreate(written, UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("http" or "https")
            || ExternalLink.From(uri) is not { } link || !SameAddress(written, authorityStart, authorityEnd, link))
        {
            return null;
        }

        return (end - at, new InboxTextPart(InboxTextPartKind.Address, link.Address, link.Target));
    }

    // True when the address may end here: the text stops, or goes on with an ASCII character (white space, a character that cuts an
    // address or a bracket not opened inside it), other white space, or closing punctuation of other scripts. Anything else (a letter
    // of another script, an invisible or direction-changing character) means the address was cut where it was written, and what is cut off is not shown.
    private static bool EndsCleanly(string text, int rawEnd)
    {
        if (rawEnd >= text.Length)
        {
            return true;
        }

        char next = text[rawEnd];
        return next <= '~' || char.IsWhiteSpace(next) || AcceptedFollowers.Contains(next, StringComparison.Ordinal) || next == '\u2026';
    }

    private static bool EllipsisFollows(string text, int end) =>
        text[end] == '\u2026' || string.CompareOrdinal(text, end, "...", 0, 3) == 0;

    // What was written is the address that opens, but for the case of scheme and host, a default port and a trailing slash.
    private static bool SameAddress(string written, int authorityStart, int authorityEnd, ExternalLink link)
    {
        string address = link.Address;
        int addressAuthorityStart = address.IndexOf("://", StringComparison.Ordinal) + 3;
        int addressAuthorityEnd = addressAuthorityStart;
        while (addressAuthorityEnd < address.Length && address[addressAuthorityEnd] is not ('/' or '?' or '#'))
        {
            addressAuthorityEnd++;
        }

        string scheme = address[..(addressAuthorityStart - 3)];
        if (!string.Equals(written[..(authorityStart - 3)], scheme, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string authority = written[authorityStart..authorityEnd];
        string defaultPort = scheme == "https" ? ":443" : ":80";
        if (authority.EndsWith(defaultPort, StringComparison.Ordinal))
        {
            authority = authority[..^defaultPort.Length];
        }

        if (!string.Equals(authority, address[addressAuthorityStart..addressAuthorityEnd], StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string writtenRest = written[authorityEnd..];
        string addressRest = address[addressAuthorityEnd..];
        if (writtenRest.Length == 0 || writtenRest[0] is '?' or '#')
        {
            writtenRest = "/" + writtenRest; // the address always has a path
        }

        if (string.Equals(writtenRest, addressRest, StringComparison.Ordinal))
        {
            return true;
        }

        // A trailing slash of the path, with nothing after it.
        return !writtenRest.Contains('?', StringComparison.Ordinal) && !writtenRest.Contains('#', StringComparison.Ordinal)
            && (string.Equals(writtenRest + "/", addressRest, StringComparison.Ordinal) || string.Equals(writtenRest, addressRest + "/", StringComparison.Ordinal));
    }

    // ---- Snippets ------------------------------------------------------------------------------------------------------

    private readonly record struct Run(int Start, int Length);

    private static IEnumerable<(int Start, string Content)> Snippets(string text)
    {
        List<Run> runs = BacktickRuns(text);
        if (runs.Count == 0)
        {
            yield break;
        }

        // The last run of each length below 3: an opener after it cannot be closed.
        var lastOfLength = new Dictionary<int, int>();
        for (int r = 0; r < runs.Count; r++)
        {
            lastOfLength[Math.Min(runs[r].Length, 3)] = r;
        }

        int failedFence = int.MaxValue;
        int index = 0;
        while (index < runs.Count)
        {
            Run open = runs[index];
            if (open.Length >= 3)
            {
                int close = open.Length >= failedFence ? -1 : CloseOfFence(runs, index);
                if (close < 0)
                {
                    failedFence = Math.Min(failedFence, open.Length);
                    index++;
                    continue;
                }

                yield return (open.Start, FenceContent(text, open, runs[close]));
                index = close + 1;
            }
            else
            {
                int close = index < lastOfLength[open.Length] ? CloseOfSpan(runs, index) : -1;
                if (close < 0)
                {
                    index++;
                    continue;
                }

                int from = open.Start + open.Length;
                yield return (open.Start, text[from..runs[close].Start]);
                index = close + 1;
            }
        }
    }

    private static List<Run> BacktickRuns(string text)
    {
        var runs = new List<Run>();
        int i = text.IndexOf('`', StringComparison.Ordinal);
        while (i >= 0)
        {
            int end = i;
            while (end < text.Length && text[end] == '`')
            {
                end++;
            }

            runs.Add(new Run(i, end - i));
            i = end < text.Length ? text.IndexOf('`', end) : -1;
        }

        return runs;
    }

    private static int CloseOfSpan(List<Run> runs, int open)
    {
        for (int r = open + 1; r < runs.Count; r++)
        {
            if (runs[r].Length == runs[open].Length)
            {
                return r;
            }
        }

        return -1;
    }

    private static int CloseOfFence(List<Run> runs, int open)
    {
        for (int r = open + 1; r < runs.Count; r++)
        {
            if (runs[r].Length >= runs[open].Length)
            {
                return r;
            }
        }

        return -1;
    }

    // The text between the fences: the opening line's remainder (the language) and the one line break before the closing fence
    // are not part of it. An inline fence (everything on one line) is its text.
    private static string FenceContent(string text, Run open, Run close)
    {
        int from = open.Start + open.Length;
        int to = close.Start;
        int lineEnd = text.AsSpan(from, to - from).IndexOfAny('\r', '\n');
        if (lineEnd >= 0)
        {
            from += lineEnd;
            from += text[from] == '\r' && from + 1 < to && text[from + 1] == '\n' ? 2 : 1;
        }

        if (to > from && text[to - 1] == '\n')
        {
            to -= to - 1 > from && text[to - 2] == '\r' ? 2 : 1;
        }
        else if (to > from && text[to - 1] == '\r')
        {
            to--;
        }

        return text[from..to];
    }
}
