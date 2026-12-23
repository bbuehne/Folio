using Folio.Core.Paths;

namespace Folio.Core.Watching;

/// <summary>Path rules of the change monitor: identity, Folio's own scratch files, and which paths are poll-only (ADR 0342).</summary>
public static class PathPolicy
{
    /// <summary>The platform's path comparer (<see cref="PathIdentity.Comparer"/>): case-insensitive on Windows and macOS. The monitor
    /// keys every path with the comparer of <see cref="FileChangeMonitorOptions.PathCase"/>, which defaults to this rule.</summary>
    public static StringComparer Comparer => PathIdentity.Comparer;

    /// <summary>Full path without a trailing separator (except for a root such as <c>C:\</c>).</summary>
    public static string Normalize(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string full = FullPath(path);
        string trimmed = Path.TrimEndingDirectorySeparator(full);
        return trimmed.Length == 0 ? full : trimmed;
    }

    // For a name with '~', Path.GetFullPath asks the file system for the long name (PROGRA~1). Callers are on the UI thread, and a
    // share that does not answer would hold it, so for a UNC path the '~' is hidden from it: such a path keeps the names it was
    // given (folio-5xd.3).
    private static string FullPath(string path)
    {
        const char Stand = '\uE07E'; // private use
        return path.Contains('~') && IsUncPath(path) && !path.Contains(Stand)
            ? Path.GetFullPath(path.Replace('~', Stand)).Replace(Stand, '~')
            : Path.GetFullPath(path);
    }

    /// <summary>
    /// The place a full path names: its drive (<c>C:</c>) or share (<c>\\server\share</c>), whichever way it is written. Files on one
    /// place are looked at one after another, so a place that does not answer holds up only its own files (ADR 0858). Taken from the
    /// text alone: a mapped drive is a place of its own, and links are <see cref="IFileSystemAccess.LeavesPlace"/>'s. Compare without case.
    /// On a Mac everything is below <c>/</c>: the places there are each mounted volume (<c>/Volumes/name</c>), each computer below an
    /// automatic mount (<c>/net/server</c>), and <c>/</c> for the rest.
    /// </summary>
    internal static string PlaceOf(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return MacPlaces.VolumeOf(path);
        }

        string root = Path.GetPathRoot(path) ?? string.Empty;
        if (root.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
        {
            root = @"\\" + root[8..];
        }
        else if (root.StartsWith(@"\\?\", StringComparison.Ordinal) || root.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            root = root[4..];
        }

        return root.TrimEnd('\\');
    }

    /// <summary>
    /// True for Folio's own save scratch files, which the monitor never reports: <c>.~&lt;name&gt;.&lt;random&gt;.folio-tmp</c>
    /// and <c>.~&lt;name&gt;.&lt;random&gt;.folio-bak</c>, created beside a document while it is saved (<c>AtomicWriter</c>, ADR 0031).
    /// </summary>
    public static bool IsFolioScratchFile(string path)
    {
        ReadOnlySpan<char> name = Path.GetFileName(path.AsSpan());
        return name.StartsWith(".~", StringComparison.Ordinal)
            && (name.EndsWith(".folio-tmp", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".folio-bak", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// True when change notifications for the path are not trusted, so it is polled only: UNC paths (<c>\\server\share</c>,
    /// <c>\\?\UNC\</c>), WSL (<c>\\wsl$</c>, <c>\\wsl.localhost</c>, which are UNC), and drive letters mapped to a network share.
    /// </summary>
    public static bool IsPollOnly(string path)
    {
        if (IsUncPath(path))
        {
            return true;
        }

        string? root = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root) || root.Length < 2 || root[1] != ':')
        {
            return false;
        }

        try
        {
            return new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>True for UNC paths, including the long form <c>\\?\UNC\</c> and WSL's <c>\\wsl$</c> and <c>\\wsl.localhost</c>.</summary>
    public static bool IsUncPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) || path.StartsWith("//?/UNC/", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // \\?\C:\ and \\.\C:\ are local device paths, not shares.
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            return false;
        }

        return path.Length > 2 && (path[0] is '\\' or '/') && (path[1] is '\\' or '/');
    }

    /// <summary>True when <paramref name="path"/> is <paramref name="root"/> or below it, compared with <paramref name="comparison"/>.</summary>
    internal static bool IsUnder(string path, string root, StringComparison comparison) =>
        path.Length > root.Length
            ? path.StartsWith(root, comparison) && (path[root.Length] == Path.DirectorySeparatorChar || root.EndsWith(Path.DirectorySeparatorChar))
            : string.Equals(path, root, comparison);
}
