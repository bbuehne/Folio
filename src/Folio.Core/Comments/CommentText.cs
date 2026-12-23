using System.Globalization;
using System.Text;
using Folio.Core.SessionBridge;

namespace Folio.Core.Comments;

/// <summary>
/// The rules for the text of comments and replies (ADR 0869). A person's own text may hold anything visible or that a language or an
/// emoji needs. An agent's text is untrusted: a character that cannot be seen is refused, except a joiner where it does its job.
/// </summary>
public static class CommentText
{
    /// <summary><paramref name="text"/> with every line end as <c>\n</c>.</summary>
    public static string NormalizeLineEnds(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Contains('\r', StringComparison.Ordinal)
            ? text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n')
            : text;
    }

    /// <summary>Why the person's text (line ends as <c>\n</c>) cannot be stored, or null when it can.</summary>
    public static string? ProblemWithPersonText(string? text) => Length(text) ?? Characters(text!, agent: false, multiLine: true, "The text");

    /// <summary>Why an agent's text (line ends as <c>\n</c>) cannot be stored, or null when it can.</summary>
    public static string? ProblemWithAgentText(string? text) => Length(text) ?? Characters(text!, agent: true, multiLine: true, "The text");

    /// <summary>Why an agent's name cannot be stored, or null when it can.</summary>
    public static string? ProblemWithAgentName(string? name) =>
        string.IsNullOrWhiteSpace(name) ? "The name is empty."
        : name.Length > CommentLimits.MaxAgentNameLength ? $"The name is longer than {CommentLimits.MaxAgentNameLength} characters."
        : Characters(name, agent: true, multiLine: false, "The name");

    /// <summary>True when <paramref name="text"/> holds half a surrogate pair, which no file can store.</summary>
    internal static bool HasBrokenSurrogate(ReadOnlySpan<char> text) => FirstBrokenSurrogate(text) >= 0;

    /// <summary>Index of the first lone surrogate, or -1.</summary>
    internal static int FirstBrokenSurrogate(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (!char.IsSurrogate(text[i]))
            {
                continue;
            }

            if (i + 1 < text.Length && char.IsSurrogatePair(text[i], text[i + 1]))
            {
                i++;
                continue;
            }

            return i;
        }

        return -1;
    }

    private static string? Length(string? text) =>
        string.IsNullOrWhiteSpace(text) ? "The text is empty."
        : text.Length > CommentLimits.MaxTextLength ? $"The text is longer than {CommentLimits.MaxTextLength} characters."
        : null;

    private static string? Characters(string text, bool agent, bool multiLine, string what)
    {
        if (HasBrokenSurrogate(text))
        {
            return what + " holds a broken surrogate pair.";
        }

        Rune[] runes = [.. text.EnumerateRunes()];
        for (int i = 0; i < runes.Length; i++)
        {
            Rune rune = runes[i];
            if (Rune.IsControl(rune) && !(multiLine && rune.Value is '\n' or '\t'))
            {
                return $"{what} holds a control character (U+{rune.Value:X4}).";
            }

            if (agent && IsUnseen(rune) && !JoinsVisible(runes, i))
            {
                return $"{what} holds a character that cannot be seen (U+{rune.Value:X4}); send it without that character.";
            }
        }

        return null;
    }

    // Format characters (direction marks and overrides, zero-width characters, tags, soft hyphens), and those that Unicode puts in
    // other categories but that show nothing.
    private static bool IsUnseen(Rune rune) =>
        InboxTextParts.IsUnseen(rune)
        || IsVariationSelector(rune)
        || Rune.GetUnicodeCategory(rune) is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
        || rune.Value is 0x034F or 0x115F or 0x1160 or 0x17B4 or 0x17B5 or 0x2800 or 0x3164 or 0xFFA0
        || rune.Value is >= 0xFFF0 and <= 0xFFF8
        || rune.Value is >= 0xE0000 and <= 0xE0FFF;

    private static bool IsVariationSelector(Rune rune) => rune.Value is (>= 0xFE00 and <= 0xFE0F) or (>= 0x180B and <= 0x180F);

    // A zero-width joiner or non-joiner between two visible non-ASCII characters (emoji sequences; Persian and the scripts of India
    // need them), and one variation selector after a visible character ("❤️", "1️⃣"). A run of them could hide data, so never two in a row.
    private static bool JoinsVisible(Rune[] runes, int at)
    {
        if (at == 0)
        {
            return false;
        }

        Rune before = runes[at - 1];
        if (IsVariationSelector(runes[at]))
        {
            return !IsUnseen(before) && !Rune.IsWhiteSpace(before) && !Rune.IsControl(before);
        }

        if (runes[at].Value is not (0x200C or 0x200D) || at + 1 >= runes.Length)
        {
            return false;
        }

        if (IsVariationSelector(before) && at >= 2)
        {
            before = runes[at - 2]; // "❤️‍🔥": the selector belongs to the heart
        }

        return IsJoinable(before) && IsJoinable(runes[at + 1]);
    }

    private static bool IsJoinable(Rune rune) => !rune.IsAscii && !IsUnseen(rune) && !Rune.IsWhiteSpace(rune) && !Rune.IsControl(rune);
}
