using System.Text;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Text;
using Folio.Core.Watching;
using Xunit;

namespace Folio.Core.Tests.Documents;

/// <summary>
/// Append-aware decoding (ADR 0846): a file that only grew is decoded from its added bytes, and the result must be exactly what
/// decoding the whole file gives; anything else must fall back (null) so the whole file is decoded as before.
/// </summary>
public sealed class DocumentAppendTests
{
    private const string Path = @"C:\logs\app.log";

    private static readonly Encoding Utf8 = new UTF8Encoding(false);

    [Fact]
    public void Added_lines_are_an_append_equal_to_the_whole_file_decode_with_one_insert_at_the_end()
    {
        byte[] before = Utf8.GetBytes("one\ntwo\n");
        byte[] after = Utf8.GetBytes("one\ntwo\nthree\nfour\n");
        TextDocument baseline = Load(before);

        TextAppend append = AssertAppend(baseline, after, out TextDocument result);

        Assert.Same(baseline, append.Base);
        Assert.Equal(after.Length - before.Length, append.AppendedBytes);
        TextEdit edit = Assert.Single(append.PageEdits);
        Assert.Equal(new TextEdit(3, 1, 3, 1, "three\nfour\n"), edit);
        Assert.Equal(LfOf(result), Apply(LfOf(baseline), edit));
    }

    [Fact]
    public void Text_added_to_an_unfinished_last_line_extends_that_line()
    {
        TextDocument baseline = Load(Utf8.GetBytes("a\npartial"));
        TextAppend append = AssertAppend(baseline, Utf8.GetBytes("a\npartial line\nnext"), out TextDocument result);

        Assert.Equal(new TextEdit(2, 8, 2, 8, " line\nnext"), Assert.Single(append.PageEdits));
        Assert.Equal(3, result.LineCount);
    }

    [Fact]
    public void A_same_length_rewrite_is_not_an_append()
    {
        TextDocument baseline = Load(Utf8.GetBytes("abc\n"));
        Assert.Null(Try(baseline, Utf8.GetBytes("xyz\n"), out _));
    }

    [Fact]
    public void A_truncation_is_not_an_append()
    {
        TextDocument baseline = Load(Utf8.GetBytes("line 1\nline 2\n"));
        Assert.Null(Try(baseline, Utf8.GetBytes("line 1\n"), out _));
        Assert.Null(Try(baseline, [], out _));
    }

    [Fact]
    public void A_rotated_log_is_not_an_append_whether_the_new_file_is_smaller_or_larger()
    {
        TextDocument baseline = Load(Utf8.GetBytes("old 1\nold 2\n"));
        Assert.Null(Try(baseline, Utf8.GetBytes("new\n"), out _));
        Assert.Null(Try(baseline, Utf8.GetBytes("new 1\nnew 2\nnew 3\n"), out _)); // larger, different start
    }

    [Fact]
    public void A_change_in_the_old_part_plus_growth_is_not_an_append()
    {
        TextDocument baseline = Load(Utf8.GetBytes("first\nsecond\n"));
        Assert.Null(Try(baseline, Utf8.GetBytes("FIRST\nsecond\nthird\n"), out _));
        // Same last bytes before the growth, so a check of a tail window alone would accept it.
        Assert.Null(Try(baseline, Utf8.GetBytes("fir5t\nsecond\nthird\n"), out _));
    }

    [Fact]
    public void A_multi_byte_character_split_at_the_end_is_not_decoded_until_it_is_complete()
    {
        byte[] before = Utf8.GetBytes("caf");
        byte[] e = Utf8.GetBytes("é"); // C3 A9
        TextDocument baseline = Load(before);

        Assert.Null(Try(baseline, [.. before, e[0]], out _)); // the writer is mid-way through the character
        AssertAppend(baseline, [.. before, .. e, (byte)'\n'], out TextDocument result);
        Assert.Equal("café\n", result.Text);
    }

