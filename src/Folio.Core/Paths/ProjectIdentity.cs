using System.Diagnostics.CodeAnalysis;
using System.Security;
using System.Text;

namespace Folio.Core.Paths;

/// <summary>Which rule of ADR 0847 gave a project root.</summary>
public enum ProjectRootSource
{
    /// <summary>Rule 1: the main working tree of the git repository the path is in.</summary>
    Git,

    /// <summary>Rule 2: the nearest ancestor folder that holds a Beads project (<c>.beads</c>).</summary>
    Beads,
}

/// <summary>A project root (normalized, <see cref="ProjectIdentity.Normalize(string)"/>) and the rule that gave it.</summary>
public sealed record ProjectRootInfo(string Root, ProjectRootSource Source);

/// <summary>
/// The project a path belongs to (ADR 0847): one normalized root folder shared by documents, workspaces and Claude sessions, and
/// proposed to CC-Docket, the docket server and Minuit as the common key.
/// <list type="number">
/// <item><b>Git.</b> Inside a git working tree the root is the <b>main</b> working tree's top-level folder: the parent of the git
/// common dir, so a linked worktree (<c>.claude/worktrees/&lt;name&gt;</c>) maps to the repository it belongs to. The <c>.git</c>
/// metadata is read directly (a <c>.git</c> folder; or a <c>.git</c> file <c>gitdir: &lt;path&gt;</c> whose folder may hold a
/// <c>commondir</c> file naming the main <c>.git</c>); <c>git</c> is never started. A submodule, and a repository whose git dir
/// was moved out of its working tree (<c>--separate-git-dir</c>), is its own project: its common dir is not a folder named
/// <c>.git</c> inside a working tree, so its root is the working tree the <c>.git</c> file is in. Inside a bare repository there
/// is no git root.</item>
/// <item><b>Beads.</b> Otherwise the nearest ancestor (or the path itself) that holds a <c>.beads</c> folder with a Beads project
/// in it (<c>metadata.json</c>, <c>config.yaml</c>, <c>issues.jsonl</c> or <c>beads.db</c>). A <c>.beads</c> folder without any
/// of them (such as the per-user <c>~/.beads</c> of the tool itself) does not make a project.</item>
/// <item>Otherwise there is no project.</item>
/// </list>
/// Reading is bounded (at most <see cref="MaxDepth"/> folders up, stopping at the drive or share root; <c>.git</c> and
/// <c>commondir</c> files of at most <see cref="MaxMetadataBytes"/>), shares every file with other writers, and never writes.
/// Symbolic links and junctions are not resolved (the path as it was reached); letter case is taken from the disk where the
/// platform folds case (Windows, macOS), see <see cref="Find(string)"/>.
/// </summary>
public static class ProjectIdentity
{
    /// <summary>The most folders the search walks up from the starting path.</summary>
    public const int MaxDepth = 256;

    /// <summary>The largest <c>.git</c> or <c>commondir</c> file that is read; a larger one is not git metadata.</summary>
    public const int MaxMetadataBytes = 32 * 1024;

    private const string GitEntry = ".git";
    private const string GitFilePrefix = "gitdir:";

    private static readonly string[] BeadsMarkers = ["metadata.json", "config.yaml", "issues.jsonl", "beads.db"];

    /// <summary>Computes the project root of <paramref name="path"/> (a file or folder; a relative path is taken from the current
    /// folder). False when the path has no project or cannot be read.</summary>
    public static bool TryCompute(string path, [NotNullWhen(true)] out string? root)
    {
        root = Find(path)?.Root;
        return root is not null;
    }

