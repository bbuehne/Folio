namespace Folio.Core.Documents;

/// <summary>
/// What Folio last read from or wrote to disk for a document: used by change detection to tell
/// external edits from its own saves (SPEC 5.4, ARCHITECTURE 4.2).
/// </summary>
/// <param name="Path">Full path of the file as the user opened it (a symlink stays the symlink path).</param>
/// <param name="Sha256">SHA-256 of the exact bytes, 64 lowercase hex characters (<see cref="Text.ContentHash"/>).</param>
/// <param name="Length">Size in bytes.</param>
/// <param name="LastWriteTimeUtc">Last write time reported by the file system after the read or write.</param>
public sealed record DiskState(string Path, string Sha256, long Length, DateTime LastWriteTimeUtc);

/// <summary>Why a document is open read-only (ADR 0016). <see cref="None"/> means editable.</summary>
public enum ReadOnlyReason
{
    None = 0,

    /// <summary>The bytes are not valid in the detected encoding; the text shows U+FFFD where they were.</summary>
    InvalidEncodedData,

    /// <summary>The text decoded, but encoding it again would not give back the same bytes.</summary>
    NotRoundTrippable,

    /// <summary>
    /// The file is a picture (<see cref="RasterImage"/>, ADR 0875): the document has no text, and there is nothing to edit, encode
    /// or save. <see cref="TextDocument.Image"/> says what is known about it.
    /// </summary>
    NotText,
}

/// <summary>
/// One replacement in Monaco's coordinate system (ADR 0015): 1-based lines, 1-based columns in
/// UTF-16 code units, end exclusive. A column may be at most the line's length plus one; the range
/// cannot point inside a line terminator, so to remove a line break the range ends at column 1 of
/// the next line. Line breaks in <paramref name="Text"/> (<c>\r\n</c>, <c>\n</c> or <c>\r</c>)
/// become the document's <see cref="TextDocument.NewLineEnding"/>.
/// </summary>
public sealed record TextEdit(int StartLine, int StartColumn, int EndLine, int EndColumn, string Text)
{
    /// <summary>An insertion at a position.</summary>
    public static TextEdit Insert(int line, int column, string text) => new(line, column, line, column, text);
}

/// <summary>Bytes ready to write, and their hash so the self-save suppressor can be armed first (SPEC 5.4).</summary>
public sealed class EncodedDocument
{
    internal EncodedDocument(byte[] bytes, string sha256)
    {
        Bytes = bytes;
        Sha256 = sha256;
    }

    /// <summary>The exact file content, including the BOM if any.</summary>
    public ReadOnlyMemory<byte> Bytes { get; }

    /// <summary>SHA-256 of <see cref="Bytes"/>; the disk hash after a successful write.</summary>
    public string Sha256 { get; }
}

/// <summary>One character a target encoding cannot represent (ADR 0220).</summary>
/// <param name="Line">1-based line of its first occurrence.</param>
/// <param name="Column">1-based column (UTF-16 code units) of its first occurrence.</param>
/// <param name="Text">The character as text (one or two UTF-16 code units; a lone surrogate is a single unit).</param>
/// <param name="CodePoint">Its Unicode scalar value, or the surrogate code unit for a lone surrogate.</param>
/// <param name="Occurrences">How many times it occurs in the document.</param>
public sealed record UnrepresentableCharacter(int Line, int Column, string Text, int CodePoint, int Occurrences)
{
    /// <summary>"U+20AC" style code point label.</summary>
    public string CodePointLabel => $"U+{CodePoint:X4}";

    /// <summary>For messages: the character (when printable) and its code point, for example <c>"€" U+20AC</c>.</summary>
    public string Describe() => char.IsControl(Text, 0) || char.IsSurrogate(Text, 0) && Text.Length == 1
        ? CodePointLabel
        : $"\"{Text}\" {CodePointLabel}";
}

/// <summary>Which characters of a document a target encoding cannot represent. Empty when the document fits.</summary>
/// <param name="TotalOccurrences">How many characters do not fit in all.</param>
/// <param name="Characters">The distinct characters, in order of first occurrence, at most the requested number.</param>
/// <param name="DistinctCount">How many distinct characters do not fit (may exceed <c>Characters.Count</c>).</param>
public sealed record EncodingFitReport(int TotalOccurrences, IReadOnlyList<UnrepresentableCharacter> Characters, int DistinctCount)
{
    /// <summary>True when every character can be written.</summary>
    public bool Fits => TotalOccurrences == 0;

    /// <summary>A sentence for dialogs, naming the first characters and where they are.</summary>
    public string Describe(DocumentEncoding encoding)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        if (Fits)
        {
            return $"Every character can be written as {encoding.KindDisplayName}.";
        }

        string list = string.Join(", ", Characters.Select(c => $"{c.Describe()} (line {c.Line}, column {c.Column}" + (c.Occurrences > 1 ? $", {c.Occurrences} times" : string.Empty) + ")"));
        string more = DistinctCount > Characters.Count ? $" and {DistinctCount - Characters.Count} more kinds of character" : string.Empty;
        return $"{encoding.KindDisplayName} cannot represent {TotalOccurrences} character(s) in this document: {list}{more}.";
    }
}

/// <summary>The text cannot be represented in the document's encoding (for example a CJK character in Windows-1252).</summary>
public sealed class DocumentEncodingException : Exception
{
    public DocumentEncodingException()
    {
    }

    public DocumentEncodingException(string message)
        : base(message)
    {
    }

    public DocumentEncodingException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    internal DocumentEncodingException(string message, int line, int column, Exception innerException)
        : base(message, innerException)
    {
        Line = line;
        Column = column;
    }

    internal DocumentEncodingException(string message, EncodingFitReport report)
        : base(message)
    {
        Report = report;
        if (report.Characters.Count > 0)
        {
            Line = report.Characters[0].Line;
            Column = report.Characters[0].Column;
        }
    }

    /// <summary>Every character that does not fit, when known (a conversion refused by <see cref="TextDocument.ConvertEncoding"/>), otherwise null.</summary>
    public EncodingFitReport? Report { get; }

    /// <summary>1-based line of the first character that cannot be encoded, or 0 if unknown.</summary>
    public int Line { get; }

    /// <summary>1-based column (UTF-16 code units) of that character, or 0 if unknown.</summary>
    public int Column { get; }
}
