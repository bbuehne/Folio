using System.Buffers;
using System.Security.Cryptography;
using System.Text;

namespace Folio.Core.Documents;

/// <summary>
/// An immutable snapshot of a document's text and of everything needed to write it back exactly
/// (SPEC 5.3, ARCHITECTURE 4.2, ADR 0015).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Text"/> holds the decoded characters <em>including every original line terminator
/// verbatim</em>, so encoding it again reproduces the file byte for byte. Line structure is kept
/// explicitly as an array of line start offsets: every line ends with exactly one terminator
/// (<c>\r\n</c>, <c>\n</c> or <c>\r</c>) except the last, and line content never contains
/// <c>\r</c> or <c>\n</c>. Because the structure is explicit it is never re-derived from
/// <see cref="Text"/> after an edit: a lone CR followed by a line ending in LF stays two lines in
/// memory (as it does in Monaco) even though the characters are adjacent. Reloading such a file
/// from disk would read <c>\r\n</c> as one terminator; that is the honest content of the file.
/// </para>
/// <para>
/// Every operation returns a new snapshot; edits copy the text once per batch (O(n)). Instances
/// are safe to share between threads.
/// </para>
/// </remarks>
public sealed class TextDocument
{
    private const int HashChunkChars = 16 * 1024;

    private readonly int[] _lineStarts;

    private TextDocument(
        string text,
        int[] lineStarts,
        DocumentEncoding encoding,
        LineEnding newLineEnding,
        DiskState? disk,
        ReadOnlyReason readOnlyReason)
    {
        Text = text;
        _lineStarts = lineStarts;
        Encoding = encoding;
        NewLineEnding = newLineEnding;
        Disk = disk;
        ReadOnlyReason = readOnlyReason;
        LineEndingCounts = CountLineEndings();
    }

    /// <summary>The decoded text with all original line terminators. Does not include the BOM.</summary>
    public string Text { get; }

    /// <summary>Encoding and BOM used when saving.</summary>
    public DocumentEncoding Encoding { get; }

    /// <summary>
    /// Terminator used for line breaks the user inserts. Set at load time to the dominant terminator
    /// (<see cref="LineEndingCounts.Dominant"/>) and kept stable across edits.
    /// </summary>
    public LineEnding NewLineEnding { get; }

    /// <summary>What was last read from or written to disk, or null for a document never saved.</summary>
    public DiskState? Disk { get; }

    /// <summary>Why the document cannot be edited or saved in place (ADR 0016).</summary>
    public ReadOnlyReason ReadOnlyReason { get; }

    /// <summary>True when the file did not round-trip; the UI opens it read-only.</summary>
    public bool IsReadOnly => ReadOnlyReason != ReadOnlyReason.None;

    /// <summary>False for a picture (ADR 0875): <see cref="Text"/> is empty and stands for nothing in the file.</summary>
    public bool IsText => ReadOnlyReason != ReadOnlyReason.NotText;

    /// <summary>What the header of a picture says; null for text, and for a picture whose header cannot be read.</summary>
    public ImageInfo? Image { get; private init; }

    /// <summary>Number of lines, Monaco-style: one more than the number of terminators (an empty document has 1).</summary>
    public int LineCount => _lineStarts.Length;

    /// <summary>How many lines end with each terminator.</summary>
    public LineEndingCounts LineEndingCounts { get; }

    /// <summary>LF, CRLF, CR, Mixed or None, for the status bar.</summary>
    public LineEndingStyle LineEndingStyle => LineEndingCounts.Style;

    /// <summary>True when the last character is a line terminator (the last line is then empty).</summary>
    public bool HasTrailingNewline => LineCount > 1 && _lineStarts[^1] == Text.Length;

    /// <summary>
    /// Creates a document from text that has not come from disk (a new file, tests). Line breaks in
    /// <paramref name="text"/> are kept exactly as given.
    /// </summary>
    /// <param name="newLineEnding">Terminator for future inserted line breaks; must not be <see cref="LineEnding.None"/>.</param>
    public static TextDocument Create(string text, DocumentEncoding encoding, LineEnding newLineEnding, DiskState? disk = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(encoding);
        ValidateNewLineEnding(newLineEnding);
        return new TextDocument(text, ParseLineStarts(text), encoding, newLineEnding, disk, ReadOnlyReason.None);
    }

