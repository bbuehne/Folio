using System.Security.Cryptography;
using System.Text;
using Folio.Core.Paths;

namespace Folio.Core.Logging;

/// <summary>
/// Helpers for the logging privacy policy (ADR 0055): logs never contain document contents, and file
/// paths are logged only as a short hash unless the message is Debug level.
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
}
