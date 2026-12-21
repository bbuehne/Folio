using System.Text;
using Folio.Core.Paths;

namespace Folio.Core.Workspace;

/// <summary>Defaults shared by the workspace features (Find in Files, Quick Open, the tree). ADR 0501.</summary>
public static class WorkspaceDefaults
{
    /// <summary>
    /// Folder names skipped at any depth unless the caller passes its own list (SPEC 5.7: "skip node_modules, .git, bin, obj by
    /// default"). Compared case-insensitively against the folder's own name.
    /// </summary>
    public static IReadOnlyList<string> ExcludedDirectoryNames { get; } = ["node_modules", ".git", "bin", "obj"];

    /// <summary>Most folder names the <c>search.excludedFolders</c> setting holds.</summary>
    public const int MaxExcludedFolders = 100;

    /// <summary>Longest folder name, in characters (the Windows limit for one path segment).</summary>
    public const int MaxExcludedFolderNameLength = 255;

    /// <summary>
    /// Why <paramref name="name"/> cannot be an entry of <c>search.excludedFolders</c>, or null when it can. An entry is the name of
    /// one folder, matched exactly (without case) at any depth: not empty, no leading or trailing space, no path separator, none of
    /// <c>: * ? " &lt; &gt; |</c> or a control character (Windows allows none of them in a name, so the entry could never match),
    /// no trailing dot (which also refuses <c>.</c> and <c>..</c>), at most <see cref="MaxExcludedFolderNameLength"/> characters.
    /// </summary>
    public static string? ValidateFolderName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "a folder name cannot be empty";
        }

        if (name.Length > MaxExcludedFolderNameLength)
        {
            return $"a folder name can have at most {MaxExcludedFolderNameLength} characters";
        }

        if (name.AsSpan().IndexOfAny('\\', '/') >= 0)
        {
            return "a folder name cannot contain a folder separator (\\ or /); give one folder name, not a path";
        }

        if (name != name.Trim())
        {
            return "a folder name cannot start or end with a space";
        }

        if (name.EndsWith('.'))
        {
            return "a folder name cannot end with a dot (so it is not . or .. either)";
        }

        foreach (char c in name)
        {
            if (c < ' ' || c is ':' or '*' or '?' or '"' or '<' or '>' or '|')
            {
                return "a folder name cannot contain : * ? \" < > | or a control character";
            }
        }

        return null;
    }

    /// <summary>Ignore files larger than this are read only up to it (1 MiB); a real .gitignore is a few KB.</summary>
    public const long MaxIgnoreFileBytes = 1024 * 1024;
}

/// <summary>What <see cref="WorkspaceFileEnumerator"/> leaves out and how it treats ignore files.</summary>
public sealed record WorkspaceEnumerationOptions
{
    /// <summary>Default true: honour <c>.gitignore</c> files and <c>.git/info/exclude</c> (ADR 0500).</summary>
    public bool UseIgnoreFiles { get; init; } = true;

    /// <summary>Folder names skipped at any depth. Default <see cref="WorkspaceDefaults.ExcludedDirectoryNames"/>.</summary>
    public IReadOnlyList<string> ExcludedDirectoryNames { get; init; } = WorkspaceDefaults.ExcludedDirectoryNames;

    /// <summary>Files (and folders, with everything inside) to leave out; null or empty for none.</summary>
    public PathGlobSet? Exclude { get; init; }

    /// <summary>When set and not empty, only files that match (or sit in a matching folder) are returned.</summary>
    public PathGlobSet? Include { get; init; }
}

/// <summary>Counts of what an enumeration skipped. Updated while enumerating; read it after the enumeration ends.</summary>
public sealed class WorkspaceEnumerationStats
{
    private int _directoriesListed;
    private int _ignoredDirectories;
    private int _excludedDirectories;
    private int _skippedLinks;
    private int _unreadableDirectories;
    private int _ignoredFiles;
    private int _excludedFiles;
    private int _filesReturned;

    /// <summary>Folders whose entries were listed (the root included).</summary>
    public int DirectoriesListed => _directoriesListed;

    /// <summary>Folders left out by ignore files (not entered).</summary>
    public int IgnoredDirectories => _ignoredDirectories;

    /// <summary>Folders left out by name (<see cref="WorkspaceEnumerationOptions.ExcludedDirectoryNames"/>) or by the exclude globs.</summary>
    public int ExcludedDirectories => _excludedDirectories;

    /// <summary>Folder links (symbolic links, junctions) not followed.</summary>
    public int SkippedLinks => _skippedLinks;

    /// <summary>Folders that could not be listed (access denied, deleted while listing).</summary>
    public int UnreadableDirectories => _unreadableDirectories;

    /// <summary>Files left out by ignore files.</summary>
    public int IgnoredFiles => _ignoredFiles;

    /// <summary>Files left out by the exclude globs or not matched by the include globs.</summary>
    public int ExcludedFiles => _excludedFiles;

