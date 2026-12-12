using System.IO;
using Folio.Core.Net;
using Folio.Core.Preview;
using Folio.ViewModels.Editor;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// Settings and the virtual host mapping of an app page (ARCHITECTURE 5.3 items 3-4; ADR 0090).
/// Applied once per <c>CoreWebView2</c>, before the first navigation, on the UI thread.
/// </summary>
internal static class AppPageLockdown
{
    /// <summary>True in Debug builds: dev tools, the default context menu and browser keys stay available.</summary>
#if DEBUG
    public const bool DeveloperFeatures = true;
#else
    public const bool DeveloperFeatures = false;
#endif

    public static void ApplySettings(CoreWebView2Settings settings, bool developerFeatures = DeveloperFeatures)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.IsScriptEnabled = true;
        settings.IsWebMessageEnabled = true;          // the bridge; origin-checked on both ends
        settings.AreHostObjectsAllowed = false;       // no AddHostObjectToScript anywhere (6.1)
        settings.AreDefaultScriptDialogsEnabled = false;
        settings.IsStatusBarEnabled = false;
        settings.IsZoomControlEnabled = false;        // Folio zooms per view
        settings.IsPinchZoomEnabled = false;
        settings.IsSwipeNavigationEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsReputationCheckingRequired = false; // SmartScreen: app pages are local, nothing to check
        settings.AreDevToolsEnabled = developerFeatures;
        settings.AreDefaultContextMenusEnabled = developerFeatures;
        settings.AreBrowserAcceleratorKeysEnabled = developerFeatures; // F5, Ctrl+P, Ctrl+F etc.
    }

    /// <summary>
    /// Maps <see cref="AppPagePolicy.AppHost"/> to <paramref name="webRoot"/> with access kind
    /// <c>Deny</c> (ADR 0017): no other origin may load or fetch from it.
    /// </summary>
    public static void MapAppHost(CoreWebView2 core, string webRoot)
    {
        ArgumentNullException.ThrowIfNull(core);
        ArgumentException.ThrowIfNullOrWhiteSpace(webRoot);
        core.SetVirtualHostNameToFolderMapping(AppPagePolicy.AppHost, webRoot, CoreWebView2HostResourceAccessKind.Deny);
    }
}

/// <summary>
/// Answers every request that is not to the app origin with an empty 403 (ARCHITECTURE 5.3 item
/// 1). The filter is <c>*</c> for every resource context and every request source kind
/// (document, shared worker, service worker), so frames and workers are covered too.
/// Two exceptions follow the tab's content policy (folio-7aq.5):
/// <list type="bullet">
/// <item>Image requests to the document's folder host (<c>doc-&lt;hash&gt;.folio.invalid</c>) are answered here with the
/// file, read-only, after <see cref="DocumentFolderFiles.Resolve"/> refused every way out of the folder (ADR 0233). The file
/// is read into memory and closed before the response is set (<see cref="DocumentFolderFiles.Load"/>, folio-64r).
/// Any other request to that host gets 403; a refused file gets 404.</item>
/// <item>Image requests to a remote http(s) host, when the policy allows remote content (ADR 0234), are fetched by the host
/// (<see cref="RemoteContentProxies.Images"/>, ADR 0407) and answered with its result: the host resolves the name, refuses
/// loopback, private and other non-public addresses, and connects to the address it checked, so Chromium never resolves or
/// connects to a remote host itself.</item>
/// </list>
/// </summary>
internal sealed class RequestBlocker : IDisposable
{
    private const string ForbiddenHeaders = "Content-Type: text/plain";
    private readonly CoreWebView2 _core;
    private readonly CoreWebView2Environment _environment;
    private readonly Action<WebHostActivity> _report;
    private readonly Func<PreviewContentPolicy> _policy;
    private readonly RemoteResourceProxy _remote;
    private readonly CancellationTokenSource _disposed = new();

    /// <param name="policy">Read per request: the tab's content policy. Null: nothing beyond the app origin.</param>
    /// <param name="remote">Fetches allowed remote images; default <see cref="RemoteContentProxies.Images"/>.</param>
    public RequestBlocker(CoreWebView2 core, CoreWebView2Environment environment, Action<WebHostActivity> report, Func<PreviewContentPolicy>? policy = null, RemoteResourceProxy? remote = null)
    {
        _core = core ?? throw new ArgumentNullException(nameof(core));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _report = report ?? throw new ArgumentNullException(nameof(report));
        _policy = policy ?? (static () => PreviewContentPolicy.None);
        _remote = remote ?? RemoteContentProxies.Images;
        _core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        _core.WebResourceRequested += OnWebResourceRequested;
    }

