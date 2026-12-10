using Folio.ViewModels.Editor;
using Xunit;
using TextEdit = Folio.Core.Documents.TextEdit;

namespace Folio.ViewModels.Tests.Editor;

/// <summary><see cref="HostEditRebase"/>: a user edit moved past a host edit lands on the same text (ADR 0510).</summary>
public sealed class HostEditRebaseTests
{
    [Fact]
    public void An_edit_before_the_host_edit_stays_where_it_is()
    {
        var host = new TextEdit(3, 1, 3, 6, "THREE");
        Assert.True(HostEditRebase.TryShiftPast([new TextEdit(1, 1, 1, 1, "Y")], host, out TextEdit[] shifted));
        Assert.Equal(new TextEdit(1, 1, 1, 1, "Y"), Assert.Single(shifted));
    }

    [Fact]
    public void An_edit_after_a_host_edit_that_adds_lines_moves_down_and_along()
    {
        // "ab|cd|ef" with "cd" (line 1, cols 3-5) replaced by "X\nYZ": "ef" now starts at line 2, column 3.
        var host = new TextEdit(1, 3, 1, 5, "X\nYZ");
        Assert.True(HostEditRebase.TryShiftPast([new TextEdit(1, 6, 1, 7, "F")], host, out TextEdit[] shifted));
        Assert.Equal(new TextEdit(2, 4, 2, 5, "F"), Assert.Single(shifted));
        Assert.Equal("abX\nYZeF", Apply(Apply("abcdef", host), shifted));
    }

    [Fact]
    public void An_edit_on_a_later_line_moves_by_the_lines_the_host_edit_added_or_removed()
    {
        var host = new TextEdit(1, 1, 3, 1, ""); // removes two lines
        Assert.True(HostEditRebase.TryShiftPast([new TextEdit(5, 2, 5, 2, "!")], host, out TextEdit[] shifted));
        Assert.Equal(new TextEdit(3, 2, 3, 2, "!"), Assert.Single(shifted));
    }

    [Fact]
    public void An_edit_inside_the_host_edits_range_cannot_be_moved()
    {
        var host = new TextEdit(3, 1, 3, 6, "THREE");
        Assert.False(HostEditRebase.TryShiftPast([new TextEdit(3, 3, 3, 3, "Y")], host, out _));
        Assert.False(HostEditRebase.TryShiftPast([new TextEdit(2, 2, 3, 2, "")], host, out _)); // overlaps its start
    }

    [Fact]
    public void Insertions_at_the_host_edits_ends_are_kept_on_their_side()
    {
        var host = new TextEdit(1, 3, 1, 5, "XYZ"); // "ab[cd]ef"
        Assert.True(HostEditRebase.TryShiftPast([new TextEdit(1, 5, 1, 5, ">"), new TextEdit(1, 3, 1, 3, "<")], host, out TextEdit[] shifted));
        Assert.Equal("ab<XYZ>ef", Apply(Apply("abcdef", host), shifted));
    }

    /// <summary>For random texts and disjoint edits, the host edit then the moved user edits give the text that applying both
    /// at their original places in one pass gives.</summary>
    [Fact]
    public void Moved_edits_produce_the_same_text_as_applying_both_at_once()
    {
        var random = new Random(4242);
        int checkedCases = 0;
        for (int round = 0; round < 3000; round++)
        {
            string text = RandomText(random, random.Next(0, 40));
            (int hs, int he) = RandomSpan(random, text.Length);
            var host = Edit(text, hs, he, RandomText(random, random.Next(0, 6)));
            var user = new List<(int Start, int End, string Text)>();
            for (int i = 0; i < random.Next(1, 4); i++)
            {
                (int us, int ue) = RandomSpan(random, text.Length);
                bool disjoint = ue <= hs || us >= he;
                bool apart = user.All(u => ue < u.Start || us > u.End);
                if (disjoint && apart)
                {
                    user.Add((us, ue, RandomText(random, random.Next(0, 4))));
                }
            }

            if (user.Count == 0)
            {
                continue;
            }

            // Monaco order: end of the document first.
            user.Sort((a, b) => b.Start.CompareTo(a.Start));
            TextEdit[] userEdits = [.. user.Select(u => Edit(text, u.Start, u.End, u.Text))];
            Assert.True(HostEditRebase.TryShiftPast(userEdits, host, out TextEdit[] shifted), $"round {round}");

            // Expected: every edit at its original offsets, applied from the end. At a shared start the one further right goes
            // first: a user range that starts at a host insertion point (after it), then the host edit, then a user insertion
            // at the host edit's start (which counts as before it, so its text ends up in front of the host's).
            var all = user.Select(u => (u.Start, u.End, u.Text, Host: false)).Append((hs, he, host.Text, Host: true))
                .OrderByDescending(e => e.Item1).ThenBy(e => e.Host ? 1 : e.Item1 == e.Item2 ? 2 : 0);
            string expected = text;
            foreach ((int s, int e, string t, bool _) in all)
            {
                expected = string.Concat(expected.AsSpan(0, s), t, expected.AsSpan(e));
            }

            string actual = Apply(Apply(text, host), shifted);
            Assert.True(expected == actual, $"text {Show(text)}, host [{hs},{he}) {Show(host.Text)}, user {string.Join(", ", user.Select(u => $"[{u.Start},{u.End}) {Show(u.Text)}"))}: expected {Show(expected)}, got {Show(actual)}");
            checkedCases++;
        }

        Assert.True(checkedCases > 500);
    }

    private static string Show(string text) => "\"" + text.Replace("\n", "\\n", StringComparison.Ordinal) + "\"";

    private static string RandomText(Random random, int length) =>
        new([.. Enumerable.Range(0, length).Select(_ => "ab\nc"[random.Next(4)])]);

    private static (int Start, int End) RandomSpan(Random random, int length)
    {
        int a = random.Next(0, length + 1);
        int b = random.Next(0, length + 1);
        return a <= b ? (a, b) : (b, a);
    }

    private static TextEdit Edit(string text, int start, int end, string insert)
    {
        (int sl, int sc) = Position(text, start);
        (int el, int ec) = Position(text, end);
        return new TextEdit(sl, sc, el, ec, insert);
    }

    private static (int Line, int Column) Position(string text, int offset)
    {
        int line = 1;
        int lineStart = 0;
        for (int i = 0; i < offset; i++)
        {
            if (text[i] == '\n')
            {
                line++;
                lineStart = i + 1;
            }
        }

        return (line, offset - lineStart + 1);
    }

    private static int Offset(string text, int line, int column)
    {
        int offset = 0;
        for (int l = 1; l < line; l++)
        {
            offset = text.IndexOf('\n', offset) + 1;
        }

        return offset + column - 1;
    }

    private static string Apply(string text, TextEdit edit) => Apply(text, [edit]);

    /// <summary>Applies a batch whose ranges all refer to <paramref name="text"/> (applied from the end).</summary>
    private static string Apply(string text, IReadOnlyList<TextEdit> edits)
    {
        var spans = edits.Select(e => (Start: Offset(text, e.StartLine, e.StartColumn), End: Offset(text, e.EndLine, e.EndColumn), e.Text))
            .Select((s, i) => (s.Start, s.End, s.Text, Index: i))
            .OrderByDescending(s => s.Start).ThenByDescending(s => s.Index);
        foreach ((int start, int end, string insert, int _) in spans)
        {
            text = string.Concat(text.AsSpan(0, start), insert, text.AsSpan(end));
        }

        return text;
    }
}
