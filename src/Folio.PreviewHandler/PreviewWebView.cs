using System.Drawing;
using System.Text;
using System.Text.Json;
using Folio.Core.Logging;
using Folio.Core.Preview;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;

namespace Folio.PreviewHandler;

/// <summary>
/// One WebView2 controller inside a preview window, locked down like Folio's app pages (ADR 0090, 0230 to 0234) and
/// more: it shows only <c>https://app.folio.invalid/explorer-preview.html</c>, every other navigation, new window,
/// download and permission is refused, every request that is not to the app host is answered 403 here, except image
/// GETs to the document's folder host, which are served read-only after <see cref="DocumentFolderFiles.Resolve"/>.
/// No bridge, no host objects: the page and the handler exchange exactly two JSON messages (src/explorerPreview/protocol.ts).
/// </summary>
internal sealed class PreviewWebView : IDisposable
{
    public const string AppHost = "app.folio.invalid";
    public const string PageUrl = "https://" + AppHost + "/explorer-preview.html";
    private const string ForbiddenHeaders = "Content-Type: text/plain";

    private readonly CoreWebView2Controller _controller;
    private readonly CoreWebView2Environment _environment;
    private readonly ILogger _log;
    private readonly TaskCompletionSource<bool> _loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private string? _folder;
    private string? _folderHost;
    private bool _disposed;

    private PreviewWebView(CoreWebView2Environment environment, CoreWebView2Controller controller, ILogger log)
    {
        _environment = environment;
        _controller = controller;
        _log = log;
    }

    /// <summary>The page drew a <c>show</c>: its seq and the async blocks that failed.</summary>
    public event Action<int, int>? Rendered;

    /// <summary>A WebView2 process failed; the preview is gone and the window should say so.</summary>
    public event Action<string>? Failed;

    /// <summary>Creates the controller as a child of <paramref name="hostWindow"/> and loads the page.</summary>
    public static async Task<PreviewWebView> CreateAsync(PreviewServices services, nint hostWindow, string theme, CancellationToken cancellation)
    {
        CoreWebView2Environment environment = await services.EnvironmentAsync().WaitAsync(PreviewServices.WebViewTimeout, cancellation).ConfigureAwait(true);
        CoreWebView2Controller controller = await environment.CreateCoreWebView2ControllerAsync(hostWindow).WaitAsync(PreviewServices.WebViewTimeout, cancellation).ConfigureAwait(true);
        var view = new PreviewWebView(environment, controller, services.Log);
        try
        {
            view.Configure(services.WebRoot, theme);
        }
        catch
        {
            view.Dispose();
            throw;
        }

        return view;
    }

    /// <summary>Completes when the page has loaded (true) or failed to (false).</summary>
    public Task<bool> Loaded => _loaded.Task;

    public void SetBounds(int width, int height)
    {
        if (!_disposed)
        {
            _controller.Bounds = new Rectangle(0, 0, Math.Max(0, width), Math.Max(0, height));
        }
    }

    /// <summary>Gives the page keyboard focus (IPreviewHandler::SetFocus).</summary>
    public void Focus(bool backwards)
    {
        if (!_disposed)
        {
            _controller.MoveFocus(backwards ? CoreWebView2MoveFocusReason.Previous : CoreWebView2MoveFocusReason.Next);
        }
    }

    /// <summary>Sends the page what to show. The folder (if any) is served for this document's images from now on.</summary>
    public void Show(int seq, string theme, PreviewContent content)
    {
        if (_disposed)
        {
            return;
        }

        _folder = DocumentFolderHost.Normalize(content.Folder);
        _folderHost = DocumentFolderHost.HostFor(_folder);
        _controller.DefaultBackgroundColor = BackgroundOf(theme);
        _controller.CoreWebView2.PostWebMessageAsJson(ShowMessage(seq, theme, content, _folderHost is null ? null : $"https://{_folderHost}/"));
    }