    [Fact]
    public void A_character_split_across_the_old_end_falls_back_to_the_whole_file_decode()
    {
        // The earlier read ended inside "é": that text was not valid UTF-8, so it decoded as Windows-1252. With the rest of the
        // character the whole file is UTF-8; only a whole-file decode can see that.
        byte[] e = Utf8.GetBytes("é");
        byte[] before = [.. Utf8.GetBytes("caf"), e[0]];
        byte[] after = [.. before, e[1], (byte)'\n'];
        TextDocument baseline = Load(before);
        Assert.Equal(DocumentEncoding.Windows1252, baseline.Encoding);

        Assert.Null(Try(baseline, after, out _));
        DiskContent content = DiskContent.Decode(Path, Snapshot(after), baseline);
        Assert.Null(content.Append);
        Assert.Equal("café\n", content.Document!.Text);
        Assert.Equal(DocumentEncoding.Utf8, content.Document.Encoding);
    }

    [Fact]
    public void A_CRLF_split_across_the_old_end_becomes_one_terminator()
    {
        TextDocument baseline = Load(Utf8.GetBytes("a\r"));
        Assert.Equal(LineEnding.Cr, baseline.GetLineEnding(1));

        TextAppend append = AssertAppend(baseline, Utf8.GetBytes("a\r\nb\r\n"), out TextDocument result);

        Assert.Equal(LineEnding.CrLf, result.GetLineEnding(1));
        Assert.Equal(3, result.LineCount);
        Assert.Equal(LineEnding.CrLf, result.NewLineEnding);
        Assert.Equal(new TextEdit(2, 1, 2, 1, "b\n"), Assert.Single(append.PageEdits)); // the page's LF view only gains "b\n"
    }

    [Fact]
    public void An_LF_that_completes_a_CRLF_changes_no_line_so_there_is_no_page_edit()
    {
        TextDocument baseline = Load(Utf8.GetBytes("x\r"));
        TextAppend append = AssertAppend(baseline, Utf8.GetBytes("x\r\n"), out TextDocument result);

        Assert.Empty(append.PageEdits);
        Assert.Equal("x\r\n", result.Text);
        DiskContent content = new(result.Disk!, DocumentLoadStatus.Loaded, result) { Append = append };
        Assert.Equal(DiskComparisonResult.LineEndingsOrEncodingOnly, DiskComparison.Compare(baseline, content));
    }

    [Fact]
    public void Per_line_terminators_are_kept_as_the_whole_file_decode_keeps_them()
    {
        TextDocument baseline = Load(Utf8.GetBytes("a\r\nb\n"));
        AssertAppend(baseline, Utf8.GetBytes("a\r\nb\nc\rd\r\ne"), out TextDocument result);
        Assert.Equal([LineEnding.CrLf, LineEnding.Lf, LineEnding.Cr, LineEnding.CrLf, LineEnding.None], Enumerable.Range(1, result.LineCount).Select(result.GetLineEnding));
    }

    [Theory]
    [InlineData("utf-8-bom")]
    [InlineData("utf-16le-bom")]
    [InlineData("utf-16be-bom")]
    [InlineData("utf-32le-bom")]
    public void Files_with_a_BOM_append_in_their_own_encoding(string id)
    {
        DocumentEncoding encoding = EncodingFor(id);
        TextDocument baseline = Load(Bytes(encoding, "héllo\n"));
        Assert.Equal(encoding, baseline.Encoding);

        AssertAppend(baseline, Bytes(encoding, "héllo\nwörld 😀\n"), out TextDocument result);
        Assert.Equal("héllo\nwörld 😀\n", result.Text);
    }

    [Fact]
    public void A_partial_UTF16_code_unit_or_surrogate_pair_at_the_end_is_not_an_append()
    {
        DocumentEncoding encoding = DocumentEncoding.Utf16LeBom;
        byte[] before = Bytes(encoding, "a\n");
        TextDocument baseline = Load(before);
        byte[] full = Bytes(encoding, "a\n😀");

        Assert.Null(Try(baseline, full[..(before.Length + 1)], out _)); // half a code unit
        Assert.Null(Try(baseline, full[..(before.Length + 2)], out _)); // a high surrogate alone
        AssertAppend(baseline, full, out _);
    }

