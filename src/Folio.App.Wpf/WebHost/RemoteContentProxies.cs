using Folio.Core.Net;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// The process-wide host fetchers for remote preview content (ADR 0407). A web view's allowed remote request is never passed
/// to Chromium's network stack: the request filter hands it to one of these, which resolves the name in the host, refuses
/// local and private addresses and connects to the address it checked. They live as long as the process, like the WebView2
/// environments that use them.
/// </summary>
internal static class RemoteContentProxies
{
    private static readonly Lazy<RemoteResourceProxy> LazyImages = new(() => new RemoteResourceProxy(RemoteProxyOptions.Images, RemoteAddressGuard.ForSystem()));
    private static readonly Lazy<RemoteResourceProxy> LazyPages = new(() => new RemoteResourceProxy(RemoteProxyOptions.Pages, RemoteAddressGuard.ForSystem()));

    /// <summary>Remote images of the Markdown preview (ADR 0234).</summary>
    public static RemoteResourceProxy Images => LazyImages.Value;

    /// <summary>Remote requests of the isolated HTML view (ADR 0404).</summary>
    public static RemoteResourceProxy Pages => LazyPages.Value;
}