    /// <summary>The document of a picture file (ADR 0875): no text, read-only for good.</summary>
    internal static TextDocument ForImage(DiskState disk, ImageInfo? image) =>
        new(string.Empty, [0], DocumentEncoding.Utf8, LineEnding.Lf, disk, ReadOnlyReason.NotText) { Image = image };

    /// <summary>Builds a decoded document; the line ending for inserts is the file's dominant one, else <paramref name="fallbackNewLine"/>.</summary>
    internal static TextDocument FromDecoded(
        string text,
        DocumentEncoding encoding,
        DiskState? disk,
        ReadOnlyReason readOnlyReason,
        LineEnding fallbackNewLine)
    {
        int[] starts = ParseLineStarts(text);
        var probe = new TextDocument(text, starts, encoding, fallbackNewLine, disk, readOnlyReason);
        LineEnding dominant = probe.LineEndingCounts.Dominant(fallbackNewLine);
        return dominant == fallbackNewLine
            ? probe
            : new TextDocument(text, starts, encoding, dominant, disk, readOnlyReason);
    }

    /// <summary>
    /// The document decoding <c>prefix bytes + tail bytes</c> gives, built from <paramref name="prefix"/> (decoded from the
    /// prefix bytes) and <paramref name="tail"/> (the tail bytes decoded on their own) without decoding the prefix again
    /// (ADR 0846). Only the prefix's last line (two when it ends with a CR, whose LF may be the tail's first character) is parsed
    /// again, so the line structure is the one <see cref="ParseLineStarts"/> gives for the whole text. The caller guarantees
    /// that <paramref name="prefix"/>'s structure is the parsed one (<see cref="GetSplitCrLfOffsets"/> is empty) and that the
    /// encodings agree.
    /// </summary>
    /// <param name="reparseFromLine">The 1-based line of the result from which the lines may differ from <paramref name="prefix"/>'s.</param>
    internal static TextDocument AppendDecoded(TextDocument prefix, string tail, DiskState disk, LineEnding fallbackNewLine, out int reparseFromLine)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(tail);
        string text = string.Concat(prefix.Text, tail);
        int[] old = prefix._lineStarts;
        int keep = old.Length - 1;
        if (keep > 0 && prefix.Text.Length > 0 && prefix.Text[^1] == '\r')
        {
            keep--; // "...\r" + "\n...": the CR and the LF become one CRLF terminator
        }

        var starts = new List<int>(old.Length + 16);
        for (int i = 0; i <= keep; i++)
        {
            starts.Add(old[i]);
        }

        int position = old[keep];
        while (true)
        {
            int found = text.AsSpan(position).IndexOfAny('\r', '\n');
            if (found < 0)
            {
                break;
            }

            int index = position + found;
            if (text[index] == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
            {
                index++;
            }

            position = index + 1;
            starts.Add(position);
        }

        reparseFromLine = keep + 1;
        var probe = new TextDocument(text, [.. starts], prefix.Encoding, fallbackNewLine, disk, ReadOnlyReason.None);
        LineEnding dominant = probe.LineEndingCounts.Dominant(fallbackNewLine);
        return dominant == fallbackNewLine
            ? probe
            : new TextDocument(text, probe._lineStarts, prefix.Encoding, dominant, disk, ReadOnlyReason.None);
    }

    /// <summary>
    /// Rebuilds a snapshot exactly as it was in memory (hot exit, ADR 0080): <paramref name="text"/> with its
    /// terminators, plus the offsets where a lone CR line ending is directly followed by a line that ends in LF.
    /// Those are the only places where the in-memory line structure differs from what parsing the text would give
    /// (parsing reads <c>\r\n</c> as one terminator); see <see cref="GetSplitCrLfOffsets"/>.
    /// </summary>
    /// <exception cref="ArgumentException">An offset is out of range, not increasing, or not between a CR and an LF.</exception>
    internal static TextDocument Restore(
        string text,
        ReadOnlySpan<int> splitCrLfOffsets,
        DocumentEncoding encoding,
        LineEnding newLineEnding,
        DiskState? disk,
        ReadOnlyReason readOnlyReason)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(encoding);
        ValidateNewLineEnding(newLineEnding);
        if (!Enum.IsDefined(readOnlyReason))
        {
            throw new ArgumentOutOfRangeException(nameof(readOnlyReason), readOnlyReason, "Unknown read-only reason.");
        }

