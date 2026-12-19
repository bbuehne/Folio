using Folio.Core.Bridge;
using Folio.Core.Net;

namespace Folio.App.Wpf.WebHost;

/// <summary>Why a web message was accepted or dropped by <see cref="AppPagePolicy.CheckWebMessage"/>.</summary>
public enum WebMessageVerdict
{
    Accept,

    /// <summary>The event came from a <c>CoreWebView2</c> that is not this tab's current one.</summary>
    WrongSender,

    /// <summary><c>args.Source</c> is not the app origin (<see cref="OriginValidator.IsAppOrigin"/>).</summary>
    WrongOrigin,
}

/// <summary>
/// The pure decisions behind the app-page lockdown (ARCHITECTURE 5.3, 6.4; ADR 0017, 0090). No
/// WebView2 types, so every rule is unit tested without a browser.
/// </summary>
public static class AppPagePolicy
{
    /// <summary>Virtual host of the bundled web layer (ADR 0017).</summary>
    public const string AppHost = "app.folio.invalid";

    /// <summary>The only origin that may load in an app page or talk to the bridge.</summary>
    public const string AppOrigin = "https://" + AppHost;

    /// <summary>Entry page of the per-tab editor, relative to the <c>web\</c> folder.</summary>
    public const string EditorPage = "editor.html";

    /// <summary>
    /// The editor page URL. The build id in the query keeps a cached entry page from an older
    /// build from being used after an update (ARCHITECTURE 5.3 item 6).
    /// </summary>
    public static Uri EditorPageUri(string buildId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(buildId);
        return new Uri($"{AppOrigin}/{EditorPage}?build={Uri.EscapeDataString(buildId)}");
    }

    /// <summary>The Copy as Rich Text capture surface page (folio-5ct), relative to the <c>web\</c> folder.</summary>
    public const string CapturePage = "capture.html";

    /// <summary>The capture surface page URL, with the build id like <see cref="EditorPageUri"/>.</summary>
    public static Uri CapturePageUri(string buildId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(buildId);
        return new Uri($"{AppOrigin}/{CapturePage}?build={Uri.EscapeDataString(buildId)}");
    }

    /// <summary>
    /// True if <paramref name="uri"/> is a page or resource of the app origin. Uses the same rules
    /// as the bridge origin check (ADR 0047): exact <c>https://app.folio.invalid</c>, ASCII only,
    /// no port, no userinfo, no trailing dot, followed by <c>/</c>, <c>?</c>, <c>#</c> or nothing.
    /// </summary>
    public static bool IsAppUri(string? uri) => OriginValidator.IsAppOrigin(uri);

    /// <summary>A top-level or frame navigation may proceed only to the app origin.</summary>
    public static bool IsAllowedNavigation(string? uri) => IsAppUri(uri);

    /// <summary>
    /// A network request may proceed only to the app origin. In practice WebView2 does not raise
    /// <c>WebResourceRequested</c> for virtual-host URLs (ARCHITECTURE 5.2), so every request the
    /// filter sees is answered with 403; the app-origin exception keeps the rule consistent if a
    /// future runtime does raise it, and the virtual host mapping then serves the file.
    /// </summary>
    public static bool IsAllowedRequest(string? uri) => IsAppUri(uri);

    /// <summary>
    /// The request rule with the document's content policy (ADR 0234): besides the app origin, an image request to a
    /// remote http(s) host passes when <paramref name="remoteImagesAllowed"/> is set. Never a non-image request (no
    /// script, style, fetch, frame or media), never a URL with a user name, never a Folio host (<c>*.folio.invalid</c>).
    /// Document-folder hosts are not passed to the network: the request filter answers them itself (ADR 0233).
    /// </summary>
    public static bool IsAllowedRequest(string? uri, bool isImageRequest, bool remoteImagesAllowed) =>
        IsAppUri(uri) || (remoteImagesAllowed && isImageRequest && IsRemoteImageUri(uri));

    /// <summary>True when <paramref name="uri"/> is an absolute URL whose host is <paramref name="host"/> (any scheme or port:
    /// the caller refuses everything but https on the default port).</summary>
    public static bool IsRequestToHost(string? uri, string host) =>
        uri is not null && Uri.TryCreate(uri, UriKind.Absolute, out Uri? parsed)
        && string.Equals(parsed.Host.TrimEnd('.'), host, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// An absolute http or https URL with a host, no user name or password, that the shared address rule accepts without the
    /// network (ADR 0407, <see cref="RemoteAddressPolicy.CheckUrl(Uri?)"/>): not a Folio host, <c>localhost</c>, <c>.local</c>
    /// or single-label name, and not a loopback, private or otherwise non-public IP literal in any spelling. Such a request is
    /// then fetched by the host (<see cref="RemoteContentProxies.Images"/>), which resolves names and refuses local addresses.
    /// </summary>
    public static bool IsRemoteImageUri(string? uri) =>
        uri is not null && Uri.TryCreate(uri, UriKind.Absolute, out Uri? parsed) && RemoteAddressPolicy.CheckUrl(parsed) is null;

    /// <summary>
    /// The host-side gate for <c>WebMessageReceived</c> (ARCHITECTURE 6.4): the sender must be this
    /// tab's current <c>CoreWebView2</c> and <c>args.Source</c> the app origin. Core's
    /// <see cref="BridgeEndpoint.ReceiveAsync"/> repeats the origin check (defense in depth).
    /// </summary>
    public static WebMessageVerdict CheckWebMessage(object? sender, object? expectedSender, string? source)
    {
        if (sender is null || expectedSender is null || !ReferenceEquals(sender, expectedSender))
        {
            return WebMessageVerdict.WrongSender;
        }

        return OriginValidator.IsAppOrigin(source) ? WebMessageVerdict.Accept : WebMessageVerdict.WrongOrigin;
    }
}