    [Fact]
    public void An_empty_file_that_gets_text_is_an_append_unless_the_text_starts_with_a_BOM()
    {
        TextDocument empty = Load([]);
        AssertAppend(empty, Utf8.GetBytes("first line\n"), out _);
        Assert.Null(Try(empty, Bytes(DocumentEncoding.Utf8Bom, "first line\n"), out _));
    }

    [Fact]
    public void Added_bytes_that_change_how_the_file_is_detected_are_not_an_append()
    {
        TextDocument baseline = Load(Utf8.GetBytes("text\n"));
        Assert.Null(Try(baseline, [.. Utf8.GetBytes("text\n"), 0, (byte)'x'], out _)); // a NUL: UTF-16 or binary
        Assert.Null(Try(baseline, [.. Utf8.GetBytes("text\n"), 0xFF, (byte)'\n'], out _)); // invalid UTF-8: Windows-1252
        Assert.Null(Try(baseline, [.. Utf8.GetBytes("text\n"), .. Enumerable.Repeat((byte)1, 20)], out _)); // looks binary
    }

    [Fact]
    public void Windows1252_and_UTF16_without_a_BOM_are_always_decoded_whole()
    {
        Encoding cp1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
        TextDocument latin = Load(cp1252.GetBytes("caf\u00e9\n"));
        Assert.Equal(DocumentEncoding.Windows1252, latin.Encoding);
        Assert.Null(Try(latin, cp1252.GetBytes("caf\u00e9\nmore\n"), out _));

        TextDocument utf16 = Load(Encoding.Unicode.GetBytes("plain ascii text\n"));
        Assert.False(utf16.Encoding.HasBom);
        Assert.Null(Try(utf16, Encoding.Unicode.GetBytes("plain ascii text\nmore\n"), out _));
    }

    [Fact]
    public void A_read_only_or_untracked_base_is_never_used()
    {
        TextDocument damaged = Load([.. Utf8.GetBytes("é ok "), 0xFF]);
        Assert.True(damaged.IsReadOnly);
        Assert.Null(Try(damaged, [.. Utf8.GetBytes("é ok "), 0xFF, (byte)'\n'], out _));

        TextDocument unsaved = TextDocument.Create("a", DocumentEncoding.Utf8, LineEnding.Lf);
        Assert.Null(Try(unsaved, Utf8.GetBytes("ab"), out _));
    }

    [Fact]
    public void A_base_whose_lines_are_not_the_parsed_ones_is_not_used()
    {
        byte[] bytes = Utf8.GetBytes("a\r\nb");
        DiskState disk = DiskOf(bytes);
        TextDocument split = TextDocument.Restore("a\r\nb", [2], DocumentEncoding.Utf8, LineEnding.Lf, disk, ReadOnlyReason.None);
        Assert.Null(Try(split, Utf8.GetBytes("a\r\nbc"), out _));
    }

    [Fact]
    public void Files_past_the_size_limit_are_never_decoded_in_part()
    {
        TextDocument baseline = Load(Utf8.GetBytes("0123456789\n"));
        byte[] after = Utf8.GetBytes("0123456789\nabcdefghij\n");
        var small = new DocumentLoadOptions { MaxBytes = 16 };

        Assert.Null(DocumentAppend.TryDecode(baseline, after, DiskOf(after), small, out _));
        DiskContent content = DiskContent.Decode(Path, Snapshot(after), baseline, small);
        Assert.Equal(DocumentLoadStatus.TooLarge, content.Status);
        Assert.Null(content.Append);

        // A snapshot the monitor kept no bytes for (above its content limit) stays "too large".
        var hashOnly = new FileContentSnapshot(ContentHash.Compute(after), 600L * 1024 * 1024, default, null);
        Assert.Equal(DocumentLoadStatus.TooLarge, DiskContent.Decode(Path, hashOnly, baseline).Status);
    }

