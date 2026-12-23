namespace Folio.Core.Git;

/// <summary>How a file stands against Git (ADR 0873), the most important answer first.</summary>
public enum GitFileState
{
    /// <summary>The same as in the last commit.</summary>
    Clean = 0,

    /// <summary>Changed since it was last staged or committed.</summary>
    Modified,

    /// <summary>Its changes are staged for the next commit, and nothing changed after that.</summary>
    Staged,

    /// <summary>Git does not track it.</summary>
    Untracked,

    /// <summary>Git is told to ignore it.</summary>
    Ignored,

    /// <summary>A merge left it with conflicts.</summary>
    Conflict,

    /// <summary>Git tracks it and it is gone.</summary>
    Deleted,

    /// <summary>A folder with at least one file that is not clean or ignored.</summary>
    ContainsChanges,
}

/// <summary>How a file stands against Git.</summary>
/// <param name="State">The answer.</param>
public sealed record GitFileStatus(GitFileState State)
{
    /// <summary>Some of its changes are staged (with <see cref="GitFileState.Modified"/>: and it changed again after that).</summary>
    public bool IsStaged { get; init; }

    /// <summary>The last commit does not have it (or there is no commit yet).</summary>
    public bool IsNew { get; init; }

    /// <summary>The path it had in the last commit, '/'-separated from the top of the repository, when it was renamed there without other changes.</summary>
    public string? RenamedFrom { get; init; }

    /// <summary>Its text is the committed one with other line endings. Whether Git counts that as a change depends on its settings.</summary>
    public bool OnlyLineEndingsDiffer { get; init; }

    internal static GitFileStatus Clean { get; } = new(GitFileState.Clean);

    internal static GitFileStatus Ignored { get; } = new(GitFileState.Ignored);
}

/// <summary>Why <see cref="GitHeadVersion"/> has no content.</summary>
public enum GitHeadVersionStatus
{
    /// <summary>The content is there.</summary>
    Found = 0,

    /// <summary>The repository has no commit yet.</summary>
    NoCommit,

    /// <summary>The last commit does not have the file.</summary>
    NotInCommit,

    /// <summary>The file in the last commit is larger than Folio reads for this.</summary>
    TooLarge,

    /// <summary>The commit's data is not on this computer (a partial clone); it is never fetched.</summary>
    NotOnThisComputer,

    /// <summary>The repository could not be read.</summary>
    Unreadable,
}

/// <summary>A file as the last commit (HEAD) has it.</summary>
/// <param name="Status">Whether it was found.</param>
/// <param name="Bytes">The stored bytes, as Git keeps them: usually with LF line endings.</param>
/// <param name="Commit">The first characters of the commit's name; empty without a commit.</param>
/// <param name="RenamedFrom">The path it had in that commit when that is another one.</param>
public sealed record GitHeadVersion(GitHeadVersionStatus Status, byte[] Bytes, string Commit, string? RenamedFrom = null)
{
    /// <summary>The commit holds only a Git LFS pointer; the content is stored elsewhere.</summary>
    public bool IsLfsPointer { get; init; }
}

/// <summary>How the files below a folder stand against one repository (<see cref="GitReader.Scan"/>). Immutable.</summary>
public sealed class GitTreeSnapshot
{
    private readonly GitRepository _repository;
    private readonly GitIndex _index;
    private readonly Dictionary<string, GitFileStatus> _changed;
    private readonly HashSet<string> _foldersWithChanges;
    private readonly HashSet<string> _ignored;
    private readonly HashSet<string> _unknown;

    internal GitTreeSnapshot(
        GitRepository repository, GitIndex index, Dictionary<string, GitFileStatus> changed, HashSet<string> ignored, HashSet<string> unknown)
    {
        _unknown = unknown;
        _repository = repository;
        _index = index;
        _changed = changed;
        _ignored = ignored;
        _foldersWithChanges = new HashSet<string>(changed.Comparer);
        foreach (string path in changed.Keys)
        {
            for (string folder = GitIndex.FolderOf(path); folder.Length > 0 && _foldersWithChanges.Add(folder); folder = GitIndex.FolderOf(folder))
            {
            }
        }
    }

    /// <summary>The top folder of the repository's working tree.</summary>
    public string WorkTree => _repository.WorkTree;

    /// <summary>The files that are neither clean nor ignored, '/'-separated from <see cref="WorkTree"/>.</summary>
    public IReadOnlyDictionary<string, GitFileStatus> Changed => _changed;

    /// <summary>
    /// The status of a file or folder below the scanned folder, or null when there is nothing to say: a folder without changes, or a path
    /// outside this repository, not looked at, or made after the scan.
    /// </summary>
    public GitFileStatus? StatusOf(string fullPath, bool isFolder)
    {
        if (_repository.RelativeOf(fullPath) is not { Length: > 0 } path)
        {
            return null;
        }

        if (_changed.TryGetValue(path, out GitFileStatus? status))
        {
            return status;
        }

        if (isFolder)
        {
            return _foldersWithChanges.Contains(path) ? new GitFileStatus(GitFileState.ContainsChanges) : IsBelowAny(path, _ignored) ? GitFileStatus.Ignored : null;
        }

        if (_unknown.Count > 0 && IsBelowAny(path, _unknown))
        {
            return null;
        }

        return _index.Find(path) >= 0 ? GitFileStatus.Clean : IsBelowAny(path, _ignored) ? GitFileStatus.Ignored : null;
    }

    private static bool IsBelowAny(string path, HashSet<string> folders)
    {
        for (string folder = path; folder.Length > 0; folder = GitIndex.FolderOf(folder))
        {
            if (folders.Contains(folder))
            {
                return true;
            }
        }

        return false;
    }
}
