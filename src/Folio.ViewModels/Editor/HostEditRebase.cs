using Folio.Core.Documents;

namespace Folio.ViewModels.Editor;

/// <summary>
/// Moves a user edit made on the page's text past one host edit that Core already holds and the page has not applied yet
/// (ADR 0510). All positions are Monaco's: 1-based lines and UTF-16 columns of the LF view (ADR 0120).
/// </summary>
public static class HostEditRebase
{
    /// <summary>
    /// Maps every range of <paramref name="userEdits"/> (one <c>doc.changed</c> batch; ranges refer to the text before the
    /// event and do not overlap) through <paramref name="hostEdit"/> (one edit against that same text). True, with the shifted
    /// batch (ranges against the text after the host edit; the edits before the host edit first, then the moved ones), when no user range overlaps the host edit's
    /// range. A user range that ends at or before the host range's start stays where it is; one that starts at or after its end
    /// moves with the text after it. An insertion exactly at an insertion point counts as before it. False when a user range and
    /// the host range overlap: the two changes touch the same text and cannot both be kept as they are.
    /// </summary>
    public static bool TryShiftPast(IReadOnlyList<TextEdit> userEdits, TextEdit hostEdit, out TextEdit[] shifted)
    {
        ArgumentNullException.ThrowIfNull(userEdits);
        ArgumentNullException.ThrowIfNull(hostEdit);
        // Edits before the host edit first, then the moved ones: when the host edit deletes text, an edit just before it and
        // one just after it can land on the same position, and a batch keeps same-position insertions in the order given
        // (TextDocument.ApplyEdits), so this keeps their document order.
        var before = new List<TextEdit>(userEdits.Count);
        var after = new List<TextEdit>(userEdits.Count);
        (int Line, int Column) hostStart = (hostEdit.StartLine, hostEdit.StartColumn);
        (int Line, int Column) hostEnd = (hostEdit.EndLine, hostEdit.EndColumn);
        foreach (TextEdit edit in userEdits)
        {
            (int Line, int Column) start = (edit.StartLine, edit.StartColumn);
            (int Line, int Column) end = (edit.EndLine, edit.EndColumn);
            if (Compare(end, hostStart) <= 0)
            {
                before.Add(edit);
            }
            else if (Compare(start, hostEnd) >= 0)
            {
                (int sl, int sc) = MapAfter(start, hostEdit);
                (int el, int ec) = MapAfter(end, hostEdit);
                after.Add(edit with { StartLine = sl, StartColumn = sc, EndLine = el, EndColumn = ec });
            }
            else
            {
                shifted = [];
                return false;
            }
        }

        shifted = [.. before, .. after];
        return true;
    }

    private static int Compare((int Line, int Column) a, (int Line, int Column) b) =>
        a.Line != b.Line ? a.Line.CompareTo(b.Line) : a.Column.CompareTo(b.Column);

    /// <summary>Where a position at or after the host edit's end lands once the host edit is applied.</summary>
    private static (int Line, int Column) MapAfter((int Line, int Column) position, TextEdit host)
    {
        // The inserted text's lines: its line breaks are \n in the LF view (LfText.Diff); \r\n and a lone \r count as one break.
        string text = host.Text;
        int breaks = 0;
        int lastLineStart = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                continue; // counted at the \n
            }

            if (c is '\n' or '\r')
            {
                breaks++;
                lastLineStart = i + 1;
            }
        }

        int lastLineLength = text.Length - lastLineStart;
        if (position.Line > host.EndLine)
        {
            return (position.Line + breaks - (host.EndLine - host.StartLine), position.Column);
        }

        // Same line as the host edit's end: the rest of that line now follows the inserted text's last line.
        int line = host.StartLine + breaks;
        int column = (breaks == 0 ? host.StartColumn + lastLineLength : lastLineLength + 1) + (position.Column - host.EndColumn);
        return (line, column);
    }
}
