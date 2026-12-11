using System.Globalization;
using Folio.Core.Documents;

namespace Folio.PreviewHandler;

/// <summary>
/// What the preview pane shows for one file: the decoded Markdown text, or a short notice instead (too large, not text,
/// unreadable). <see cref="Folder"/> is the document's folder when it is known (file initialization only): its images are
/// then served read-only to the page (ADR 0233, 0736).
/// </summary>
internal sealed record PreviewContent(string? Text, string? Notice, string? Folder = null)
{
    public static PreviewContent ForNotice(string notice) => new(null, notice);

    /// <summary>
    /// The content of a file whose first bytes are <paramref name="bytes"/>. More than <paramref name="limitBytes"/> bytes
    /// (callers read at most one byte more), or a <paramref name="knownSize"/> above it, gives the size notice without
    /// decoding. Decoding is Folio's own (BOM, UTF-8, UTF-16, the legacy fallback; ADR 0016), never lossy for display.
    /// </summary>
    public static PreviewContent FromBytes(ReadOnlySpan<byte> bytes, long limitBytes, long? knownSize, string? folder)
    {
        if (bytes.Length > limitBytes || knownSize > limitBytes)
        {
            return ForNotice(TooLarge(knownSize ?? bytes.Length, limitBytes));
        }

        DocumentLoadResult result = DocumentCodec.Decode(bytes);
        if (result.Status != DocumentLoadStatus.Loaded || result.Document is null)
        {
            return ForNotice("This file does not look like text, so there is nothing to preview.");
        }

        return new PreviewContent(result.Document.Text, null, folder);
    }

    /// <summary>
    /// Reads <paramref name="path"/> read-only, sharing read, write and delete (an agent may be rewriting it), at most
    /// <paramref name="limitBytes"/> + 1 bytes. Never throws for a missing, locked or unreadable file: the notice says so.
    /// </summary>
    public static PreviewContent FromFile(string path, long limitBytes, CancellationToken cancellation)
    {
        try
        {
            using var stream = new FileStream(path, new FileStreamOptions
            {
                Mode = FileMode.Open,
                Access = FileAccess.Read,
                Share = FileShare.ReadWrite | FileShare.Delete,
                Options = FileOptions.SequentialScan,
            });
            long size = stream.Length;
            if (size > limitBytes)
            {
                return ForNotice(TooLarge(size, limitBytes));
            }

            byte[] bytes = new byte[(int)Math.Min(size + 1, limitBytes + 1)];
            int total = 0;
            while (total < bytes.Length)
            {
                cancellation.ThrowIfCancellationRequested();
                int read = stream.Read(bytes, total, bytes.Length - total);
                if (read == 0)
                {
                    break;
                }

                total += read;
            }

            return FromBytes(bytes.AsSpan(0, total), limitBytes, null, Path.GetDirectoryName(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return ForNotice("Folio could not read this file: " + e.Message);
        }
    }

    /// <summary>The notice for a file above the preview limit (<c>largeFile.previewThresholdBytes</c>).</summary>
    public static string TooLarge(long size, long limitBytes) =>
        $"This file is {FormatBytes(size)}, larger than the preview limit of {FormatBytes(limitBytes)}. Open it in Folio to see it.";

    /// <summary>"12.3 MB", "640 KB" (1 KB = 1024 bytes), like the editor page's notice.</summary>
    public static string FormatBytes(long bytes) =>
        bytes >= 1024 * 1024
            ? (Math.Round(bytes / (1024.0 * 1024.0) * 10) / 10).ToString("0.#", CultureInfo.InvariantCulture) + " MB"
            : Math.Round(bytes / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB";
}
