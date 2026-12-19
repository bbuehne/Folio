using Folio.Core.Paths;

namespace Folio.Core.Recent;

/// <summary>Path identity rules for the recent lists (ADR 0059).</summary>
public static class RecentPath
{
    /// <summary>
    /// Returns the canonical form used as identity (compared with <see cref="PathIdentity.Comparison"/>, the platform's case
    /// rule). On Windows: forward slashes become backslashes, the <c>\\?\</c> prefix is removed from drive and UNC paths (and
    /// <c>\\?\UNC\server\share</c> becomes <c>\\server\share</c>), <c>.</c> and <c>..</c> are resolved, and trailing
    /// separators are dropped except on a root such as <c>C:\</c>. Other <c>\\?\</c> forms (for example volume GUIDs)
    /// are kept as they are. Nothing touches the disk, so case is not canonicalized. The implementation is shared with
    /// <see cref="ProjectIdentity.Normalize(string)"/> (<see cref="PathSpelling.Recent"/>): this spelling is stored in the recent
    /// lists, tab colour rules and history keys, so it differs from the project one only where that keeps stored text the same.
    /// </summary>
    /// <exception cref="ArgumentException">The path is empty or not fully qualified.</exception>
    public static string Normalize(string path) => PathNormalization.Normalize(path, PathSpelling.Recent);

    /// <summary>Like <see cref="Normalize"/> but returns null instead of throwing.</summary>
    public static string? TryNormalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return Normalize(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}
