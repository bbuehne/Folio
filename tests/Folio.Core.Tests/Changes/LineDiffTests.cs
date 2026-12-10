using System.Text;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Text;
using Xunit;

namespace Folio.Core.Tests.Changes;

/// <summary>
/// The line diff that turns a reload into minimal editor edits (ADR 0344): the edits, applied to the buffer's LF view the
/// way Monaco applies them, must give exactly the disk text's LF view.
/// </summary>
public sealed class LineDiffTests
{
    private static TextDocument Doc(string text) => DiskContent.FromBytes(@"C:\work\a.md", Encoding.UTF8.GetBytes(text)).Document!;

    /// <summary>Applies Monaco edits (1-based, end exclusive, non-overlapping, any order) to an LF string.</summary>
    private static string Apply(string lf, IReadOnlyList<TextEdit> edits)
    {
        var lineStarts = new List<int> { 0 };
        for (int i = 0; i < lf.Length; i++)
        {
            if (lf[i] == '\n')
            {
                lineStarts.Add(i + 1);
            }
        }

        int Offset(int line, int column) => lineStarts[line - 1] + column - 1;
        var sb = new StringBuilder(lf);
        foreach (TextEdit edit in edits.OrderByDescending(e => Offset(e.StartLine, e.StartColumn)))
        {
            int start = Offset(edit.StartLine, edit.StartColumn);
            int end = Offset(edit.EndLine, edit.EndColumn);
            Assert.InRange(start, 0, lf.Length);
            Assert.InRange(end, start, lf.Length);
            sb.Remove(start, end - start).Insert(start, edit.Text);
        }

        return sb.ToString();
    }

    private static string Lf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static void AssertTransforms(string from, string to)
    {
        IReadOnlyList<TextEdit> edits = LineDiff.ComputeEdits(Doc(from), Doc(to));
        Assert.Equal(Lf(to), Apply(Lf(from), edits));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("", "a")]
    [InlineData("a", "")]
    [InlineData("a\n", "")]
    [InlineData("", "a\nb\n")]
    [InlineData("a\nb\nc\n", "a\nB\nc\n")]
    [InlineData("a\nb\nc\n", "a\nc\n")]
    [InlineData("a\nb\nc\n", "a\nb\nc\nd\n")]
    [InlineData("a\nb\nc\n", "x\na\nb\nc\n")]
    [InlineData("a\nb\nc", "a\nb\nc\n")]
    [InlineData("a\nb\nc\n", "a\nb\nc")]
    [InlineData("a\nb\nc", "a\nb")]
    [InlineData("a\nb", "a\nb\nc")]
    [InlineData("a\nb\nc\nd\ne\n", "a\nX\nc\nY\ne\n")]
    [InlineData("a\r\nb\r\nc\r\n", "a\r\nB\r\nc\r\n")]
    [InlineData("a\r\nb\r\n", "a\nb\nc\n")]
    [InlineData("one line", "another line")]
    public void Edits_TurnTheOldLfViewIntoTheNewOne(string from, string to) => AssertTransforms(from, to);

    [Fact]
    public void OneChangedLine_IsOneSmallEdit()
    {
        string from = string.Join('\n', Enumerable.Range(0, 1000).Select(i => $"line {i}")) + "\n";
        string to = from.Replace("line 500\n", "line five hundred\n", StringComparison.Ordinal);
        IReadOnlyList<TextEdit> edits = LineDiff.ComputeEdits(Doc(from), Doc(to));
        TextEdit edit = Assert.Single(edits);
        Assert.Equal(501, edit.StartLine);
        Assert.Equal(501, edit.EndLine);
        Assert.Equal("line five hundred", edit.Text);
    }

    [Fact]
    public void SameLines_HaveNoEdits_EvenWithOtherLineEndings()
    {
        Assert.Empty(LineDiff.ComputeEdits(Doc("a\nb\n"), Doc("a\r\nb\r\n")));
        Assert.True(LineDiff.SameLines(Doc("a\nb\n"), Doc("a\r\nb\r\n")));
        Assert.False(LineDiff.SameLines(Doc("a\nb\n"), Doc("a\nb")));
    }

    [Fact]
    public void Edits_AreOrderedFromTheEnd_AndDoNotOverlap()
    {
        IReadOnlyList<TextEdit> edits = LineDiff.ComputeEdits(Doc("a\nb\nc\nd\ne\nf\n"), Doc("A\nb\nC\nd\nE\nf\n"));
        Assert.Equal(3, edits.Count);
        for (int i = 1; i < edits.Count; i++)
        {
            Assert.True(edits[i].EndLine < edits[i - 1].StartLine || (edits[i].EndLine == edits[i - 1].StartLine && edits[i].EndColumn <= edits[i - 1].StartColumn));
        }
    }

    [Fact]
    public void BeyondTheEditDistanceCap_FallsBackToOneHunk_ThatIsStillCorrect()
    {
        string from = string.Join('\n', Enumerable.Range(0, 200).Select(i => $"a{i}")) + "\n";
        string to = string.Join('\n', Enumerable.Range(0, 200).Select(i => $"b{i}")) + "\n";
        IReadOnlyList<TextEdit> edits = LineDiff.ComputeEdits(Doc(from), Doc(to), maxEditDistance: 10);
        Assert.Single(edits);
        Assert.Equal(to, Apply(from, edits));
    }

    [Fact]
    public void RandomEdits_AlwaysTransformCorrectly()
    {
        var random = new Random(343);
        string[] vocabulary = ["alpha", "beta", "gamma", "", "delta", "# head", "- item"];
        for (int round = 0; round < 500; round++)
        {
            var lines = Enumerable.Range(0, random.Next(0, 30)).Select(_ => vocabulary[random.Next(vocabulary.Length)]).ToList();
            var next = new List<string>(lines);
            for (int k = random.Next(0, 6); k > 0; k--)
            {
                int op = random.Next(3);
                if (op == 0 || next.Count == 0)
                {
                    next.Insert(random.Next(next.Count + 1), vocabulary[random.Next(vocabulary.Length)]);
                }
                else if (op == 1)
                {
                    next.RemoveAt(random.Next(next.Count));
                }
                else
                {
                    next[random.Next(next.Count)] = vocabulary[random.Next(vocabulary.Length)] + "!";
                }
            }

            string eolA = random.Next(2) == 0 ? "\n" : "\r\n";
            string eolB = random.Next(2) == 0 ? "\n" : "\r\n";
            string from = string.Join(eolA, lines) + (random.Next(2) == 0 ? eolA : string.Empty);
            string to = string.Join(eolB, next) + (random.Next(2) == 0 ? eolB : string.Empty);
            AssertTransforms(from, to);
        }
    }

    [Fact]
    public void Hunks_DescribeTheMinimalChange()
    {
        IReadOnlyList<LineDiff.Hunk> hunks = LineDiff.ComputeHunks(["a", "b", "c", "d"], ["a", "x", "c", "d", "e"]);
        Assert.Equal([new LineDiff.Hunk(1, 2, 1, 2), new LineDiff.Hunk(4, 4, 4, 5)], hunks);
    }
}
