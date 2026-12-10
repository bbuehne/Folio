using System.IO.Enumeration;
using Folio.Core.IO;

namespace Folio.Core.Workspace;

/// <summary>One entry of a folder listing. <see cref="Length"/> comes from the directory entry and can be stale (ADR 0375).</summary>
/// <param name="Name">The entry's name (no path).</param>
/// <param name="IsDirectory">True for a folder (or a folder link).</param>
/// <param name="Length">Size from the directory entry; 0 for folders.</param>
/// <param name="IsReparsePoint">A symbolic link, junction or other reparse point.</param>
/// <param name="IsHidden">The Hidden or System attribute is set (the workspace tree's "show hidden" choice, ADR 0520).</param>
public readonly record struct WorkspaceEntry(string Name, bool IsDirectory, long Length, bool IsReparsePoint, bool IsHidden = false);

/// <summary>
/// The file system as the workspace enumerator and Find in Files see it. Tests wrap <see cref="PhysicalWorkspaceFileSystem"/>
/// to count or delay reads.
/// </summary>
public interface IWorkspaceFileSystem
{
    /// <summary>The entries of one folder (not recursive, no "." or ".."). May be lazy; may throw while enumerating.</summary>
    /// <exception cref="IOException">The folder cannot be listed.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder cannot be listed.</exception>
    IEnumerable<WorkspaceEntry> EnumerateDirectory(string directoryPath);

    /// <summary>
    /// Reads at most <paramref name="maxBytes"/> bytes from the start of the file and closes it before returning: one open, no
    /// handle kept (ADR 0375).
    /// </summary>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be read.</exception>
    byte[] ReadFile(string filePath, long maxBytes);

    /// <summary>True when a folder exists at the path.</summary>
    bool DirectoryExists(string path);

    /// <summary>True when a file exists at the path.</summary>
    bool FileExists(string path);
}

/// <summary>The real file system. Listings are directory queries, which do not open the files listed (ADR 0375).</summary>
public sealed class PhysicalWorkspaceFileSystem : IWorkspaceFileSystem
{
    private static readonly EnumerationOptions ListOptions = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = false,
        AttributesToSkip = 0,
        ReturnSpecialDirectories = false,
    };

    private PhysicalWorkspaceFileSystem()
    {
    }

    /// <summary>The single instance (it has no state).</summary>
    public static PhysicalWorkspaceFileSystem Instance { get; } = new();

    /// <inheritdoc/>
    public IEnumerable<WorkspaceEntry> EnumerateDirectory(string directoryPath) =>
        new FileSystemEnumerable<WorkspaceEntry>(
            directoryPath,
            (ref FileSystemEntry entry) => new WorkspaceEntry(
                entry.FileName.ToString(),
                entry.IsDirectory,
                entry.IsDirectory ? 0 : entry.Length,
                (entry.Attributes & FileAttributes.ReparsePoint) != 0,
                (entry.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0),
            ListOptions);

    /// <inheritdoc/>
    public byte[] ReadFile(string filePath, long maxBytes) => SharedFile.ReadUpTo(filePath, maxBytes);

    /// <inheritdoc/>
    public bool DirectoryExists(string path) => Directory.Exists(path);

    /// <inheritdoc/>
    public bool FileExists(string path) => File.Exists(path);
}
