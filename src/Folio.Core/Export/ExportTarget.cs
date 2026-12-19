using Folio.Core.Documents;
using Folio.Core.Paths;

namespace Folio.Core.Export;

/// <summary>
/// The checks every export shares before it writes a file (folio-u6y.2, folio-u6y.1): a full path, a folder that exists,
/// and never the document the export was made from.
/// </summary>
internal static class ExportTarget
{
    /// <summary>The full path to write, or an exception that says why the target cannot be used.</summary>
    /// <param name="path">The path the user chose.</param>
    /// <param name="sourcePath">The exported document's path, or null for an untitled document.</param>
    /// <exception cref="ArgumentException">The path is not a full path, or it is the source document.</exception>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    public static string Resolve(string path, string? sourcePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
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

        return target;
    }

    /// <summary>The same path, or (when both exist) the same file reached through another name, link or 8.3 alias.</summary>
    private static bool IsSameFile(string a, string b)
    {
        if (string.Equals(a, b, PathIdentity.Comparison))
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