    [Fact]
    public void Decode_with_a_base_sets_Append_only_for_a_proven_append()
    {
        byte[] before = Utf8.GetBytes("a\n");
        TextDocument baseline = Load(before);

        DiskContent grown = DiskContent.Decode(Path, Snapshot(Utf8.GetBytes("a\nb\n")), baseline);
        Assert.NotNull(grown.Append);
        Assert.Equal(DiskComparisonResult.Different, DiskComparison.Compare(baseline, grown));

        DiskContent rewritten = DiskContent.Decode(Path, Snapshot(Utf8.GetBytes("z\nb\n")), baseline);
        Assert.Null(rewritten.Append);
        Assert.Equal("z\nb\n", rewritten.Document!.Text);

        // The comparison shortcut applies only to the base the append was found against.
        TextDocument other = Load(Utf8.GetBytes("a\n"));
        Assert.Equal(DiskComparisonResult.Different, DiskComparison.Compare(other, grown));
    }

    [Fact]
    public void Random_growth_in_every_supported_encoding_always_matches_the_whole_file_decode()
    {
        string[] pieces = ["a", "bc", " ", "é", "€", "😀", "\r", "\n", "\r\n", "\t", "\u001B"];
        DocumentEncoding[] encodings = [DocumentEncoding.Utf8, DocumentEncoding.Utf8Bom, DocumentEncoding.Utf16LeBom, DocumentEncoding.Utf16BeBom, new DocumentEncoding(TextEncodingKind.Utf32BigEndian, true)];
        var random = new Random(846);
        int appends = 0;
        for (int round = 0; round < 3000; round++)
        {
            DocumentEncoding encoding = encodings[random.Next(encodings.Length)];
            var text = new StringBuilder();
            int count = random.Next(1, 30);
            for (int i = 0; i < count; i++)
            {
                text.Append(pieces[random.Next(pieces.Length)]);
            }

            byte[] all = Bytes(encoding, text.ToString());
            int cut = random.Next(encoding.Preamble.Length, all.Length); // any byte: also inside a character or a CRLF
            int end = random.Next(cut + 1, all.Length + 1); // the writer may also stop inside a character
            DocumentLoadResult first = DocumentCodec.Decode(all.AsSpan(0, cut), DiskOf(all[..cut]), cancellationToken: TestContext.Current.CancellationToken);
            if (first.Document is not { IsReadOnly: false } baseline)
            {
                continue;
            }

            byte[] now = all[..end];
            if (Try(baseline, now, out TextDocument? appended) is null)
            {
                continue;
            }

            appends++;
            AssertSameDocument(DocumentCodec.Decode(now, DiskOf(now), cancellationToken: TestContext.Current.CancellationToken).Document!, appended!);
        }

        Assert.True(appends > 500, $"Only {appends} of the random growths were decoded as appends.");
    }

    [Fact]
    public void A_prefix_hash_of_the_base_length_from_the_monitor_is_used_instead_of_hashing_the_old_part_again()
    {
        // folio-a0n.5: the monitor computes the hash of the old part in the same pass as the whole file's. The check is still
        // exact: a supplied hash that does not match the base is not an append, which also shows the supplied one is the one used
        // (the bytes here do match the base, so hashing them would have found an append).
        byte[] before = Utf8.GetBytes("one\ntwo\n");
        byte[] after = Utf8.GetBytes("one\ntwo\nthree\n");
        TextDocument baseline = Load(before);

        var right = new ContentPrefix(before.Length, ContentHash.Compute(before));
        Assert.NotNull(DocumentAppend.TryDecode(baseline, after, DiskOf(after), null, right, out TextDocument? appended));
        AssertSameDocument(Load(after), appended!);

        var wrong = new ContentPrefix(before.Length, ContentHash.Compute(Utf8.GetBytes("one\ntwX\n")));
        Assert.Null(DocumentAppend.TryDecode(baseline, after, DiskOf(after), null, wrong, out _));

        // A prefix of another length says nothing about the base: the old part is hashed here, as without one.
        var otherLength = new ContentPrefix(4, "not-a-hash");
        Assert.NotNull(DocumentAppend.TryDecode(baseline, after, DiskOf(after), null, otherLength, out _));
    }

