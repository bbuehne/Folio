namespace Folio.Core.IO;

/// <summary>
/// Reads files without getting in the way of other programs. Folio never holds a file open between operations:
/// a handle without <see cref="FileShare.Delete"/> would break other tools' atomic saves (ADR 0031, 0051).
/// </summary>
internal static class SharedFile
{
    /// <summary>The sharing every Folio read of a user-visible file uses.</summary>
    public const FileShare Sharing = FileShare.ReadWrite | FileShare.Delete;

    /// <summary>
    /// Reads the whole file with <see cref="Sharing"/> and closes it before returning.
    /// </summary>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    /// <exception cref="IOException">Another I/O error, for example a sharing violation.</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be read.</exception>
    public static byte[] ReadAllBytes(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, Sharing);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
