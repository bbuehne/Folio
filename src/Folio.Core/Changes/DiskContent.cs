using Folio.Core.Documents;
using Folio.Core.Text;
using Folio.Core.Watching;

namespace Folio.Core.Changes;

/// <summary>
/// The content of a watched file as the change monitor read it, decoded the way opening the file decodes it (SPEC 5.3,
/// ADR 0034): what a reload would show and what "Show changes" compares against.
/// </summary>
/// <param name="Disk">The bytes' hash, size and time; <c>Path</c> is the watched path.</param>
/// <param name="Status">
/// <see cref="DocumentLoadStatus.Loaded"/> when <paramref name="Document"/> is set; <see cref="DocumentLoadStatus.Binary"/> when
/// the file no longer looks like text; <see cref="DocumentLoadStatus.TooLarge"/> when the monitor did not keep the bytes
/// (above <see cref="FileChangeMonitorOptions.MaxContentBytes"/>).
/// </param>
/// <param name="Document">The decoded document (its <see cref="TextDocument.Disk"/> is <paramref name="Disk"/>), or null.</param>
public sealed record DiskContent(DiskState Disk, DocumentLoadStatus Status, TextDocument? Document)
{
    /// <summary>True when the content could be decoded as text.</summary>
    public bool IsText => Document is { IsText: true };

    /// <summary>
    /// Set when the file only grew past the document the decode was given as its append base (ADR 0846):
    /// <see cref="Document"/> is still the whole file, decoded exactly as <see cref="DocumentCodec.Decode"/> would, and this says
    /// how to bring <see cref="TextAppend.Base"/> to it with an insertion at the end instead of a full comparison.
    /// </summary>
    public TextAppend? Append { get; init; }

    /// <summary>
    /// Decodes a monitor snapshot. Pure and CPU-bound (it can take a while for tens of megabytes): call it off the UI thread.
    /// </summary>
    /// <param name="path">The document's path (becomes <see cref="DiskState.Path"/>).</param>
    /// <param name="snapshot">What the monitor read.</param>
    /// <param name="options">Load options (the size cap and the default line ending for files without one).</param>
    public static DiskContent Decode(string path, FileContentSnapshot snapshot, DocumentLoadOptions? options = null) =>
        Decode(path, snapshot, appendBase: null, options);

    /// <summary>
    /// Decodes a monitor snapshot, trying first whether it is <paramref name="appendBase"/> plus bytes added at the end (ADR
    /// 0846): then only the added bytes are decoded and <see cref="Append"/> is set. Otherwise (no base, a rewrite, a truncation,
    /// a replaced file, anything the append check cannot prove) it decodes the whole file as <see cref="Decode(string, FileContentSnapshot, DocumentLoadOptions?)"/>
    /// does. Either way <see cref="Document"/> is the same. Call it off the UI thread.
    /// </summary>
    /// <param name="path">The document's path (becomes <see cref="DiskState.Path"/>).</param>
    /// <param name="snapshot">What the monitor read.</param>
    /// <param name="appendBase">The unedited buffer the file was last read into, or null.</param>
    /// <param name="options">Load options (the size cap and the default line ending for files without one).</param>
    public static DiskContent Decode(string path, FileContentSnapshot snapshot, TextDocument? appendBase, DocumentLoadOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(snapshot);
        options ??= new DocumentLoadOptions();
        var disk = new DiskState(path, snapshot.Sha256, snapshot.Length, snapshot.LastWriteTimeUtc);
        if (snapshot.Bytes is not { } bytes || snapshot.Length > options.MaxBytes)
        {
            return new DiskContent(disk, DocumentLoadStatus.TooLarge, null);
        }

        if (appendBase is not null
            && DocumentAppend.TryDecode(appendBase, bytes.Span, disk, options, snapshot.Prefix, out TextDocument? appended) is { } append
            && appended is not null)
        {
            return new DiskContent(disk, DocumentLoadStatus.Loaded, appended) { Append = append };
        }

        DocumentLoadResult result = DocumentCodec.Decode(bytes.Span, disk, options);
        return new DiskContent(disk, result.Status, result.Status == DocumentLoadStatus.Loaded ? result.Document : null);
    }

