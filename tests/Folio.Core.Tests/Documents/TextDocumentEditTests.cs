using System.Text;
using Folio.Core.Documents;
using Xunit;

namespace Folio.Core.Tests.Documents;

public sealed class TextDocumentEditTests
{
    private static TextDocument Doc(string text, LineEnding newLine = LineEnding.Lf) =>
        TextDocument.Create(text, DocumentEncoding.Utf8, newLine);

    private static LineEnding[] Endings(TextDocument doc) =>
        Enumerable.Range(1, doc.LineCount).Select(doc.GetLineEnding).ToArray();

    private static string[] Lines(TextDocument doc) =>
        Enumerable.Range(1, doc.LineCount).Select(doc.GetLineText).ToArray();

    [Fact]
    public void ReplaceWithinLine_KeepsAllTerminators()
    {
        TextDocument doc = Doc("one\r\ntwo\nthree\rfour");

        TextDocument edited = doc.ApplyEdits([new TextEdit(2, 2, 2, 3, "WW")]);

        Assert.Equal("one\r\ntWWo\nthree\rfour", edited.Text);
        Assert.Equal(Endings(doc), Endings(edited));
    }

    [Fact]
    public void InsertedLineBreaks_UseNewLineEnding_WhateverTheyWere()
    {
        TextDocument doc = Doc("a\r\nb\r\nc", LineEnding.CrLf);

        TextDocument edited = doc.ApplyEdits([TextEdit.Insert(2, 2, "x\ny\rz\r\nw")]);

        Assert.Equal("a\r\nbx\r\ny\r\nz\r\nw\r\nc", edited.Text);
        Assert.Equal(["a", "bx", "y", "z", "w", "c"], Lines(edited));
    }

    [Fact]
    public void MixedFixture_EditInMiddle_LeavesOtherTerminatorsByteIdentical()
    {
        byte[] original = File.ReadAllBytes(Path.Combine(TestFiles.EncodingFixtures, "mixed-line-endings.md"));
        TextDocument doc = DocumentCodec.Decode(original, cancellationToken: TestContext.Current.CancellationToken).Document!;
        LineEnding[] before = Endings(doc);
        int target = 4;
        string lineText = doc.GetLineText(target);

        // Replace line 4's content and add a line after it.
        TextDocument edited = doc.ApplyEdits([new TextEdit(target, 1, target, lineText.Length + 1, "EDITED\nADDED")]);

        LineEnding[] after = Endings(edited);
        Assert.Equal(before.Length + 1, after.Length);
        Assert.Equal(before[..(target - 1)], after[..(target - 1)]);
        Assert.Equal(doc.NewLineEnding, after[target - 1]); // the inserted break
        Assert.Equal(before[(target - 1)..], after[target..]); // line 4's own terminator moved to "ADDED", rest unchanged

        // Bytes outside the edited line are identical.
        byte[] written = DocumentCodec.Encode(edited).Bytes.ToArray();
        int prefix = Encoding.UTF8.GetByteCount(doc.Text[..IndexOfLine(doc, target)]);
        int suffixStart = Encoding.UTF8.GetByteCount(doc.Text[..(IndexOfLine(doc, target) + lineText.Length)]);
        Assert.Equal(original[..prefix], written[..prefix]);
        Assert.Equal(original[suffixStart..], written[^(original.Length - suffixStart)..]);
    }

    [Fact]
    public void MixedFixture_EditsOnEveryLine_PreserveEveryTerminator()
    {
        TextDocument doc = DocumentCodec.Decode(File.ReadAllBytes(Path.Combine(TestFiles.EncodingFixtures, "mixed-line-endings.md")), cancellationToken: TestContext.Current.CancellationToken).Document!;
        var edits = Enumerable.Range(1, doc.LineCount).Select(line => TextEdit.Insert(line, 1, "> ")).ToList();

        TextDocument edited = doc.ApplyEdits(edits);

        Assert.Equal(Endings(doc), Endings(edited));
        Assert.Equal(Lines(doc).Select(l => "> " + l), Lines(edited));
    }

    [Fact]
    public void DeleteAcrossLines_RemovesInnerTerminators_KeepsEndLineTerminator()
    {
        TextDocument doc = Doc("aa\r\nbb\ncc\rdd");

        // From line 1 col 2 to line 3 col 2: removes "a\r\nbb\nc".
        TextDocument edited = doc.ApplyEdits([new TextEdit(1, 2, 3, 2, "")]);

        Assert.Equal("ac\rdd", edited.Text);
        Assert.Equal([LineEnding.Cr, LineEnding.None], Endings(edited));
    }