    /// <summary>The project root of <paramref name="path"/> and the rule that gave it, or null when it has none. The root is
    /// normalized (<see cref="Normalize(string)"/>) and, on Windows and macOS, each folder name below the drive or share is
    /// spelled as stored on disk (a name the disk does not list, or a folder that cannot be read, is kept as given).</summary>
    public static ProjectRootInfo? Find(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        string start;
        try
        {
            start = Normalize(Path.GetFullPath(path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or IOException or SecurityException)
        {
            return null;
        }

        if (FindGitRoot(start) is { } git)
        {
            return new ProjectRootInfo(WithDiskCase(git), ProjectRootSource.Git);
        }

        return FindBeadsRoot(start) is { } beads ? new ProjectRootInfo(WithDiskCase(beads), ProjectRootSource.Beads) : null;
    }

    /// <summary>
    /// The normalized form of a fully qualified path (ADR 0847), without touching the disk: <c>.</c> and <c>..</c> resolved, no
    /// trailing separator except on a root (<c>C:\</c>, <c>/</c>); on Windows backslashes, an upper-case drive letter, UNC paths
    /// kept as UNC (<c>\\server\share\...</c>), and the <c>\\?\</c> prefix of a drive or UNC path dropped. Symbolic links are not
    /// resolved and letter case is kept as given.
    /// </summary>
    /// <exception cref="ArgumentException">The path is empty or not fully qualified (relative, or drive-relative such as <c>C:x</c>).</exception>
    public static string Normalize(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string p = path;
        if (OperatingSystem.IsWindows())
        {
            if (p.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) || p.StartsWith(@"\\.\UNC\", StringComparison.OrdinalIgnoreCase))
            {
                p = @"\\" + p[8..];
            }
            else if (p.Length >= 6 && (p.StartsWith(@"\\?\", StringComparison.Ordinal) || p.StartsWith(@"\\.\", StringComparison.Ordinal))
                && char.IsAsciiLetter(p[4]) && p[5] == ':')
            {
                p = p[4..];
            }
        }

        if (!Path.IsPathFullyQualified(p))
        {
            throw new ArgumentException($"'{path}' is not a fully qualified path.", nameof(path));
        }

        string full = Path.GetFullPath(p);
        int rootLength = Path.GetPathRoot(full)?.Length ?? 0;
        int end = full.Length;
        while (end > rootLength && end > 1 && IsSeparator(full[end - 1]))
        {
            end--;
        }

        full = full[..end];
        if (OperatingSystem.IsWindows() && full.Length >= 2 && full[1] == ':' && char.IsAsciiLetterLower(full[0]))
        {
            full = string.Concat(char.ToUpperInvariant(full[0]).ToString(), full.AsSpan(1));
        }

        return full;
    }

    /// <summary><see cref="Normalize(string)"/>, false instead of an exception for a path that is not fully qualified.</summary>
    public static bool TryNormalize(string? path, [NotNullWhen(true)] out string? normalized)
    {
        normalized = null;
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            normalized = Normalize(path);
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>True when two roots name the same project: both normalize (<see cref="Normalize(string)"/>) and the results are
    /// equal by the platform's case rule (<see cref="PathIdentity"/>). A path that is not fully qualified equals nothing.</summary>
    public static bool Equals(string? a, string? b) => Equals(a, b, PathIdentity.PlatformCase);

    /// <summary><see cref="Equals(string?, string?)"/> with the case rule <paramref name="rule"/> (another platform's roots).</summary>
    public static bool Equals(string? a, string? b, PathCase rule) =>
        TryNormalize(a, out string? x) && TryNormalize(b, out string? y) && PathIdentity.Equals(x, y, rule);

    // Rule 1. Walks up like git's discovery: a valid ".git" folder or a ".git" file in a folder makes it a working tree; a folder
    // that is itself a git dir ends the search (a bare repository: no root; inside a ".git" folder: its repository).
    private static string? FindGitRoot(string start)
    {
        int depth = 0;
        for (string? dir = start; dir is not null && depth < MaxDepth; dir = Path.GetDirectoryName(dir), depth++)
        {
            string entry = Path.Join(dir, GitEntry);
            if (Directory.Exists(entry))
            {
                if (IsGitDir(entry))
                {
                    return RootOf(dir, entry);
                }

                // Git skips a ".git" folder that is not a repository and goes on searching upward.
                continue;
            }

            if (File.Exists(entry))
            {
                // Git stops at a ".git" file: one that does not lead to a repository is an error, not a reason to look further up.
                return ReadGitFile(entry, dir) is { } gitDir && IsGitDir(gitDir) ? RootOf(dir, gitDir) : null;
            }

            if (IsGitDir(dir))
            {
                return RootOf(workTree: null, dir);
            }
        }

        return null;
    }

    // The main working tree of the repository whose git dir is gitDir: the parent of its common dir when that is a ".git" folder.
    // Otherwise (submodule, separate git dir, bare) the working tree the search came from, if any.
    private static string? RootOf(string? workTree, string gitDir)
    {
        if (CommonDir(gitDir) is not { } common)
        {
            return null;
        }

        if (PathIdentity.Equals(Path.GetFileName(common), GitEntry) && Path.GetDirectoryName(common) is { } main)
        {
            return main;
        }

        return workTree;
    }

    // Git's is_git_directory: HEAD, and objects and refs in the common dir.
    private static bool IsGitDir(string dir)
    {
        if (!File.Exists(Path.Join(dir, "HEAD")) || CommonDir(dir) is not { } common)
        {
            return false;
        }

        return Directory.Exists(Path.Join(common, "objects")) && Directory.Exists(Path.Join(common, "refs"));
    }

    // The git common dir: the folder named by gitDir's "commondir" file (relative to gitDir unless absolute), else gitDir itself.
    // Null when the file exists but cannot be read or is empty.
    private static string? CommonDir(string gitDir)
    {
        string file = Path.Join(gitDir, "commondir");
        if (!File.Exists(file))
        {
            return gitDir;
        }

        return ReadMetadataLine(file) is { Length: > 0 } value ? Resolve(gitDir, value) : null;
    }

    // A ".git" file: "gitdir: <path>", the path relative to the folder holding the file unless absolute.
    private static string? ReadGitFile(string file, string dir)
    {
        string? text = ReadMetadataLine(file);
        if (text is null || !text.StartsWith(GitFilePrefix, StringComparison.Ordinal))
        {
            return null;
        }

        string value = text[GitFilePrefix.Length..].Trim();
        return value.Length > 0 ? Resolve(dir, value) : null;
    }

    private static string? Resolve(string baseDir, string value)
    {
        try
        {
            string combined = Path.IsPathFullyQualified(value) ? value : Path.Join(baseDir, value);
            return Normalize(Path.GetFullPath(combined));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    // The file's text without its trailing line ends (as git reads both files), or null when it is too large or unreadable. Read
    // with every share mode, so a writer (git itself) is never blocked.
    private static string? ReadMetadataLine(string file)
    {
        try
        {
            using var stream = new FileStream(
                file, new FileStreamOptions
                {
                    Mode = FileMode.Open,
                    Access = FileAccess.Read,
                    Share = FileShare.ReadWrite | FileShare.Delete,
                    BufferSize = 0,
                });
            byte[] buffer = new byte[MaxMetadataBytes + 1];
            int total = 0;
            int read;
            while (total < buffer.Length && (read = stream.Read(buffer, total, buffer.Length - total)) > 0)
            {
                total += read;
            }

            if (total > MaxMetadataBytes)
            {
                return null;
            }

            string text = Encoding.UTF8.GetString(buffer, 0, total);
            return text.TrimEnd('\r', '\n');
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return null;
        }
    }

    // Rule 2: the nearest folder (the path itself or an ancestor) whose ".beads" folder holds a Beads project.
    private static string? FindBeadsRoot(string start)
    {
        int depth = 0;
        for (string? dir = start; dir is not null && depth < MaxDepth; dir = Path.GetDirectoryName(dir), depth++)
        {
            string beads = Path.Join(dir, ".beads");
            if (Directory.Exists(beads) && Array.Exists(BeadsMarkers, marker => File.Exists(Path.Join(beads, marker))))
            {
                return dir;
            }
        }

        return null;
    }

    // Each folder name below the drive or share as the disk lists it, on platforms that fold case (elsewhere the given text is the
    // name). One filtered listing per folder; links are listed under their own name, never followed. On any failure the rest of
    // the path is kept as given.
    internal static string WithDiskCase(string path)
    {
        if (PathIdentity.PlatformCase == PathCase.Sensitive)
        {
            return path;
        }

        string? root = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root))
        {
            return path;
        }

        string[] names = path[root.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        var options = new EnumerationOptions
        {
            MatchType = MatchType.Simple,
            MatchCasing = MatchCasing.CaseInsensitive,
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
            AttributesToSkip = 0,
        };
        string current = root;
        for (int i = 0; i < names.Length; i++)
        {
            string name = names[i];
            string? stored = null;
            if (name.AsSpan().IndexOfAny('*', '?') < 0)
            {
                try
                {
                    foreach (FileSystemInfo info in new DirectoryInfo(current).EnumerateFileSystemInfos(name, options))
                    {
                        if (string.Equals(info.Name, name, StringComparison.OrdinalIgnoreCase))
                        {
                            stored = info.Name;
                            break;
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or ArgumentException)
                {
                    // Keep the rest as given.
                }
            }

            current = Path.Join(current, stored ?? name);
        }

        return current;
    }

    private static bool IsSeparator(char c) => c == Path.DirectorySeparatorChar || c == Path.AltDirectorySeparatorChar;
}