    /// <summary>The <c>show</c> message (src/explorerPreview/protocol.ts).</summary>
    public static string ShowMessage(int seq, string theme, PreviewContent content, string? resourceBase)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("type", "show");
            json.WriteNumber("seq", seq);
            json.WriteString("theme", theme);
            if (content.Text is { } text)
            {
                json.WriteString("text", text);
                if (resourceBase is not null)
                {
                    json.WriteString("resourceBase", resourceBase);
                }
            }
            else
            {
                json.WriteString("notice", content.Notice ?? string.Empty);
            }

            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _loaded.TrySetResult(false);
        try
        {
            _controller.Close();
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            _log.LogDebug(e, "Closing the WebView2 controller failed");
        }
    }

    private static Color BackgroundOf(string theme)
    {
        (byte r, byte g, byte b) = PreviewTheme.Background(theme);
        return Color.FromArgb(255, r, g, b);
    }

    private void Configure(string webRoot, string theme)
    {
        _controller.DefaultBackgroundColor = BackgroundOf(theme);
        CoreWebView2 core = _controller.CoreWebView2;
        CoreWebView2Settings settings = core.Settings;
        settings.IsScriptEnabled = true;
        settings.IsWebMessageEnabled = true;          // the two messages of protocol.ts; the source is checked below
        settings.AreHostObjectsAllowed = false;
        settings.AreDefaultScriptDialogsEnabled = false;
        settings.IsStatusBarEnabled = false;
        settings.IsZoomControlEnabled = false;
        settings.IsPinchZoomEnabled = false;
        settings.IsSwipeNavigationEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsReputationCheckingRequired = false;
        settings.AreDevToolsEnabled = false;
        settings.AreDefaultContextMenusEnabled = false;
        settings.AreBrowserAcceleratorKeysEnabled = false; // F5, Ctrl+P, Ctrl+F: nothing to do in a read-only pane

        core.SetVirtualHostNameToFolderMapping(AppHost, webRoot, CoreWebView2HostResourceAccessKind.Deny);
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        core.WebResourceRequested += OnWebResourceRequested;
        core.NavigationStarting += (_, e) =>
        {
            if (!string.Equals(e.Uri, PageUrl, StringComparison.Ordinal))
            {
                e.Cancel = true;
                _log.LogInformation("Navigation refused: {Uri}", LogPrivacy.SiteOf(e.Uri));
            }
        };
        core.FrameNavigationStarting += (_, e) => e.Cancel = true;
        core.NewWindowRequested += (_, e) => e.Handled = true; // handled without a new window: nothing opens
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        core.DownloadStarting += (_, e) => e.Cancel = true;
        core.NavigationCompleted += (_, e) =>
        {
            // A missing page (a broken install) arrives as a completed navigation with HTTP 404 from the folder mapping.
            bool loaded = e.IsSuccess && e.HttpStatusCode is 0 or (>= 200 and < 300);
            if (!loaded)
            {
                _log.LogWarning("The preview page did not load: {Status}, HTTP {Code}", e.WebErrorStatus, e.HttpStatusCode);
            }

            _loaded.TrySetResult(loaded);
        };
        core.WebMessageReceived += OnWebMessageReceived;
        core.ProcessFailed += (_, e) =>
        {
            _log.LogWarning("WebView2 process failed: {Kind} ({Reason})", e.ProcessFailedKind, e.Reason);
            _loaded.TrySetResult(false);
            Failed?.Invoke("The preview stopped unexpectedly. Select the file again to retry.");
        };
        _controller.IsVisible = true;
        core.Navigate(PageUrl);
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!e.Source.StartsWith("https://" + AppHost + "/", StringComparison.Ordinal))
        {
            return;
        }

        try
        {
            using JsonDocument message = JsonDocument.Parse(e.WebMessageAsJson);
            JsonElement root = message.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("type", out JsonElement type) && type.ValueEquals("rendered")
                && root.TryGetProperty("seq", out JsonElement seq) && seq.TryGetInt32(out int seqValue)
                && root.TryGetProperty("blockErrors", out JsonElement errors) && errors.TryGetInt32(out int errorCount))
            {
                Rendered?.Invoke(seqValue, errorCount);
            }
        }
        catch (JsonException ex)
        {
            _log.LogDebug(ex, "Ignored a malformed page message");
        }
    }

    private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        string uri = e.Request.Uri;
        if (IsAppRequest(uri))
        {
            return; // the folder mapping answers
        }

        if (_folder is { } folder && _folderHost is { } host && IsRequestToHost(uri, host)
            && e.ResourceContext == CoreWebView2WebResourceContext.Image && e.Request.Method == "GET")
        {
            e.Response = DocumentImage(folder, host, uri);
            return;
        }

        e.Response = _environment.CreateWebResourceResponse(null, 403, "Forbidden", ForbiddenHeaders);
    }

    private CoreWebView2WebResourceResponse DocumentImage(string folder, string host, string uri)
    {
        // Read whole and closed before answering (folio-64r): WebView2 never disposes a response stream, so a file stream
        // would keep the image open and make an agent's rename over it fail (ADR 0375). Synchronous on this thread: the
        // response must be set here, and the preview thread is not known to have a context to come back to after a wait.
        DocumentFileContent file = DocumentFolderFiles.Load(folder, host, uri);
        if (file is { Bytes: { } bytes, ContentType: { } type })
        {
            return _environment.CreateWebResourceResponse(new MemoryStream(bytes, writable: false), 200, "OK", "Content-Type: " + type);
        }

        if (file.Path is not null)
        {
            _log.LogDebug("Document image unreadable: {Reason}", file.Reason);
        }

        return _environment.CreateWebResourceResponse(null, 404, "Not Found", ForbiddenHeaders);
    }

    /// <summary>True for exactly <c>https://app.folio.invalid/...</c> (no user info, no port).</summary>
    public static bool IsAppRequest(string uri) => IsRequestToHost(uri, AppHost);

    private static bool IsRequestToHost(string uri, string host) =>
        Uri.TryCreate(uri, UriKind.Absolute, out Uri? parsed)
        && parsed.Scheme == Uri.UriSchemeHttps
        && parsed.IsDefaultPort
        && string.IsNullOrEmpty(parsed.UserInfo)
        && string.Equals(parsed.Host, host, StringComparison.OrdinalIgnoreCase);
}
