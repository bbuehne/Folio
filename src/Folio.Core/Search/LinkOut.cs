using Folio.Core.Paths;

namespace Folio.Core.Search;

/// <summary>
/// A link in a folder whose file is somewhere else. Folio reads such files (ADR 0500), and a save goes to the file the link leads to
/// (ADR 0031), so Replace in Files names that place and leaves the choice to the user (ADR 0825).
/// </summary>
public static class LinkOut
{
    /// <summary>
    /// Where the file at <paramref name="fullPath"/> really is, when it is a link to a place outside <paramref name="root"/>; null for
    /// any other file. Reads the links only, never the file. When the links cannot be followed the answer is what the first one says.
    /// </summary>
    public static string? TargetOutside(string fullPath, string root)
    {
        ArgumentException.ThrowIfNullOrEmpty(fullPath);
        ArgumentException.ThrowIfNullOrEmpty(root);
        var file = new FileInfo(fullPath);
        string? named = null;
        try
        {
            named = file.LinkTarget;
            if (named is null)
            {
                return null;
            }

            string target = file.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? named;

            // The folder can itself be reached through a link, or by a short name (GetFullPath gives the long one).
            return PathIdentity.IsSameOrBelow(target, Path.GetFullPath(root))
                || (new DirectoryInfo(root).ResolveLinkTarget(returnFinalTarget: true) is { } real && PathIdentity.IsSameOrBelow(target, real.FullName))
                ? null
                : target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return named;
        }
    }
}
