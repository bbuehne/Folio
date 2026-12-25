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

    /// <summary>The scheme of the app pages in a WebKit shell: <c>folio-app://app</c> (ADR 0850, 0884).</summary>
    public const string WebKitAppScheme = "folio-app";

    /// <summary>The host of the app pages in a WebKit shell.</summary>
    public const string WebKitAppHost = "app";

    /// <summary>
    /// The source URI a WebKit shell passes to <see cref="BridgeEndpoint.ReceiveAsync"/>: <see cref="AppOrigin"/> for a message
    /// from the main frame of the app pages, else null, which the endpoint refuses. The arguments are the fields of the message's
    /// <c>WKFrameInfo</c>: <c>securityOrigin.protocol</c>, <c>.host</c>, <c>.port</c> (0 when the address names none) and
    /// <c>isMainFrame</c>. They compare exactly: WebKit reports scheme and host in lower case.
    /// </summary>
    public static string? FromWebKit(string? protocol, string? host, long port, bool isMainFrame) =>
        isMainFrame &&
        port == 0 &&
        string.Equals(protocol, WebKitAppScheme, StringComparison.Ordinal) &&
        string.Equals(host, WebKitAppHost, StringComparison.Ordinal)
            ? AppOrigin
            : null;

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
