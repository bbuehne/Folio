using System.Buffers;
using System.Text;
using Folio.Core.Text;

namespace Folio.Core.Documents;

/// <summary>Outcome of decoding file bytes.</summary>
public enum DocumentLoadStatus
{
    /// <summary>Decoded as text (see <see cref="TextDocument.IsReadOnly"/> for files that do not round-trip), or a picture (<see cref="TextDocument.IsText"/> is false).</summary>
    Loaded = 0,

    /// <summary>Looks like a binary file; refused (SPEC 4: "refuse politely, offer Open with default app").</summary>
    Binary,

    /// <summary>Larger than <see cref="DocumentLoadOptions.MaxBytes"/>; not read.</summary>
    TooLarge,
}

/// <summary>Result of <see cref="DocumentCodec.Decode"/> or <see cref="DocumentFile.LoadAsync"/>.</summary>
public sealed class DocumentLoadResult
{
    internal DocumentLoadResult(DocumentLoadStatus status, TextDocument? document, DiskState? disk)
    {
        Status = status;
        Document = document;
        Disk = disk;
    }

    public DocumentLoadStatus Status { get; }

    /// <summary>The document when <see cref="Status"/> is <see cref="DocumentLoadStatus.Loaded"/>, otherwise null.</summary>
    public TextDocument? Document { get; }

    /// <summary>Disk state of the bytes read (set for Loaded and Binary results of a file load; null when TooLarge or when decoding bytes from memory).</summary>
    public DiskState? Disk { get; }

    /// <summary>
    /// The exact bytes <see cref="DocumentFile.LoadAsync"/> read (their hash is <see cref="DiskState.Sha256"/> of <see cref="Disk"/>),
    /// so a caller can keep them (local history's opened version, ADR 0833) without a second read of the file. Null when TooLarge
    /// or when decoding bytes from memory.
    /// </summary>
    public ReadOnlyMemory<byte>? Bytes { get; internal set; }
}

/// <summary>Options for loading.</summary>
public sealed record DocumentLoadOptions
{
    /// <summary>Default hard cap: 512 MiB. .NET strings top out near 1 G chars, and the UI cannot usefully edit more.</summary>
    public const long DefaultMaxBytes = 512L * 1024 * 1024;

    /// <summary>Files larger than this are not read (<see cref="DocumentLoadStatus.TooLarge"/>).</summary>
    public long MaxBytes { get; init; } = DefaultMaxBytes;

    /// <summary>Terminator for inserted line breaks when the file has none (empty or one line). ADR 0034: LF.</summary>
    public LineEnding DefaultNewLineEnding { get; init; } = LineEnding.Lf;

    /// <summary>
    /// "Reopen with Encoding" (ADR 0220): decode with this encoding instead of detecting one. The BOM is kept only when the
    /// bytes start with this encoding's own BOM. Every other check still runs: undecodable bytes make the document read-only
    /// (lossy text), text that looks binary is refused, and a document that does not encode back to the same bytes is read-only.
    /// </summary>
    public TextEncodingKind? ForcedEncoding { get; init; }
}

/// <summary>
/// Pure byte/text conversion with exact preservation (SPEC 5.3, ADR 0016, ADR 0034): encoding and
/// binary detection, decoding, the open-time round-trip check, and encoding for save.
/// </summary>
public static class DocumentCodec
{
    /// <summary>How many leading characters the control-character heuristic samples.</summary>
    internal const int BinarySampleChars = 64 * 1024;

    private const int CompareChunkBytes = 64 * 1024;

