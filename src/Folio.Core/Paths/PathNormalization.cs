namespace Folio.Core.Paths;

/// <summary>
/// Which of the two stored spellings of a normalized path to produce (folio-ltg.4). Both resolve <c>.</c> and <c>..</c>, drop
/// trailing separators except on a root, use backslashes on Windows, turn <c>\\?\UNC\server\share</c> into
/// <c>\\server\share</c> and drop <c>\\?\</c> before a drive path. They differ only in Windows details that are already stored
/// on disk, so neither can change without migrating data (ADR 0842 addendum "Path identity audit").
/// </summary>
internal enum PathSpelling
{
    /// <summary>
    /// ADR 0847 (<see cref="ProjectIdentity.Normalize(string)"/>): the drive letter in upper case; the <c>\\.\</c> device
    /// prefix is dropped like <c>\\?\</c> (<c>\\.\C:\x</c>, <c>\\.\UNC\server\share</c>); <c>\\?\C:</c> needs no separator after
    /// the colon; separators are left to <see cref="Path.GetFullPath(string)"/>.
    /// </summary>
    Project,

    /// <summary>
    /// ADR 0059 (<see cref="Recent.RecentPath.Normalize(string)"/>, used by the recent lists, history keys and tab colours):
    /// the drive letter as given; <c>\\.\</c> forms kept as they are; <c>\\?\</c> is dropped only before <c>C:\</c>; forward
    /// slashes become backslashes before the prefix is looked at (so <c>//?/UNC/</c> is the same as <c>\\?\UNC\</c>).
    /// </summary>
    Recent,
}

/// <summary>The one implementation of path text normalization (ADR 0847, ADR 0059); it never touches the disk.</summary>
internal static class PathNormalization
{
    /// <summary>The normalized form of a fully qualified <paramref name="path"/> in <paramref name="spelling"/>.</summary>
    /// <exception cref="ArgumentException">The path is empty or not fully qualified.</exception>
    public static string Normalize(string path, PathSpelling spelling)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string p = OperatingSystem.IsWindows() ? WithoutWindowsPrefix(path, spelling) : path;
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

        full = end == full.Length ? full : full[..end];
        if (spelling == PathSpelling.Project && OperatingSystem.IsWindows() && full.Length >= 2 && full[1] == ':' && char.IsAsciiLetterLower(full[0]))
        {
            full = string.Concat(char.ToUpperInvariant(full[0]).ToString(), full.AsSpan(1));
        }

        return full;
    }

    // The \\?\ (and for Project \\.\) prefix of a drive or UNC path, removed; any other device path is kept as it is.
    private static string WithoutWindowsPrefix(string path, PathSpelling spelling)
    {
        if (spelling == PathSpelling.Recent)
        {
            string p = path.Replace('/', '\\');
            if (p.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            {
                return @"\\" + p[8..];
            }

            return p.StartsWith(@"\\?\", StringComparison.Ordinal) && p.Length >= 7 && char.IsAsciiLetter(p[4]) && p[5] == ':' && p[6] == '\\'
                ? p[4..]
                : p;
        }

        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) || path.StartsWith(@"\\.\UNC\", StringComparison.OrdinalIgnoreCase))
        {
            return @"\\" + path[8..];
        }

        return path.Length >= 6 && (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
            && char.IsAsciiLetter(path[4]) && path[5] == ':'
            ? path[4..]
            : path;
    }

    private static bool IsSeparator(char c) => c == Path.DirectorySeparatorChar || c == Path.AltDirectorySeparatorChar;
}
