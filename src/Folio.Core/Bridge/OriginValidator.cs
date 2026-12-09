namespace Folio.Core.Bridge;

/// <summary>
/// Decides whether a message source URI belongs to Folio's own app pages (ARCHITECTURE 6.4,
/// ADR 0017, ADR 0047). <c>WebViewHost</c> checks <c>WebMessageReceivedEventArgs.Source</c>; Core's
/// <see cref="BridgeEndpoint"/> repeats the check on the string it is given (defense in depth).
/// </summary>
/// <remarks>
/// Accepted: <c>https://app.folio.invalid</c>, optionally followed by a path, query or fragment.
/// Scheme and host compare ASCII-case-insensitively (URIs define them case-insensitive); every
/// character must be printable ASCII, so Unicode case folding (dotless i, long s, Kelvin sign),
/// full-width letters, whitespace and control characters never match. Rejected among others:
/// another scheme, an explicit port (even <c>:443</c>), userinfo, a trailing dot on the host
/// (WebView2 does not normalize it, ADR 0017), a longer host, backslashes, percent-encoding in
/// the authority.
/// </remarks>
public static class OriginValidator
{
    /// <summary>The app pages' origin (ARCHITECTURE 5.2).</summary>
    public const string AppOrigin = "https://app.folio.invalid";

    /// <summary>The app pages' virtual host name.</summary>
    public const string AppHost = "app.folio.invalid";

    /// <summary>True only for a source URI on <see cref="AppOrigin"/>.</summary>
    public static bool IsAppOrigin(string? sourceUri)
    {
        if (string.IsNullOrEmpty(sourceUri) || sourceUri.Length < AppOrigin.Length)
        {
            return false;
        }

        foreach (char c in sourceUri)
        {
            if (c is < '!' or > '~')
            {
                return false;
            }
        }

        if (!AsciiEqualsIgnoreCase(sourceUri.AsSpan(0, AppOrigin.Length), AppOrigin))
        {
            return false;
        }

        // What follows the host must end the authority: nothing, a path, a query or a fragment.
        // ':' (port), '.' (trailing dot or longer host), '@' (userinfo), '\' and anything else fail.
        if (sourceUri.Length > AppOrigin.Length && sourceUri[AppOrigin.Length] is not ('/' or '?' or '#'))
        {
            return false;
        }

        // Second opinion from the platform parser: it must agree on scheme, host, port and userinfo.
        return Uri.TryCreate(sourceUri, UriKind.Absolute, out Uri? uri) &&
               uri.Scheme == Uri.UriSchemeHttps &&
               uri.IdnHost == AppHost &&
               uri.IsDefaultPort &&
               uri.UserInfo.Length == 0;
    }

    private static bool AsciiEqualsIgnoreCase(ReadOnlySpan<char> value, string expected)
    {
        for (int i = 0; i < expected.Length; i++)
        {
            char a = value[i];
            char b = expected[i];
            if (a == b) continue;
            if (a is >= 'A' and <= 'Z' && (char)(a + 32) == b) continue;
            return false;
        }

        return true;
    }
}