    private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        string uri = e.Request.Uri;
        if (AppPagePolicy.IsAllowedRequest(uri)) return;
        PreviewContentPolicy policy = _policy();
        bool isImage = e.ResourceContext == CoreWebView2WebResourceContext.Image;
        if (policy is { Folder: { } folder, HostName: { } host } && AppPagePolicy.IsRequestToHost(uri, host))
        {
            if (isImage && e.Request.Method == "GET")
            {
                ServeDocumentFile(e, folder, host, uri);
                return;
            }
        }
        else if (AppPagePolicy.IsAllowedRequest(uri, isImage, policy.RemoteAllowed))
        {
            _report(new WebHostActivity(WebHostActivityKind.RemoteImageAllowed, uri));
            FetchRemoteImage(e, uri);
            return;
        }

        e.Response = _environment.CreateWebResourceResponse(null, 403, "Forbidden", ForbiddenHeaders);
        _report(new WebHostActivity(WebHostActivityKind.RequestBlocked, uri, e.ResourceContext.ToString()));
    }

    /// <summary>
    /// Answers an allowed remote image with what the host's fetcher got (ADR 0407). The fetch, name resolution included, runs on
    /// the thread pool; the answer is set back on this WebView2 thread (its dispatcher context) before the deferral completes.
    /// </summary>
    private async void FetchRemoteImage(CoreWebView2WebResourceRequestedEventArgs e, string uri)
    {
        // Every path sets a response: a deferral completed without one would let WebView2 fetch the request itself.
        CoreWebView2Deferral deferral = e.GetDeferral();
        try
        {
            List<KeyValuePair<string, string>> headers = [.. e.Request.Headers];
            CancellationToken stop = _disposed.Token;
            RemoteFetchResponse answer = await Task.Run(() => _remote.FetchAsync(new RemoteFetchRequest("GET", uri, headers), stop), stop).ConfigureAwait(true);
            Stream? body = answer.Body is { } bytes ? new MemoryStream(bytes, writable: false) : null;
            e.Response = _environment.CreateWebResourceResponse(body, answer.StatusCode, answer.ReasonPhrase, answer.HeadersText);
            if (answer.Outcome != RemoteFetchOutcome.Fetched)
            {
                _report(new WebHostActivity(WebHostActivityKind.RemoteImageRefused, uri, answer.Problem));
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            // The blocker was disposed or the view closed while the image was fetched: refuse if the request still exists.
            try
            {
                e.Response = _environment.CreateWebResourceResponse(null, 403, "Forbidden", ForbiddenHeaders);
            }
            catch (Exception gone) when (gone is InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException)
            {
            }
        }
        finally
        {
            try
            {
                deferral.Complete();
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
            }
        }
    }

    /// <summary>
    /// Answers an image request to the document's folder host (ADR 0233). The file is resolved and read whole into memory on
    /// the thread pool, closed, and served from a <see cref="MemoryStream"/> (folio-64r): WebView2 reads a response stream
    /// later and never disposes it, so a file stream would keep the image open for an unknown time and make an agent's rename
    /// over it fail (ADR 0375). The answer is set back on this WebView2 thread before the deferral completes.
    /// </summary>
    private async void ServeDocumentFile(CoreWebView2WebResourceRequestedEventArgs e, string folder, string host, string uri)
    {
        // Every path sets a response: a deferral completed without one would let WebView2 fetch the request itself.
        CoreWebView2Deferral deferral = e.GetDeferral();
        try
        {
            CancellationToken stop = _disposed.Token;
            DocumentFileContent file = await Task.Run(() => DocumentFolderFiles.Load(folder, host, uri), stop).ConfigureAwait(true);
            if (file is not { Bytes: { } bytes, ContentType: { } type })
            {
                e.Response = _environment.CreateWebResourceResponse(null, 404, "Not Found", ForbiddenHeaders);
                _report(new WebHostActivity(WebHostActivityKind.DocumentFileRefused, uri, file.Reason));
                return;
            }

            e.Response = _environment.CreateWebResourceResponse(
                new MemoryStream(bytes, writable: false), 200, "OK", DocumentFolderFiles.ResponseHeaders(type));
            _report(new WebHostActivity(WebHostActivityKind.DocumentFileServed, uri, file.Path));
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            // The blocker was disposed or the view closed while the image was read: refuse if the request still exists.
            try
            {
                e.Response = _environment.CreateWebResourceResponse(null, 404, "Not Found", ForbiddenHeaders);
            }
            catch (Exception gone) when (gone is InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException)
            {
            }
        }
        finally
        {
            try
            {
                deferral.Complete();
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
            }
        }
    }

    public void Dispose()
    {
        _core.WebResourceRequested -= OnWebResourceRequested;
        _disposed.Cancel(); // not disposed: a fetch still in flight reads its token
    }
}