    [Fact]
    public void DiskContent_passes_the_snapshot_prefix_to_the_append_check()
    {
        byte[] before = Utf8.GetBytes("a\n");
        byte[] after = Utf8.GetBytes("a\nb\n");
        TextDocument baseline = Load(before);

        DiskContent good = DiskContent.Decode(Path, Snapshot(after) with { Prefix = new ContentPrefix(before.Length, ContentHash.Compute(before)) }, baseline);
        Assert.NotNull(good.Append);

        // A snapshot whose prefix hash differs from the base (the old part changed) decodes the whole file, never as an append.
        DiskContent changed = DiskContent.Decode(Path, Snapshot(after) with { Prefix = new ContentPrefix(before.Length, ContentHash.Compute(Utf8.GetBytes("X\n"))) }, baseline);
        Assert.Null(changed.Append);
        AssertSameDocument(Load(after), changed.Document!);
    }

    private static TextAppend AssertAppend(TextDocument baseline, byte[] after, out TextDocument result)
    {
        TextAppend? append = Try(baseline, after, out TextDocument? appended);
        Assert.NotNull(append);
        Assert.NotNull(appended);
        AssertSameDocument(DocumentCodec.Decode(after, DiskOf(after), cancellationToken: TestContext.Current.CancellationToken).Document!, appended);
        result = appended;
        return append;
    }

    private static void AssertSameDocument(TextDocument expected, TextDocument actual)
    {
        Assert.Equal(expected.Text, actual.Text);
        Assert.Equal(expected.Encoding, actual.Encoding);
        Assert.Equal(expected.ReadOnlyReason, actual.ReadOnlyReason);
        Assert.Equal(expected.NewLineEnding, actual.NewLineEnding);
        Assert.Equal(expected.LineCount, actual.LineCount);
        Assert.Equal(expected.LineEndingCounts, actual.LineEndingCounts);
        for (int line = 1; line <= expected.LineCount; line++)
        {
            Assert.Equal(expected.GetLineText(line), actual.GetLineText(line));
            Assert.Equal(expected.GetLineEnding(line), actual.GetLineEnding(line));
        }

        Assert.Equal(expected.Disk, actual.Disk);
    }

    private static TextAppend? Try(TextDocument baseline, byte[] after, out TextDocument? document) =>
        DocumentAppend.TryDecode(baseline, after, DiskOf(after), null, out document);

    private static TextDocument Load(byte[] bytes) => DocumentCodec.Decode(bytes, DiskOf(bytes), cancellationToken: TestContext.Current.CancellationToken).Document!;

    private static DiskState DiskOf(byte[] bytes) => new(Path, ContentHash.Compute(bytes), bytes.Length, default);

    private static FileContentSnapshot Snapshot(byte[] bytes) => new(ContentHash.Compute(bytes), bytes.Length, default, bytes);

    private static DocumentEncoding EncodingFor(string id) => id switch
    {
        "utf-8-bom" => DocumentEncoding.Utf8Bom,
        "utf-16le-bom" => DocumentEncoding.Utf16LeBom,
        "utf-16be-bom" => DocumentEncoding.Utf16BeBom,
        _ => new DocumentEncoding(TextEncodingKind.Utf32LittleEndian, true),
    };

    private static byte[] Bytes(DocumentEncoding encoding, string text) => [.. encoding.Preamble, .. encoding.CreateStrict().GetBytes(text)];

    private static string LfOf(TextDocument document) =>
        string.Join('\n', Enumerable.Range(1, document.LineCount).Select(document.GetLineText));

    private static string Apply(string lfText, TextEdit edit)
    {
        string[] lines = lfText.Split('\n');
        int start = lines.Take(edit.StartLine - 1).Sum(l => l.Length + 1) + edit.StartColumn - 1;
        int end = lines.Take(edit.EndLine - 1).Sum(l => l.Length + 1) + edit.EndColumn - 1;
        return string.Concat(lfText.AsSpan(0, start), edit.Text, lfText.AsSpan(end));
    }
}
