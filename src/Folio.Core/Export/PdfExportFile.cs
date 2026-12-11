using Folio.Core.IO;

namespace Folio.Core.Export;

/// <summary>
/// Writes an exported PDF (folio-u6y.1, ADR 0610): the bytes the browser engine produced, written atomically (a flushed temp
/// file beside the target, then a replace), so an existing file is either kept whole or replaced whole. It never writes over
/// the document it was exported from, and it refuses bytes that are not a PDF, so a failed render can never replace a good
/// file with junk.
/// </summary>
public static class PdfExportFile
{
    private static readonly byte[] Magic = "%PDF-"u8.ToArray();

    /// <summary>True when <paramref name="bytes"/> starts with the PDF signature (<c>%PDF-</c>).</summary>
    public static bool LooksLikePdf(ReadOnlySpan<byte> bytes) => bytes.StartsWith(Magic);

    /// <summary>
    /// Writes <paramref name="pdf"/> to <paramref name="path"/>.
    /// </summary>
    /// <param name="path">The full path the user chose.</param>
    /// <param name="pdf">The whole file.</param>
    /// <param name="sourcePath">The exported document's path, or null for an untitled document.</param>
    /// <exception cref="ArgumentException">The path is not a full path, it is the source document, or the bytes are not a PDF.</exception>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    /// <exception cref="IOException">The write failed; an existing file is unchanged.</exception>
    /// <exception cref="UnauthorizedAccessException">Access was denied; an existing file is unchanged.</exception>
    public static void Write(string path, byte[] pdf, string? sourcePath)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        if (!LooksLikePdf(pdf))
        {
            throw new ArgumentException("The data is not a PDF.", nameof(pdf));
        }

        string target = ExportTarget.Resolve(path, sourcePath);
        AtomicFile.WriteAllBytes(target, pdf);
    }
}
