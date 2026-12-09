using System.Text;

namespace Folio.Core.Documents;

/// <summary>The character encodings Folio reads and writes (ADR 0034).</summary>
public enum TextEncodingKind
{
    Utf8 = 0,
    Utf16LittleEndian,
    Utf16BigEndian,
    Utf32LittleEndian,
    Utf32BigEndian,

    /// <summary>Fallback for files that are not valid UTF-8 and have no BOM (ADR 0034). Never has a BOM.</summary>
    Windows1252,
}

/// <summary>
/// A document's encoding and whether the file starts with a byte order mark. Both are preserved
/// on save (SPEC 5.3). Immutable; compare with <c>==</c>.
/// </summary>
public sealed record DocumentEncoding
{
    private const int Windows1252CodePage = 1252;

    private static readonly byte[] Utf8Preamble = [0xEF, 0xBB, 0xBF];
    private static readonly byte[] Utf16LePreamble = [0xFF, 0xFE];
    private static readonly byte[] Utf16BePreamble = [0xFE, 0xFF];
    private static readonly byte[] Utf32LePreamble = [0xFF, 0xFE, 0x00, 0x00];
    private static readonly byte[] Utf32BePreamble = [0x00, 0x00, 0xFE, 0xFF];

    /// <exception cref="ArgumentException"><paramref name="kind"/> is Windows-1252 and <paramref name="hasBom"/> is true.</exception>
    public DocumentEncoding(TextEncodingKind kind, bool hasBom)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown encoding.");
        }

        if (kind == TextEncodingKind.Windows1252 && hasBom)
        {
            throw new ArgumentException("Windows-1252 has no byte order mark.", nameof(hasBom));
        }

        Kind = kind;
        HasBom = hasBom;
    }

    public static DocumentEncoding Utf8 { get; } = new(TextEncodingKind.Utf8, false);
    public static DocumentEncoding Utf8Bom { get; } = new(TextEncodingKind.Utf8, true);
    public static DocumentEncoding Utf16LeBom { get; } = new(TextEncodingKind.Utf16LittleEndian, true);
    public static DocumentEncoding Utf16BeBom { get; } = new(TextEncodingKind.Utf16BigEndian, true);
    public static DocumentEncoding Windows1252 { get; } = new(TextEncodingKind.Windows1252, false);

    public TextEncodingKind Kind { get; }

    public bool HasBom { get; }

    /// <summary>Lowercase identifier: <c>utf-8</c>, <c>utf-16le</c>, <c>utf-16be</c>, <c>utf-32le</c>, <c>utf-32be</c>, <c>windows-1252</c>.</summary>
    public string Name => Kind switch
    {
        TextEncodingKind.Utf8 => "utf-8",
        TextEncodingKind.Utf16LittleEndian => "utf-16le",
        TextEncodingKind.Utf16BigEndian => "utf-16be",
        TextEncodingKind.Utf32LittleEndian => "utf-32le",
        TextEncodingKind.Utf32BigEndian => "utf-32be",
        TextEncodingKind.Windows1252 => "windows-1252",
        _ => throw new InvalidOperationException("Unknown encoding."),
    };

    /// <summary>Status bar text, for example "UTF-8 with BOM" or "UTF-16 LE".</summary>
    public string DisplayName
    {
        get
        {
            string baseName = Kind switch
            {
                TextEncodingKind.Utf8 => "UTF-8",
                TextEncodingKind.Utf16LittleEndian => "UTF-16 LE",
                TextEncodingKind.Utf16BigEndian => "UTF-16 BE",
                TextEncodingKind.Utf32LittleEndian => "UTF-32 LE",
                TextEncodingKind.Utf32BigEndian => "UTF-32 BE",
                TextEncodingKind.Windows1252 => "Windows-1252",
                _ => throw new InvalidOperationException("Unknown encoding."),
            };

            // UTF-8 is the only encoding where "no BOM" is the norm; for UTF-16/32 flag the unusual case.
            return Kind switch
            {
                TextEncodingKind.Utf8 => HasBom ? baseName + " with BOM" : baseName,
                TextEncodingKind.Windows1252 => baseName,
                _ => HasBom ? baseName : baseName + " (no BOM)",
            };
        }
    }

    /// <summary>The BOM bytes written before the text, or empty when <see cref="HasBom"/> is false.</summary>
    public ReadOnlySpan<byte> Preamble => HasBom ? BomFor(Kind) : ReadOnlySpan<byte>.Empty;

    public override string ToString() => DisplayName;

    internal static ReadOnlySpan<byte> BomFor(TextEncodingKind kind) => kind switch
    {
        TextEncodingKind.Utf8 => Utf8Preamble,
        TextEncodingKind.Utf16LittleEndian => Utf16LePreamble,
        TextEncodingKind.Utf16BigEndian => Utf16BePreamble,
        TextEncodingKind.Utf32LittleEndian => Utf32LePreamble,
        TextEncodingKind.Utf32BigEndian => Utf32BePreamble,
        _ => ReadOnlySpan<byte>.Empty,
    };

    /// <summary>
    /// An encoding that throws on invalid input in both directions (decoder and encoder exception
    /// fallbacks) and emits no preamble of its own; the BOM is handled separately.
    /// </summary>
    internal Encoding CreateStrict() => Kind switch
    {
        TextEncodingKind.Utf8 => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
        TextEncodingKind.Utf16LittleEndian => new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true),
        TextEncodingKind.Utf16BigEndian => new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: true),
        TextEncodingKind.Utf32LittleEndian => new UTF32Encoding(bigEndian: false, byteOrderMark: false, throwOnInvalidCharacters: true),
        TextEncodingKind.Utf32BigEndian => new UTF32Encoding(bigEndian: true, byteOrderMark: false, throwOnInvalidCharacters: true),
        TextEncodingKind.Windows1252 => GetCodePage(EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback),
        _ => throw new InvalidOperationException("Unknown encoding."),
    };

    /// <summary>An encoding that substitutes U+FFFD for invalid input; used only for read-only display.</summary>
    internal Encoding CreateLossy() => Kind switch
    {
        TextEncodingKind.Utf8 => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false),
        TextEncodingKind.Utf16LittleEndian => new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: false),
        TextEncodingKind.Utf16BigEndian => new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: false),
        TextEncodingKind.Utf32LittleEndian => new UTF32Encoding(bigEndian: false, byteOrderMark: false, throwOnInvalidCharacters: false),
        TextEncodingKind.Utf32BigEndian => new UTF32Encoding(bigEndian: true, byteOrderMark: false, throwOnInvalidCharacters: false),
        TextEncodingKind.Windows1252 => GetCodePage(EncoderFallback.ReplacementFallback, new DecoderReplacementFallback("�")),
        _ => throw new InvalidOperationException("Unknown encoding."),
    };

    private static Encoding GetCodePage(EncoderFallback encoderFallback, DecoderFallback decoderFallback) =>
        CodePagesEncodingProvider.Instance.GetEncoding(Windows1252CodePage, encoderFallback, decoderFallback)
        ?? throw new InvalidOperationException("Windows-1252 is not available from CodePagesEncodingProvider.");
}
