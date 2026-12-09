using System.Security.Cryptography;

namespace Folio.Core.Text;

/// <summary>
/// SHA-256 content hashing used for change detection (SPEC 5.4): two byte sequences are
/// considered identical on disk if and only if their hashes match.
/// </summary>
public static class ContentHash
{
    /// <summary>Returns the SHA-256 of <paramref name="content"/> as 64 lowercase hex characters.</summary>
    public static string Compute(ReadOnlySpan<byte> content)
    {
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(content, digest);
        return Convert.ToHexStringLower(digest);
    }

    /// <summary>
    /// Returns the SHA-256 of everything readable from <paramref name="content"/> (from its current
    /// position to the end) as 64 lowercase hex characters. The stream is not disposed.
    /// </summary>
    public static async Task<string> ComputeAsync(Stream content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        byte[] digest = await SHA256.HashDataAsync(content, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexStringLower(digest);
    }
}
