using System.Text;
using Folio.Core.Documents;

namespace Folio.ViewModels.Editor;

/// <summary>
/// The "LF view" of a document: its lines joined with <c>\n</c>. It is what the Monaco model shows (ADR 0120: same
/// line structure, terminators not represented) and what the <c>doc.flush</c> hash covers. Used to compute the edit
/// that brings one side to the other's text without touching the lines both agree on.
/// </summary>
public static class LfText
{
    /// <summary>The lines of <paramref name="document"/> joined with <c>\n</c>.</summary>
    public static string Of(TextDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var builder = new StringBuilder(document.Text.Length);
        for (int line = 1; line <= document.LineCount; line++)
        {
            if (line > 1)
            {
                builder.Append('\n');
            }

            builder.Append(document.GetLineContent(line));
        }

        return builder.ToString();
    }

    /// <summary>Page text (the model's single EOL, <c>doc.getText</c>) to the LF view: CRLF and lone CR become LF.</summary>
    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Contains('\r', StringComparison.Ordinal) ? text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n') : text;
    }

    /// <summary>
    /// One edit (Monaco coordinates, against <paramref name="oldLf"/>) that turns <paramref name="oldLf"/> into
    /// <paramref name="newLf"/>: the differing middle between the longest common prefix and suffix, never splitting a
    /// surrogate pair. Line breaks in the edit's text are <c>\n</c>; Core gives them its dominant EOL, and every line
    /// outside the edit keeps its own terminator. Null when the texts are equal.
    /// </summary>
    public static TextEdit? Diff(string oldLf, string newLf)
    {
        ArgumentNullException.ThrowIfNull(oldLf);
        ArgumentNullException.ThrowIfNull(newLf);
        if (string.Equals(oldLf, newLf, StringComparison.Ordinal))
        {
            return null;
        }

        int max = Math.Min(oldLf.Length, newLf.Length);
        int prefix = oldLf.AsSpan(0, max).CommonPrefixLength(newLf.AsSpan(0, max));
        if (prefix > 0 && char.IsHighSurrogate(oldLf[prefix - 1]))
        {
            prefix--;
        }

        int suffixMax = max - prefix;
        int suffix = 0;
        while (suffix < suffixMax && oldLf[oldLf.Length - 1 - suffix] == newLf[newLf.Length - 1 - suffix])
        {
            suffix++;
        }

        if (suffix > 0 && char.IsLowSurrogate(oldLf[oldLf.Length - suffix]))
        {
            suffix--;
        }

        (int startLine, int startColumn) = PositionOf(oldLf, prefix);
        (int endLine, int endColumn) = PositionOf(oldLf, oldLf.Length - suffix);
        string text = newLf.Substring(prefix, newLf.Length - suffix - prefix);
        return new TextEdit(startLine, startColumn, endLine, endColumn, text);
    }

    /// <summary>1-based line and UTF-16 column of <paramref name="offset"/> in an LF text.</summary>
    internal static (int Line, int Column) PositionOf(string lf, int offset)
    {
        ReadOnlySpan<char> before = lf.AsSpan(0, offset);
        int line = 1 + before.Count('\n');
        int lastBreak = before.LastIndexOf('\n');
        return (line, offset - lastBreak);
    }
}
