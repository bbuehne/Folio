using Folio.Core.Paths;

namespace Folio.Core.Workspace;

/// <summary>What the workspace tree shows (SPEC 5.7, ADR 0520).</summary>
public sealed record WorkspaceTreeOptions
{
    /// <summary>
    /// Default false: entries with the Hidden or System attribute, and names starting with '.', are left out. True shows
    /// them (marked <see cref="WorkspaceTreeEntry.IsHidden"/>).
    /// </summary>
    public bool ShowHidden { get; init; }

    /// <summary>
    /// Default true: entries ignored by <c>.gitignore</c> rules or inside a skipped folder (<see cref="ExcludedDirectoryNames"/>)
    /// are shown, marked <see cref="WorkspaceTreeEntry.IsIgnored"/> (the tree dims them). False leaves them out.
    /// </summary>
    public bool ShowIgnored { get; init; } = true;

    /// <summary>
    /// When set, a file is listed only when this returns true for its name (the "supported types only" filter). Folders are
    /// always listed. Null lists every file.
    /// </summary>
    public Func<string, bool>? FileFilter { get; init; }

    /// <summary>Folder names treated as ignored at any depth. Default <see cref="WorkspaceDefaults.ExcludedDirectoryNames"/>.</summary>
    public IReadOnlyList<string> ExcludedDirectoryNames { get; init; } = WorkspaceDefaults.ExcludedDirectoryNames;

    /// <summary>Default true: honour <c>.gitignore</c> files and <c>.git/info/exclude</c> as the enumerator does (ADR 0500).</summary>
    public bool UseIgnoreFiles { get; init; } = true;
}

/// <summary>One entry of a workspace folder, as the tree shows it.</summary>
/// <param name="Name">The entry's name.</param>
/// <param name="FullPath">Absolute path.</param>
/// <param name="RelativePath">Path from the workspace root, '/'-separated.</param>
/// <param name="IsDirectory">A folder (or a folder link).</param>
/// <param name="IsHidden">Hidden or System attribute, or a name starting with '.'.</param>
/// <param name="IsIgnored">Ignored by a <c>.gitignore</c> rule, a skipped folder name, or inside an ignored folder.</param>
/// <param name="IsLink">A symbolic link or junction (folder links are listed when expanded; the folder watcher does not follow them).</param>
public sealed record WorkspaceTreeEntry(
    string Name,
    string FullPath,
    string RelativePath,
    bool IsDirectory,
    bool IsHidden,
    bool IsIgnored,
    bool IsLink);

/// <summary>
/// Lists one folder of a workspace at a time for the lazily expanded tree (folio-y2u.1, ADR 0520). Ignore rules are the
/// enumerator's (<see cref="WorkspaceFileEnumerator.LoadAncestorRules"/>, <see cref="IgnoreRules"/>, ADR 0500): the rules at a
/// folder are the ancestor rules plus every <c>.gitignore</c> from the workspace root down to it, cached per folder until
/// <see cref="InvalidateIgnoreRules"/>. Listing is a directory query and never opens the files listed (ADR 0375).
/// </summary>
/// <remarks>Thread-safe: folders may be listed concurrently from worker threads. Each call does synchronous I/O.</remarks>
public sealed class WorkspaceTreeLister
{
    private readonly IWorkspaceFileSystem _fileSystem;
    private readonly WorkspaceFileEnumerator _enumerator;
    private readonly Lock _gate = new();
    private readonly StringComparison _pathComparison;
    private readonly Dictionary<string, FolderRules> _rulesByFolder;
    private (IgnoreRules Rules, string Prefix)? _ancestor;

    /// <param name="root">The workspace folder.</param>
    /// <param name="fileSystem">Null for the real file system.</param>
    /// <param name="pathCase">Whether paths that differ only in case are the same; null for the platform's rule (<see cref="PathIdentity"/>).</param>
    public WorkspaceTreeLister(string root, IWorkspaceFileSystem? fileSystem = null, PathCase? pathCase = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        _fileSystem = fileSystem ?? PhysicalWorkspaceFileSystem.Instance;
        _enumerator = new WorkspaceFileEnumerator(_fileSystem);
        PathCase rule = pathCase ?? PathIdentity.PlatformCase;
        _pathComparison = PathIdentity.ComparisonFor(rule);
        _rulesByFolder = new(PathIdentity.ComparerFor(rule));
    }

