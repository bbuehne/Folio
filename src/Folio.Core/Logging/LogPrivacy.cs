using System.Security.Cryptography;
using System.Text;
using Folio.Core.Paths;

namespace Folio.Core.Logging;

/// <summary>
/// Helpers for the logging privacy policy (ADR 0055): logs never contain document contents, file
/// paths are logged only as a short hash, and web addresses only as their site, unless the message is Debug level.
/// Crash reports copy log lines, so the same holds for them. <c>LogTemplatePrivacyTests</c> checks the calls.
/// </summary>
public static class LogPrivacy
{
    /// <summary>
    /// A stable, non-reversible tag for a path (case-insensitive, separator-insensitive): 12 hex characters
    /// of SHA-256. The same path gives the same tag within and across sessions, so entries can be correlated
    /// without revealing folder or file names.
    /// </summary>
    public static string HashPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return "path:none";
        }

        string normalized = PathIdentity.CaseKey(path.Replace('/', '\\'));
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return "path:" + Convert.ToHexString(hash, 0, 6).ToLowerInvariant();
    }

    /// <summary>
    /// Scheme and host of an address (<c>https://example.com</c>), or the scheme alone when it has no host (<c>mailto:</c>).
    /// User name, port, path, query and fragment are never included: a document or its page may have put text there.
    /// </summary>
    public static string SiteOf(Uri? address)
    {
        if (address is null)
        {
            return "address:none";
        }

        if (!address.IsAbsoluteUri)
        {
            return "address:relative";
        }

        return address.Scheme is "http" or "https" && address.Host.Length > 0 ? $"{address.Scheme}://{address.Host}" : address.Scheme + ":";
    }

    /// <summary><see cref="SiteOf(Uri?)"/> of an address given as text.</summary>
    public static string SiteOf(string? address) =>
        string.IsNullOrEmpty(address) ? "address:none"
        : Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) ? SiteOf(uri)
        : "address:relative";

    /// <summary>
    /// One of Folio's own folders or files with the user's folder replaced by its variable
    /// (<c>%LOCALAPPDATA%\Folio\Logs</c>, on macOS <c>~/Library/Logs/Folio</c>); the hash of the path when it is anywhere else. Never for a user's document.
    /// </summary>
    public static string OwnPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return "path:none";
        }

        foreach ((string variable, string root) in OwnRoots.Value)
        {
            if (path.StartsWith(root + Path.DirectorySeparatorChar, PathIdentity.Comparison))
            {
                return variable + path[root.Length..];
            }
        }

        return HashPath(path);
    }

    /// <summary>The reason part of an export or copy problem line (<c>&lt;address&gt;: &lt;reason&gt;</c>), without the address.</summary>
    public static string ReasonOf(string? problem)
    {
        int split = problem?.IndexOf(": ", StringComparison.Ordinal) ?? -1;
        return split < 0 ? "no reason given" : problem![(split + 2)..];
    }

    private static readonly Lazy<(string Variable, string Root)[]> OwnRoots = new(static () =>
    {
        if (AppPaths.MacLibrary(Environment.GetFolderPath) is { } library)
        {
            return
            [
                .. new[] { "Application Support", "Logs", "Caches" }.Select(folder => ($"~/Library/{folder}/Folio", Path.Combine(library, folder, "Folio"))),
            ];
        }

        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return
        [
            .. new[]
            {
                (@"%LOCALAPPDATA%\Folio", local.Length == 0 ? "" : Path.Combine(local, "Folio")),
                (@"%LOCALAPPDATA%\FolioApp", local.Length == 0 ? "" : Path.Combine(local, "FolioApp")),
                (@"%APPDATA%\Folio", roaming.Length == 0 ? "" : Path.Combine(roaming, "Folio")),
                (@"%LOCALAPPDATA%Low\Folio", local.Length == 0 ? "" : Path.Combine(local + "Low", "Folio")),
            }.Where(r => r.Item2.Length > 0),
        ];
    });
}
