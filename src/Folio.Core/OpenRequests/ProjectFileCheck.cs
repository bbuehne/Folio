using Folio.Core.Ipc;

namespace Folio.Core.OpenRequests;

/// <summary>What the disk says about one name in a folder. <see cref="LinkTarget"/> is the text stored in a link, not followed.</summary>
/// <param name="Name">The name as stored on the disk.</param>
/// <param name="IsFolder">A folder, or a link made for a folder.</param>
/// <param name="LinkTarget">Where the link leads, as written in it; null when the entry is not a link.</param>
public sealed record FolderEntry(string Name, bool IsFolder, string? LinkTarget);

/// <summary>The few disk questions of <see cref="ProjectFileCheck"/>, behind an interface so that each platform answers them its own way
/// (ADR 0842) and tests can show that another computer is never contacted.</summary>
public interface IProjectDisk
{
    /// <summary>The user's profile folder, or null when there is none.</summary>
    string? UserProfile { get; }

    /// <summary>True when <paramref name="root"/> (like <c>C:\</c>) is a fixed or removable drive of this computer. Must not contact a network.</summary>
    bool IsLocalDrive(string root);

    /// <summary>The entry called <paramref name="name"/> in <paramref name="folder"/>, or null when there is none or it cannot be read.
    /// <paramref name="folder"/> holds no links. A short (8.3) name is not an entry's name.</summary>
    FolderEntry? Find(string folder, string name);
}

/// <summary>A project folder and a file in it after all links were followed: full paths with the names as stored on the disk.</summary>
public sealed record ProjectFile(string Folder, string Path);

/// <summary>
/// Whether a connector's request names a file that may be opened this way (ADR 0881 section 3, rules 4 to 6). Links are read one by one
/// and never followed by the system, so a link to another computer ends the check without contacting it.
/// </summary>
/// <param name="disk">The disk questions.</param>
/// <param name="isShownKind">Whether Folio shows a file of this name.</param>
/// <param name="isSecret">Whether a file of this name usually holds secrets.</param>
public sealed class ProjectFileCheck(IProjectDisk disk, Func<string, bool> isShownKind, Func<string, bool> isSecret)
{
    private const int MaxLinks = 32;
    private static readonly string[] ProjectMarks = [".git", ".beads"];

    /// <summary>The folder and file with links followed, or null when the request is not for a file that opens this way.</summary>
    public ProjectFile? Check(OpenFileRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Follow(request.ProjectPath) is not { IsFolder: true } project || !IsProjectFolder(project.Path))
        {
            return null;
        }

        if (Follow(Path.Join(project.Path, request.RelativePath.Replace('/', Path.DirectorySeparatorChar))) is not { IsFolder: false } file
            || !file.Path.StartsWith(project.Path + Path.DirectorySeparatorChar, PathComparison))
        {
            return null;
        }

        string[] names = file.Path[(project.Path.Length + 1)..].Split(Path.DirectorySeparatorChar);
        if (names.Any(name => ProjectMarks.Contains(name, StringComparer.OrdinalIgnoreCase)))
        {
            return null;
        }

        // Both names count: the one asked for, and the one a link leads to.
        string asked = request.RelativePath[(request.RelativePath.LastIndexOf('/') + 1)..];
        return IsOpenable(names[^1]) && IsOpenable(asked) ? new ProjectFile(project.Path, file.Path) : null;
    }

    private static StringComparison PathComparison =>
        OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    private bool IsOpenable(string name) => isShownKind(name) && !isSecret(name);

    private bool IsProjectFolder(string folder)
    {
        if (string.Equals(folder, Path.GetPathRoot(folder), PathComparison))
        {
            return false;
        }

        if (disk.UserProfile is { Length: > 0 } profile
            && (Path.TrimEndingDirectorySeparator(profile) + Path.DirectorySeparatorChar).StartsWith(folder + Path.DirectorySeparatorChar, PathComparison))
        {
            return false;
        }

        return ProjectMarks.Any(mark => disk.Find(folder, mark) is not null);
    }

    // Walks the path name by name from the drive's root. A link starts the walk again at its target.
    private (string Path, bool IsFolder)? Follow(string path)
    {
        for (int links = 0; links <= MaxLinks; links++)
        {
            if (!DisplayPaths.TryNormalize(path, out string? full, out _) || Path.GetPathRoot(full) is not { } root || !disk.IsLocalDrive(root))
            {
                return null;
            }

            string[] names = full![root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
            string reached = root.ToUpperInvariant(); // ADR 0847: one spelling of the drive letter
            bool isFolder = true;
            string? next = null;
            for (int i = 0; i < names.Length; i++)
            {
                if (!isFolder || disk.Find(reached, names[i]) is not { } entry)
                {
                    return null;
                }

                if (entry.LinkTarget is { } target)
                {
                    // A relative target starts at the folder that holds the link; Path.Combine keeps a full one as it is.
                    next = Path.Join(Path.Combine(reached, target), string.Join(Path.DirectorySeparatorChar, names[(i + 1)..]));
                    break;
                }

                reached = Path.Join(reached, entry.Name);
                isFolder = entry.IsFolder;
            }

            if (next is null)
            {
                return (reached, isFolder);
            }

            path = next;
        }

        return null;
    }
}
