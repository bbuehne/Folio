using System.Text;
using Folio.Core.Documents;

namespace Folio.Core.Text;

/// <summary>
/// A line diff between two documents' "LF views" (their lines without terminators, ADR 0120), turned into the edits that
/// bring the first to the second (ADR 0344). Used by the external change path: an auto-reload sends these edits to the
/// page as one <c>doc.applyEdits</c> batch, so the lines both versions share are not touched, the page keeps its scroll
/// position, and the changed blocks are what the page highlights.
/// </summary>
/// <remarks>
/// Myers' O((N+M)D) algorithm on the lines between the common prefix and suffix, with each distinct line mapped to an
/// integer first. When the two versions differ in more than <see cref="DefaultMaxEditDistance"/> lines the search stops and
/// the whole differing middle becomes one replacement: still correct, only coarser. Line terminators never take part: two
/// documents whose lines are equal produce no edits even if every terminator differs (<see cref="SameLines"/>).
/// </remarks>
public static class LineDiff
{
    /// <summary>The largest number of inserted plus deleted lines the diff searches for before it falls back to one block.</summary>
    public const int DefaultMaxEditDistance = 4096;

    /// <summary>A block of changed lines: old lines [<paramref name="OldStart"/>, <paramref name="OldEnd"/>) became new lines [<paramref name="NewStart"/>, <paramref name="NewEnd"/>). 0-based.</summary>
    public readonly record struct Hunk(int OldStart, int OldEnd, int NewStart, int NewEnd)
    {
        /// <summary>Number of old lines replaced.</summary>
        public int OldCount => OldEnd - OldStart;

        /// <summary>Number of new lines inserted.</summary>
        public int NewCount => NewEnd - NewStart;
    }

    /// <summary>True when both documents have the same lines (content without terminators), whatever their line endings.</summary>
    public static bool SameLines(TextDocument a, TextDocument b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.LineCount != b.LineCount)
        {
            return false;
        }

        for (int line = 1; line <= a.LineCount; line++)
        {
            if (!a.GetLineContent(line).SequenceEqual(b.GetLineContent(line)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The changed blocks between the lines of <paramref name="oldLines"/> and <paramref name="newLines"/>, in document order.</summary>
    public static IReadOnlyList<Hunk> ComputeHunks(IReadOnlyList<string> oldLines, IReadOnlyList<string> newLines, int maxEditDistance = DefaultMaxEditDistance)
    {
        ArgumentNullException.ThrowIfNull(oldLines);
        ArgumentNullException.ThrowIfNull(newLines);
        ArgumentOutOfRangeException.ThrowIfNegative(maxEditDistance);

        int n = oldLines.Count;
        int m = newLines.Count;
        int prefix = 0;
        while (prefix < n && prefix < m && string.Equals(oldLines[prefix], newLines[prefix], StringComparison.Ordinal))
        {
            prefix++;
        }

        int suffix = 0;
        while (suffix < n - prefix && suffix < m - prefix
            && string.Equals(oldLines[n - 1 - suffix], newLines[m - 1 - suffix], StringComparison.Ordinal))
        {
            suffix++;
        }

        int oldCount = n - prefix - suffix;
        int newCount = m - prefix - suffix;
        if (oldCount == 0 && newCount == 0)
        {
            return [];
        }

        if (oldCount == 0 || newCount == 0)
        {
            return [new Hunk(prefix, prefix + oldCount, prefix, prefix + newCount)];
        }

        // Map lines to small integers so the inner loop compares ints.
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        int[] a = new int[oldCount];
        int[] b = new int[newCount];
        for (int i = 0; i < oldCount; i++)
        {
            a[i] = IdOf(ids, oldLines[prefix + i]);
        }

        for (int i = 0; i < newCount; i++)
        {
            b[i] = IdOf(ids, newLines[prefix + i]);
        }

        List<(int A, int B)>? matches = Myers(a, b, maxEditDistance);
        if (matches is null)
        {
            return [new Hunk(prefix, prefix + oldCount, prefix, prefix + newCount)];
        }

        var hunks = new List<Hunk>();
        int lastA = -1;
        int lastB = -1;
        foreach ((int ma, int mb) in matches.Append((oldCount, newCount)))
        {
            if (ma > lastA + 1 || mb > lastB + 1)
            {
                hunks.Add(new Hunk(prefix + lastA + 1, prefix + ma, prefix + lastB + 1, prefix + mb));
            }

            lastA = ma;
            lastB = mb;
        }

        return hunks;
    }

    /// <summary>
    /// Edits in Monaco coordinates against <paramref name="from"/>'s LF view (1-based lines, UTF-16 columns, line breaks in
    /// the text as <c>\n</c>) that turn its lines into <paramref name="to"/>'s lines. Non-overlapping, ordered from the end of
    /// the document to the start (like Monaco's own change events, so applying them one by one in order gives the same result
    /// as one batch). Empty when the documents have the same lines.
    /// </summary>
    public static IReadOnlyList<TextEdit> ComputeEdits(TextDocument from, TextDocument to, int maxEditDistance = DefaultMaxEditDistance)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        string[] oldLines = Lines(from);
        string[] newLines = Lines(to);
        IReadOnlyList<Hunk> hunks = ComputeHunks(oldLines, newLines, maxEditDistance);
        var edits = new List<TextEdit>(hunks.Count);
        for (int i = hunks.Count - 1; i >= 0; i--)
        {
            edits.Add(ToEdit(hunks[i], oldLines, newLines));
        }

        return edits;
    }

    /// <summary>The lines of a document without their terminators.</summary>
    public static string[] Lines(TextDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        string[] lines = new string[document.LineCount];
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i] = document.GetLineText(i + 1);
        }

        return lines;
    }