        int[] parsed = ParseLineStarts(text);
        if (splitCrLfOffsets.IsEmpty)
        {
            return new TextDocument(text, parsed, encoding, newLineEnding, disk, readOnlyReason);
        }

        var merged = new int[parsed.Length + splitCrLfOffsets.Length];
        int p = 0;
        int m = 0;
        int previous = 0;
        foreach (int offset in splitCrLfOffsets)
        {
            if (offset <= previous || offset >= text.Length || text[offset - 1] != '\r' || text[offset] != '\n')
            {
                throw new ArgumentException(
                    $"Split line offset {offset} is not increasing or does not sit between a CR and an LF.",
                    nameof(splitCrLfOffsets));
            }

            // Parsed starts never equal a split offset: parsing puts the start after the LF, not before it.
            while (p < parsed.Length && parsed[p] < offset)
            {
                merged[m++] = parsed[p++];
            }

            merged[m++] = offset;
            previous = offset;
        }

        while (p < parsed.Length)
        {
            merged[m++] = parsed[p++];
        }

        return new TextDocument(text, merged, encoding, newLineEnding, disk, readOnlyReason);
    }

    /// <summary>
    /// Offsets of line starts that parsing <see cref="Text"/> would not produce: a line that ended with a lone CR
    /// followed by a line that begins with the LF of its own terminator (ADR 0015 keeps these two lines apart).
    /// Empty for every document read from disk.
    /// </summary>
    internal int[] GetSplitCrLfOffsets()
    {
        List<int>? splits = null;
        for (int i = 1; i < _lineStarts.Length; i++)
        {
            int start = _lineStarts[i];
            if (start < Text.Length && Text[start] == '\n' && Text[start - 1] == '\r')
            {
                (splits ??= []).Add(start);
            }
        }

        return splits is null ? [] : [.. splits];
    }

    /// <summary>The content of a line without its terminator.</summary>
    /// <param name="lineNumber">1-based line number.</param>
    public ReadOnlySpan<char> GetLineContent(int lineNumber)
    {
        int index = LineIndex(lineNumber);
        int start = _lineStarts[index];
        return Text.AsSpan(start, ContentEnd(index) - start);
    }

    /// <summary>The content of a line without its terminator, as a string.</summary>
    public string GetLineText(int lineNumber) => GetLineContent(lineNumber).ToString();

    /// <summary>The terminator of a line (<see cref="LineEnding.None"/> for the last line).</summary>
    /// <param name="lineNumber">1-based line number.</param>
    public LineEnding GetLineEnding(int lineNumber) => EndingAt(LineIndex(lineNumber));

    /// <summary>Returns a copy whose disk state is <paramref name="disk"/> (after a save or Save As).</summary>
    public TextDocument WithDisk(DiskState disk)
    {
        ArgumentNullException.ThrowIfNull(disk);
        return new TextDocument(Text, _lineStarts, Encoding, NewLineEnding, disk, ReadOnlyReason) { Image = Image };
    }

    /// <summary>
    /// Applies a batch of edits (ADR 0015). All ranges refer to <em>this</em> snapshot, must be
    /// valid and must not overlap; insertions at the same position are applied in the order given.
    /// Terminators outside the edited ranges are untouched; line breaks in inserted text become
    /// <see cref="NewLineEnding"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The document is read-only.</exception>
    /// <exception cref="ArgumentException">A range is out of bounds, reversed, or overlaps another.</exception>
    public TextDocument ApplyEdits(IReadOnlyList<TextEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(edits);
        ThrowIfReadOnly();
        if (edits.Count == 0)
        {
            return this;
        }

        var resolved = new ResolvedEdit[edits.Count];
        long removed = 0;
        long inserted = 0;
        for (int i = 0; i < edits.Count; i++)
        {
            TextEdit edit = edits[i] ?? throw new ArgumentException($"Edit {i} is null.", nameof(edits));
            if (edit.Text is null)
            {
                throw new ArgumentException($"Edit {i} has null text.", nameof(edits));
            }

            int start = OffsetOf(edit.StartLine, edit.StartColumn, i, "start");
            int end = OffsetOf(edit.EndLine, edit.EndColumn, i, "end");
            if (end < start)
            {
                throw new ArgumentException(
                    $"Edit {i} ends ({edit.EndLine}:{edit.EndColumn}) before it starts ({edit.StartLine}:{edit.StartColumn}).",
                    nameof(edits));
            }

            resolved[i] = new ResolvedEdit(start, end, edit.Text, i);
            removed += end - start;
            inserted += edit.Text.Length;
        }

        Array.Sort(resolved, static (a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.Order.CompareTo(b.Order));
        for (int i = 1; i < resolved.Length; i++)
        {
            if (resolved[i].Start < resolved[i - 1].End)
            {
                throw new ArgumentException(
                    $"Edits {resolved[i - 1].Order} and {resolved[i].Order} overlap.", nameof(edits));
            }
        }

        // A CR or LF inserted as one char may become two (CRLF): reserve for the worst case, capped.
        long estimate = Text.Length - removed + (inserted * 2);
        var builder = new StringBuilder((int)Math.Clamp(estimate, 16, Array.MaxLength));
        var starts = new List<int>(_lineStarts.Length + 16) { 0 };
        string eol = NewLineEnding.ToText();
        int source = 0;
        int nextLine = 1;

        foreach (ResolvedEdit edit in resolved)
        {
            CopyOriginal(builder, starts, source, edit.Start, ref nextLine);
            AppendInserted(builder, starts, edit.Text, eol);
            source = edit.End;

            // Line starts inside the replaced range, or exactly at its end, are consumed by the edit.
            while (nextLine < _lineStarts.Length && _lineStarts[nextLine] <= source)
            {
                nextLine++;
            }
        }

        CopyOriginal(builder, starts, source, Text.Length, ref nextLine);
        return new TextDocument(builder.ToString(), [.. starts], Encoding, NewLineEnding, Disk, ReadOnlyReason.None);
    }

    /// <summary>
    /// Explicit "Change line endings" command: every terminator becomes <paramref name="ending"/>,
    /// and it becomes <see cref="NewLineEnding"/>. The trailing-newline state is kept.
    /// </summary>
    /// <exception cref="InvalidOperationException">The document is read-only.</exception>
    public TextDocument WithLineEndings(LineEnding ending)
    {
        ValidateNewLineEnding(ending);
        ThrowIfReadOnly();

        string eol = ending.ToText();
        var builder = new StringBuilder(Text.Length + LineEndingCounts.Total);
        var starts = new int[_lineStarts.Length];
        for (int i = 0; i < _lineStarts.Length; i++)
        {
            starts[i] = builder.Length;
            int start = _lineStarts[i];
            builder.Append(Text, start, ContentEnd(i) - start);
            if (i < _lineStarts.Length - 1)
            {
                builder.Append(eol);
            }
        }

        return new TextDocument(builder.ToString(), starts, Encoding, ending, Disk, ReadOnlyReason.None);
    }

    /// <summary>
    /// Explicit "Change encoding" / "Save with encoding" command. The text is kept; it is encoded
    /// with <paramref name="encoding"/> on the next save. On a read-only document this is the
    /// explicit conversion ADR 0016 allows: the result is editable, and the replacement characters
    /// that stand for undecodable bytes are written as U+FFFD. Characters the new encoding cannot
    /// represent make the save fail with <see cref="DocumentEncodingException"/>; nothing is lost silently.
    /// </summary>
    public TextDocument ConvertEncoding(DocumentEncoding encoding)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        EncodingFitReport report = FindUnrepresentable(encoding);
        if (!report.Fits)
        {
            throw new DocumentEncodingException(report.Describe(encoding), report);
        }

        return new TextDocument(Text, _lineStarts, encoding, NewLineEnding, Disk, ReadOnlyReason.None);
    }

    /// <summary>Like <see cref="ConvertEncoding"/> but reports a refusal as a value; nothing changes on a refusal.</summary>
    public bool TryConvertEncoding(DocumentEncoding encoding, out TextDocument? converted, out EncodingFitReport report)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        report = FindUnrepresentable(encoding);
        converted = report.Fits ? new TextDocument(Text, _lineStarts, encoding, NewLineEnding, Disk, ReadOnlyReason.None) : null;
        return report.Fits;
    }

    /// <summary>
    /// Finds the characters <paramref name="encoding"/> cannot write: for the Unicode encodings only lone surrogates; for
    /// Windows-1252 every character outside its 256. Cheap when the whole text fits (one counting pass).
    /// </summary>
    /// <param name="encoding">The target encoding.</param>
    /// <param name="maxDistinct">How many distinct characters to list in the report.</param>
    public EncodingFitReport FindUnrepresentable(DocumentEncoding encoding, int maxDistinct = 8)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxDistinct, 1);
        Encoding strict = encoding.CreateStrict();
        try
        {
            _ = strict.GetByteCount(Text);
            return new EncodingFitReport(0, [], 0);
        }
        catch (EncoderFallbackException)
        {
            // Fall through to find which characters.
        }

        var fits = new Dictionary<int, bool>();
        var found = new Dictionary<int, (int Index, int Count)>();
        var order = new List<int>();
        int total = 0;
        ReadOnlySpan<char> text = Text;
        for (int i = 0; i < text.Length;)
        {
            char c = text[i];
            if (c < 0x80)
            {
                i++;
                continue;
            }

            int key;
            int length;
            bool ok;
            if (Rune.DecodeFromUtf16(text[i..], out Rune rune, out int consumed) == OperationStatus.Done)
            {
                key = rune.Value;
                length = consumed;
                if (!fits.TryGetValue(key, out ok))
                {
                    try
                    {
                        _ = strict.GetByteCount(text.Slice(i, length));
                        ok = true;
                    }
                    catch (EncoderFallbackException)
                    {
                        ok = false;
                    }

                    fits[key] = ok;
                }
            }
            else
            {
                key = c; // a lone surrogate: no encoding can write it
                length = 1;
                ok = false;
            }

            if (!ok)
            {
                total++;
                if (found.TryGetValue(key, out (int Index, int Count) entry))
                {
                    found[key] = (entry.Index, entry.Count + 1);
                }
                else
                {
                    found[key] = (i, 1);
                    order.Add(key);
                }
            }

            i += length;
        }

        var characters = new List<UnrepresentableCharacter>(Math.Min(order.Count, maxDistinct));
        foreach (int key in order.Take(maxDistinct))
        {
            (int index, int count) = found[key];
            (int line, int column) = PositionOf(index);
            characters.Add(new UnrepresentableCharacter(line, column, Text.Substring(index, key > 0xFFFF ? 2 : 1), key, count));
        }

        return new EncodingFitReport(total, characters, order.Count);
    }

    /// <summary>
    /// SHA-256 (lowercase hex) of the UTF-8 encoding of the text with every terminator written as
    /// <c>\n</c>: the value the page computes over <c>model.getValue()</c> for <c>doc.flush</c>
    /// (ADR 0015). Lone surrogates are encoded as U+FFFD, as the browser's <c>TextEncoder</c> does.
    /// </summary>
    public string ComputeLfNormalizedSha256()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Encoder encoder = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false).GetEncoder();
        byte[] buffer = ArrayPool<byte>.Shared.Rent(System.Text.Encoding.UTF8.GetMaxByteCount(HashChunkChars));
        try
        {
            for (int i = 0; i < _lineStarts.Length; i++)
            {
                int start = _lineStarts[i];
                AppendUtf8(hash, encoder, Text.AsSpan(start, ContentEnd(i) - start), buffer, flush: false);
                if (i < _lineStarts.Length - 1)
                {
                    AppendUtf8(hash, encoder, "\n", buffer, flush: false);
                }
            }

            AppendUtf8(hash, encoder, ReadOnlySpan<char>.Empty, buffer, flush: true);
            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Converts a character offset in <see cref="Text"/> to a 1-based line and column.</summary>
    internal (int Line, int Column) PositionOf(int offset)
    {
        int index = Array.BinarySearch(_lineStarts, offset);
        if (index < 0)
        {
            index = ~index - 1;
        }

        return (index + 1, offset - _lineStarts[index] + 1);
    }

    private static void AppendUtf8(IncrementalHash hash, Encoder encoder, ReadOnlySpan<char> chars, byte[] buffer, bool flush)
    {
        do
        {
            ReadOnlySpan<char> chunk = chars.Length > HashChunkChars ? chars[..HashChunkChars] : chars;
            bool last = chunk.Length == chars.Length;
            encoder.Convert(chunk, buffer, flush && last, out int used, out int written, out _);
            hash.AppendData(buffer, 0, written);
            chars = chars[used..];
        }
        while (!chars.IsEmpty);
    }

    private static void ValidateNewLineEnding(LineEnding ending)
    {
        if (ending is not (LineEnding.Lf or LineEnding.CrLf or LineEnding.Cr))
        {
            throw new ArgumentOutOfRangeException(nameof(ending), ending, "A line ending for line breaks must be LF, CRLF or CR.");
        }
    }

    private static int[] ParseLineStarts(string text)
    {
        var starts = new List<int> { 0 };
        int position = 0;
        while (true)
        {
            int found = text.AsSpan(position).IndexOfAny('\r', '\n');
            if (found < 0)
            {
                break;
            }

            int index = position + found;
            if (text[index] == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
            {
                index++;
            }

            position = index + 1;
            starts.Add(position);
        }

        return [.. starts];
    }

    private static void AppendInserted(StringBuilder builder, List<int> starts, string text, string eol)
    {
        int segmentStart = 0;
        while (true)
        {
            int found = text.AsSpan(segmentStart).IndexOfAny('\r', '\n');
            if (found < 0)
            {
                break;
            }

            int index = segmentStart + found;
            builder.Append(text, segmentStart, index - segmentStart);
            builder.Append(eol);
            starts.Add(builder.Length);
            if (text[index] == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
            {
                index++;
            }

            segmentStart = index + 1;
        }

        builder.Append(text, segmentStart, text.Length - segmentStart);
    }

    private void CopyOriginal(StringBuilder builder, List<int> starts, int from, int to, ref int nextLine)
    {
        int shift = builder.Length - from;
        while (nextLine < _lineStarts.Length && _lineStarts[nextLine] <= to)
        {
            if (_lineStarts[nextLine] > from)
            {
                starts.Add(_lineStarts[nextLine] + shift);
            }

            nextLine++;
        }

        builder.Append(Text, from, to - from);
    }

    private void ThrowIfReadOnly()
    {
        if (IsReadOnly)
        {
            throw new InvalidOperationException($"The document is read-only ({ReadOnlyReason}).");
        }
    }

    private int LineIndex(int lineNumber)
    {
        if (lineNumber < 1 || lineNumber > _lineStarts.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(lineNumber), lineNumber, $"Line must be between 1 and {_lineStarts.Length}.");
        }

        return lineNumber - 1;
    }

    private int OffsetOf(int line, int column, int editIndex, string which)
    {
        if (line < 1 || line > _lineStarts.Length)
        {
            throw new ArgumentException(
                $"Edit {editIndex} {which} line {line} is outside 1..{_lineStarts.Length}.", "edits");
        }

        int index = line - 1;
        int start = _lineStarts[index];
        int length = ContentEnd(index) - start;
        if (column < 1 || column > length + 1)
        {
            throw new ArgumentException(
                $"Edit {editIndex} {which} column {column} is outside 1..{length + 1} on line {line}.", "edits");
        }

        return start + column - 1;
    }

    private int ContentEnd(int index) => index == _lineStarts.Length - 1
        ? Text.Length
        : _lineStarts[index + 1] - EndingAt(index) switch
        {
            LineEnding.CrLf => 2,
            _ => 1,
        };

    private LineEnding EndingAt(int index)
    {
        if (index == _lineStarts.Length - 1)
        {
            return LineEnding.None;
        }

        int sliceEnd = _lineStarts[index + 1];
        if (Text[sliceEnd - 1] == '\r')
        {
            return LineEnding.Cr;
        }

        return sliceEnd - 2 >= _lineStarts[index] && Text[sliceEnd - 2] == '\r' ? LineEnding.CrLf : LineEnding.Lf;
    }

    private LineEndingCounts CountLineEndings()
    {
        int lf = 0;
        int crlf = 0;
        int cr = 0;
        for (int i = 0; i < _lineStarts.Length - 1; i++)
        {
            switch (EndingAt(i))
            {
                case LineEnding.Lf:
                    lf++;
                    break;
                case LineEnding.CrLf:
                    crlf++;
                    break;
                default:
                    cr++;
                    break;
            }
        }

        return new LineEndingCounts(lf, crlf, cr);
    }

    private readonly record struct ResolvedEdit(int Start, int End, string Text, int Order);
}