    /// <summary>
    /// Detects the encoding of <paramref name="bytes"/>, decodes them, and checks that encoding the
    /// result gives back exactly the same bytes. Never throws for any input content. A file that is a picture by its extension
    /// (<see cref="RasterImage"/>) becomes a document without text.
    /// </summary>
    /// <param name="disk">Disk state to attach to the document, or null for bytes not from a file.</param>
    public static DocumentLoadResult Decode(
        ReadOnlySpan<byte> bytes,
        DiskState? disk = null,
        DocumentLoadOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new DocumentLoadOptions();
        cancellationToken.ThrowIfCancellationRequested();

        if (disk is not null && RasterImage.IsRasterPath(disk.Path))
        {
            // Never read as text, whatever the bytes are (ADR 0875).
            return new DocumentLoadResult(DocumentLoadStatus.Loaded, TextDocument.ForImage(disk, RasterImage.Read(bytes)), disk);
        }

        if (!TryDetectAndDecode(bytes, options.ForcedEncoding, out string text, out DocumentEncoding encoding, out ReadOnlyReason reason))
        {
            return new DocumentLoadResult(DocumentLoadStatus.Binary, null, disk);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (reason == ReadOnlyReason.None && !EncodesTo(text, encoding, bytes))
        {
            reason = ReadOnlyReason.NotRoundTrippable;
        }

        cancellationToken.ThrowIfCancellationRequested();
        TextDocument document = TextDocument.FromDecoded(text, encoding, disk, reason, options.DefaultNewLineEnding);
        return new DocumentLoadResult(DocumentLoadStatus.Loaded, document, disk);
    }

    /// <summary>
    /// Encodes a document exactly: BOM if it had one, then the text with its own terminators.
    /// Call before writing so the self-save suppressor can be armed with <see cref="EncodedDocument.Sha256"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The document is read-only (ADR 0016).</exception>
    /// <exception cref="DocumentEncodingException">A character cannot be represented in the document's encoding.</exception>
    public static EncodedDocument Encode(TextDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.IsReadOnly)
        {
            throw new InvalidOperationException(
                $"The document is read-only ({document.ReadOnlyReason}); saving it would change bytes the user never edited.");
        }

        Encoding encoding = document.Encoding.CreateStrict();
        ReadOnlySpan<byte> preamble = document.Encoding.Preamble;
        byte[] bytes;
        try
        {
            int count = encoding.GetByteCount(document.Text);
            bytes = new byte[preamble.Length + count];
            preamble.CopyTo(bytes);
            encoding.GetBytes(document.Text, bytes.AsSpan(preamble.Length));
        }
        catch (EncoderFallbackException ex)
        {
            (int line, int column) = ex.Index >= 0 && ex.Index < document.Text.Length
                ? document.PositionOf(ex.Index)
                : (0, 0);
            throw new DocumentEncodingException(
                $"Line {line}, column {column}: the text contains a character that {document.Encoding.DisplayName} cannot represent.",
                line,
                column,
                ex);
        }

        return new EncodedDocument(bytes, ContentHash.Compute(bytes));
    }

    /// <summary>
    /// Decodes <paramref name="bytes"/> exactly as the editor would show them (same encoding detection, same lossy fallback for
    /// undecodable bytes, same binary refusal) without the round-trip check or building a <see cref="TextDocument"/>. Find in
    /// Files uses it so its results match what the editor shows (ADR 0502). Never throws for any input content.
    /// </summary>
    /// <returns>False when the bytes look binary (the editor refuses them).</returns>
    internal static bool TryDecodeText(ReadOnlySpan<byte> bytes, out string text, out DocumentEncoding encoding) =>
        TryDetectAndDecode(bytes, null, out text, out encoding, out _);