/// <summary>
/// Keeps the page on the app origin (ARCHITECTURE 5.3 items 2-3): cancels top-level and frame
/// navigations elsewhere, denies popups, downloads, external protocol launches and permission
/// prompts. Links clicked in the preview never navigate: the page sends <c>link.open</c> and the host decides (ADR 0232).
/// </summary>
internal sealed class NavigationGuard : IDisposable
{
    private readonly CoreWebView2 _core;
    private readonly Action<WebHostActivity> _report;

    public NavigationGuard(CoreWebView2 core, Action<WebHostActivity> report)
    {
        _core = core ?? throw new ArgumentNullException(nameof(core));
        _report = report ?? throw new ArgumentNullException(nameof(report));
        _core.NavigationStarting += OnNavigationStarting;
        _core.FrameNavigationStarting += OnFrameNavigationStarting;
        _core.NewWindowRequested += OnNewWindowRequested;
        _core.DownloadStarting += OnDownloadStarting;
        _core.LaunchingExternalUriScheme += OnLaunchingExternalUriScheme;
        _core.PermissionRequested += OnPermissionRequested;
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (AppPagePolicy.IsAllowedNavigation(e.Uri)) return;
        e.Cancel = true;
        _report(new WebHostActivity(WebHostActivityKind.NavigationBlocked, e.Uri));
    }

    private void OnFrameNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (AppPagePolicy.IsAllowedNavigation(e.Uri)) return;
        e.Cancel = true;
        _report(new WebHostActivity(WebHostActivityKind.FrameNavigationBlocked, e.Uri));
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        // Handled = true with no NewWindow set cancels the popup; window.open returns null.
        e.Handled = true;
        _report(new WebHostActivity(WebHostActivityKind.NewWindowBlocked, e.Uri));
    }

    private void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        e.Cancel = true;
        e.Handled = true;
        _report(new WebHostActivity(WebHostActivityKind.DownloadBlocked, e.DownloadOperation?.Uri));
    }

    private void OnLaunchingExternalUriScheme(object? sender, CoreWebView2LaunchingExternalUriSchemeEventArgs e)
    {
        e.Cancel = true;
        _report(new WebHostActivity(WebHostActivityKind.ExternalSchemeBlocked, e.Uri));
    }

    private void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        e.State = CoreWebView2PermissionState.Deny;
        e.Handled = true;
        _report(new WebHostActivity(WebHostActivityKind.PermissionDenied, e.Uri, e.PermissionKind.ToString()));
    }

    public void Dispose()
    {
        _core.NavigationStarting -= OnNavigationStarting;
        _core.FrameNavigationStarting -= OnFrameNavigationStarting;
        _core.NewWindowRequested -= OnNewWindowRequested;
        _core.DownloadStarting -= OnDownloadStarting;
        _core.LaunchingExternalUriScheme -= OnLaunchingExternalUriScheme;
        _core.PermissionRequested -= OnPermissionRequested;
    }
}

/// <summary>
/// Feeds <c>WebMessageReceived</c> into the bridge (ARCHITECTURE 6.1, 6.4). Only messages whose
/// sender is this <c>CoreWebView2</c> and whose <c>args.Source</c> is the app origin reach
/// <paramref name="sink"/>; the source string is passed on unchanged so Core checks it again.
/// </summary>
internal sealed class WebMessagePump : IDisposable
{
    private readonly CoreWebView2 _core;
    private readonly Func<string, string, Task> _sink;
    private readonly Action<WebHostActivity> _report;

    public WebMessagePump(CoreWebView2 core, Func<string, string, Task> sink, Action<WebHostActivity> report)
    {
        _core = core ?? throw new ArgumentNullException(nameof(core));
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
        _report = report ?? throw new ArgumentNullException(nameof(report));
        _core.WebMessageReceived += OnWebMessageReceived;
    }

    /// <summary>Messages dropped by the gate; for tests and diagnostics.</summary>
    public int DroppedCount { get; private set; }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string source = e.Source;
        WebMessageVerdict verdict = AppPagePolicy.CheckWebMessage(sender, _core, source);
        if (verdict != WebMessageVerdict.Accept)
        {
            DroppedCount++;
            _report(new WebHostActivity(WebHostActivityKind.WebMessageDropped, source, verdict.ToString()));
            return;
        }

        // Enqueue only; the endpoint processes on its own loop, so the UI thread never waits.
        _ = _sink(source, e.WebMessageAsJson);
    }

    public void Dispose()
    {
        _core.WebMessageReceived -= OnWebMessageReceived;
    }
}
