namespace Folio.Core.Ipc;

/// <summary>
/// The path rule of the display commands and of <c>folio mcp</c> (ADR 0710, 0711). Paths reach Folio from a model's tool
/// call, so they are untrusted: only a fully qualified path on a local drive letter is accepted. Network paths
/// (<c>\\server\share</c>) are refused because even checking whether such a file exists contacts that machine and can hand
/// it the user's Windows credentials; device and namespace paths (<c>\\.\</c>, <c>\\?\</c>, <c>CON</c>, <c>NUL</c> ...),
/// alternate data streams (<c>file.md:stream</c>), wildcards and control characters are refused too. Nothing here touches
/// the file system; whether the file exists is checked afterwards, and only for paths this accepted.
/// </summary>
public static class DisplayPaths
{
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

    private static bool IsDriveRooted(string path) =>
        path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/';
}
