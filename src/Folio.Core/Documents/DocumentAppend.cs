using System.Text;
using Folio.Core.Text;
using Folio.Core.Watching;

namespace Folio.Core.Documents;

/// <summary>
/// A file that only grew at its end, decoded without decoding the old part again (ADR 0846): <see cref="Base"/> is the document
/// the old bytes were decoded to, and <see cref="PageEdits"/> turn its lines into the new document's lines.
/// </summary>
/// <param name="Base">The document decoded from the old bytes (the buffer the append was detected against).</param>
/// <param name="PageEdits">
/// Edits in Monaco coordinates against <paramref name="Base"/>'s LF view (as <see cref="LineDiff.ComputeEdits"/> gives them):
/// one insertion at the end in the usual case, or none when the new bytes only completed a line break (a CR the LF of a CRLF
/// followed), so the lines are the same.
/// </param>
/// <param name="AppendedBytes">How many bytes were added.</param>
public sealed record TextAppend(TextDocument Base, IReadOnlyList<TextEdit> PageEdits, long AppendedBytes);

/// <summary>
/// Append-aware decoding of a growing file (ADR 0846). When the new bytes are the old bytes plus more, only the added bytes are
/// decoded, and the result is exactly the document <see cref="DocumentCodec.Decode"/> gives for the whole file. Anything this
/// cannot prove (a different prefix, a truncation, an encoding whose detection depends on the whole file, a split character,
/// text that would make the file look binary) returns null, and the caller decodes the whole file as before.
/// </summary>
public static class DocumentAppend
{
    /// <summary>
    /// Decodes <paramref name="bytes"/> as <paramref name="baseDocument"/> plus the bytes added after it, or returns null when
    /// that is not provably the same as decoding all of <paramref name="bytes"/>.
    /// </summary>
    /// <param name="baseDocument">
    /// The document decoded from the file's earlier bytes, whose <see cref="TextDocument.Disk"/> gives their length and SHA-256.
    /// It must be what decoding those bytes gives (an unedited buffer); the prefix hash is checked here.
    /// </param>
    /// <param name="bytes">The whole file now.</param>
    /// <param name="disk">The new disk state (hash, length and time of <paramref name="bytes"/>).</param>
    /// <param name="options">The load options the whole-file decode would use.</param>
    /// <param name="document">The decoded document (its <see cref="TextDocument.Disk"/> is <paramref name="disk"/>).</param>
    /// <returns>The append, or null (then <paramref name="document"/> is null).</returns>
    public static TextAppend? TryDecode(
        TextDocument baseDocument,
        ReadOnlySpan<byte> bytes,
        DiskState disk,
        DocumentLoadOptions? options,
        out TextDocument? document) =>
        TryDecode(baseDocument, bytes, disk, options, knownPrefix: null, out document);