    [Fact]
    public void DeleteLineBreak_EndsAtColumnOneOfNextLine()
    {
        TextDocument doc = Doc("a\r\nb\nc");

        TextDocument edited = doc.ApplyEdits([new TextEdit(1, 2, 2, 1, "")]);

        Assert.Equal("ab\nc", edited.Text);
        Assert.Equal([LineEnding.Lf, LineEnding.None], Endings(edited));
    }

    [Fact]
    public void LoneCrFollowedByLfLine_StaysTwoLines_AfterDeletingBetweenThem()
    {
        // Line 1 ends with CR, line 2 is "b" ending with LF. Deleting "b" puts CR and LF next to each
        // other in the text; the model must still have three lines, as Monaco does.
        TextDocument doc = Doc("a\rb\nc");

        TextDocument edited = doc.ApplyEdits([new TextEdit(2, 1, 2, 2, "")]);

        Assert.Equal("a\r\nc", edited.Text);
        Assert.Equal(3, edited.LineCount);
        Assert.Equal([LineEnding.Cr, LineEnding.Lf, LineEnding.None], Endings(edited));
        Assert.Equal(["a", "", "c"], Lines(edited));
        Assert.Equal(new LineEndingCounts(1, 0, 1), edited.LineEndingCounts);
    }

    [Fact]
    public void InsertCrBeforeExistingLf_StaysSeparateLines()
    {
        TextDocument doc = Doc("x\ny", LineEnding.Cr);

        TextDocument edited = doc.ApplyEdits([TextEdit.Insert(1, 2, "\n")]);

        Assert.Equal("x\r\ny", edited.Text);
        Assert.Equal([LineEnding.Cr, LineEnding.Lf, LineEnding.None], Endings(edited));
    }

    [Fact]
    public void MultipleEdits_AreRelativeToOriginal_AnyOrder()
    {
        TextDocument doc = Doc("line1\nline2\nline3\n");
        TextEdit first = new(1, 1, 1, 6, "L1");
        TextEdit third = new(3, 5, 3, 6, "THREE");

        TextDocument forward = doc.ApplyEdits([first, third]);
        TextDocument backward = doc.ApplyEdits([third, first]);

        Assert.Equal("L1\nline2\nlineTHREE\n", forward.Text);
        Assert.Equal(forward.Text, backward.Text);
    }

    [Fact]
    public void InsertsAtSamePosition_ApplyInGivenOrder()
    {
        TextDocument edited = Doc("ab").ApplyEdits([TextEdit.Insert(1, 2, "1"), TextEdit.Insert(1, 2, "2")]);

        Assert.Equal("a12b", edited.Text);
    }

    [Fact]
    public void AdjacentEdits_AreAllowed()
    {
        TextDocument edited = Doc("abcd").ApplyEdits([new TextEdit(1, 1, 1, 3, "X"), new TextEdit(1, 3, 1, 5, "Y")]);

        Assert.Equal("XY", edited.Text);
    }

    [Fact]
    public void OverlappingEdits_Throw()
    {
        TextDocument doc = Doc("abcdef");

        Assert.Throws<ArgumentException>(() => doc.ApplyEdits([new TextEdit(1, 1, 1, 4, "x"), new TextEdit(1, 3, 1, 5, "y")]));
    }

    [Theory]
    [InlineData(0, 1, 1, 1)]
    [InlineData(3, 1, 3, 1)]
    [InlineData(1, 0, 1, 1)]
    [InlineData(1, 1, 1, 5)] // "abc" has columns 1..4; column 5 would point into the terminator
    [InlineData(2, 1, 1, 1)] // reversed
    [InlineData(1, 3, 1, 2)] // reversed within line
    public void InvalidRanges_Throw(int sl, int sc, int el, int ec)
    {
        TextDocument doc = Doc("abc\r\nde");

        Assert.Throws<ArgumentException>(() => doc.ApplyEdits([new TextEdit(sl, sc, el, ec, "x")]));
    }

    [Fact]
    public void AppendingAfterTrailingNewline_KeepsTrailingNewlineState()
    {
        TextDocument doc = Doc("a\n");
        Assert.True(doc.HasTrailingNewline);
        Assert.Equal(2, doc.LineCount);

        TextDocument edited = doc.ApplyEdits([TextEdit.Insert(2, 1, "b")]);

        Assert.Equal("a\nb", edited.Text);
        Assert.False(edited.HasTrailingNewline);
    }