    private static TextEdit ToEdit(Hunk hunk, string[] oldLines, string[] newLines)
    {
        int n = oldLines.Length;
        string inserted = Join(newLines, hunk.NewStart, hunk.NewEnd);
        if (hunk.OldCount > 0 && hunk.NewCount > 0)
        {
            // Replace the content of the old lines; the terminator of the last one stays.
            return new TextEdit(hunk.OldStart + 1, 1, hunk.OldEnd, oldLines[hunk.OldEnd - 1].Length + 1, inserted);
        }

        if (hunk.OldCount == 0)
        {
            // Pure insertion before old line OldStart, or after the last line.
            return hunk.OldStart < n
                ? TextEdit.Insert(hunk.OldStart + 1, 1, inserted + "\n")
                : TextEdit.Insert(n, oldLines[n - 1].Length + 1, "\n" + inserted);
        }

        // Pure deletion of whole lines.
        if (hunk.OldEnd < n)
        {
            return new TextEdit(hunk.OldStart + 1, 1, hunk.OldEnd + 1, 1, string.Empty);
        }

        return hunk.OldStart > 0
            ? new TextEdit(hunk.OldStart, oldLines[hunk.OldStart - 1].Length + 1, n, oldLines[n - 1].Length + 1, string.Empty)
            : new TextEdit(1, 1, n, oldLines[n - 1].Length + 1, string.Empty);
    }

    private static string Join(string[] lines, int start, int end)
    {
        if (end - start == 1)
        {
            return lines[start];
        }

        var builder = new StringBuilder();
        for (int i = start; i < end; i++)
        {
            if (i > start)
            {
                builder.Append('\n');
            }

            builder.Append(lines[i]);
        }

        return builder.ToString();
    }

    private static int IdOf(Dictionary<string, int> ids, string line)
    {
        if (!ids.TryGetValue(line, out int id))
        {
            id = ids.Count;
            ids[line] = id;
        }

        return id;
    }

    /// <summary>
    /// Myers' greedy forward search. Returns the matched index pairs in increasing order, or null when more than
    /// <paramref name="maxD"/> edits would be needed.
    /// </summary>
    private static List<(int A, int B)>? Myers(int[] a, int[] b, int maxD)
    {
        int n = a.Length;
        int m = b.Length;
        int limit = Math.Min(maxD, n + m);
        var trace = new List<int[]>();
        int[] previous = [];
        int found = -1;
        for (int d = 0; d <= limit; d++)
        {
            int[] v = new int[(2 * d) + 1];
            for (int k = -d; k <= d; k += 2)
            {
                int x;
                if (d == 0)
                {
                    x = 0;
                }
                else if (k == -d || (k != d && At(previous, d - 1, k - 1) < At(previous, d - 1, k + 1)))
                {
                    x = At(previous, d - 1, k + 1); // down: insert b[y]
                }
                else
                {
                    x = At(previous, d - 1, k - 1) + 1; // right: delete a[x]
                }

                int y = x - k;
                while (x < n && y < m && a[x] == b[y])
                {
                    x++;
                    y++;
                }

                v[k + d] = x;
                if (x >= n && y >= m)
                {
                    found = d;
                    break;
                }
            }

            trace.Add(v);
            previous = v;
            if (found >= 0)
            {
                break;
            }
        }

        if (found < 0)
        {
            return null;
        }

        var matches = new List<(int A, int B)>();
        int cx = n;
        int cy = m;
        for (int d = found; d > 0; d--)
        {
            int[] prev = trace[d - 1];
            int k = cx - cy;
            int prevK = k == -d || (k != d && At(prev, d - 1, k - 1) < At(prev, d - 1, k + 1)) ? k + 1 : k - 1;
            int prevX = At(prev, d - 1, prevK);
            int prevY = prevX - prevK;
            int startX = prevK == k + 1 ? prevX : prevX + 1;
            int startY = prevK == k + 1 ? prevY + 1 : prevY;
            while (cx > startX && cy > startY)
            {
                cx--;
                cy--;
                matches.Add((cx, cy));
            }

            cx = prevX;
            cy = prevY;
        }

        while (cx > 0 && cy > 0)
        {
            cx--;
            cy--;
            matches.Add((cx, cy));
        }

        matches.Reverse();
        return matches;
    }

    private static int At(int[] v, int d, int k) => v[k + d];
}