    /// <summary>
    /// Detection and decoding shared by <see cref="Decode"/> and <see cref="TryDecodeText"/>: BOM (or the forced encoding),
    /// UTF-16 without a BOM when there are NUL bytes, strict UTF-8, damaged UTF-8 shown lossily, then Windows-1252 (ADR 0034).
    /// </summary>
    /// <returns>False when the bytes look binary.</returns>
    private static bool TryDetectAndDecode(
        ReadOnlySpan<byte> bytes,
        TextEncodingKind? forcedEncoding,
        out string text,
        out DocumentEncoding encoding,
        out ReadOnlyReason reason)
    {
        DocumentEncoding? detected = forcedEncoding is { } forced ? ForcedFor(bytes, forced) : DetectBom(bytes);
        reason = ReadOnlyReason.None;

        if (detected is not null)
        {
            if (!TryDecodeStrict(bytes, detected, out text))
            {
                text = Lossy(bytes, detected);
                reason = ReadOnlyReason.InvalidEncodedData;
            }
        }
        else if (bytes.Contains((byte)0))
        {
            // NUL bytes: either UTF-16 without a BOM, or binary.
            detected = DetectUtf16WithoutBom(bytes);
            if (detected is null || !TryDecodeStrict(bytes, detected, out text))
            {
                text = string.Empty;
                encoding = DocumentEncoding.Utf8;
                return false;
            }
        }
        else if (TryDecodeStrict(bytes, DocumentEncoding.Utf8, out text))
        {
            detected = DocumentEncoding.Utf8;
        }
        else if (LooksLikeDamagedUtf8(bytes))
        {
            // Valid multi-byte UTF-8 next to invalid bytes: show it as UTF-8 so the text is readable, read-only.
            detected = DocumentEncoding.Utf8;
            text = Lossy(bytes, detected);
            reason = ReadOnlyReason.InvalidEncodedData;
        }
        else
        {
            detected = DocumentEncoding.Windows1252;
            if (!TryDecodeStrict(bytes, detected, out text))
            {
                text = Lossy(bytes, detected);
                reason = ReadOnlyReason.InvalidEncodedData;
            }
        }

        encoding = detected;
        if (LooksBinary(text))
        {
            text = string.Empty;
            return false;
        }

        return true;
    }

    private static DocumentEncoding ForcedFor(ReadOnlySpan<byte> bytes, TextEncodingKind kind) =>
        kind != TextEncodingKind.Windows1252 && bytes.StartsWith(DocumentEncoding.BomFor(kind))
            ? new DocumentEncoding(kind, true)
            : new DocumentEncoding(kind, false);

    /// <summary>The encoding announced by a BOM at the start of <paramref name="bytes"/>, or null.</summary>
    internal static DocumentEncoding? DetectBom(ReadOnlySpan<byte> bytes)
    {
        // UTF-32 LE (FF FE 00 00) must be tested before UTF-16 LE (FF FE). A UTF-16 LE file whose first
        // character is U+0000 is indistinguishable; it is binary-like anyway and falls through below.
        if (bytes.StartsWith(DocumentEncoding.BomFor(TextEncodingKind.Utf32LittleEndian)) && bytes.Length % 4 == 0)
        {
            return new DocumentEncoding(TextEncodingKind.Utf32LittleEndian, true);
        }

        if (bytes.StartsWith(DocumentEncoding.BomFor(TextEncodingKind.Utf32BigEndian)))
        {
            return new DocumentEncoding(TextEncodingKind.Utf32BigEndian, true);
        }

        if (bytes.StartsWith(DocumentEncoding.BomFor(TextEncodingKind.Utf8)))
        {
            return DocumentEncoding.Utf8Bom;
        }

        if (bytes.StartsWith(DocumentEncoding.BomFor(TextEncodingKind.Utf16LittleEndian)))
        {
            return DocumentEncoding.Utf16LeBom;
        }

        if (bytes.StartsWith(DocumentEncoding.BomFor(TextEncodingKind.Utf16BigEndian)))
        {
            return DocumentEncoding.Utf16BeBom;
        }

        return null;
    }

    /// <summary>
    /// UTF-16 without a BOM is recognised only when the length is even, at least 90% of the NUL
    /// bytes sit at one parity (odd offsets for LE, even for BE), and those NULs make up at least a
    /// third of the code units, as they do for text with plenty of ASCII (Markdown punctuation,
    /// spaces, line breaks). Mostly-CJK UTF-16 without a BOM is therefore refused as binary.
    /// The caller still requires a strict decode and the binary checks to pass (ADR 0034).
    /// </summary>
    internal static DocumentEncoding? DetectUtf16WithoutBom(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 2 || bytes.Length % 2 != 0)
        {
            return null;
        }

        long even = 0;
        long odd = 0;
        for (int i = 0; i < bytes.Length; i += 2)
        {
            if (bytes[i] == 0)
            {
                even++;
            }

            if (bytes[i + 1] == 0)
            {
                odd++;
            }
        }

        long total = even + odd;
        long codeUnits = bytes.Length / 2;
        if (odd * 10 >= total * 9 && odd * 3 >= codeUnits)
        {
            return new DocumentEncoding(TextEncodingKind.Utf16LittleEndian, false);
        }

