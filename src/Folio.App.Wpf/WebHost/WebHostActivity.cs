namespace Folio.App.Wpf.WebHost;

/// <summary>Kinds of things the app-page lockdown refused or noticed.</summary>
public enum WebHostActivityKind
{
    /// <summary>A network request was answered with 403 by the request filter.</summary>
    RequestBlocked,

    /// <summary>A top-level navigation away from the app origin was cancelled.</summary>
    NavigationBlocked,

    /// <summary>A frame navigation away from the app origin was cancelled.</summary>
    FrameNavigationBlocked,

    /// <summary>A popup (<c>window.open</c>, target=_blank) was denied.</summary>
    NewWindowBlocked,

    DownloadBlocked,

    /// <summary>An external protocol launch (<c>mailto:</c>, custom schemes) was cancelled.</summary>
    ExternalSchemeBlocked,

    PermissionDenied,

    /// <summary>A web message failed the sender or origin check and never reached the bridge.</summary>
    WebMessageDropped,

    /// <summary>A WebView2 process failed; <see cref="WebHostActivity.Detail"/> says which and what the host did.</summary>
    ProcessFailed,

    /// <summary>The page was reloaded or the WebView recreated after a failure.</summary>
    Recovered,

    /// <summary>The editor page failed to load (NavigationCompleted with IsSuccess false).</summary>
    PageLoadFailed,

    /// <summary>A remote image request passed the filter because the document's policy allows remote content (ADR 0234) and was
    /// handed to the host's fetcher (ADR 0407), which may still refuse it (<see cref="RemoteImageRefused"/>).</summary>
    RemoteImageAllowed,

    /// <summary>The host's fetcher did not load a remote image (<see cref="WebHostActivity.Detail"/>: why, such as a name that
    /// resolves to a local address, ADR 0407); the page got an error status.</summary>
    RemoteImageRefused,

    /// <summary>An image of the document's folder was served (<see cref="WebHostActivity.Detail"/>: the file; ADR 0233).</summary>
    DocumentFileServed,

    /// <summary>A request to the document's folder host was answered 404 (<see cref="WebHostActivity.Detail"/>: why).</summary>
    DocumentFileRefused,
}

/// <summary>One report from the web host, for logging and tests. Raised on the UI thread.</summary>
public sealed record WebHostActivity(WebHostActivityKind Kind, string? Uri, string? Detail = null);
