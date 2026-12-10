using System.Collections.Concurrent;
using Folio.Core.Workspace;

namespace Folio.Core.Tests.Workspace;

/// <summary>The real file system, recording every folder listed and every file read; optionally holding chosen reads.</summary>
internal sealed class CountingFileSystem : IWorkspaceFileSystem
{
    private readonly ConcurrentQueue<string> _listed = new();
    private readonly ConcurrentQueue<string> _read = new();

    /// <summary>Called before a file is read (on the reading thread); may block to hold the read.</summary>
    public Action<string>? BeforeRead { get; set; }

    public IReadOnlyCollection<string> Listed => _listed;

    public IReadOnlyCollection<string> Read => _read;

    public IEnumerable<WorkspaceEntry> EnumerateDirectory(string directoryPath)
    {
        _listed.Enqueue(directoryPath);
        return PhysicalWorkspaceFileSystem.Instance.EnumerateDirectory(directoryPath);
    }

    public byte[] ReadFile(string filePath, long maxBytes)
    {
        _read.Enqueue(filePath);
        BeforeRead?.Invoke(filePath);
        return PhysicalWorkspaceFileSystem.Instance.ReadFile(filePath, maxBytes);
    }

    public bool DirectoryExists(string path) => PhysicalWorkspaceFileSystem.Instance.DirectoryExists(path);

    public bool FileExists(string path) => PhysicalWorkspaceFileSystem.Instance.FileExists(path);

    /// <summary>Paths listed or read whose path contains <paramref name="segment"/> as a folder (case-insensitive).</summary>
    public IEnumerable<string> Touched(string segment)
    {
        string needle = Path.DirectorySeparatorChar + segment + Path.DirectorySeparatorChar;
        return _listed.Concat(_read).Where(p => (p + Path.DirectorySeparatorChar).Contains(needle, StringComparison.OrdinalIgnoreCase));
    }
}