    [Fact]
    public void RemovingTrailingNewline_IsAnEdit()
    {
        TextDocument edited = Doc("a\r\n").ApplyEdits([new TextEdit(1, 2, 2, 1, "")]);

        Assert.Equal("a", edited.Text);
        Assert.False(edited.HasTrailingNewline);
        Assert.Equal(1, edited.LineCount);
    }

    [Fact]
    public void ReplaceWholeDocument()
    {
        TextDocument doc = Doc("a\r\nb\r\n", LineEnding.CrLf);

        TextDocument edited = doc.ApplyEdits([new TextEdit(1, 1, 3, 1, "x\ny\n")]);

        Assert.Equal("x\r\ny\r\n", edited.Text);
    }

    [Fact]
    public void SurrogatePairs_CountAsTwoColumns()
    {
        TextDocument doc = Doc("😀x\n");

        TextDocument edited = doc.ApplyEdits([new TextEdit(1, 3, 1, 4, "y")]);

        Assert.Equal("😀y\n", edited.Text);
    }

    [Fact]
    public void EmptyBatch_ReturnsSameInstance()
    {
        TextDocument doc = Doc("a");
        Assert.Same(doc, doc.ApplyEdits([]));
    }

    [Fact]
    public void Edits_KeepEncodingDiskStateAndNewLineEnding()
    {
        var disk = new DiskState(@"C:\x.md", new string('0', 64), 3, DateTime.UnixEpoch);
        TextDocument doc = TextDocument.Create("a\rb", DocumentEncoding.Utf16LeBom, LineEnding.Cr, disk);

        TextDocument edited = doc.ApplyEdits([TextEdit.Insert(1, 1, "z")]);

        Assert.Equal(DocumentEncoding.Utf16LeBom, edited.Encoding);
        Assert.Same(disk, edited.Disk);
        Assert.Equal(LineEnding.Cr, edited.NewLineEnding);
        Assert.Equal("za\rb", doc.ApplyEdits([TextEdit.Insert(1, 1, "z")]).Text);
        Assert.Equal("a\rb", doc.Text); // the original snapshot is unchanged
    }

    [Theory]
    [InlineData(LineEnding.Lf, "a\nb\n\nc")]
    [InlineData(LineEnding.CrLf, "a\r\nb\r\n\r\nc")]
    [InlineData(LineEnding.Cr, "a\rb\r\rc")]
    public void WithLineEndings_RewritesEveryTerminator(LineEnding ending, string expected)
    {
        TextDocument doc = Doc("a\r\nb\r\n\nc");

        TextDocument changed = doc.WithLineEndings(ending);

        Assert.Equal(expected, changed.Text);
        Assert.Equal(ending, changed.NewLineEnding);
        Assert.Equal(doc.LineCount, changed.LineCount);
        Assert.False(changed.HasTrailingNewline);
    }

    [Fact]
    public void WithLineEndings_KeepsTrailingNewline()
    {
        TextDocument changed = Doc("a\r\nb\r\n").WithLineEndings(LineEnding.Lf);

        Assert.Equal("a\nb\n", changed.Text);
        Assert.True(changed.HasTrailingNewline);
    }

    [Fact]
    public void WithLineEndings_None_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Doc("a").WithLineEndings(LineEnding.None));
    }

    [Fact]
    public void ConvertEncoding_ChangesSavedBytes()
    {
        TextDocument doc = Doc("é\n").ConvertEncoding(DocumentEncoding.Utf16BeBom);

        Assert.Equal(new byte[] { 0xFE, 0xFF, 0x00, 0xE9, 0x00, 0x0A }, DocumentCodec.Encode(doc).Bytes.ToArray());
    }

    [Fact]
    public void LargeBatch_OnLargeDocument_IsCorrect()
    {
        var builder = new StringBuilder();
        string[] eols = ["\n", "\r\n", "\r"];
        for (int i = 0; i < 20_000; i++)
        {
            builder.Append("line ").Append(i).Append(eols[i % 3]);
        }

        TextDocument doc = Doc(builder.ToString());
        var edits = Enumerable.Range(0, 1000).Select(i => TextEdit.Insert((i * 20) + 1, 1, "#")).ToList();

        TextDocument edited = doc.ApplyEdits(edits);

        Assert.Equal(Endings(doc), Endings(edited));
        Assert.Equal(doc.Text.Length + 1000, edited.Text.Length);
        Assert.Equal("#line 20", edited.GetLineText(21));
    }

    private static int IndexOfLine(TextDocument doc, int lineNumber)
    {
        int offset = 0;
        for (int i = 1; i < lineNumber; i++)
        {
            offset += doc.GetLineContent(i).Length + doc.GetLineEnding(i).ToText().Length;
        }

        return offset;
    }
}
