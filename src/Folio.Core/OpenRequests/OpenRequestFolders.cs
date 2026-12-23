using Folio.Core.Ipc;

namespace Folio.Core.OpenRequests;

/// <summary>The rules of the list of project folders whose files connectors may open without asking (<c>connections.openRequestFolders</c>,
/// ADR 0881).</summary>
public static class OpenRequestFolders
{
    /// <summary>The most folders on the list.</summary>
    public const int MaxCount = 100;

    /// <summary>Folders are compared as the platform compares paths (ADR 0847).</summary>
    public static StringComparer Comparer => OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    /// <summary>Why <paramref name="folder"/> cannot be on the list, or null when it can. Does not look at the disk.</summary>
    public static string? Validate(string? folder) =>
        !DisplayPaths.TryNormalize(folder, out string? full, out string? error) ? error
        : string.Equals(full, Path.GetPathRoot(full), StringComparison.OrdinalIgnoreCase) ? "A whole drive cannot be allowed; give a project's folder."
        : null;

    /// <summary>The one stored form of a valid folder: full, without a separator at the end, the drive letter upper-case.</summary>
    public static string Normalize(string folder)
    {
        if (!DisplayPaths.TryNormalize(folder, out string? full, out _))
        {
            return folder;
        }

        string trimmed = Path.TrimEndingDirectorySeparator(full!);
        return char.ToUpperInvariant(trimmed[0]) + trimmed[1..];
    }
}