    /// <summary>Files returned.</summary>
    public int FilesReturned => _filesReturned;

    internal void AddDirectoryListed() => Interlocked.Increment(ref _directoriesListed);
    internal void AddIgnoredDirectory() => Interlocked.Increment(ref _ignoredDirectories);
    internal void AddExcludedDirectory() => Interlocked.Increment(ref _excludedDirectories);
    internal void AddSkippedLink() => Interlocked.Increment(ref _skippedLinks);
    internal void AddUnreadableDirectory() => Interlocked.Increment(ref _unreadableDirectories);
    internal void AddIgnoredFile() => Interlocked.Increment(ref _ignoredFiles);
    internal void AddExcludedFile() => Interlocked.Increment(ref _excludedFiles);
    internal void AddFileReturned() => Interlocked.Increment(ref _filesReturned);
}

/// <summary>A file found in the workspace.</summary>
/// <param name="FullPath">Absolute path.</param>
/// <param name="RelativePath">Path from the workspace root, '/'-separated.</param>
/// <param name="Length">Size from the directory entry (can be stale, ADR 0375).</param>
public readonly record struct WorkspaceFile(string FullPath, string RelativePath, long Length);

/// <summary>
/// Lists the files of a workspace folder lazily, depth first (files of a folder before its subfolders, names in ordinal
/// case-insensitive order), honouring ignore files, default folder skips and include/exclude globs (ADR 0500, 0501). Folders
/// that are left out are never listed and their files never read. Folder links (symbolic links, junctions) are not followed,
/// so a link cycle cannot trap it. Reused by Find in Files (folio-y2u.4), Quick Open (folio-y2u.3) and the tree (folio-y2u.1).
/// </summary>
public sealed class WorkspaceFileEnumerator
{
    private readonly IWorkspaceFileSystem _fileSystem;

    /// <param name="fileSystem">Null for the real file system.</param>
    public WorkspaceFileEnumerator(IWorkspaceFileSystem? fileSystem = null) =>
        _fileSystem = fileSystem ?? PhysicalWorkspaceFileSystem.Instance;

    /// <summary>
    /// Enumerates the files under <paramref name="root"/>. Synchronous I/O happens as the sequence is iterated, on the caller's
    /// thread: iterate it on a worker thread. A folder that cannot be listed is counted and skipped; only a root that cannot be
    /// listed throws.
    /// </summary>
    /// <exception cref="DirectoryNotFoundException">The root does not exist.</exception>
    /// <exception cref="OperationCanceledException">Cancelled.</exception>
    public IEnumerable<WorkspaceFile> Enumerate(
        string root,
        WorkspaceEnumerationOptions? options = null,
        WorkspaceEnumerationStats? stats = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        string fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (!_fileSystem.DirectoryExists(fullRoot))
        {
            throw new DirectoryNotFoundException($"The folder does not exist: {fullRoot}");
        }

        return EnumerateCore(fullRoot, options ?? new WorkspaceEnumerationOptions(), stats ?? new WorkspaceEnumerationStats(), cancellationToken);
    }

    /// <summary>
    /// The ignore rules that apply at <paramref name="root"/> before any file inside it is read: when the root is inside a git
    /// repository (a parent folder holds <c>.git</c>), <c>.git/info/exclude</c> and the <c>.gitignore</c> files of the folders
    /// between the repository root and <paramref name="root"/>. The returned prefix is the root's path from the repository root
    /// ("" when the rules are rooted at <paramref name="root"/>). If those rules would ignore the root itself (the user opened
    /// an ignored folder on purpose), they are dropped (ADR 0500).
    /// </summary>
    public (IgnoreRules Rules, string Prefix) LoadAncestorRules(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        string fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string? repoRoot = null;
        for (string? dir = fullRoot; dir is not null; dir = Path.GetDirectoryName(dir))
        {
            string marker = Path.Combine(dir, ".git");
            if (_fileSystem.DirectoryExists(marker) || _fileSystem.FileExists(marker))
            {
                repoRoot = dir;
                break;
            }
        }

        if (repoRoot is null)
        {
            return (IgnoreRules.Empty, string.Empty);
        }

        IgnoreRules rules = IgnoreRules.Empty;
        string gitDir = Path.Combine(repoRoot, ".git");
        if (_fileSystem.DirectoryExists(gitDir))
        {
            rules = PushIfPresent(rules, Path.Combine(gitDir, "info", "exclude"), string.Empty);
        }

        string prefix = Path.GetRelativePath(repoRoot, fullRoot).Replace('\\', '/');
        if (prefix == ".")
        {
            prefix = string.Empty;
        }

        if (prefix.Length == 0)
        {
            return (rules, prefix);
        }

        // .gitignore of the repository root and every folder above the workspace root (the root's own is read while listing).
        string[] segments = prefix.Split('/');
        string relative = string.Empty;
        string current = repoRoot;
        for (int i = 0; i < segments.Length; i++)
        {
            rules = PushIfPresent(rules, Path.Combine(current, ".gitignore"), relative);
            current = Path.Combine(current, segments[i]);
            relative = relative.Length == 0 ? segments[i] : relative + "/" + segments[i];
        }

        if (rules.IsIgnoredOrInIgnoredFolder(prefix, isDirectory: true))
        {
            return (IgnoreRules.Empty, string.Empty);
        }

        return (rules, prefix);
    }

