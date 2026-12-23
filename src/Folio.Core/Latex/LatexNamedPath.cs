using Folio.Core.Paths;
using Folio.Core.Watching;

namespace Folio.Core.Latex;

/// <summary>
/// Resolves a path that a LaTeX document, or the output of its compile, names (ADR 0202, addendum 2026-12-21). Such a path may be on a
/// local drive, or on the same drive or share as the document. Any other network place (a UNC path, a mapped drive) and every
/// device form (<c>\\?\</c>, <c>\\.\</c>) is refused from its text alone: Folio asks neither the file system nor the network about it.
/// On macOS that is every place of <see cref="MacPlaces"/> the document is not in itself.
/// </summary>
internal static class LatexNamedPath
{
    /// <summary>The full path <paramref name="name"/> stands for in a document in <paramref name="folder"/>, or null.</summary>
    /// <param name="name">The name as written; <c>/</c> and <c>\</c> both separate.</param>
    /// <param name="folder">The full path of the folder relative names start from.</param>
    /// <param name="refused">True when the name is refused by the rule above; false with a null result when it is no path at all.</param>
    /// <param name="isNetworkDrive">Whether a drive root (<c>X:\</c>) is a network drive; null asks Windows (which does not contact the server).</param>
    public static string? Resolve(string name, string folder, out bool refused, Func<string, bool>? isNetworkDrive = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentException.ThrowIfNullOrEmpty(folder);
        // Before GetFullPath, which may itself look at the disk (it expands short names).
        refused = OperatingSystem.IsWindows() && IsElsewhere(name.Replace('/', '\\'), folder, isNetworkDrive ?? PathPolicy.IsPollOnly);
        if (refused)
        {
            return null;
        }

        try
        {
            string full = Path.GetFullPath(name, folder);
            // A device name (NUL) becomes \\.\NUL.
            refused = OperatingSystem.IsWindows()
                ? full.StartsWith(@"\\", StringComparison.Ordinal) && !SameRoot(full, folder)
                : MacPlaces.IsElsewhere(full, folder);
            return refused ? null : full;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static bool IsElsewhere(string name, string folder, Func<string, bool> isNetworkDrive)
    {
        if (name.StartsWith(@"\\?\", StringComparison.Ordinal) || name.StartsWith(@"\\.\", StringComparison.Ordinal) || name.StartsWith(@"\??\", StringComparison.Ordinal))
        {
            return true;
        }

        if (name.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return !SameRoot(name, folder);
        }

        return name.Length >= 2 && name[1] == ':' && char.IsAsciiLetter(name[0])
            && char.ToUpperInvariant(name[0]) != char.ToUpperInvariant(folder[0]) && isNetworkDrive(name[0] + @":\");
    }

    private static bool SameRoot(string path, string folder) =>
        Path.GetPathRoot(folder) is { Length: > 0 } root
        && string.Equals(Path.GetPathRoot(path)?.TrimEnd('\\'), root.TrimEnd('\\'), PathIdentity.Comparison);
}
