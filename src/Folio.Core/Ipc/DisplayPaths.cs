using Folio.Core.Paths;

namespace Folio.Core.Ipc;

/// <summary>
/// The path rule of the display commands and of <c>folio mcp</c> (ADR 0710, 0711). Paths reach Folio from a model's tool
/// call, so they are untrusted: only a fully qualified path on a local drive letter is accepted. Network paths
/// (<c>\\server\share</c>) are refused because even checking whether such a file exists contacts that machine and can hand
/// it the user's Windows credentials; device and namespace paths (<c>\\.\</c>, <c>\\?\</c>, <c>CON</c>, <c>NUL</c> ...),
/// alternate data streams (<c>file.md:stream</c>), wildcards and control characters are refused too. Nothing here touches
/// the file system; whether the file exists is checked afterwards, and only for paths this accepted.
/// <para>
/// On macOS a path starts with <c>/</c>, and the same reasons refuse the places of <see cref="MacPlaces"/>. Names may have the characters
/// Windows forbids.
/// </para>
/// </summary>
public static class DisplayPaths
{
    /// <summary>An absolute path for examples in messages and tool descriptions.</summary>
    public static string Example { get; } = OperatingSystem.IsWindows() ? @"C:\docs\notes.md" : "/Users/me/docs/notes.md";

    private static readonly char[] Forbidden = ['"', '<', '>', '|', '*', '?'];

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³",
    };

    /// <summary>
    /// Checks <paramref name="raw"/> against the rule above and returns its normalized full form (<c>..</c> and <c>.</c>
    /// resolved, separators made <c>\</c>). On failure <paramref name="error"/> says why in a sentence for the caller.
    /// </summary>
    public static bool TryNormalize(string? raw, out string? fullPath, out string? error)
    {
        fullPath = null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            error = "The path is empty.";
            return false;
        }

        if (raw.Length > DisplayProtocol.MaxPathLength)
        {
            error = $"The path is longer than {DisplayProtocol.MaxPathLength} characters.";
            return false;
        }

        if (!OperatingSystem.IsWindows())
        {
            return TryNormalizeUnix(raw, out fullPath, out error);
        }

        if (raw.IndexOfAny(Forbidden) >= 0 || raw.Any(char.IsControl))
        {
            error = "The path contains a character that is not allowed in a file path (quotes, <, >, |, wildcards or control characters).";
            return false;
        }

        if (raw.StartsWith(@"\\", StringComparison.Ordinal) || raw.StartsWith("//", StringComparison.Ordinal)
            || raw.StartsWith(@"\/", StringComparison.Ordinal) || raw.StartsWith(@"/\", StringComparison.Ordinal))
        {
            error = "Network, device and namespace paths (starting with \\\\) are not accepted; give a path on a local drive, like C:\\docs\\notes.md.";
            return false;
        }

        if (!IsDriveRooted(raw))
        {
            error = "The path must be absolute, starting with a drive letter, like C:\\docs\\notes.md.";
            return false;
        }

        if (raw.IndexOf(':', 2) >= 0)
        {
            error = "The path names an alternate data stream (a ':' after the drive letter); give the file itself.";
            return false;
        }

        string full;
        try
        {
            full = Path.GetFullPath(raw);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            error = $"The path is not valid: {ex.Message}";
            return false;
        }

        if (!IsDriveRooted(full) || full.IndexOf(':', 2) >= 0)
        {
            error = "The path must stay on a local drive.";
            return false;
        }

        foreach (string segment in full[3..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            int dot = segment.IndexOf('.', StringComparison.Ordinal);
            string stem = (dot < 0 ? segment : segment[..dot]).TrimEnd(' ');
            if (ReservedNames.Contains(stem))
            {
                error = $"The path contains the reserved device name '{segment}'.";
                return false;
            }
        }

        fullPath = full;
        error = null;
        return true;
    }

    private static bool TryNormalizeUnix(string raw, out string? fullPath, out string? error)
    {
        fullPath = null;
        error = UnixProblem(raw);
        if (error is not null)
        {
            return false;
        }

        // Again after ".." is resolved: "/Users/../dev/tty" is "/dev/tty".
        string full = Path.GetFullPath(raw);
        error = UnixProblem(full);
        if (error is not null)
        {
            return false;
        }

        fullPath = full;
        return true;
    }

    /// <summary>Why <paramref name="path"/> is refused on macOS, or null. Text only, so it can be tested everywhere.</summary>
    internal static string? UnixProblem(string path)
    {
        if (path.Any(char.IsControl))
        {
            return "The path contains control characters.";
        }

        if (path.StartsWith("//", StringComparison.Ordinal) || path.StartsWith(@"/\", StringComparison.Ordinal))
        {
            return "Network paths are not accepted; give a path on this computer, like /Users/me/docs/notes.md.";
        }

        if (path[0] != '/')
        {
            return "The path must be absolute, starting with /, like /Users/me/docs/notes.md.";
        }

        return MacPlaces.Of(path) switch
        {
            { Kind: MacPlaceKind.Stream } => "The path names a stream of a file (..namedfork); give the file itself.",
            { Kind: MacPlaceKind.AutomaticMount } place => $"Paths in {place.Name} are not accepted: a name there can stand for another computer.",
            { Kind: MacPlaceKind.Device } => "Devices (/dev) are not accepted; give a file.",
            { Kind: MacPlaceKind.SystemName } place => $"The path starts with the system's own name '{place.Name}'; give the file's ordinary path.",
            _ => null,
        };
    }

    private static bool IsDriveRooted(string path) =>
        path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/';
}