    private IEnumerable<WorkspaceFile> EnumerateCore(
        string fullRoot,
        WorkspaceEnumerationOptions options,
        WorkspaceEnumerationStats stats,
        CancellationToken cancellationToken)
    {
        (IgnoreRules rootRules, string prefix) = options.UseIgnoreFiles ? LoadAncestorRules(fullRoot) : (IgnoreRules.Empty, string.Empty);
        var excludedNames = new HashSet<string>(options.ExcludedDirectoryNames, StringComparer.OrdinalIgnoreCase);
        PathGlobSet? exclude = options.Exclude is { IsEmpty: false } e ? e : null;
        PathGlobSet? include = options.Include is { IsEmpty: false } i ? i : null;

        var pending = new Stack<(string FullPath, string RelativePath, IgnoreRules Rules)>();
        pending.Push((fullRoot, string.Empty, rootRules));
        bool isRoot = true;
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (string dirPath, string dirRelative, IgnoreRules rules) = pending.Pop();

            List<WorkspaceEntry> entries;
            try
            {
                entries = [.. _fileSystem.EnumerateDirectory(dirPath)];
            }
            catch (Exception ex) when (!isRoot && ex is IOException or UnauthorizedAccessException)
            {
                stats.AddUnreadableDirectory();
                continue;
            }

            isRoot = false;
            stats.AddDirectoryListed();
            entries.Sort(static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));

            if (options.UseIgnoreFiles)
            {
                foreach (WorkspaceEntry entry in entries)
                {
                    if (!entry.IsDirectory && string.Equals(entry.Name, ".gitignore", PathIdentity.Comparison))
                    {
                        rules = PushIfPresent(rules, Path.Combine(dirPath, entry.Name), Join(prefix, dirRelative));
                        break;
                    }
                }
            }

            List<(string, string)> subfolders = [];
            foreach (WorkspaceEntry entry in entries)
            {
                string relative = dirRelative.Length == 0 ? entry.Name : dirRelative + "/" + entry.Name;
                string rulesPath = Join(prefix, relative);
                if (entry.IsDirectory)
                {
                    if (entry.IsReparsePoint)
                    {
                        stats.AddSkippedLink();
                    }
                    else if (excludedNames.Contains(entry.Name))
                    {
                        stats.AddExcludedDirectory();
                    }
                    else if (rules.IsIgnored(rulesPath, isDirectory: true))
                    {
                        stats.AddIgnoredDirectory();
                    }
                    else if (exclude is not null && exclude.MatchesPathOrAncestor(relative))
                    {
                        stats.AddExcludedDirectory();
                    }
                    else
                    {
                        subfolders.Add((Path.Combine(dirPath, entry.Name), relative));
                    }

                    continue;
                }

                if (rules.IsIgnored(rulesPath, isDirectory: false))
                {
                    stats.AddIgnoredFile();
                    continue;
                }

                if ((exclude is not null && exclude.MatchesPathOrAncestor(relative))
                    || (include is not null && !include.MatchesPathOrAncestor(relative)))
                {
                    stats.AddExcludedFile();
                    continue;
                }

                stats.AddFileReturned();
                yield return new WorkspaceFile(Path.Combine(dirPath, entry.Name), relative, entry.Length);
            }

            for (int k = subfolders.Count - 1; k >= 0; k--)
            {
                pending.Push((subfolders[k].Item1, subfolders[k].Item2, rules));
            }
        }
    }

    private static string Join(string prefix, string relative) =>
        prefix.Length == 0 ? relative : relative.Length == 0 ? prefix : prefix + "/" + relative;

    /// <summary>Pushes the ignore file at <paramref name="path"/> (if it exists and can be read) onto <paramref name="rules"/>. Shared with <see cref="WorkspaceTreeLister"/>.</summary>
    internal IgnoreRules PushIfPresent(IgnoreRules rules, string path, string baseDirectory)
    {
        byte[] bytes;
        try
        {
            bytes = _fileSystem.ReadFile(path, WorkspaceDefaults.MaxIgnoreFileBytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Absent (FileNotFoundException, DirectoryNotFoundException) or unreadable: no rules from it.
            return rules;
        }

        ReadOnlySpan<byte> content = bytes;
        if (content.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            content = content[3..];
        }

        return rules.Push(GitIgnoreFile.Parse(Encoding.UTF8.GetString(content), baseDirectory));
    }
}
