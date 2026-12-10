using Folio.Core.CommandLine;
using Folio.Core.Recent;

namespace Folio.App.Wpf.Services;

/// <summary>One item of the taskbar jump list, independent of the WPF types (ADR 0184).</summary>
/// <param name="Kind">Whether the item came from the recent files or the recent folders.</param>
/// <param name="Path">Full path of the file or folder (what the entry opens).</param>
/// <param name="Title">The text in the list: the file or folder name, with the parent folder added when two items share a name.</param>
/// <param name="Description">The tooltip: the full path.</param>
/// <param name="Arguments">Command-line arguments that make Folio open <paramref name="Path"/>: <c>-- "path"</c>, quoted.</param>
/// <param name="Category">The jump list group the item is shown in.</param>
internal sealed record JumpListEntry(RecentKind Kind, string Path, string Title, string Description, string Arguments, string Category);

/// <summary>Turns the recent files and folders of the Core MRU into jump list entries (pure; no WPF, no shell).</summary>
internal static class JumpListMapper
{
    public const string FilesCategory = "Recent files";
    public const string FoldersCategory = "Recent folders";

    /// <summary>
    /// Windows shows about ten items below the tasks by default (the user can change it) and drops the rest, so more would
    /// only be wasted work. The files and folders share these slots.
    /// </summary>
    public const int MaxItems = 10;

    /// <summary>Slots kept for folders when there are any, so a long file list does not push them out.</summary>
    public const int ReservedFolderSlots = 3;

    /// <summary>
    /// Maps the lists (pinned first, then newest first, as the store returns them) to at most <see cref="MaxItems"/>
    /// entries: up to <see cref="ReservedFolderSlots"/> folders, then files in the remaining slots. Files come before
    /// folders in the result.
    /// </summary>
    public static IReadOnlyList<JumpListEntry> Map(IReadOnlyList<RecentEntry> files, IReadOnlyList<RecentEntry> folders)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(folders);

        int folderCount = Math.Min(folders.Count, ReservedFolderSlots);
        int fileCount = Math.Min(files.Count, MaxItems - folderCount);
        folderCount = Math.Min(folders.Count, MaxItems - fileCount);

        var items = new List<(RecentKind Kind, string Path)>(fileCount + folderCount);
        items.AddRange(files.Take(fileCount).Select(f => (RecentKind.File, f.Path)));
        items.AddRange(folders.Take(folderCount).Select(f => (RecentKind.Folder, f.Path)));

        string[] titles = [.. items.Select(i => NameOf(i.Path))];
        var duplicated = titles.GroupBy(t => t, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var result = new List<JumpListEntry>(items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            (RecentKind kind, string path) = items[i];
            string title = duplicated.Contains(titles[i]) ? $"{titles[i]} ({ParentNameOf(path)})" : titles[i];
            result.Add(new JumpListEntry(
                kind,
                path,
                title,
                path,
                // "--": the path is a path even if it started with a dash. Quoting follows CommandLineToArgvW.
                WindowsCommandLine.BuildArguments(["--", path]),
                kind == RecentKind.File ? FilesCategory : FoldersCategory));
        }

        return result;
    }

    private static string NameOf(string path)
    {
        string name = System.IO.Path.GetFileName(path.TrimEnd('\\', '/'));
        return name.Length > 0 ? name : path; // "C:\" has no name
    }

    private static string ParentNameOf(string path)
    {
        string? parent = System.IO.Path.GetDirectoryName(path.TrimEnd('\\', '/'));
        if (string.IsNullOrEmpty(parent))
        {
            return path;
        }

        string name = System.IO.Path.GetFileName(parent);
        return name.Length > 0 ? name : parent;
    }
}
