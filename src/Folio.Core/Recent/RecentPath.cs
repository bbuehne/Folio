namespace Folio.Core.Recent;

/// <summary>Path identity rules for the recent lists (ADR 0059).</summary>
public static class RecentPath
{
    private const string ExtendedPrefix = @"\\?\";
    private const string ExtendedUncPrefix = @"\\?\UNC\";

    /// <summary>
    /// Returns the canonical form used as identity (compared with <see cref="StringComparison.OrdinalIgnoreCase"/>):
    /// forward slashes become backslashes, the <c>\\?\</c> prefix is removed from drive and UNC paths (and
    /// <c>\\?\UNC\server\share</c> becomes <c>\\server\share</c>), <c>.</c> and <c>..</c> are resolved, and trailing
    /// separators are dropped except on a root such as <c>C:\</c>. Other <c>\\?\</c> forms (for example volume GUIDs)
    /// are kept as they are. Nothing touches the disk, so case is not canonicalized.
    /// </summary>
    /// <exception cref="ArgumentException">The path is empty or not fully qualified.</exception>
    public static string Normalize(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        string p = path.Replace('/', '\\');
        if (p.StartsWith(ExtendedUncPrefix, StringComparison.OrdinalIgnoreCase))
        {
            p = @"\\" + p[ExtendedUncPrefix.Length..];
        }
        else if (p.StartsWith(ExtendedPrefix, StringComparison.Ordinal)
            && p.Length >= 7 && char.IsAsciiLetter(p[4]) && p[5] == ':' && p[6] == '\\')
        {
            p = p[ExtendedPrefix.Length..];
        }

        if (!Path.IsPathFullyQualified(p))
        {
            throw new ArgumentException($"A recent path must be fully qualified, but was '{path}'.", nameof(path));
        }

        string full = Path.GetFullPath(p);
        int rootLength = Path.GetPathRoot(full)?.Length ?? 0;
        int end = full.Length;
        while (end > rootLength && end > 0 && (full[end - 1] == '\\' || full[end - 1] == '/'))
        {
            end--;
        }

        return end == full.Length ? full : full[..end];
    }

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
