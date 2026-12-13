using Folio.Core.Recent;

namespace Folio.Core.TabColors;

/// <summary>What kind of folder <see cref="ProjectRoot.Find"/> returned.</summary>
public enum ProjectRootKind
{
    /// <summary>The root of a git working tree: it holds a <c>.git</c> folder, or a <c>.git</c> file (worktrees, submodules).</summary>
    GitRepository = 0,

    /// <summary>No repository contains the file: the folder open in the window's sidebar, which does.</summary>
    WorkspaceFolder,
}

/// <summary>A project root and how it was found.</summary>
public sealed record ProjectRootResult(string Path, ProjectRootKind Kind);

/// <summary>
/// The repository root for tab colors (folio-7s4, ADR 0823): where the Tab Color dialog starts and what the automatic colors group by.
/// Kept in this one small function so a different answer (another marker, the workspace folder) changes one place.
/// <para>
/// The rule: walk up from the file's folder to the drive root and stop at the first folder that holds an entry named
/// <c>.git</c> (a folder in a normal clone, a file in a linked worktree or a submodule). No git process runs and nothing is
/// read. When there is none and a <c>workspaceRoot</c> is given, that folder counts if the file is inside it (tab colors pass
/// none). Otherwise there is no project.
/// </para>
/// </summary>
public static class ProjectRoot
{
    /// <summary>The name a git working tree's marker has.</summary>
    public const string GitMarker = ".git";

    /// <summary>
    /// Finds the project root of <paramref name="filePath"/>. <paramref name="markerExists"/> answers whether a folder holds a
    /// <c>.git</c> entry (default: <see cref="HasGitMarker"/>, a file or folder test). Never throws for file system problems: a
    /// folder that cannot be tested counts as having no marker.
    /// </summary>
    /// <param name="filePath">Absolute path of the file.</param>
    /// <param name="workspaceRoot">The folder open in the window's sidebar, or null.</param>
    /// <param name="markerExists">Test seam for the marker check.</param>
    public static ProjectRootResult? Find(string? filePath, string? workspaceRoot, Func<string, bool>? markerExists = null)
    {
        if (TabColorRules.FolderOf(filePath) is not { } folder)
        {
            return null;
        }

        Func<string, bool> exists = markerExists ?? HasGitMarker;
        for (string? dir = folder; !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
        {
            bool found;
            try
            {
                found = exists(dir);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                found = false;
            }

            if (found)
            {
                return new ProjectRootResult(RecentPath.Normalize(dir), ProjectRootKind.GitRepository);
            }
        }

        if (TabColorRules.NormalizePath(workspaceRoot) is { } workspace && RecentPath.TryNormalize(filePath) is { } file
            && TabColorRules.Contains(workspace, file))
        {
            return new ProjectRootResult(workspace, ProjectRootKind.WorkspaceFolder);
        }

        return null;
    }

    /// <summary>True when <paramref name="folder"/> holds a <c>.git</c> folder or file.</summary>
    public static bool HasGitMarker(string folder)
    {
        string marker = Path.Combine(folder, GitMarker);
        return Directory.Exists(marker) || File.Exists(marker);
    }
}
