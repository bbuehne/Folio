using System.Globalization;
using Folio.Core.IO;

namespace Folio.Core.Documents;

/// <summary>Where <see cref="ImageAssets.SaveNew"/> put an image.</summary>
/// <param name="FullPath">The new file's absolute path.</param>
/// <param name="RelativePath">Its path relative to the document's folder with <c>/</c> separators, for example <c>assets/image-20261210-101500.png</c>.</param>
public readonly record struct SavedAsset(string FullPath, string RelativePath);

/// <summary>
/// Saves a pasted image as a new file in the <c>assets</c> folder beside a document (SPEC 5.1 helpers; ADR 0244).
/// It only ever creates: an existing file is never opened, replaced or deleted, and the only folder it creates is
/// <c>assets</c> directly inside the document's folder. The file name is generated here (no caller-supplied name, so
/// nothing can point outside the folder) and the bytes are written to a temp file first, then moved into place without
/// overwriting, so a reader never sees a partial image.
/// </summary>
public static class ImageAssets
{
    /// <summary>Name of the folder beside the document that holds pasted images.</summary>
    public const string FolderName = "assets";

    /// <summary>Largest image accepted (a 8K RGBA screenshot is about 130 MB raw but well under this as PNG).</summary>
    public const long MaxBytes = 256L * 1024 * 1024;

    private const int MaxNameAttempts = 1000;

    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp",
    };

    /// <summary>
    /// Writes <paramref name="bytes"/> to <c>&lt;document folder&gt;/assets/image-yyyyMMdd-HHmmss[-n]&lt;extension&gt;</c>, creating
    /// <c>assets</c> when needed. <c>n</c> counts up from 2 when the name is taken, so two pastes in the same second keep both.
    /// </summary>
    /// <param name="documentPath">Absolute path of the saved document.</param>
    /// <param name="bytes">The encoded image.</param>
    /// <param name="extension">One of <c>.png .jpg .jpeg .gif .bmp .webp</c>, with the dot.</param>
    /// <param name="now">The local time used in the name.</param>
    /// <exception cref="ArgumentException">No document folder (an untitled or relative path), an empty image, or an extension that is not allowed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The image is larger than <see cref="MaxBytes"/>.</exception>
    /// <exception cref="IOException"><c>assets</c> exists but is a file or a link to somewhere else, no free name was found, or the write failed.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder is not writable.</exception>
    public static SavedAsset SaveNew(string documentPath, ReadOnlySpan<byte> bytes, string extension, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(documentPath) || !Path.IsPathFullyQualified(documentPath))
        {
            throw new ArgumentException("The document has no folder yet: save it first.", nameof(documentPath));
        }

        if (bytes.IsEmpty)
        {
            throw new ArgumentException("The image has no data.", nameof(bytes));
        }

        if (bytes.Length > MaxBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(bytes), bytes.Length, "The image is too large to save.");
        }

        if (!Extensions.Contains(extension))
        {
            throw new ArgumentException($"'{extension}' is not an image extension Folio saves.", nameof(extension));
        }

        string folder = Path.GetDirectoryName(Path.GetFullPath(documentPath))
            ?? throw new ArgumentException("The document has no folder.", nameof(documentPath));
        string assets = Path.Combine(folder, FolderName);
        PrepareAssetsFolder(assets);

        string stamp = now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string ext = extension.ToLowerInvariant();
        string temp = Path.Combine(assets, $".{FolderName}-{Guid.NewGuid():N}.tmp");
        try
        {
            AtomicFile.CreateFlushed(temp, bytes);
            for (int attempt = 1; attempt <= MaxNameAttempts; attempt++)
            {
                string name = attempt == 1 ? $"image-{stamp}{ext}" : $"image-{stamp}-{attempt.ToString(CultureInfo.InvariantCulture)}{ext}";
                string target = Path.Combine(assets, name);
                try
                {
                    // Never replaces: a name taken in the meantime (by another paste or another program) moves us on.
                    File.Move(temp, target, overwrite: false);
                    return new SavedAsset(target, $"{FolderName}/{name}");
                }
                catch (IOException) when (File.Exists(target) || Directory.Exists(target))
                {
                    // Taken; try the next name.
                }
            }

            throw new IOException($"Could not find a free image name in {assets}.");
        }
        finally
        {
            AtomicFile.TryDelete(temp);
        }
    }

    /// <summary>Creates <c>assets</c> if missing; refuses a file or a link (junction, symlink) in its place.</summary>
    private static void PrepareAssetsFolder(string assets)
    {
        if (File.Exists(assets))
        {
            throw new IOException($"'{assets}' is a file, so Folio cannot save images there. Rename or remove it.");
        }

        if (Directory.Exists(assets))
        {
            // A link could lead anywhere; images are only ever written inside the document's own folder.
            if (new DirectoryInfo(assets).LinkTarget is not null ||
                (File.GetAttributes(assets) & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException($"'{assets}' is a link to another folder, so Folio will not save images there.");
            }

            return;
        }

        Directory.CreateDirectory(assets);
    }
}
