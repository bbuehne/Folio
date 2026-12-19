using System.Security.Cryptography;
using System.Text;
using Folio.Core.Paths;

namespace Folio.Core.Preview;

/// <summary>
/// The virtual host that serves a document's folder to its preview (folio-7aq.5, ADR 0233):
/// <c>doc-&lt;16 hex&gt;.folio.invalid</c>, where the hex is the start of the SHA-256 of the normalized folder path.
/// One host per folder, so two documents in the same folder share it and documents in different folders never
/// see each other's files. The page accepts only this shape as <c>ContentPolicy.resourceBase</c>
/// (<c>src/render/urlPolicy.ts</c>, <c>RESOURCE_BASE</c>).
/// </summary>
public static class DocumentFolderHost
{
    /// <summary>Every document-folder host ends with this (RFC 6761 <c>.invalid</c>: never a real site).</summary>
    public const string Suffix = ".folio.invalid";

    /// <summary>The longest folder path WebView2 accepts for a mapping (its documented <c>MAX_PATH</c> limit).</summary>
    public const int MaxFolderPathLength = 259;

    /// <summary>
    /// The host name for <paramref name="folderPath"/>, or null when the folder cannot be served: not an absolute,
    /// fully qualified local or UNC path, longer than <see cref="MaxFolderPathLength"/>, or containing characters a
    /// path must not have.
    /// </summary>
    public static string? HostFor(string? folderPath)
    {
        string? normalized = Normalize(folderPath);
        if (normalized is null)
        {
            return null;
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(PathIdentity.CaseKey(normalized)));
        return "doc-" + Convert.ToHexStringLower(hash.AsSpan(0, 8)) + Suffix;
    }

    /// <summary><c>https://&lt;host&gt;/</c> for <paramref name="folderPath"/>, or null (see <see cref="HostFor"/>).</summary>
    public static string? ResourceBaseFor(string? folderPath) => HostFor(folderPath) is { } host ? $"https://{host}/" : null;

    /// <summary>
    /// The folder as it is mapped: full path without a trailing separator (a drive root keeps its <c>\</c>), or null
    /// when it cannot be served (see <see cref="HostFor"/>).
    /// </summary>
    public static string? Normalize(string? folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Path.IsPathFullyQualified(folderPath)
            || folderPath.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || folderPath.Contains('*') || folderPath.Contains('?'))
        {
            return null;
        }

        string full;
        try
        {
            full = Path.GetFullPath(folderPath);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        // \\?\ and \\.\ device paths are not served: WebView2 maps plain folder paths only.
        if (full.StartsWith(@"\\?\", StringComparison.Ordinal) || full.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            return null;
        }

        string root = Path.GetPathRoot(full) ?? string.Empty;
        if (full.Length > root.Length)
        {
            full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        return full.Length > MaxFolderPathLength ? null : full;
    }
}
