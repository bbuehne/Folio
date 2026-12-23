using System.Security;
using System.Text;
using Folio.Core.IO;
using Folio.Core.Paths;
using Folio.Core.Watching;

namespace Folio.Core.Git;

/// <summary>
/// A Git working tree on this computer and where its data is (ADR 0873). Found by reading, as every other Git feature of Folio: no
/// program is started, nothing is written, and nothing the repository names is run.
/// </summary>
/// <param name="WorkTree">The top folder of the working tree.</param>
/// <param name="GitDirectory">Its own Git folder: HEAD and the index. For a linked worktree or a submodule not inside the working tree.</param>
/// <param name="CommonDirectory">The folder with the objects and branches; the same as <paramref name="GitDirectory"/> except in a linked worktree.</param>
public sealed record GitRepository(string WorkTree, string GitDirectory, string CommonDirectory)
{
    private const int MaxDepth = 256;
    private const int MaxMetadataBytes = 32 * 1024;
    private const int MaxConfigBytes = 1024 * 1024;

    // What the reader knows, or need not know because it only concerns writing. Git's rule: do not touch a repository with others.
    private static readonly HashSet<string> KnownExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "noop", "noop-v1", "preciousObjects", "partialClone", "worktreeConfig", "objectFormat", "compatObjectFormat", "refStorage", "relativeWorktrees",
    };

    /// <summary>The length of object names: 20 bytes, or 32 for a SHA-256 repository.</summary>
    internal int IdLength { get; private init; } = GitId.Sha1Length;

    /// <summary>Branches are in the reftable format, not in files.</summary>
    internal bool HasReftable { get; private init; }

    /// <summary>
    /// The folders whose direct entries change with the repository's state: its Git folder (HEAD, the index) and the one with the branch
    /// HEAD names now (ADR 0873). Reads the disk; never throws for what it finds.
    /// </summary>
    public IReadOnlyList<string> StateFolders() => [.. new[] { GitDirectory }.Concat(GitHead.BranchFolders(this)).Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// The repository whose working tree holds <paramref name="path"/> (a file or a folder), or null: there is none, the path is inside a
    /// Git folder, the repository is bare or of a kind Folio cannot read, or it (or its data) is not on a drive of this computer.
    /// Reads the disk: call it off the UI thread. Never throws for what it finds.
    /// </summary>
    public static GitRepository? Find(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        try
        {
            string start = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            return IsOnThisComputer(start) ? Search(start) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or SecurityException or GitFormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// The '/'-separated path of <paramref name="fullPath"/> from <see cref="WorkTree"/>, "" for the working tree itself, or null when it
    /// is not inside it.
    /// </summary>
    public string? RelativeOf(string fullPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(fullPath));
        if (PathIdentity.Equals(full, WorkTree))
        {
            return string.Empty;
        }

        string prefix = Path.EndsInDirectorySeparator(WorkTree) ? WorkTree : WorkTree + Path.DirectorySeparatorChar;
        return full.StartsWith(prefix, PathIdentity.Comparison) ? full[prefix.Length..].Replace(Path.DirectorySeparatorChar, '/') : null;
    }

    /// <summary>
    /// True for a full path on a drive of this computer. A repository can name other folders (its data, shared objects, a file of
    /// patterns); one on a server would make Folio log on there only because a folder was opened, so those are never touched.
    /// </summary>
    internal static bool IsOnThisComputer(string fullPath) => IsOnThisComputer(fullPath, PathPolicy.IsPollOnly);

    /// <summary>The same with the check for a network drive given, for tests: a drive letter can stand for a server.</summary>
    internal static bool IsOnThisComputer(string fullPath, Func<string, bool> isNetworkDrive)
    {
        if (!Path.IsPathFullyQualified(fullPath))
        {
            return false;
        }

        if (OperatingSystem.IsWindows() && !(fullPath.Length >= 3 && char.IsAsciiLetter(fullPath[0]) && fullPath[1] == ':' && fullPath[2] is '\\' or '/'))
        {
            return false; // \\server\share, \\?\..., \\.\...
        }

        return !isNetworkDrive(fullPath);
    }

    /// <summary>True for a symbolic link or junction (a cloud drive's folder is a reparse point too, and no link).</summary>
    internal static bool IsLink(FileSystemInfo info) => (info.Attributes & FileAttributes.ReparsePoint) != 0 && info.LinkTarget is not null;

    /// <summary>
    /// Refuses a link inside a Git folder. Git writes none there, and one could lead to a server, so it is refused before anything opens it.
    /// </summary>
    /// <exception cref="GitFormatException">The file or folder is a link.</exception>
    internal static void RefuseLink(string path)
    {
        if (IsLink(new FileInfo(path)))
        {
            throw new GitFormatException("A file of the Git folder is a link.");
        }
    }

    /// <summary><see cref="ReadText"/> for a file inside a Git folder, which may not be a link.</summary>
    /// <exception cref="GitFormatException">It is a link, or larger than <paramref name="maxBytes"/>.</exception>
    internal static string? ReadOwnText(string path, int maxBytes)
    {
        RefuseLink(path);
        return ReadText(path, maxBytes);
    }

    /// <summary>A small text file, or null when it does not exist.</summary>
    /// <exception cref="GitFormatException">It is larger than <paramref name="maxBytes"/>.</exception>
    internal static string? ReadText(string path, int maxBytes)
    {
        try
        {
            byte[] bytes = SharedFile.ReadUpTo(path, maxBytes + 1L);
            return bytes.Length > maxBytes ? throw new GitFormatException("A Git file is larger than expected.") : Encoding.UTF8.GetString(bytes);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    private static GitRepository? Search(string start)
    {
        int depth = 0;
        for (string? folder = start; folder is not null && depth < MaxDepth; folder = Path.GetDirectoryName(folder), depth++)
        {
            string entry = Path.Join(folder, ".git");
            var directory = new DirectoryInfo(entry);
            if (directory.Exists)
            {
                if (IsLink(directory))
                {
                    return null;
                }

                if (IsGitDirectory(entry, entry))
                {
                    return Open(folder, entry, entry);
                }

                continue; // Git goes on searching as well
            }

            if (File.Exists(entry))
            {
                // A linked worktree or a submodule. A file that leads nowhere is an error to Git, not a reason to look further up.
                return OpenThroughFile(folder, entry);
            }

            if (IsGitDirectory(folder, folder))
            {
                return null; // inside a Git folder, or a bare repository
            }
        }

        return null;
    }

    private static GitRepository? OpenThroughFile(string workTree, string file)
    {
        const string Prefix = "gitdir:";
        if (IsLink(new FileInfo(file)) || ReadText(file, MaxMetadataBytes) is not { } text || !text.StartsWith(Prefix, StringComparison.Ordinal)
            || Resolve(workTree, text[Prefix.Length..].Trim()) is not { } gitDirectory)
        {
            return null;
        }

        string common = gitDirectory;
        if (ReadOwnText(Path.Join(gitDirectory, "commondir"), MaxMetadataBytes) is { } commonText)
        {
            if (Resolve(gitDirectory, commonText.Trim()) is not { } resolved)
            {
                return null;
            }

            common = resolved;
        }

        return IsGitDirectory(gitDirectory, common) ? Open(workTree, gitDirectory, common) : null;
    }

    /// <summary>A path a Git file names, relative to <paramref name="folder"/>; null when it is empty or not on this computer.</summary>
    internal static string? Resolve(string folder, string value)
    {
        if (value.Length == 0 || value.Contains('\0', StringComparison.Ordinal))
        {
            return null;
        }

        // Before anything looks at the disk: "\\server\share", "//server/share" and "/folder" are rooted and refused here.
        if (Path.IsPathRooted(value) && !Path.IsPathFullyQualified(value))
        {
            return null;
        }

        string combined = Path.IsPathRooted(value) ? value : Path.Join(folder, value);
        if (!IsOnThisComputer(combined))
        {
            return null;
        }

        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(combined));
        return IsOnThisComputer(full) ? full : null;
    }

    private static bool IsGitDirectory(string gitDirectory, string common) =>
        File.Exists(Path.Join(gitDirectory, "HEAD")) && IsPlainFolder(Path.Join(common, "objects")) && IsPlainFolder(Path.Join(common, "refs"));

    internal static bool IsPlainFolder(string path)
    {
        var info = new DirectoryInfo(path);
        return info.Exists && !IsLink(info);
    }

    private static GitRepository? Open(string workTree, string gitDirectory, string common)
    {
        GitConfigFile config = GitConfigFile.Parse(ReadOwnText(Path.Join(common, "config"), MaxConfigBytes) ?? string.Empty);
        if (config["core.repositoryformatversion"] is { } version && version is not ("0" or "1"))
        {
            return null;
        }

        if (config["core.repositoryformatversion"] is "1" && config.Keys("extensions").Any(e => !KnownExtensions.Contains(e)))
        {
            return null;
        }

        if (PathIdentity.Equals(gitDirectory, common))
        {
            // Only the main working tree has these two; a linked worktree of a bare repository is a normal one.
            GitConfigFile own = config.IsTrue("extensions.worktreeConfig")
                ? GitConfigFile.Parse(ReadOwnText(Path.Join(gitDirectory, "config.worktree"), MaxConfigBytes) ?? string.Empty)
                : config;
            if ((own["core.bare"] is null ? config : own).IsTrue("core.bare"))
            {
                return null;
            }

            if ((own["core.worktree"] ?? config["core.worktree"]) is { } elsewhere && !PathIdentity.Equals(Resolve(gitDirectory, elsewhere), workTree))
            {
                return null;
            }
        }

        bool sha256;
        switch (config["extensions.objectFormat"]?.ToLowerInvariant())
        {
            case null or "sha1":
                sha256 = false;
                break;
            case "sha256":
                sha256 = true;
                break;
            default:
                return null;
        }

        bool reftable;
        switch (config["extensions.refStorage"]?.ToLowerInvariant())
        {
            case null or "files":
                reftable = false;
                break;
            case "reftable":
                reftable = true;
                break;
            default:
                return null;
        }

        return new GitRepository(workTree, gitDirectory, common) { IdLength = sha256 ? GitId.Sha256Length : GitId.Sha1Length, HasReftable = reftable };
    }
}
