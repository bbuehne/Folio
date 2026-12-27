using Folio.Core.Net;

namespace Folio.Core.Preview;

/// <summary>What the isolated HTML view does with a top-level navigation (<see cref="UserContentPolicy.ClassifyNavigation"/>).</summary>
public enum UserNavigationAction
{
    /// <summary>The document itself (first load, Folio's own reload): proceeds.</summary>
    Allow,

    /// <summary>A web or mail link: cancelled; opened in the system browser or mail client if the user clicked it.</summary>
    OpenExternal,

    /// <summary>Another file of the document's folder: cancelled; opened as a Folio tab if the user clicked it.</summary>
    OpenInFolio,

    /// <summary>Anything else (file:, javascript:, other hosts, Folio's own hosts): cancelled.</summary>
    Block,
}

/// <summary>What the view's request filter does with a request (<see cref="UserContentPolicy.ClassifyRequest"/>).</summary>
public enum UserRequestAction
{
    /// <summary>A request to the view's own folder host: answered by the filter from the folder (or the buffer).</summary>
    ServeLocal,

    /// <summary>A remote http(s) request while remote content is allowed: fetched by the host's <see cref="RemoteResourceProxy"/>,
    /// which connects only to a public address it resolved and checked itself (ADR 0407).</summary>
    Network,

    /// <summary>A remote http(s) request while remote content is blocked: answered 403 and counted for the bar.</summary>
    BlockedRemote,

    /// <summary>Anything else: answered 403.</summary>
    Block,
}

/// <summary>
/// The pure decisions of the isolated HTML view (SPEC 5.6; folio-7kw.6, ADR 0400 to 0404). No WebView2 types, so every rule is
/// unit tested without a browser; the WPF view applies them in its event handlers.
/// </summary>
public static class UserContentPolicy
{
    /// <summary>
    /// A top-level navigation of the view, whose document is <paramref name="documentUri"/>. Only the document URL itself (any
    /// fragment, no other query) loads. Links elsewhere never navigate the view: http, https and mailto go to the system
    /// (<see cref="UserNavigationAction.OpenExternal"/>), another file of the same folder opens in Folio.
    /// </summary>
    public static UserNavigationAction ClassifyNavigation(string? uri, Uri documentUri)
    {
        ArgumentNullException.ThrowIfNull(documentUri);
        if (uri is null || !Uri.TryCreate(uri, UriKind.Absolute, out Uri? target))
        {
            return UserNavigationAction.Block;
        }

        if (IsSameDocument(target, documentUri))
        {
            return UserNavigationAction.Allow;
        }

        if (IsOwnHost(target, documentUri.Host))
        {
            return target.Query.Length == 0 ? UserNavigationAction.OpenInFolio : UserNavigationAction.Block;
        }

        return IsExternalLink(target) ? UserNavigationAction.OpenExternal : UserNavigationAction.Block;
    }

    /// <summary>
    /// A navigation of a frame inside the document. Frames may show files of the folder, <c>about:blank</c>/<c>about:srcdoc</c>,
    /// and (only while remote content is allowed) remote http(s) pages. Never a top-level escape: that is
    /// <see cref="ClassifyNavigation"/>.
    /// </summary>
    public static bool IsAllowedFrameNavigation(string? uri, string host, bool remoteAllowed)
    {
        ArgumentException.ThrowIfNullOrEmpty(host);
        if (uri is null)
        {
            return false;
        }

        if (uri is "about:blank" or "about:srcdoc")
        {
            return true;
        }

        if (!Uri.TryCreate(uri, UriKind.Absolute, out Uri? target))
        {
            return false;
        }

        return IsOwnHost(target, host) || (remoteAllowed && IsRemoteWebUri(target));
    }

    /// <summary>A request of the view (any frame, worker): its own host, a remote request, or something to refuse.</summary>
    public static UserRequestAction ClassifyRequest(string? uri, string host, bool remoteAllowed)
    {
        ArgumentException.ThrowIfNullOrEmpty(host);
        if (uri is null || !Uri.TryCreate(uri, UriKind.Absolute, out Uri? target))
        {
            return UserRequestAction.Block;
        }

        if (IsOwnHost(target, host))
        {
            return UserRequestAction.ServeLocal;
        }

        if (!IsRemoteWebUri(target))
        {
            return UserRequestAction.Block;
        }

        return remoteAllowed ? UserRequestAction.Network : UserRequestAction.BlockedRemote;
    }

