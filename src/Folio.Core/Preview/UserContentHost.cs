using System.Security.Cryptography;
using System.Text;
using Folio.Core.Paths;

namespace Folio.Core.Preview;

/// <summary>
/// Where the isolated HTML view (SPEC 5.6, folio-7kw.6, ADR 0401) loads a document from:
/// <c>https://&lt;16 hex&gt;.folio-user.invalid/&lt;file name&gt;</c>. The hex is the same start of the SHA-256 of the normalized folder
/// path as <see cref="DocumentFolderHost"/> uses, so one host serves one folder; the registrable domain
/// (<c>folio-user.invalid</c>) differs from the app's (<c>folio.invalid</c>), so a user page is never same-site with an app
/// page, and two folders are two origins that cannot read each other's storage or files.
/// </summary>
public static class UserContentHost
{
    /// <summary>Every user-content host ends with this (RFC 6761 <c>.invalid</c>: never a real site).</summary>
    public const string Suffix = ".folio-user.invalid";

    /// <summary>The host for <paramref name="folderPath"/>, or null when the folder cannot be served (see <see cref="DocumentFolderHost.Normalize"/>).</summary>
    public static string? HostFor(string? folderPath)
    {
        string? normalized = DocumentFolderHost.Normalize(folderPath);
        if (normalized is null)
        {
            return null;
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(PathIdentity.CaseKey(normalized)));
        return Convert.ToHexStringLower(hash.AsSpan(0, 8)) + Suffix;
    }

    /// <summary>True when <paramref name="host"/> has the shape of a user-content host (any folder).</summary>
    public static bool IsUserContentHost(string? host) =>
        host is { Length: 16 + 19 }
        && host.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase)
        && host.AsSpan(0, 16).ContainsAnyExcept("0123456789abcdef") is false;

    /// <summary>
    /// The URL the view navigates to for the document at <paramref name="documentPath"/>: its folder's host and its file name,
    /// percent-encoded as one path segment. Null when the path has no servable folder or file name.
    /// </summary>
    public static Uri? DocumentUri(string? documentPath)
    {
        if (string.IsNullOrEmpty(documentPath) || !Path.IsPathFullyQualified(documentPath))
        {
            return null;
        }

        string name = Path.GetFileName(documentPath);
        if (name.Length == 0 || HostFor(Path.GetDirectoryName(documentPath)) is not { } host)
        {
            return null;
        }

        return new Uri($"https://{host}/{Uri.EscapeDataString(name)}");
    }
}