    /// <summary>The workspace root: absolute, without a trailing separator.</summary>
    public string Root { get; }

    /// <summary>True when a folder exists at the path (the second look that confirms a "not found" listing failure).</summary>
    public bool FolderExists(string folder) => _fileSystem.DirectoryExists(folder);

    /// <summary>
    /// Forgets every cached ignore rule (a <c>.gitignore</c> or <c>.git/info/exclude</c> changed); the next listing reads them again.
    /// </summary>
    public void InvalidateIgnoreRules()
    {
        lock (_gate)
        {
            _rulesByFolder.Clear();
            _ancestor = null;
        }
    }

    /// <summary>
    /// The entries of <paramref name="folder"/> (the root or a folder under it): folders first, then files, each in ordinal
    /// case-insensitive name order, filtered by <paramref name="options"/>.
    /// </summary>
    /// <exception cref="ArgumentException">The folder is not the root or under it.</exception>
    /// <exception cref="IOException">The folder cannot be listed (deleted, renamed away).</exception>
    /// <exception cref="UnauthorizedAccessException">The folder cannot be listed.</exception>
    public IReadOnlyList<WorkspaceTreeEntry> List(string folder, WorkspaceTreeOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        options ??= new WorkspaceTreeOptions();
        string fullFolder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        string relativeFolder = RelativeOf(fullFolder)
            ?? throw new ArgumentException($"'{fullFolder}' is not inside the workspace '{Root}'.", nameof(folder));

        var excludedNames = new HashSet<string>(options.ExcludedDirectoryNames, StringComparer.OrdinalIgnoreCase);
        FolderRules folderRules = options.UseIgnoreFiles ? RulesFor(relativeFolder, excludedNames) : new FolderRules(IgnoreRules.Empty, string.Empty, IsIgnored: IsUnderExcludedName(relativeFolder, excludedNames));

        cancellationToken.ThrowIfCancellationRequested();
        List<WorkspaceEntry> entries = [.. _fileSystem.EnumerateDirectory(fullFolder)];
        var result = new List<WorkspaceTreeEntry>(entries.Count);
        foreach (WorkspaceEntry entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool hidden = entry.IsHidden || entry.Name.StartsWith('.');
            if (hidden && !options.ShowHidden)
            {
                continue;
            }

            if (!entry.IsDirectory && options.FileFilter is { } filter && !filter(entry.Name))
            {
                continue;
            }

            string relative = relativeFolder.Length == 0 ? entry.Name : relativeFolder + "/" + entry.Name;
            bool ignored = folderRules.IsIgnored
                || (entry.IsDirectory && excludedNames.Contains(entry.Name))
                || folderRules.Rules.IsIgnored(Join(folderRules.Prefix, relative), entry.IsDirectory);
            if (ignored && !options.ShowIgnored)
            {
                continue;
            }

            result.Add(new WorkspaceTreeEntry(
                entry.Name,
                Path.Combine(fullFolder, entry.Name),
                relative,
                entry.IsDirectory,
                hidden,
                ignored,
                entry.IsReparsePoint));
        }

        result.Sort(static (a, b) => a.IsDirectory != b.IsDirectory
            ? (a.IsDirectory ? -1 : 1)
            : StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name) is var byName and not 0 ? byName : StringComparer.Ordinal.Compare(a.Name, b.Name));
        return result;
    }

    /// <summary>
    /// Whether the tree, listing with <paramref name="options"/>, would show the entry at <paramref name="fullPath"/> once its
    /// folders are expanded: the same name, filter and ignore decisions as <see cref="List"/>, applied to every folder on the way
    /// down, without listing any folder (the workspace activity feed, ADR 0835). Only names are checked for "hidden" (a name
    /// starting with '.'); the Hidden and System attributes would need a query of the entry, which this never makes. Reads the
    /// <c>.gitignore</c> files of the folders on the way the first time (cached as for <see cref="List"/>). False for a path that
    /// is not under the root, and for the root itself.
    /// </summary>
    /// <param name="fullPath">An absolute path under the root.</param>
    /// <param name="isDirectory">Whether the entry is a folder.</param>
    /// <param name="options">The tree's current options; null for the defaults.</param>
    public bool IsShown(string fullPath, bool isDirectory, WorkspaceTreeOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        options ??= new WorkspaceTreeOptions();
        if (RelativeOf(fullPath) is not { Length: > 0 } relative)
        {
            return false;
        }

        string[] segments = relative.Split('/');
        if (!options.ShowHidden && segments.Any(s => s.StartsWith('.')))
        {
            return false;
        }

        string name = segments[^1];
        if (!isDirectory && options.FileFilter is { } filter && !filter(name))
        {
            return false;
        }

        if (options.ShowIgnored)
        {
            return true;
        }

        var excludedNames = new HashSet<string>(options.ExcludedDirectoryNames, StringComparer.OrdinalIgnoreCase);
        int slash = relative.LastIndexOf('/');
        string relativeFolder = slash < 0 ? string.Empty : relative[..slash];
        FolderRules folderRules = options.UseIgnoreFiles
            ? RulesFor(relativeFolder, excludedNames)
            : new FolderRules(IgnoreRules.Empty, string.Empty, IsIgnored: IsUnderExcludedName(relativeFolder, excludedNames));
        bool ignored = folderRules.IsIgnored
            || (isDirectory && excludedNames.Contains(name))
            || folderRules.Rules.IsIgnored(Join(folderRules.Prefix, relative), isDirectory);
        return !ignored;
    }

    /// <summary>
    /// The '/'-separated path of <paramref name="fullPath"/> from the root ("" for the root itself), or null when it is not
    /// the root or inside it.
    /// </summary>
    public string? RelativeOf(string fullPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(fullPath));
        if (string.Equals(full, Root, _pathComparison))
        {
            return string.Empty;
        }

        string rootWithSeparator = Root.EndsWith(Path.DirectorySeparatorChar) ? Root : Root + Path.DirectorySeparatorChar;
        return full.StartsWith(rootWithSeparator, _pathComparison)
            ? full[rootWithSeparator.Length..].Replace(Path.DirectorySeparatorChar, '/')
            : null;
    }

    private static bool IsUnderExcludedName(string relativeFolder, HashSet<string> excludedNames) =>
        relativeFolder.Length > 0 && relativeFolder.Split('/').Any(excludedNames.Contains);

    private static string Join(string prefix, string relative) =>
        prefix.Length == 0 ? relative : relative.Length == 0 ? prefix : prefix + "/" + relative;

    // The rules that apply to the entries of a folder: ancestor rules, then each folder's .gitignore from the root down. A folder
    // that is itself ignored (or under one) marks everything in it ignored; git does not read .gitignore files below it.
    private FolderRules RulesFor(string relativeFolder, HashSet<string> excludedNames)
    {
        lock (_gate)
        {
            if (_rulesByFolder.TryGetValue(relativeFolder, out FolderRules? cached))
            {
                return cached;
            }
        }

        FolderRules computed;
        if (relativeFolder.Length == 0)
        {
            (IgnoreRules ancestorRules, string prefix) = Ancestor();
            computed = new FolderRules(_enumerator.PushIfPresent(ancestorRules, Path.Combine(Root, ".gitignore"), prefix), prefix, IsIgnored: false);
        }
        else
        {
            int slash = relativeFolder.LastIndexOf('/');
            string parentRelative = slash < 0 ? string.Empty : relativeFolder[..slash];
            string name = slash < 0 ? relativeFolder : relativeFolder[(slash + 1)..];
            FolderRules parent = RulesFor(parentRelative, excludedNames);
            if (parent.IsIgnored || excludedNames.Contains(name) || parent.Rules.IsIgnored(Join(parent.Prefix, relativeFolder), isDirectory: true))
            {
                computed = parent with { IsIgnored = true };
            }
            else
            {
                string folderPath = Path.Combine(Root, relativeFolder.Replace('/', Path.DirectorySeparatorChar));
                computed = parent with
                {
                    Rules = _enumerator.PushIfPresent(parent.Rules, Path.Combine(folderPath, ".gitignore"), Join(parent.Prefix, relativeFolder)),
                };
            }
        }

        lock (_gate)
        {
            _rulesByFolder[relativeFolder] = computed;
        }

        return computed;
    }

    private (IgnoreRules Rules, string Prefix) Ancestor()
    {
        lock (_gate)
        {
            if (_ancestor is { } known)
            {
                return known;
            }
        }

        (IgnoreRules, string) loaded = _enumerator.LoadAncestorRules(Root);
        lock (_gate)
        {
            _ancestor ??= loaded;
            return _ancestor.Value;
        }
    }

    private sealed record FolderRules(IgnoreRules Rules, string Prefix, bool IsIgnored);
}