        if (even * 10 >= total * 9 && even * 3 >= codeUnits)
        {
            return new DocumentEncoding(TextEncodingKind.Utf16BigEndian, false);
        }

        return null;
    }

    /// <summary>
    /// Binary if the text contains U+0000, or if more than 2% of the first 64 Ki characters (and at
    /// least 8) are C0 control characters other than tab, LF, VT, FF, CR and ESC (ADR 0034).
    /// </summary>
    internal static bool LooksBinary(string text)
    {
        if (text.Contains('\0', StringComparison.Ordinal))
        {
            return true;
        }

        return SampleLooksBinary(text.AsSpan(0, Math.Min(text.Length, BinarySampleChars)));
    }

    /// <summary>
    /// The control-character half of <see cref="LooksBinary"/> for the first <see cref="BinarySampleChars"/> characters only
    /// (the caller passes that sample): more than 2% (and at least 8) C0 controls other than tab, LF, VT, FF, CR and ESC.
    /// </summary>
    internal static bool SampleLooksBinary(ReadOnlySpan<char> sample)
    {
        int controls = 0;
        foreach (char c in sample)
        {
            if (c < 0x20 && c is not ('\t' or '\n' or '\v' or '\f' or '\r' or '\x1B'))
            {
                controls++;
            }
        }

        return controls >= 8 && controls * 50L > sample.Length;
    }

    private static bool LooksLikeDamagedUtf8(ReadOnlySpan<byte> bytes)
    {
        while (!bytes.IsEmpty)
        {
            if (System.Text.Rune.DecodeFromUtf8(bytes, out _, out int consumed) == OperationStatus.Done && consumed > 1)
            {
                return true;
            }

            bytes = bytes[Math.Max(consumed, 1)..];
        }

        return false;
    }

    private static bool TryDecodeStrict(ReadOnlySpan<byte> bytes, DocumentEncoding encoding, out string text)
    {
        int preamble = encoding.Preamble.Length;
        try
        {
            text = encoding.CreateStrict().GetString(bytes[preamble..]);
            return true;
        }
        catch (DecoderFallbackException)
        {
            text = string.Empty;
            return false;
        }
    }

    /// <summary>
    /// Strictly decodes bytes from the middle of a file (no BOM is looked for or skipped): false when they are not a whole,
    /// valid sequence of characters in <paramref name="encoding"/> (a split UTF-8 sequence or surrogate pair, a partial code unit).
    /// </summary>
    internal static bool TryDecodeStrictWithoutPreamble(ReadOnlySpan<byte> bytes, DocumentEncoding encoding, out string text)
    {
        try
        {
            text = encoding.CreateStrict().GetString(bytes);
            return true;
        }
        catch (DecoderFallbackException)
        {
            text = string.Empty;
            return false;
        }
    }

    private static string Lossy(ReadOnlySpan<byte> bytes, DocumentEncoding encoding) =>
        encoding.CreateLossy().GetString(bytes[encoding.Preamble.Length..]);

    /// <summary>True when BOM + strict encoding of <paramref name="text"/> equals <paramref name="expected"/>, compared in chunks.</summary>
    private static bool EncodesTo(string text, DocumentEncoding encoding, ReadOnlySpan<byte> expected)
    {
        ReadOnlySpan<byte> preamble = encoding.Preamble;
        if (!expected.StartsWith(preamble))
        {
            return false;
        }

        expected = expected[preamble.Length..];
        Encoder encoder = encoding.CreateStrict().GetEncoder();
        byte[] buffer = ArrayPool<byte>.Shared.Rent(CompareChunkBytes);
        try
        {
            ReadOnlySpan<char> chars = text;
            int position = 0;
            bool completed = false;
            while (!completed)
            {
                encoder.Convert(chars, buffer, flush: true, out int charsUsed, out int bytesUsed, out completed);
                if (bytesUsed > expected.Length - position ||
                    !buffer.AsSpan(0, bytesUsed).SequenceEqual(expected.Slice(position, bytesUsed)))
                {
                    return false;
                }

                position += bytesUsed;
                chars = chars[charsUsed..];
            }

            return position == expected.Length;
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
