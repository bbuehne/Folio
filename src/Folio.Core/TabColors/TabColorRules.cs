using Folio.Core.Paths;
using Folio.Core.Recent;

namespace Folio.Core.TabColors;

/// <summary>Where a tab's color comes from.</summary>
public enum TabColorSource
{
    /// <summary>The tab has no color.</summary>
    None = 0,

    /// <summary>The untitled tab's own color (kept with the session; an untitled tab has no path for a rule).</summary>
    Tab,

    /// <summary>A rule on the file itself.</summary>
    File,

    /// <summary>A rule on a folder that contains the file (the repository root, a folder above it or below it).</summary>
    Folder,

    /// <summary>
    /// No rule applies and <c>display.colorTabsByRepository</c> is on: the color this run gave the file's git repository
    /// (<see cref="RepositoryColors"/>). Never saved.
    /// </summary>
    Automatic,
}

/// <summary>
/// One persisted rule (folio-7s4, ADR 0823): <see cref="Path"/> is a folder (every file inside it, at any depth) or a single file
/// (that file only). Rules at every level coexist; the deepest one that applies wins (<see cref="TabColorRules.Resolve"/>). The path
/// is normalized (<see cref="TabColorRules.NormalizePath"/>); identity is that path compared without regard to case.
/// </summary>
public sealed record TabColorRule(string Path, TabColor Color);

/// <summary>A tab's color after precedence, and where it came from.</summary>
/// <param name="Color">The color shown, or null for none.</param>
/// <param name="Source">Where it came from.</param>
/// <param name="RulePath">
/// The path of the rule that applies (for <see cref="TabColorSource.File"/> and <see cref="TabColorSource.Folder"/>), the repository root
/// (for <see cref="TabColorSource.Automatic"/>), else null.
/// </param>
public sealed record TabColorResolution(TabColor? Color, TabColorSource Source, string? RulePath)
{
    /// <summary>No color.</summary>
    public static TabColorResolution None { get; } = new(null, TabColorSource.None, null);

    /// <summary>
    /// The color in words, for the tooltip and UI Automation (so color is never the only cue): "Color: Blue", "Color: Blue, set on
    /// this file" or "Color: Green, from folder C:\repo". Null when there is no color.
    /// </summary>
    public string? Description => Color is not { } color
        ? null
        : Source switch
        {
            TabColorSource.Folder => $"Color: {TabColorPalette.Get(color).Name}, from folder {RulePath}",
            TabColorSource.File => $"Color: {TabColorPalette.Get(color).Name}, set on this file",
            TabColorSource.Automatic => $"Color: {TabColorPalette.Get(color).Name} (automatic, repository {RepositoryName(RulePath)})",
            _ => $"Color: {TabColorPalette.Get(color).Name}",
        };

    private static string RepositoryName(string? root) =>
        root is null ? string.Empty : System.IO.Path.GetFileName(root.TrimEnd(System.IO.Path.DirectorySeparatorChar)) is { Length: > 0 } name ? name : root;
}

/// <summary>
/// Tab color precedence (ADR 0823): the rule with the deepest path that contains the file wins. A rule on the file itself is the
/// deepest possible; a deeper folder beats a shallower one. Setting a rule on a child never removes a parent's rule, it only
/// overrides it for what is inside the child. An untitled tab takes only its own color.
/// </summary>
public static class TabColorRules
{
    /// <summary>
    /// Resolves the color of a tab. <paramref name="own"/> (an untitled tab's color) applies only when <paramref name="filePath"/> is
    /// null. Otherwise the rule whose path equals the file, else the deepest folder rule containing it, applies (paths compared without
    /// regard to case after normalization).
    /// </summary>
    public static TabColorResolution Resolve(TabColor? own, string? filePath, IEnumerable<TabColorRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (filePath is null)
        {
            return own is { } color ? new TabColorResolution(color, TabColorSource.Tab, null) : TabColorResolution.None;
        }

        if (RecentPath.TryNormalize(filePath) is not { } file)
        {
            return TabColorResolution.None;
        }

        TabColorRule? best = null;
        bool bestIsFile = false;
        foreach (TabColorRule rule in rules)
        {
            bool isFile = string.Equals(rule.Path, file, PathIdentity.Comparison);
            if (isFile)
            {
                best = rule;
                bestIsFile = true;
                break;
            }

            if (Contains(rule.Path, file) && (best is null || rule.Path.Length > best.Path.Length))
            {
                best = rule;
            }
        }

        return best is null
            ? TabColorResolution.None
            : new TabColorResolution(best.Color, bestIsFile ? TabColorSource.File : TabColorSource.Folder, best.Path);
    }

    /// <summary>
    /// True when <paramref name="path"/> is strictly inside <paramref name="folder"/>. Both must already be normalized
    /// (<see cref="NormalizePath"/>). A root such as <c>C:\</c> or <c>/</c> contains everything on it.
    /// </summary>
    public static bool Contains(string folder, string path)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(path);
        if (path.Length <= folder.Length || !path.StartsWith(folder, PathIdentity.Comparison))
        {
            return false;
        }

        return folder.EndsWith(Path.DirectorySeparatorChar) || path[folder.Length] == Path.DirectorySeparatorChar;
    }

    /// <summary>True when <paramref name="path"/> is <paramref name="folderOrFile"/> or inside it (both normalized).</summary>
    public static bool IsSameOrInside(string folderOrFile, string path) =>
        string.Equals(folderOrFile, path, PathIdentity.Comparison) || Contains(folderOrFile, path);

    /// <summary>The normalized form of a path used as a rule's identity, or null when it is not a usable absolute path.</summary>
    public static string? NormalizePath(string? path) => RecentPath.TryNormalize(path);

    /// <summary>The folder that holds <paramref name="filePath"/>, normalized; null for an unusable path or a root.</summary>
    public static string? FolderOf(string? filePath) =>
        RecentPath.TryNormalize(filePath) is { } file && Path.GetDirectoryName(file) is { Length: > 0 } dir ? RecentPath.TryNormalize(dir) : null;

    /// <summary>
    /// The levels of <paramref name="filePath"/> from the root down: the drive or share root, each folder, then the file itself (all
    /// normalized). Empty for an unusable path.
    /// </summary>
    public static IReadOnlyList<string> Levels(string? filePath)
    {
        if (RecentPath.TryNormalize(filePath) is not { } file)
        {
            return [];
        }

        var levels = new List<string>();
        for (string? p = file; !string.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
        {
            levels.Add(p);
        }

        levels.Reverse();
        return levels;
    }
}