    /// <summary>Content from bytes in memory (tests, and callers that read the file themselves).</summary>
    public static DiskContent FromBytes(string path, byte[] bytes, DateTime lastWriteTimeUtc = default, DocumentLoadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return Decode(path, new FileContentSnapshot(ContentHash.Compute(bytes), bytes.LongLength, lastWriteTimeUtc, bytes), options);
    }
}

/// <summary>How the text on disk relates to the buffer's text (<see cref="DiskComparison.Compare"/>).</summary>
public enum DiskComparisonResult
{
    /// <summary>Same characters, terminators, encoding and editability: saving the buffer would write exactly these bytes.</summary>
    Same = 0,

    /// <summary>
    /// Same lines, but the bytes differ only in line endings and/or encoding (or BOM). A line diff (the diff view) shows no
    /// differences, so the notice has to say what differs.
    /// </summary>
    LineEndingsOrEncodingOnly,

    /// <summary>The lines differ.</summary>
    Different,
}

/// <summary>Compares a buffer with the content on disk (ADR 0345).</summary>
public static class DiskComparison
{
    /// <summary>Compares <paramref name="buffer"/> with <paramref name="disk"/>.</summary>
    public static DiskComparisonResult Compare(TextDocument buffer, TextDocument disk)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(disk);
        if (!buffer.IsText || !disk.IsText)
        {
            // Pictures have no text to compare: the bytes decide (ADR 0875).
            return !buffer.IsText && !disk.IsText && buffer.Disk is { } a && disk.Disk is { } b
                && string.Equals(a.Sha256, b.Sha256, StringComparison.OrdinalIgnoreCase)
                ? DiskComparisonResult.Same
                : DiskComparisonResult.Different;
        }

        if (string.Equals(buffer.Text, disk.Text, StringComparison.Ordinal))
        {
            return buffer.Encoding.Equals(disk.Encoding) && buffer.IsReadOnly == disk.IsReadOnly
                ? DiskComparisonResult.Same
                : DiskComparisonResult.LineEndingsOrEncodingOnly;
        }

        return LineDiff.SameLines(buffer, disk) ? DiskComparisonResult.LineEndingsOrEncodingOnly : DiskComparisonResult.Different;
    }

    /// <summary>
    /// Compares <paramref name="buffer"/> with decoded content. When the content is an append to this very buffer (ADR 0846) the
    /// answer comes from the append without comparing the whole text: the text grew, so it is never the same; the lines are the
    /// same only when the added bytes completed a line break (no page edits).
    /// </summary>
    public static DiskComparisonResult Compare(TextDocument buffer, DiskContent content)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(content);
        TextDocument disk = content.Document ?? throw new ArgumentException("Only text content is compared.", nameof(content));
        if (content.Append is { } append && ReferenceEquals(append.Base, buffer))
        {
            return append.PageEdits.Count == 0 ? DiskComparisonResult.LineEndingsOrEncodingOnly : DiskComparisonResult.Different;
        }

        return Compare(buffer, disk);
    }

    /// <summary>
    /// A sentence saying what differs when the lines are the same, for example
    /// "Only the line endings differ: CRLF on disk, LF in Folio." Null when the lines differ or nothing does.
    /// </summary>
    public static string? DescribeSameLines(TextDocument buffer, TextDocument disk)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(disk);
        if (Compare(buffer, disk) != DiskComparisonResult.LineEndingsOrEncodingOnly)
        {
            return null;
        }

        bool endings = !string.Equals(buffer.Text, disk.Text, StringComparison.Ordinal);
        bool encoding = !buffer.Encoding.Equals(disk.Encoding);
        string eol = $"{Style(disk)} on disk, {Style(buffer)} in Folio";
        string enc = $"{disk.Encoding.DisplayName} on disk, {buffer.Encoding.DisplayName} in Folio";
        return (endings, encoding) switch
        {
            (true, true) => $"Only the line endings and the encoding differ: {eol}; {enc}.",
            (true, false) => $"Only the line endings differ: {eol}.",
            (false, true) => $"Only the encoding differs: {enc}.",
            _ => "The text is the same, but the file on disk contains bytes Folio cannot keep, so it opens read-only.",
        };
    }

    private static string Style(TextDocument document) => document.LineEndingStyle switch
    {
        LineEndingStyle.Lf => "LF",
        LineEndingStyle.CrLf => "CRLF",
        LineEndingStyle.Cr => "CR",
        LineEndingStyle.Mixed => "mixed",
        _ => "no line breaks",
    };
}
