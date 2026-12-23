using System.Text;
using Folio.Core.Documents;
using Xunit;

namespace Folio.Core.Tests.Documents;

/// <summary>
/// Putting one change back from an older version (folio-d64.5, ADR 0868): the edits the page's diff view sends for each shape of
/// change (diffHunks.ts; the ranges are the ones diffHistory.spec.ts checks) leave every other line's terminator, the encoding, the
/// byte order mark and the end of the file as they were, byte for byte.
/// </summary>
public sealed class RevertedChangeTests
{
    public static TheoryData<string, string, TextEdit, string> Cases => new()
    {
        // shape, the file now, the revert, the file after it
        { "changed line, CRLF", "one\r\nTWO\r\nthree\r\n", new TextEdit(2, 1, 2, 4, "two"), "one\r\ntwo\r\nthree\r\n" },
        { "changed line, mixed", "one\nTWO\r\nthree\rfour", new TextEdit(2, 1, 2, 4, "two"), "one\ntwo\r\nthree\rfour" },
        { "first line", "ONE\r\ntwo\nthree\n", new TextEdit(1, 1, 1, 4, "one"), "one\r\ntwo\nthree\n" },
        { "last line without a newline", "a\nb\r\nLAST", new TextEdit(3, 1, 3, 5, "last"), "a\nb\r\nlast" },
        { "removed line put back in the middle", "a\nb\r\nc\r\n", new TextEdit(2, 1, 2, 1, "X\n"), "a\nX\r\nb\r\nc\r\n" },
        { "removed first line put back", "a\nb\r\nc\r\n", new TextEdit(1, 1, 1, 1, "X\n"), "X\r\na\nb\r\nc\r\n" },
        { "removed last line put back", "a\nb\r\nc", new TextEdit(3, 2, 3, 2, "\nX"), "a\nb\r\nc\r\nX" },
        { "added line removed", "a\nNEW\r\nb\r\nc", new TextEdit(2, 1, 3, 1, ""), "a\nb\r\nc" },
        { "added final newline removed", "a\nb\r\nc\r\n", new TextEdit(3, 2, 4, 1, ""), "a\nb\r\nc" },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void A_reverted_change_leaves_every_other_byte_as_it_was(string shape, string now, TextEdit revert, string expected)
    {
        foreach (DocumentEncoding encoding in new[] { DocumentEncoding.Utf8, DocumentEncoding.Utf8Bom })
        {
            // CRLF for new breaks whatever the text holds, so a terminator that is rewritten shows.
            TextDocument document = TextDocument.Create(now, encoding, LineEnding.CrLf);

            byte[] saved = DocumentCodec.Encode(document.ApplyEdits([revert])).Bytes.ToArray();

            byte[] bom = encoding.HasBom ? [0xEF, 0xBB, 0xBF] : [];
            Assert.True(saved.AsSpan().SequenceEqual([.. bom, .. Encoding.UTF8.GetBytes(expected)]), $"{shape}, {encoding.DisplayName}: {Encoding.UTF8.GetString(saved)}");
        }
    }

    [Fact]
    public void Text_the_encoding_cannot_hold_is_refused_when_saving_never_written_as_something_else()
    {
        TextDocument document = TextDocument.Create("a\nb\n", DocumentEncoding.Windows1252, LineEnding.Lf);

        TextDocument reverted = document.ApplyEdits([new TextEdit(2, 1, 2, 2, "\u65E5")]);

        Assert.Throws<DocumentEncodingException>(() => DocumentCodec.Encode(reverted));
    }
}
