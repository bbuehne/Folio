using System.Text;
using Folio.Core.Documents;
using Folio.Core.IO;

namespace Folio.Core.Export;

/// <summary>
/// Writes an exported HTML file (folio-u6y.2, ADR 0600): UTF-8 without a byte order mark (the file declares
/// <c>&lt;meta charset="utf-8"&gt;</c>), atomically (a flushed temp file beside the target, then a replace), so an existing
/// file is either kept whole or replaced whole. It never writes over the document it was exported from.
/// </summary>
public static class HtmlExportFile
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// Writes <paramref name="html"/> to <paramref name="path"/>.
    /// </summary>
    /// <param name="path">The full path the user chose.</param>
    /// <param name="html">The whole file.</param>
    /// <param name="sourcePath">The exported document's path, or null for an untitled document.</param>
    /// <exception cref="ArgumentException">The path is not a full path, or it is the source document.</exception>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    /// <exception cref="IOException">The write failed; an existing file is unchanged.</exception>
    /// <exception cref="UnauthorizedAccessException">Access was denied; an existing file is unchanged.</exception>
    public static void Write(string path, string html, string? sourcePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(html);
        if (!Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException("The export path must be a full path.", nameof(path));
        }

        string target = Path.GetFullPath(path);
        if (sourcePath is not null && IsSameFile(target, Path.GetFullPath(sourcePath)))
        {
            throw new ArgumentException("The export would replace the document it was made from.", nameof(path));
        }

        string folder = Path.GetDirectoryName(target) ?? throw new ArgumentException("The export path has no folder.", nameof(path));
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"The folder '{folder}' does not exist.");
        }

        AtomicFile.WriteAllBytes(target, Utf8NoBom.GetBytes(html));
    }

    /// <summary>The same path, or (when both exist) the same file reached through another name, link or 8.3 alias.</summary>
    private static bool IsSameFile(string a, string b)
    {
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!File.Exists(a) || !File.Exists(b))
        {
            return false;
        }

        return FileLinks.TryGetIdentity(a, out var first) && FileLinks.TryGetIdentity(b, out var second) && first == second;
    }
}