    /// <summary>
    /// True for an absolute http/https URL with a DNS or IP host and no user name that may be fetched as remote content: the
    /// shared rule of ADR 0407 (<see cref="RemoteAddressPolicy.CheckUrl(Uri?)"/>: not <c>localhost</c>, <c>.local</c>, a
    /// single-label name, a Folio host, or a non-public IP literal in any spelling), and not any <c>.invalid</c> name. This is
    /// the early check only: a name is resolved, checked and connected to by the host's proxy (<see cref="RemoteResourceProxy"/>),
    /// so a public name that resolves to a private address is refused there.
    /// </summary>
    public static bool IsRemoteWebUri(Uri target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (RemoteAddressPolicy.CheckUrl(target) is not null)
        {
            return false;
        }

        string host = RemoteAddressPolicy.HostOf(target);
        return !host.Equals("invalid", StringComparison.Ordinal) && !host.EndsWith(".invalid", StringComparison.Ordinal);
    }

    /// <summary>
    /// A link the view may hand to the system (ADR 0403): an absolute http/https URL with a host and no user name that is not a
    /// Folio or <c>.invalid</c> host, or a <c>mailto:</c> URL. The shell's launcher checks the scheme again.
    /// </summary>
    public static bool IsExternalLink(Uri target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!target.IsAbsoluteUri)
        {
            return false;
        }

        if (target.Scheme == Uri.UriSchemeMailto)
        {
            return true;
        }

        return (target.Scheme == Uri.UriSchemeHttps || target.Scheme == Uri.UriSchemeHttp)
            && target.Host.Length > 0 && target.UserInfo.Length == 0 && !target.IsUnc
            && !target.Host.TrimEnd('.').EndsWith(".invalid", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The <c>Content-Security-Policy</c> header sent with every response of the view (ADR 0404).</summary>
    /// <remarks>
    /// A second gate behind the request filter, which is authoritative for addresses: the fetch directives list
    /// <c>https: http:</c> whether or not remote content is allowed, so that a remote request reaches the filter, which refuses it
    /// (and counts it for the remote-content bar) or passes it on. Without them Chromium would drop the request before the host
    /// sees it, and the bar could never offer to load it (the Markdown preview's pages do the same, ARCHITECTURE 5.3). <c>sandbox</c> leaves out <c>allow-modals</c> (no
    /// alert/confirm/prompt/print), <c>allow-downloads</c>, <c>allow-top-navigation*</c>, <c>allow-popups-to-escape-sandbox</c>,
    /// <c>allow-pointer-lock</c>, <c>allow-presentation</c> and <c>allow-orientation-lock</c>; it keeps
    /// <c>allow-same-origin</c> (the page may read its own folder), <c>allow-forms</c> (script-driven forms; <c>form-action
    /// 'none'</c> still stops every submission) and <c>allow-popups</c> (so that a clicked <c>target=_blank</c> link reaches the
    /// host's new-window handler, which opens it in the system browser and never opens a window). <c>allow-scripts</c> only while
    /// scripts are on.
    /// </remarks>
    /// <param name="scriptsEnabled">Scripts run in the page.</param>
    /// <param name="remoteReachesHost">False where the browser cannot hand a remote request to the host (WebKit, ADR 0820): the policy then
    /// leaves out <c>https: http:</c>, so the page itself refuses every remote address before a request exists.</param>
    public static string ContentSecurityPolicy(bool scriptsEnabled, bool remoteReachesHost = true)
    {
        string remote = remoteReachesHost ? " https: http:" : string.Empty;
        string local = "'self' data: blob:" + remote;
        string sandbox = "sandbox allow-same-origin allow-forms allow-popups" + (scriptsEnabled ? " allow-scripts" : string.Empty);
        return string.Join("; ",
            $"default-src {local}",
            $"script-src {(scriptsEnabled ? local + " 'unsafe-inline' 'unsafe-eval'" : "'none'")}",
            $"style-src {local} 'unsafe-inline'",
            $"img-src {local}",
            $"font-src {local}",
            $"media-src {local}",
            $"connect-src {local}",
            $"frame-src {local}",
            $"worker-src 'self' blob:{remote}",
            "object-src 'none'",
            "base-uri 'self'",
            "form-action 'none'",
            "manifest-src 'none'",
            sandbox);
    }

    /// <summary>The <c>Permissions-Policy</c> header: powerful features off for the document and every frame (ADR 0403).</summary>
    public const string PermissionsPolicy =
        "camera=(), microphone=(), geolocation=(), clipboard-read=(), display-capture=(), usb=(), serial=(), hid=(), bluetooth=(), " +
        "midi=(), payment=(), publickey-credentials-get=(), screen-wake-lock=(), idle-detection=(), local-fonts=(), window-management=()";

    private static bool IsSameDocument(Uri target, Uri documentUri) =>
        target.Scheme == Uri.UriSchemeHttps
        && IsOwnHost(target, documentUri.Host)
        && string.Equals(target.AbsolutePath, documentUri.AbsolutePath, StringComparison.Ordinal)
        && target.Query.Length == 0;

    private static bool IsOwnHost(Uri target, string host) =>
        target.Scheme == Uri.UriSchemeHttps
        && target.IsDefaultPort
        && target.UserInfo.Length == 0
        && string.Equals(target.Host, host, StringComparison.OrdinalIgnoreCase);
}