    /// <summary>
    /// As above, with the SHA-256 of the first bytes of <paramref name="bytes"/> when the caller already has it (the change
    /// monitor computes it in the same pass as the whole file's hash, <see cref="FileContentSnapshot.Prefix"/>,
    /// folio-a0n.5). It is used only when its length is the base's length; otherwise the old part is hashed here.
    /// </summary>
    /// <param name="baseDocument">The document decoded from the file's earlier bytes (see the overload above).</param>
    /// <param name="bytes">The whole file now.</param>
    /// <param name="disk">The new disk state.</param>
    /// <param name="options">The load options the whole-file decode would use.</param>
    /// <param name="knownPrefix">The SHA-256 of exactly the first <see cref="ContentPrefix.Length"/> bytes of <paramref name="bytes"/>, or null.</param>
    /// <param name="document">The decoded document, or null.</param>
    public static TextAppend? TryDecode(
        TextDocument baseDocument,
        ReadOnlySpan<byte> bytes,
        DiskState disk,
        DocumentLoadOptions? options,
        ContentPrefix? knownPrefix,
        out TextDocument? document)
    {
        ArgumentNullException.ThrowIfNull(baseDocument);
        ArgumentNullException.ThrowIfNull(disk);
        options ??= new DocumentLoadOptions();
        document = null;
        if (baseDocument.IsReadOnly
            || baseDocument.Disk is not { } previous
            || options.ForcedEncoding is not null
            || bytes.Length > options.MaxBytes
            || previous.Length < 0
            || bytes.Length <= previous.Length)
        {
            return null; // not a growth, or not something whose old bytes are known
        }

        // Only encodings whose detection the old bytes already settle: any BOM (the BOM is in the old bytes; UTF-32 LE also
        // depends on the length, which DetectBom checks), or UTF-8 without one. Windows-1252 and UTF-16 without a BOM are chosen
        // from the whole content, so new bytes can change the choice.
        DocumentEncoding encoding = baseDocument.Encoding;
        DocumentEncoding? bom = DocumentCodec.DetectBom(bytes);
        bool sameDetection = encoding.HasBom
            ? encoding.Equals(bom)
            : encoding.Kind == TextEncodingKind.Utf8 && bom is null;
        if (!sameDetection)
        {
            return null;
        }

        int prefixLength = (int)previous.Length;
        if (prefixLength < encoding.Preamble.Length)
        {
            return null;
        }

        // The old bytes must be exactly the ones the base was decoded from: a same-length rewrite, an edit in the middle plus
        // growth, or a replaced file all fail here. The monitor's prefix hash is of exactly these bytes when its length matches.
        string prefixSha256 = knownPrefix is { } known && known.Length == prefixLength
            ? known.Sha256
            : ContentHash.Compute(bytes[..prefixLength]);
        if (!string.Equals(prefixSha256, previous.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // The structure of the base must be the parsed one (a buffer that was saved with a lone CR before a CRLF line keeps the
        // two lines apart in memory; decoding the file would not).
        if (baseDocument.GetSplitCrLfOffsets().Length > 0)
        {
            return null;
        }

        ReadOnlySpan<byte> added = bytes[prefixLength..];
        int unit = encoding.Kind switch
        {
            TextEncodingKind.Utf16LittleEndian or TextEncodingKind.Utf16BigEndian => 2,
            TextEncodingKind.Utf32LittleEndian or TextEncodingKind.Utf32BigEndian => 4,
            _ => 1,
        };

        if (added.Length % unit != 0
            || (!encoding.HasBom && added.Contains((byte)0)) // a NUL makes detection look for UTF-16 without a BOM
            || !DocumentCodec.TryDecodeStrictWithoutPreamble(added, encoding, out string tail)
            || tail.Length == 0
            || tail.Contains('\0', StringComparison.Ordinal))
        {
            return null; // a character split at the end (the writer is mid-way), invalid bytes, or binary-looking text
        }

        if (baseDocument.Text.Length < DocumentCodec.BinarySampleChars)
        {
            // The binary check samples the first characters; the new ones may be among them.
            int fromTail = Math.Min(tail.Length, DocumentCodec.BinarySampleChars - baseDocument.Text.Length);
            if (DocumentCodec.SampleLooksBinary(string.Concat(baseDocument.Text, tail.AsSpan(0, fromTail))))
            {
                return null;
            }
        }

        // Strict decoding of a valid prefix that ends on a character boundary plus a valid tail is the strict decoding of the
        // whole, and a strict decode of a Unicode encoding encodes back to the same bytes, so the result is editable as the
        // whole-file decode would be.
        TextDocument result = TextDocument.AppendDecoded(baseDocument, tail, disk, options.DefaultNewLineEnding, out int reparseFromLine);
        document = result;
        return new TextAppend(baseDocument, PageEditsFor(baseDocument, result, reparseFromLine), added.Length);
    }

    /// <summary>
    /// The page edits from <paramref name="from"/> to <paramref name="to"/>, whose lines before <paramref name="firstLine"/> are
    /// the same: the LF text of the remaining lines is compared, and what follows their common start is replaced.
    /// </summary>
    private static IReadOnlyList<TextEdit> PageEditsFor(TextDocument from, TextDocument to, int firstLine)
    {
        string oldTail = LfLines(from, firstLine);
        string newTail = LfLines(to, firstLine);
        int common = oldTail.AsSpan().CommonPrefixLength(newTail);
        if (common == oldTail.Length && common == newTail.Length)
        {
            return [];
        }

        // Where the common part ends in from's lines.
        int line = firstLine;
        int column = 1;
        for (int i = 0; i < common; i++)
        {
            if (oldTail[i] == '\n')
            {
                line++;
                column = 1;
            }
            else
            {
                column++;
            }
        }

        int endLine = from.LineCount;
        int endColumn = from.GetLineContent(endLine).Length + 1;
        return [new TextEdit(line, column, endLine, endColumn, newTail[common..])];
    }

    private static string LfLines(TextDocument document, int firstLine)
    {
        var builder = new StringBuilder();
        for (int line = firstLine; line <= document.LineCount; line++)
        {
            if (line > firstLine)
            {
                builder.Append('\n');
            }

            builder.Append(document.GetLineContent(line));
        }

        return builder.ToString();
    }
}
