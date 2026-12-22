namespace Folio.Core.Watching;

/// <summary>Finds out whether links on the way to a path lead to another place, reading only the links themselves (ADR 0858).</summary>
internal static class LinkPlaces
{
    private const int MaxLinks = 32; // more is a loop

    /// <summary>
    /// Where <paramref name="path"/> leads when a link on the way takes it off its place (<see cref="PathPolicy.PlaceOf"/>), else null.
    /// The walk goes from the root down and ends at the first link to another place, so nothing behind that link is touched.
    /// </summary>
    /// <param name="path">A full path.</param>
    /// <param name="linkTarget">The target of a link as stored (it may be relative to the link's folder), or null when the path is no link.</param>
    public static string? Leaves(string path, Func<string, string?> linkTarget)
    {
        string place = PathPolicy.PlaceOf(path);
        string current = path;
        for (int links = 0; links < MaxLinks; links++)
        {
            if (FollowFirstLink(current, linkTarget) is not { } next)
            {
                return null;
            }

            if (!string.Equals(PathPolicy.PlaceOf(next), place, StringComparison.OrdinalIgnoreCase))
            {
                return next;
            }

            current = next;
        }

        return null;
    }

    private static string? FollowFirstLink(string path, Func<string, string?> linkTarget)
    {
        int end = Path.GetPathRoot(path)?.Length ?? 0;
        while (end < path.Length)
        {
            int separator = path.IndexOf(Path.DirectorySeparatorChar, end + 1);
            int next = separator < 0 ? path.Length : separator;
            string prefix = path[..next];
            if (linkTarget(prefix) is { Length: > 0 } target)
            {
                string folder = Path.GetDirectoryName(prefix) ?? prefix;
                return PathPolicy.Normalize(Path.Combine(folder, target) + path[next..]);
            }

            end = next;
        }

        return null;
    }
}
