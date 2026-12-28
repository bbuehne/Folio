using Folio.Core.Paths;

namespace Folio.ViewModels.Shell;

/// <summary>
/// The titles of an Open Recent menu that shows names instead of paths, as Mac menus do (ADR 0888). Entries with the same name also say
/// which folder they are in.
/// </summary>
public static class RecentMenuTitles
{
    /// <summary>One title for each of <paramref name="paths"/>, in the same order.</summary>
    /// <param name="paths">Full paths of files or of folders.</param>
    /// <param name="home">The user's folder, written as "~" in a title.</param>
    public static IReadOnlyList<string> For(IReadOnlyList<string> paths, string home)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentException.ThrowIfNullOrEmpty(home);
        ILookup<string, string> byName = paths.ToLookup(NameOf, StringComparer.OrdinalIgnoreCase);
        return [.. paths.Select(path => byName[NameOf(path)].Count() > 1 && Path.GetDirectoryName(path) is { } folder ? $"{NameOf(path)} — {Short(folder, home)}" : NameOf(path))];
    }

    private static string NameOf(string path) => Path.GetFileName(path) is { Length: > 0 } name ? name : path;

    private static string Short(string folder, string home) =>
        PathIdentity.Equals(folder, home) ? "~"
        : PathIdentity.Below(folder, home) is { } rest ? "~" + Path.DirectorySeparatorChar + rest
        : folder;
}
