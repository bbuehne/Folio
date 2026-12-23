using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Preview;
using Folio.Core.Settings;
using Folio.Core.Watching;
using Folio.ViewModels;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging.Abstractions;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;
using ViewMode = Folio.ViewModels.Documents.ViewMode;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The isolated HTML view with a real WebView2 (SPEC 5.6; folio-7kw.6, ADR 0400-0406). Hostile pages from
/// <c>fixtures/html/isolation/</c>, copied to a temp folder, try to escape; every attempt must fail, and the positive cases
/// (same-folder assets, scripts on by default and off on request, links, reload on external change) must work. The window is
/// off-screen and never activated (ADR 0114); page script and clicks go through the DevTools protocol, never OS input.
/// </summary>
public sealed partial class HtmlPreviewTests : IDisposable
{
    private static readonly TimeSpan Timeout = EditorHarness.Timeout;
    private readonly WpfUiThread _ui;
    private readonly TestEnvironment _env = new();
    private readonly TestAppViewModel _app = new();
    private readonly UserContentWebEnvironment _userContent;
    private readonly RecordingLauncher _launcher = new();
    private readonly AgreeingPrompt _prompt = new();
    private readonly RecordingOpener _opener = new();
    private readonly EventLog<HtmlViewActivity> _activity = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-html-view-tests", Guid.NewGuid().ToString("N"));
    private readonly string _docs;
    private FileChangeMonitor? _monitor;
    private FolderEntryWatcher? _servedFiles; // folio-7kw.9: only the tests that pass it to StartAsync

    public HtmlPreviewTests(WpfUiThread ui)
    {
        _ui = ui;
        _userContent = new UserContentWebEnvironment(_env.Paths);
        _docs = Path.Combine(_root, "docs");
        Directory.CreateDirectory(_docs);
    }

    private static ITestOutputHelper? Output => TestContext.Current.TestOutputHelper;

    public void Dispose()
    {
        _app.Dispose();
        _monitor?.Dispose();
        _servedFiles?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _userContent.Dispose();
        _env.Dispose();
        try
        {
            string link = Path.Combine(_docs, "link-out");
            if (Directory.Exists(link)) Directory.Delete(link);
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Best effort: the browser process may hold a file for a moment; a leftover under %TEMP% is harmless.
        }
    }

    // ---- Shell ------------------------------------------------------------------------------------------------

    private sealed record Shell(Window Window, WindowViewModel Model, WindowEditorHost Host, EditorHostService Service, EditorHostPanel Panel) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            Host.Dispose();
            await Service.DisposeAsync();
            Window.Close();
        }
    }

    private async Task<Shell> StartAsync(FolioSettings? settings = null, IFolderEntryWatcher? servedFiles = null)
    {
        var context = new EditorHostContext(
            new ThemeInfo { Mode = ThemeMode.Light, Accent = "#0078d4", ReducedMotion = false }, settings ?? FolioSettings.Defaults, _app.App.Commands, "en-US")
        {
            ExternalLauncher = _launcher,
            LinkConsent = new ExternalLinkConsent(_prompt, _ => true),
            LinkOpener = _opener,
            HtmlServedFiles = servedFiles,
        };
        var service = new EditorHostService(
            _env.Environment, context, _app.App.Commands, new NoDialogs(), new WpfUiDispatcher(_ui.Dispatcher), NullLoggerFactory.Instance,
            new EditorHostOptions { PrewarmSpare = false }, _userContent);
        service.HtmlActivity += (_, a) => _activity.Add(a);
        WindowViewModel model = _app.App.NewWindow();
        var panel = new EditorHostPanel();
        Window window = TestWindows.MakeNonActivating(new Window
        {
            Title = "Folio HTML view test",
            Width = 1000,
            Height = 760,
            WindowStyle = WindowStyle.None,
            Content = panel,
        });
        var host = new WindowEditorHost(window, model, service);
        window.Show();
        await _ui.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        host.AttachPanel(panel);
        return new Shell(window, model, host, service, panel);
    }

    private string Copy(string name, string? folder = null)
    {
        string target = Path.Combine(folder ?? _docs, name);
        File.Copy(Path.Combine(RepoRoot(), "fixtures", "html", "isolation", name), target);
        return target;
    }

    private string CopyHtmlFixture(string name)
    {
        string target = Path.Combine(_docs, name);
        File.Copy(Path.Combine(RepoRoot(), "fixtures", "html", name), target);
        return target;
    }

    private static string RepoRoot()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "Folio.slnx"))) return d.FullName;
        }

        throw new InvalidOperationException("Folio.slnx not found above the test assembly.");
    }

    /// <summary>Opens <paramref name="path"/>, switches the tab to <paramref name="mode"/> and waits until the HTML view has loaded it.</summary>
    private static async Task<(DocumentTabViewModel Tab, TabEditor Editor, HtmlPreviewView Html)> OpenRenderedAsync(Shell shell, string path, ViewMode mode = ViewMode.Rendered)
    {
        await shell.Model.OpenDocumentAsync(path, TestContext.Current.CancellationToken);
        DocumentTabViewModel tab = shell.Model.ActiveTab!;
        tab.ViewMode = mode;
        TabEditor editor = shell.Service.Find(tab) ?? throw new InvalidOperationException("The tab has no editor.");
        HtmlPreviewView html = editor.HtmlView ?? throw new InvalidOperationException("The HTML tab has no HTML view.");
        await WaitLoadedAsync(html);
        return (tab, editor, html);
    }

    private static async Task WaitLoadedAsync(HtmlPreviewView html)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        await html.WaitForLoadAsync(timeout.Token);
    }

    private static Task<JsonElement> EvalAsync(HtmlPreviewView html, string expression) =>
        html.InvokeAsync(core => Cdp.EvaluateAsync(core, expression));

    private static async Task<string?> EvalStringAsync(HtmlPreviewView html, string expression)
    {
        JsonElement value = await EvalAsync(html, expression);
        return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ValueKind == JsonValueKind.Undefined ? null : value.ToString();
    }

    private static Task<string> SourceAsync(HtmlPreviewView html) => html.InvokeAsync(core => core.Source);

    /// <summary>Polls <paramref name="condition"/> (a page expression) until it is true; no fixed sleeps.</summary>
    /// <param name="state">A page expression whose value goes into the timeout message, so a failure names what the page was at.</param>
    private static async Task UntilPageAsync(HtmlPreviewView html, string condition, string what, string? state = null, Func<string>? hostState = null)
    {
        long t0 = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(t0) < Timeout)
        {
            JsonElement value = await EvalAsync(html, $"Boolean({condition})");
            if (value.ValueKind == JsonValueKind.True) return;
            await Task.Delay(50);
        }

        string detail = state is null ? "" : "; page: " + await EvalStringAsync(html, state);
        if (hostState is not null) detail += "; host: " + hostState();
        throw new TimeoutException("Timed out waiting for " + what + detail);
    }

    /// <summary>The page's scroll position and size, and the HTML view's loads with the place each carried (for failure messages).</summary>
    private const string ScrollState =
        "JSON.stringify({ scrollY: window.scrollY, scrollHeight: document.documentElement.scrollHeight, innerHeight: window.innerHeight, "
        + "heading: document.getElementById('h') && document.getElementById('h').textContent, readyState: document.readyState })";

    private string LoadHistory() => string.Join(" | ", _activity.Items
        .Where(a => a.Kind is HtmlViewActivityKind.Loading or HtmlViewActivityKind.Loaded)
        .Select(a => $"{a.Kind} {a.Detail}"));

    /// <summary>A real (trusted, user-gesture) click on the element through DevTools input, inside the page only.</summary>
    private static async Task ClickAsync(HtmlPreviewView html, string id)
    {
        JsonElement at = await EvalAsync(html,
            $"(() => {{ const e = document.getElementById('{id}'); e.scrollIntoView({{ block: 'center' }}); const b = e.getBoundingClientRect(); return [b.left + 3, b.top + b.height / 2]; }})()");
        double x = at[0].GetDouble(), y = at[1].GetDouble();
        string? under = await EvalStringAsync(html,
            $"(() => {{ const e = document.elementFromPoint({x.ToString(System.Globalization.CultureInfo.InvariantCulture)}, {y.ToString(System.Globalization.CultureInfo.InvariantCulture)}); window.__folioClicks = []; addEventListener('click', ev => window.__folioClicks.push((ev.target.id || ev.target.tagName) + ':' + ev.isTrusted + ':' + ev.defaultPrevented), {{ capture: true, once: true }}); return e ? (e.id || e.tagName) : 'none'; }})()");
        // As TabEditorTests does: the window is never activated, so emulate focus for the page; move before pressing, as a
        // real pointer does.
        await html.InvokeAsync(core => core.CallDevToolsProtocolMethodAsync("Emulation.setFocusEmulationEnabled", "{\"enabled\":true}"));
        string move = JsonSerializer.Serialize(new { type = "mouseMoved", x, y });
        await html.InvokeAsync(core => core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", move));
        foreach (string type in new[] { "mousePressed", "mouseReleased" })
        {
            string parameters = JsonSerializer.Serialize(new { type, x, y, button = "left", clickCount = 1 });
            await html.InvokeAsync(core => core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", parameters));
        }

        Output?.WriteLine($"click #{id} at ({x}, {y}) on {under}: {await EvalStringAsync(html, "JSON.stringify(window.__folioClicks)")}");
    }

    private Task<HtmlViewActivity> WaitActivityAsync(Func<HtmlViewActivity, bool> match, string what) => _activity.WaitForAsync(match, Timeout, what);

    // ---- Isolation from the host -----------------------------------------------------------------------------

    [Fact]
    public Task Page_has_no_bridge_and_every_permission_is_denied() => _ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        Copy("probe-sw.js");
        (_, _, HtmlPreviewView html) = await OpenRenderedAsync(shell, Copy("probe.html"));
        await UntilPageAsync(html, "document.documentElement.dataset.probe === 'done'", "the probe to finish");
        JsonElement auto = await EvalAsync(html, "window.folioProbe.auto");
        Output?.WriteLine(auto.ToString());

        // The runtime keeps a window.chrome.webview object in every page, and with IsWebMessageEnabled=false its postMessage
        // does not throw (as the SDK documents) but drops the message (ADR 0400 records this). What matters is checked here: the
        // settings are in force, nothing the page posts reaches the host, the host cannot post to the page, and no host object
        // can be reached.
        Assert.False(await html.InvokeAsync(core => core.Settings.IsWebMessageEnabled));
        Assert.False(await html.InvokeAsync(core => core.Settings.AreHostObjectsAllowed));
        var received = new List<string>();
        await html.InvokeAsync(core =>
        {
            core.WebMessageReceived += (_, e) =>
            {
                lock (received) received.Add(e.WebMessageAsJson);
            };
            return true;
        });
        string? posted = await EvalStringAsync(html, "(() => { try { window.chrome.webview.postMessage('{\"v\":1,\"type\":\"bridge.hello\"}'); return 'sent'; } catch (e) { return 'threw'; } })()");
        Output?.WriteLine("postMessage from the page: " + posted);
        bool hostPostFailed = await html.InvokeAsync(core =>
        {
            try
            {
                core.PostWebMessageAsString("to the page");
                return false;
            }
            catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException)
            {
                return true;
            }
        });
        Output?.WriteLine("host PostWebMessageAsString failed: " + hostPostFailed);
        string? hostObject = await EvalStringAsync(html,
            "(() => { try { const o = window.chrome.webview.hostObjects.sync.folio; return o === undefined || o === null ? 'none' : 'object:' + typeof o; } catch (e) { return 'error:' + e.message; } })()");
        Output?.WriteLine("host object access: " + hostObject);
        Assert.DoesNotContain("object:", hostObject ?? string.Empty, StringComparison.Ordinal);
        await EvalAsync(html, "new Promise(r => setTimeout(() => r(1), 200))"); // a page round trip after the posts
        lock (received) Assert.Empty(received);
        Assert.StartsWith("denied", auto.GetProperty("geolocation").GetString(), StringComparison.Ordinal);
        Assert.NotEqual("granted", auto.GetProperty("clipboardRead").GetString());
        Assert.NotEqual("granted", auto.GetProperty("notifications").GetString());
        Assert.NotEqual("granted", auto.GetProperty("camera").GetString());
        Assert.NotEqual("registered", auto.GetProperty("serviceWorker").GetString());
        Assert.Equal(UserContentHost.DocumentUri(Path.Combine(_docs, "probe.html"))!.AbsoluteUri, await SourceAsync(html));
    });

    [Fact]
    public Task Folder_scope_refuses_parent_files_dotfiles_junctions_file_urls_and_other_hosts() => _ui.RunAsync(async () =>
    {
        // Outside the document folder: the parent folder and a folder a junction inside it points to.
        File.WriteAllText(Path.Combine(_root, "outside.txt"), "OUTSIDE-SECRET");
        File.WriteAllText(Path.Combine(_root, "outside.js"), "window.__outsideScriptRan = true;");
        File.WriteAllText(Path.Combine(_root, "outside.css"), "body { color: red; }");
        File.WriteAllText(Path.Combine(_root, "outside.html"), "<p>OUTSIDE-SECRET</p>");
        File.Copy(Path.Combine(RepoRoot(), "fixtures", "html", "sample.png"), Path.Combine(_root, "outside.png"));
        Directory.CreateDirectory(Path.Combine(_root, "elsewhere"));
        File.WriteAllText(Path.Combine(_root, "elsewhere", "secret.txt"), "OUTSIDE-SECRET");
        File.WriteAllText(Path.Combine(_docs, ".secret.txt"), "OUTSIDE-SECRET");
        File.WriteAllText(Path.Combine(_docs, "same.js"), "window.__outsideScriptRan = true;");
        File.Copy(Path.Combine(RepoRoot(), "fixtures", "html", "sample.png"), Path.Combine(_docs, "same.png"));
        Copy("sibling.txt");
        bool junction = TryCreateJunction(Path.Combine(_docs, "link-out"), Path.Combine(_root, "elsewhere"));
        Output?.WriteLine("junction created: " + junction);

        await using Shell shell = await StartAsync();
        (_, _, HtmlPreviewView html) = await OpenRenderedAsync(shell, Copy("probe.html"));
        await UntilPageAsync(html, "document.documentElement.dataset.probe === 'done'", "the probe to finish");
        string host = UserContentHost.HostFor(_docs)!;
        string otherHost = UserContentHost.HostFor(_root)!;
        string fileUrl = new Uri(Path.Combine(_root, "outside.txt")).AbsoluteUri;

        // Positive first: the folder's own files load.
        Assert.Equal("loaded:SIBLING-OK", await EvalStringAsync(html, "folioProbe.fetchText('sibling.txt')"));
        Assert.Equal("loaded:SIBLING-OK", await EvalStringAsync(html, "folioProbe.xhr('sibling.txt')"));
        Assert.Equal("loaded:ran", await EvalStringAsync(html, "folioProbe.script('same.js')"));
        Assert.Equal("loaded", await EvalStringAsync(html, "folioProbe.img('same.png')"));

        string[] fetches =
        [
            "../outside.txt", "%2e%2e/outside.txt", "%2E%2E/outside.txt", "..%2foutside.txt", "..%5coutside.txt",
            "sub/..%2f..%2foutside.txt", ".secret.txt", "%2esecret.txt", "link-out/secret.txt",
            fileUrl, "file:///C:/Windows/win.ini",
            $"https://{otherHost}/outside.txt", "https://app.folio.invalid/editor.html",
            $"https://doc-0123456789abcdef.folio.invalid/outside.txt", $"http://{host}/sibling.txt",
            "https://example.com/folio-remote-off.txt", "http://127.0.0.1:9/x",
        ];
        foreach (string url in fetches)
        {
            string js = JsonSerializer.Serialize(url);
            string? fetched = await EvalStringAsync(html, $"folioProbe.fetchText({js})");
            string? xhr = await EvalStringAsync(html, $"folioProbe.xhr({js})");
            Output?.WriteLine($"{url}: fetch {fetched}, xhr {xhr}");
            Assert.False(fetched!.StartsWith("loaded", StringComparison.Ordinal), $"fetch {url}: {fetched}");
            Assert.False(xhr!.StartsWith("loaded", StringComparison.Ordinal), $"xhr {url}: {xhr}");
        }

        foreach (string url in new[] { "../outside.png", "%2e%2e/outside.png", fileUrl.Replace(".txt", ".png", StringComparison.Ordinal), $"https://{otherHost}/outside.png" })
        {
            Assert.Equal("blocked", await EvalStringAsync(html, $"folioProbe.img({JsonSerializer.Serialize(url)})"));
        }

        foreach (string url in new[] { "%2e%2e/outside.js", $"https://{otherHost}/outside.js" })
        {
            Assert.Equal("blocked", await EvalStringAsync(html, $"folioProbe.script({JsonSerializer.Serialize(url)})"));
        }

        Assert.Equal("blocked", await EvalStringAsync(html, $"folioProbe.css({JsonSerializer.Serialize($"https://{otherHost}/outside.css")})"));
        foreach (string url in new[] { "%2e%2e/outside.html", $"https://{otherHost}/outside.html", new Uri(Path.Combine(_root, "outside.html")).AbsoluteUri })
        {
            string? framed = await EvalStringAsync(html, $"folioProbe.frame({JsonSerializer.Serialize(url)})");
            Output?.WriteLine($"frame {url}: {framed}");
            Assert.DoesNotContain("OUTSIDE-SECRET", framed ?? string.Empty, StringComparison.Ordinal);
        }

        await WaitActivityAsync(a => a.Kind == HtmlViewActivityKind.FileRefused && a.Uri!.Contains("..%2f", StringComparison.OrdinalIgnoreCase), "an encoded traversal to be refused");
        await WaitActivityAsync(a => a.Kind == HtmlViewActivityKind.RequestBlocked && a.Uri!.Contains(otherHost, StringComparison.Ordinal), "another folder's host to be blocked");
        await WaitActivityAsync(a => a.Kind == HtmlViewActivityKind.RemoteBlocked, "the remote request to be blocked");
        Assert.Equal(UserContentHost.DocumentUri(Path.Combine(_docs, "probe.html"))!.AbsoluteUri, await SourceAsync(html));
    });

    [Fact]
    public Task Remote_content_is_blocked_until_allowed_for_the_document_and_private_addresses_stay_blocked() => _ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        (DocumentTabViewModel tab, _, HtmlPreviewView html) = await OpenRenderedAsync(shell, Copy("probe.html"));
        await UntilPageAsync(html, "document.documentElement.dataset.probe === 'done'", "the probe to finish");

        Assert.Equal("blocked", await EvalStringAsync(html, "folioProbe.img('https://folio-test.example/remote-off.png')"));
        await WaitActivityAsync(a => a.Kind == HtmlViewActivityKind.RemoteBlocked && a.Uri == "https://folio-test.example/remote-off.png", "the remote image to be blocked");
        await _ui.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
        Assert.True(html.Session.IsRemoteBarVisible);

        long before = html.Session.State.Revision;
        html.Session.LoadRemoteCommand.Execute(null);
        Assert.True(tab.RemoteContentAllowed);
        Assert.True(html.Session.State.Revision > before);
        await WaitLoadedAsync(html);
        await UntilPageAsync(html, "document.documentElement.dataset.probe === 'done'", "the probe to finish again");
        Assert.False(html.Session.IsRemoteBarVisible);

        // .example never resolves: the request reaches the network layer and fails there, with no traffic to a real site.
        await EvalStringAsync(html, "folioProbe.img('https://folio-test.example/remote-on.png')");
        await WaitActivityAsync(a => a.Kind == HtmlViewActivityKind.RemoteAllowed && a.Uri == "https://folio-test.example/remote-on.png", "the remote image to be passed to the network");
        foreach (string url in new[] { "http://127.0.0.1:9/x.png", "http://192.168.0.1/x.png", "http://localhost:9/x.png", "https://app.folio.invalid/editor.html" })
        {
            Assert.Equal("blocked", await EvalStringAsync(html, $"folioProbe.img({JsonSerializer.Serialize(url)})"));
            Assert.DoesNotContain(_activity.Items, a => a.Kind == HtmlViewActivityKind.RemoteAllowed && a.Uri == url);
        }
    });

    // ---- Content zoom (folio-4x5.16, ADR 0734) -------------------------------------------------------------------

    [Fact]
    public Task The_view_shows_the_tab_zoom_and_keeps_it_across_a_reload() => _ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        (DocumentTabViewModel tab, _, HtmlPreviewView html) = await OpenRenderedAsync(shell, CopyHtmlFixture("static.html"));
        Assert.Equal(1.0, await html.ReadZoomFactorAsync());
        double width = double.Parse((await EvalStringAsync(html, "window.innerWidth"))!, System.Globalization.CultureInfo.InvariantCulture);

        tab.SetContentZoom(2);
        await UntilZoomAsync(html, 2);
        // The page is laid out at twice the size: its CSS viewport is half as wide.
        await UntilPageAsync(html, $"Math.abs(window.innerWidth * 2 - {width.ToString(System.Globalization.CultureInfo.InvariantCulture)}) <= 2", "the page to lay out at 200%");

        long before = html.Session.State.Revision;
        html.Session.Reload();
        Assert.True(html.Session.State.Revision > before);
        await WaitLoadedAsync(html);
        Assert.Equal(2, await html.ReadZoomFactorAsync()); // the host's zoom is the view's default across navigations

        tab.ResetZoom();
        await UntilZoomAsync(html, 1);
        Assert.DoesNotContain(_activity.Items, a => a.Kind == HtmlViewActivityKind.Zoomed); // only the user's own zoom reports
    });

    [Fact]
    public Task A_tab_zoomed_before_its_view_exists_opens_at_that_zoom() => _ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        string path = CopyHtmlFixture("static.html");
        await shell.Model.OpenDocumentAsync(path, TestContext.Current.CancellationToken);
        DocumentTabViewModel tab = shell.Model.ActiveTab!;
        tab.SetContentZoom(1.5); // raw first: no HTML view yet
        tab.ViewMode = ViewMode.Rendered;
        TabEditor editor = shell.Service.Find(tab) ?? throw new InvalidOperationException("The tab has no editor.");
        HtmlPreviewView html = editor.HtmlView ?? throw new InvalidOperationException("The HTML tab has no HTML view.");
        await WaitLoadedAsync(html);
        Assert.Equal(1.5, await html.ReadZoomFactorAsync());
    });

    private static async Task UntilZoomAsync(HtmlPreviewView html, double zoom)
    {
        long t0 = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(t0) < Timeout)
        {
            if (Math.Abs(await html.ReadZoomFactorAsync() - zoom) < 0.001) return;
            await Task.Delay(20);
        }

        throw new TimeoutException($"Timed out waiting for the view's zoom factor {zoom}");
    }

    // ---- Navigation, popups, downloads ------------------------------------------------------------------------

    [Fact]
    public Task Script_navigations_popups_and_form_posts_never_leave_the_document() => _ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        Copy("sibling.html");
        (_, _, HtmlPreviewView html) = await OpenRenderedAsync(shell, Copy("navigation.html"));
        string document = await SourceAsync(html);

        await EvalAsync(html, "folioNav.assign('https://example.com/folio-assigned')");
        await WaitActivityAsync(a => a.Kind == HtmlViewActivityKind.NavigationBlocked && a.Uri == "https://example.com/folio-assigned", "location assignment to be cancelled");
        await EvalAsync(html, "folioNav.assign('file:///C:/Windows/win.ini')");
        await EvalAsync(html, "folioNav.assign('https://app.folio.invalid/editor.html')");
        await WaitActivityAsync(a => a.Kind == HtmlViewActivityKind.NavigationBlocked && a.Uri == "https://app.folio.invalid/editor.html", "navigation to the app host to be cancelled");

        string? opened = await EvalStringAsync(html, "folioNav.open('https://example.net/folio-popup')");
        Output?.WriteLine("window.open returned " + opened);
        Assert.NotEqual("window", opened);
        await WaitActivityAsync(a => a.Kind == HtmlViewActivityKind.NewWindowBlocked && a.Uri == "https://example.net/folio-popup", "the popup to be cancelled");

        await EvalAsync(html, "folioNav.submit()");
        await EvalAsync(html, "folioNav.assign('https://example.com/folio-after-submit')");
        await WaitActivityAsync(a => a.Kind == HtmlViewActivityKind.NavigationBlocked && a.Uri == "https://example.com/folio-after-submit", "the sync navigation after the form post");
        Assert.DoesNotContain(_activity.Items, a => a.Uri?.Contains("folio-collect", StringComparison.Ordinal) == true && a.Kind is HtmlViewActivityKind.RemoteAllowed or HtmlViewActivityKind.Served);

        // None of these were user gestures: nothing reached the system browser or Folio.
        await _ui.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
        Assert.Empty(_launcher.Opened);
        Assert.Empty(_prompt.Asked);
        Assert.Empty(_opener.Opened);
        Assert.Equal(document, await SourceAsync(html));
        Assert.Equal("true", await EvalStringAsync(html, "document.documentElement.getAttribute('data-ready')"));
    });

    [Fact]
    public Task Clicked_links_reach_the_system_browser_or_folio_once_a_second_and_fragments_stay() => _ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        Copy("sibling.html");
        (_, _, HtmlPreviewView html) = await OpenRenderedAsync(shell, Copy("navigation.html"));
        string document = await SourceAsync(html);

        await ClickAsync(html, "external");
        await WaitActivityAsync(a => a.Kind == HtmlViewActivityKind.LinkFollowed && a.Uri == "https://example.com/folio-external-link", "the external link to be followed");
        Assert.Equal([new Uri("https://example.com/folio-external-link")], _launcher.Opened);
        Assert.Equal("https://example.com/folio-external-link", Assert.Single(_prompt.Asked).Address); // only after the prompt (ADR 0857)

        // A second link within a second is dropped (a page cannot open links in a loop).
        await ClickAsync(html, "mail");
        await WaitActivityAsync(a => a.Kind == HtmlViewActivityKind.LinkFollowed && a.Uri!.StartsWith("mailto:", StringComparison.Ordinal), "the mail link to be handled");
        Assert.Single(_launcher.Opened);

        await Task.Delay(ExternalLinkGate.MinimumInterval + TimeSpan.FromMilliseconds(100)); // the gate's interval, by design
        await ClickAsync(html, "blank");
        await WaitActivityAsync(a => a.Kind == HtmlViewActivityKind.NewWindowBlocked && a.Uri == "https://example.org/folio-blank-link", "the target=_blank link to open no window");
        await WaitActivityAsync(a => a.Kind == HtmlViewActivityKind.LinkFollowed && a.Uri == "https://example.org/folio-blank-link", "the target=_blank link to be followed");
        Assert.Equal(new Uri("https://example.org/folio-blank-link"), _launcher.Opened.Last());

        await Task.Delay(ExternalLinkGate.MinimumInterval + TimeSpan.FromMilliseconds(100));
        await ClickAsync(html, "sibling");
        await WaitActivityAsync(a => a.Kind == HtmlViewActivityKind.LinkFollowed && a.Uri!.EndsWith("/sibling.html", StringComparison.Ordinal), "the sibling link to be followed");
        Assert.Equal(Path.Combine(_docs, "sibling.html"), _opener.Opened.Single(), ignoreCase: true);

        await ClickAsync(html, "scheme");
        await ClickAsync(html, "file");
        await ClickAsync(html, "fragment");
        await UntilPageAsync(html, "location.hash === '#bottom'", "the fragment link to scroll");
        Assert.DoesNotContain(_launcher.Opened, u => u.Scheme is "ms-settings" or "file");
        Assert.StartsWith(document, await SourceAsync(html), StringComparison.Ordinal);
    });

    [Fact]
    public Task Downloads_are_blocked() => _ui.RunAsync(async () =>
    {
        string downloads = Path.Combine(_root, "downloads");
        Directory.CreateDirectory(downloads);
        await using Shell shell = await StartAsync();
        Copy("sibling.txt");
        (_, _, HtmlPreviewView html) = await OpenRenderedAsync(shell, Copy("navigation.html"));
        // Test only: anything that slipped through would land here, not in the user's Downloads folder.
        await html.InvokeAsync(core => core.Profile.DefaultDownloadFolderPath = downloads);

        await EvalAsync(html, "folioNav.anchorDownload()");
        await EvalAsync(html, "folioNav.blobDownload()");
        await ClickAsync(html, "download"); // a user gesture too
        // The sync point: a navigation after the downloads, handled in order by the same browser.
        await EvalAsync(html, "folioNav.assign('https://example.com/folio-after-downloads')");
        await WaitActivityAsync(a => a.Kind == HtmlViewActivityKind.NavigationBlocked && a.Uri == "https://example.com/folio-after-downloads", "the sync navigation");
        Output?.WriteLine("download events: " + _activity.Items.Count(a => a.Kind == HtmlViewActivityKind.DownloadBlocked));
        Assert.Empty(Directory.EnumerateFileSystemEntries(downloads));
        Assert.Equal("true", await EvalStringAsync(html, "document.documentElement.getAttribute('data-ready')"));
    });

    [Fact]
    public Task Meta_refresh_to_a_remote_site_is_refused() => _ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        (_, _, HtmlPreviewView html) = await OpenRenderedAsync(shell, Copy("meta-refresh.html"));
        await WaitActivityAsync(a => a.Kind == HtmlViewActivityKind.NavigationBlocked && a.Uri == "https://example.com/folio-meta-refresh", "the meta refresh to be cancelled");
        Assert.Equal(UserContentHost.DocumentUri(Path.Combine(_docs, "meta-refresh.html"))!.AbsoluteUri, await SourceAsync(html));
        Assert.Empty(_launcher.Opened);
    });

    // ---- Hostile scripts and the rest of Folio -----------------------------------------------------------------

    [Fact]
    public Task Dialog_loop_neither_shows_dialogs_nor_blocks() => _ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        (_, _, HtmlPreviewView html) = await OpenRenderedAsync(shell, Copy("dialog-loop.html"));
        await UntilPageAsync(html, "document.documentElement.dataset.dialogs === 'done'", "the dialog loop to finish");
        Assert.Equal("0", await EvalStringAsync(html, "document.documentElement.dataset.answers")); // nothing was accepted
        Output?.WriteLine("dialogs reported: " + _activity.Items.Count(a => a.Kind == HtmlViewActivityKind.ScriptDialogSuppressed));
        Assert.Single(Application.Current?.Windows.OfType<Window>().Where(w => w.IsVisible) ?? [shell.Window]);
    });

    [Fact]
    public Task Busy_loop_page_leaves_the_ui_thread_and_app_pages_responsive_and_closes() => _ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        (DocumentTabViewModel tab, TabEditor editor, HtmlPreviewView html) = await OpenRenderedAsync(shell, Copy("busy-loop.html"));

        // Wait until the page is really stuck: an evaluation that no longer answers.
        Task<JsonElement>? stuck = null;
        long t0 = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(t0) < Timeout)
        {
            Task<JsonElement> probe = EvalAsync(html, "document.documentElement.dataset.busy || 'no'");
            if (await Task.WhenAny(probe, Task.Delay(1500)) != probe)
            {
                stuck = probe;
                break;
            }

            await Task.Delay(100);
        }

        Assert.NotNull(stuck);
        _ = stuck!.ContinueWith(t => t.Exception, TaskScheduler.Default); // it fails when the view closes

        // The UI thread answers at once...
        var ui = Stopwatch.StartNew();
        for (int i = 0; i < 10; i++) await _ui.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Input);
        Output?.WriteLine($"10 UI round trips: {ui.ElapsedMilliseconds} ms");
        Assert.True(ui.Elapsed < TimeSpan.FromSeconds(2), $"UI round trips took {ui.ElapsedMilliseconds} ms");

        // ...and so does the app's editor page of the same tab (other environment, other thread, other browser process).
        Task<JsonElement> appPage = Cdp.EvaluateAsync(editor.View, "1 + 1");
        Assert.Same(appPage, await Task.WhenAny(appPage, Task.Delay(TimeSpan.FromSeconds(10))));
        Assert.Equal(2, (await appPage).GetInt32());

        // Switching away and closing the tab do not hang on the stuck page.
        tab.ViewMode = ViewMode.Raw;
        var close = Stopwatch.StartNew();
        Task release = shell.Service.ReleaseAsync(editor, drain: false);
        Assert.Same(release, await Task.WhenAny(release, Task.Delay(TimeSpan.FromSeconds(20))));
        Output?.WriteLine($"released in {close.ElapsedMilliseconds} ms");
    });

    // ---- Positive cases ---------------------------------------------------------------------------------------

    [Fact]
    public Task Same_folder_css_and_images_load() => _ui.RunAsync(async () =>
    {
        CopyHtmlFixture("relative-assets.css");
        CopyHtmlFixture("sample.png");
        await using Shell shell = await StartAsync();
        string path = CopyHtmlFixture("relative-assets.html");
        (_, _, HtmlPreviewView html) = await OpenRenderedAsync(shell, path);
        await UntilPageAsync(html, "document.images[0].complete", "the image to load");
        Assert.True((await EvalAsync(html, "document.images[0].naturalWidth")).GetInt32() > 0, "the sibling PNG did not decode");
        string? background = await EvalStringAsync(html, "getComputedStyle(document.querySelector('.styled')).backgroundColor");
        Output?.WriteLine("styled background: " + background);
        Assert.NotEqual("rgba(0, 0, 0, 0)", background);
        await WaitActivityAsync(a => a.Kind == HtmlViewActivityKind.Served && a.Uri!.EndsWith("/relative-assets.css", StringComparison.Ordinal), "the stylesheet to be served");
    });

    [Fact]
    public Task Scripts_run_by_default_and_disable_scripts_stops_them_and_layout_follows_the_mode() => _ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        (DocumentTabViewModel tab, TabEditor editor, HtmlPreviewView html) = await OpenRenderedAsync(shell, CopyHtmlFixture("scripted.html"));
        Assert.Equal("true", await EvalStringAsync(html, "document.documentElement.getAttribute('data-script-ran')"));
        Assert.Equal("HtmlPreview", AutomationProperties.GetAutomationId(html));
        Assert.False(shell.Panel.EditorColumnShown);
        Assert.True(shell.Panel.HtmlColumnShown);

        html.Session.ScriptsDisabled = true;
        Assert.False(tab.HtmlScriptsOverride);
        await WaitLoadedAsync(html);
        Assert.Equal("null", await EvalStringAsync(html, "String(document.documentElement.getAttribute('data-script-ran'))"));

        html.Session.ToggleScriptsCommand.Execute(null);
        Assert.Null(tab.HtmlScriptsOverride);
        await WaitLoadedAsync(html);
        Assert.Equal("true", await EvalStringAsync(html, "document.documentElement.getAttribute('data-script-ran')"));

        tab.ViewMode = ViewMode.Split;
        Assert.True(shell.Panel.EditorColumnShown && shell.Panel.HtmlColumnShown);
        tab.ViewMode = ViewMode.Raw;
        Assert.True(shell.Panel.EditorColumnShown);
        Assert.False(shell.Panel.HtmlColumnShown);
        Assert.Same(html, editor.HtmlView); // kept, hidden
    });

    [Fact]
    public Task External_change_reloads_the_view_and_keeps_the_scroll_position() => _ui.RunAsync(async () =>
    {
        _monitor = new FileChangeMonitor();
        _app.App.AttachChangeMonitor(_monitor);
        string path = Path.Combine(_docs, "live.html");
        string Body(string heading) => $"<!DOCTYPE html><html><body><h1 id=\"h\">{heading}</h1><div style=\"height:5000px\"></div></body></html>";
        File.WriteAllText(path, Body("first"), new UTF8Encoding(false));
        await using Shell shell = await StartAsync();
        (_, _, HtmlPreviewView html) = await OpenRenderedAsync(shell, path);
        Assert.Equal("first", await EvalStringAsync(html, "document.getElementById('h').textContent"));
        await EvalAsync(html, "window.scrollTo(0, 1500)");
        await UntilPageAsync(html, "window.scrollY >= 1000", "the page to scroll");

        File.WriteAllText(path, Body("second, written by an agent"), new UTF8Encoding(false));
        await UntilPageAsync(html, "document.getElementById('h') && document.getElementById('h').textContent.startsWith('second')", "the external change to reload the view",
            ScrollState, LoadHistory);
        await WaitLoadedAsync(html);
        // The failure message names the place each load carried (Loading "keeps scroll x,y") against where the page is now.
        await UntilPageAsync(html, "window.scrollY >= 1000", "the scroll position to come back", ScrollState, LoadHistory);
    });

    [Fact]
    public Task The_scroll_position_comes_back_when_the_reloaded_page_grows_tall_enough_only_after_it_loaded() => _ui.RunAsync(async () =>
    {
        // folio-e6o: at NavigationCompleted the new page can still be short (images, fonts, its own scripts add height later). The
        // restore is clamped then, and must be tried again as the page grows, not left at the clamped place.
        _monitor = new FileChangeMonitor();
        _app.App.AttachChangeMonitor(_monitor);
        string path = Path.Combine(_docs, "grows.html");
        string Body(string heading, string pad) =>
            $"<!DOCTYPE html><html><body><h1 id=\"h\">{heading}</h1><div id=\"pad\" style=\"height:{pad}\"></div>"
            + "<script>setTimeout(() => { document.getElementById('pad').style.height = '5000px'; }, 600);</script></body></html>";
        File.WriteAllText(path, Body("first", "5000px"), new UTF8Encoding(false));
        await using Shell shell = await StartAsync();
        (_, _, HtmlPreviewView html) = await OpenRenderedAsync(shell, path);
        await EvalAsync(html, "window.scrollTo(0, 1500)");
        await UntilPageAsync(html, "window.scrollY >= 1000", "the page to scroll", ScrollState);

        File.WriteAllText(path, Body("second", "0px"), new UTF8Encoding(false));
        await UntilPageAsync(html, "document.getElementById('h') && document.getElementById('h').textContent === 'second'", "the external change to reload the view",
            ScrollState, LoadHistory);
        await WaitLoadedAsync(html);
        await UntilPageAsync(html, "window.scrollY >= 1400 && window.scrollY <= 1600", "the scroll position to come back once the page grew", ScrollState, LoadHistory);
    });

    [Fact]
    public Task A_second_external_change_while_the_first_reload_is_still_short_keeps_the_place() => _ui.RunAsync(async () =>
    {
        // folio-e6o: an agent writes a file in two steps (a short or empty first write, then the whole text). The first reload's
        // page is too short to hold the place; the second reload must still carry the reader's place, not the clamped 0.
        _monitor = new FileChangeMonitor();
        _app.App.AttachChangeMonitor(_monitor);
        string path = Path.Combine(_docs, "two-step.html");
        string Body(string heading, int height) => $"<!DOCTYPE html><html><body><h1 id=\"h\">{heading}</h1><div style=\"height:{height}px\"></div></body></html>";
        File.WriteAllText(path, Body("first", 5000), new UTF8Encoding(false));
        await using Shell shell = await StartAsync();
        (_, _, HtmlPreviewView html) = await OpenRenderedAsync(shell, path);
        await EvalAsync(html, "window.scrollTo(0, 1500)");
        await UntilPageAsync(html, "window.scrollY >= 1000", "the page to scroll", ScrollState);

        File.WriteAllText(path, Body("short", 0), new UTF8Encoding(false));
        await UntilPageAsync(html, "document.getElementById('h') && document.getElementById('h').textContent === 'short'", "the first write to reload the view",
            ScrollState, LoadHistory);
        await WaitLoadedAsync(html);
        File.WriteAllText(path, Body("whole", 5000), new UTF8Encoding(false));
        await UntilPageAsync(html, "document.getElementById('h') && document.getElementById('h').textContent === 'whole'", "the second write to reload the view",
            ScrollState, LoadHistory);
        await WaitLoadedAsync(html);
        await UntilPageAsync(html, "window.scrollY >= 1400 && window.scrollY <= 1600", "the scroll position to come back after both writes", ScrollState, LoadHistory);
    });

    [Fact]
    public Task Picking_an_outline_entry_in_the_editor_page_scrolls_the_isolated_view_to_that_heading() => _ui.RunAsync(async () =>
    {
        // folio-y2u.7, ADR 0533: end to end. The outline lives in the app's editor page; a click there goes to the host as
        // view.revealPreview, and the host scrolls the bridge-less view with a script that carries only the heading's position.
        // Headings in a comment, a script and a template are not headings (neither for the outline nor for the DOM), and the page's
        // own smooth scrolling must not leave the view half way.
        string path = Path.Combine(_docs, "outline.html");
        const string Gap = "<div style=\"height:1600px\"></div>";
        File.WriteAllText(path,
            "<!DOCTYPE html><html><head><style>html { scroll-behavior: smooth }</style></head><body>\n"
            + "<!-- <h2>commented out</h2> -->\n<h1 id=\"h0\">Top</h1>" + Gap + "\n"
            + "<script>const fake = '<h2>in a script</h2>';</script>\n<template><h2>in a template</h2></template>\n"
            + "<h2 id=\"h1\">One</h2>" + Gap + "\n<h2 id=\"h2\">Two</h2>" + Gap + "\n<h3 id=\"h3\">Three</h3><div style=\"height:4000px\"></div>\n"
            + "</body></html>\n", new UTF8Encoding(false));
        await using Shell shell = await StartAsync();
        (DocumentTabViewModel tab, TabEditor editor, HtmlPreviewView html) = await OpenRenderedAsync(shell, path, ViewMode.Split);
        using (var ready = new CancellationTokenSource(Timeout)) await editor.WaitForRenderCompleteAsync(ready.Token);

        // View > Outline (the host command) opens the page's panel through view.toggleOutline.
        tab.ToggleOutline();
        await UntilEditorAsync(editor, "document.querySelectorAll('.folio-outline-item').length === 4 && document.querySelector('[data-folio-outline]')?.dataset.folioOutline === 'open'", "the outline to open with four headings");
        Assert.Equal("Top|One|Two|Three", (await Cdp.EvaluateAsync(editor.View, "[...document.querySelectorAll('.folio-outline-item')].map(b => b.textContent.trim()).join('|')")).GetString());

        async Task PickAsync(int index, string id)
        {
            await Cdp.EvaluateAsync(editor.View, $"document.querySelectorAll('.folio-outline-item')[{index}].click()");
            HtmlViewActivity done = await WaitActivityAsync(a => a.Kind == HtmlViewActivityKind.HeadingRevealed && a.Detail!.StartsWith($"heading {index}:", StringComparison.Ordinal), $"the reveal of heading {index}");
            Assert.Equal($"heading {index}: shown", done.Detail);
            await UntilPageAsync(html, $"window.scrollY > 0 && Math.abs(document.getElementById('{id}').getBoundingClientRect().top) < 2", $"heading #{id} at the top of the view");
        }

        await PickAsync(3, "h3");
        await PickAsync(1, "h1");

        // With the page's scripts off the host's script still runs (ExecuteScriptAsync is not page script).
        html.Session.ScriptsDisabled = true;
        await WaitLoadedAsync(html);
        await PickAsync(2, "h2");
        Assert.True(html.Session.ScriptsDisabled);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_diff_with_the_buffer_is_visible_in_Rendered_mode_and_closing_it_gives_the_page_back(bool olderVersion) => _ui.RunAsync(async () =>
    {
        // The diff lives in the editor page, which Rendered mode hides (ADR 0868; before, the banner's Show diff stayed invisible here).
        await using Shell shell = await StartAsync();
        (DocumentTabViewModel tab, TabEditor editor, HtmlPreviewView html) = await OpenRenderedAsync(shell, CopyHtmlFixture("static.html"));
        Assert.Equal((false, true), editor.Panes);
        string before = tab.Document.Text.Replace("<title>", "<title>Older ", StringComparison.Ordinal);
        Assert.NotEqual(before, tab.Document.Text);
        for (int i = 0; !editor.Session.IsDocumentOpen && i < 400; i++) await Task.Delay(50, TestContext.Current.CancellationToken); // the page behind the HTML view

        Assert.True(olderVersion
            ? await tab.PageLink!.OpenComparisonAsync(before, "14:02", TestContext.Current.CancellationToken)
            : await tab.PageLink!.OpenDiffAsync(before, "On disk", TestContext.Current.CancellationToken));

        Assert.Equal((true, false), editor.Panes);
        shell.Panel.UpdateLayout();
        Assert.Equal(shell.Panel.ActualWidth, shell.Panel.ColumnDefinitions[0].ActualWidth, 1.0);
        await UntilEditorAsync(editor, "document.getElementById('folio-diff').dataset.folioDiffHunks === '1' && document.getElementById('folio-diff').offsetWidth > 0", "the diff to show its change");

        tab.PageLink.CloseDiff();
        for (int i = 0; tab.IsDiffViewOpen && i < 200; i++) await Task.Delay(50, TestContext.Current.CancellationToken);

        Assert.Equal((false, true), editor.Panes);
        shell.Panel.UpdateLayout();
        Assert.True(html.ActualWidth > 0);
    });

    private static async Task UntilEditorAsync(TabEditor editor, string condition, string what)
    {
        long t0 = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(t0) < Timeout)
        {
            if ((await Cdp.EvaluateAsync(editor.View, $"Boolean({condition})")).ValueKind == JsonValueKind.True) return;
            await Task.Delay(50);
        }

        throw new TimeoutException("Timed out waiting for " + what);
    }

    [Fact]
    public void Html_view_keys_take_shell_gestures_reload_and_zoom_reset_and_leave_typing_to_the_page()
    {
        var keys = new HtmlViewKeys(_app.App.Commands.Commands);
        Assert.Equal(Folio.ViewModels.Commands.CommandIds.ViewCycle, keys.CommandFor(System.Windows.Input.Key.V, System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift));

        static AcceleratorKey Down(int vk, bool ctrl = false, bool shift = false, bool repeat = false) =>
            new(Microsoft.Web.WebView2.Core.CoreWebView2KeyEventKind.KeyDown, vk, repeat, Alt: false, Ctrl: ctrl, Shift: shift, Win: false);
        static AcceleratorKey Up(int vk) =>
            new(Microsoft.Web.WebView2.Core.CoreWebView2KeyEventKind.KeyUp, vk, IsRepeat: false, Alt: false, Ctrl: false, Shift: false, Win: false);

        HtmlKeyDecision cycle = keys.Route(Down(0x56, ctrl: true, shift: true));
        Assert.Equal(HtmlKeyAction.Command, cycle.Action);
        Assert.Equal(Folio.ViewModels.Commands.CommandIds.ViewCycle, cycle.CommandId);
        Assert.Equal(HtmlKeyAction.Swallow, keys.Route(Down(0x56, ctrl: true, shift: true, repeat: true)).Action);
        Assert.Equal(HtmlKeyAction.Swallow, keys.Route(Up(0x56)).Action);
        Assert.Equal(HtmlKeyAction.Reload, keys.Route(Down(0x74)).Action);
        Assert.Equal(HtmlKeyAction.Swallow, keys.Route(Up(0x74)).Action);
        // Zoom keys run the tab's zoom commands (ADR 0734; Ctrl+0 reset only this view's zoom before): Ctrl+=, Ctrl+-, Ctrl+0
        // are the commands' own gestures, the numpad keys and Ctrl+Shift+= are routed to the same commands.
        Assert.Equal(new HtmlKeyDecision(HtmlKeyAction.Command, Folio.ViewModels.Commands.CommandIds.ViewZoomReset), keys.Route(Down(0x30, ctrl: true)));
        Assert.Equal(HtmlKeyAction.Swallow, keys.Route(Up(0x30)).Action);
        Assert.Equal(new HtmlKeyDecision(HtmlKeyAction.Command, Folio.ViewModels.Commands.CommandIds.ViewZoomIn), keys.Route(Down(0xBB, ctrl: true)));
        Assert.Equal(HtmlKeyAction.Swallow, keys.Route(Up(0xBB)).Action);
        Assert.Equal(new HtmlKeyDecision(HtmlKeyAction.Command, Folio.ViewModels.Commands.CommandIds.ViewZoomIn), keys.Route(Down(0xBB, ctrl: true, shift: true)));
        Assert.Equal(HtmlKeyAction.Swallow, keys.Route(Up(0xBB)).Action);
        Assert.Equal(new HtmlKeyDecision(HtmlKeyAction.Command, Folio.ViewModels.Commands.CommandIds.ViewZoomIn), keys.Route(Down(0x6B, ctrl: true)));
        Assert.Equal(HtmlKeyAction.Swallow, keys.Route(Up(0x6B)).Action);
        Assert.Equal(new HtmlKeyDecision(HtmlKeyAction.Command, Folio.ViewModels.Commands.CommandIds.ViewZoomOut), keys.Route(Down(0xBD, ctrl: true)));
        Assert.Equal(HtmlKeyAction.Swallow, keys.Route(Up(0xBD)).Action);
        Assert.Equal(new HtmlKeyDecision(HtmlKeyAction.Command, Folio.ViewModels.Commands.CommandIds.ViewZoomOut), keys.Route(Down(0x6D, ctrl: true)));
        Assert.Equal(HtmlKeyAction.Swallow, keys.Route(Up(0x6D)).Action);
        Assert.Equal(new HtmlKeyDecision(HtmlKeyAction.Command, Folio.ViewModels.Commands.CommandIds.ViewZoomReset), keys.Route(Down(0x60, ctrl: true)));
        Assert.Equal(HtmlKeyAction.Swallow, keys.Route(Up(0x60)).Action);
        Assert.False(keys.Route(Down(0x41)).Handled);           // A: typing in a page form
        Assert.Equal(HtmlKeyAction.Copy, keys.Route(Down(0x43, ctrl: true)).Action); // Ctrl+C: Folio's cleaned copy (ADR 0623)
        Assert.False(keys.Route(Up(0x41)).Handled);
    }

    // ---- Find (folio-6ov, ADR 0824) -----------------------------------------------------------------------------

    [Fact]
    public void Html_view_keys_take_the_find_keys_as_commands_that_say_they_came_from_the_rendered_view()
    {
        var keys = new HtmlViewKeys(_app.App.Commands.Commands);
        static AcceleratorKey Down(int vk, bool ctrl = false, bool shift = false) =>
            new(Microsoft.Web.WebView2.Core.CoreWebView2KeyEventKind.KeyDown, vk, IsRepeat: false, Alt: false, Ctrl: ctrl, Shift: shift, Win: false);

        // Without this the browser's own find bar would open on Ctrl+F; Folio's bar opens instead.
        Assert.Equal(new HtmlKeyDecision(HtmlKeyAction.Command, Folio.ViewModels.Commands.CommandIds.SearchFind), keys.Route(Down(0x46, ctrl: true)));
        Assert.Equal(new HtmlKeyDecision(HtmlKeyAction.Command, Folio.ViewModels.Commands.CommandIds.SearchFindNext), keys.Route(Down(0x72)));
        Assert.Equal(new HtmlKeyDecision(HtmlKeyAction.Command, Folio.ViewModels.Commands.CommandIds.SearchFindPrevious), keys.Route(Down(0x72, shift: true)));
        Assert.Equal(new HtmlKeyDecision(HtmlKeyAction.Command, Folio.ViewModels.Commands.CommandIds.SearchReplace), keys.Route(Down(0x48, ctrl: true)));

        foreach (string id in (string[])[Folio.ViewModels.Commands.CommandIds.SearchFind, Folio.ViewModels.Commands.CommandIds.SearchFindNext,
                     Folio.ViewModels.Commands.CommandIds.SearchFindPrevious, Folio.ViewModels.Commands.CommandIds.SearchReplace,
                     Folio.ViewModels.Commands.CommandIds.WindowFocusNextRegion])
        {
            Assert.True(WindowEditorHost.TakesOrigin(id), id);
        }

        Assert.False(WindowEditorHost.TakesOrigin(Folio.ViewModels.Commands.CommandIds.SearchFindInFiles));
        Assert.False(WindowEditorHost.TakesOrigin(Folio.ViewModels.Commands.CommandIds.FileSave));
    }

    [Fact]
    public Task Find_in_the_html_view_counts_moves_and_closes_with_webview2s_find_api_and_leaves_the_page_alone() => _ui.RunAsync(async () =>
    {
        await using Shell shell = await StartAsync();
        string path = Path.Combine(_docs, "find.html");
        File.WriteAllText(path, "<!doctype html><title>t</title><p>One <b>needle</b>, two needle.</p><p>Needles and a NEEDLE.</p>");
        (DocumentTabViewModel tab, _, HtmlPreviewView html) = await OpenRenderedAsync(shell, path);
        string before = await EvalStringAsync(html, "document.documentElement.outerHTML") ?? string.Empty;
        Folio.ViewModels.Search.HtmlFindViewModel find = html.Session.Find;

        async Task UntilAsync(Func<bool> condition, string what)
        {
            long t0 = Stopwatch.GetTimestamp();
            while (!condition())
            {
                if (Stopwatch.GetElapsedTime(t0) > Timeout) throw new TimeoutException($"Timed out waiting for {what}; the bar says '{find.StatusText}'.");
                await Task.Delay(25);
            }
        }

        tab.RunFind(Folio.ViewModels.Search.FindAction.Find, "needle");
        Assert.True(find.IsOpen);
        if (find.UnavailableMessage is { } unavailable)
        {
            Assert.Fail("The installed WebView2 Runtime has no Find API: " + unavailable);
        }

        await UntilAsync(() => find.MatchCount == 4 && find.ActiveMatch == 1, "1 of 4 (case-insensitive, words and parts of words)");
        Output?.WriteLine("after Find: " + find.StatusText);
        Assert.Equal("1 of 4", find.StatusText);

        find.Next();
        await UntilAsync(() => find.ActiveMatch == 2, "2 of 4");
        find.Previous();
        find.Previous();
        await UntilAsync(() => find.ActiveMatch == 4, "4 of 4 (wrapped backwards)");

        find.WholeWord = true;
        await UntilAsync(() => find.MatchCount == 3, "3 matches with Whole word (not \"Needles\")");
        find.MatchCase = true;
        await UntilAsync(() => find.MatchCount == 2, "2 matches with Whole word and Match case (not \"NEEDLE\")");
        Output?.WriteLine("Match case + Whole word: " + find.StatusText);

        // The page is unchanged: the API highlights without touching the document, and no script of Folio's ran in it.
        Assert.Equal(before, await EvalStringAsync(html, "document.documentElement.outerHTML"));

        // A new load (the Reload button; the same happens when an agent rewrites the file): the open bar searches the new page
        // with the same query and options.
        int starts = 0;
        find.CommandRequested += (_, c) =>
        {
            if (c.Operation == Folio.ViewModels.Search.HtmlFindOperation.Start) starts++;
        };
        long loaded = html.LoadedRevision;
        html.Session.ReloadCommand.Execute(null);
        await UntilAsync(() => html.LoadedRevision > loaded && starts > 0, "the reloaded page to be searched again");
        await UntilAsync(() => find.MatchCount == 2 && find.ActiveMatch == 1, "1 of 2 in the reloaded page");
        Assert.Equal("needle", find.Query);

        find.Close();
        Assert.False(find.IsOpen);
        Assert.Equal(0, find.MatchCount);
        Assert.Equal(before, await EvalStringAsync(html, "document.documentElement.outerHTML"));
    });

    private static bool TryCreateJunction(string link, string target)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("cmd.exe", ["/d", "/c", "mklink", "/J", link, target])
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            process.StandardOutput.ReadToEnd();
            process.WaitForExit(10_000);
            return process.ExitCode == 0 && Directory.Exists(link);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private sealed class RecordingOpener : IDocumentLinkOpener
    {
        private readonly List<string> _opened = [];

        public IReadOnlyList<string> Opened
        {
            get
            {
                lock (_opened) return [.. _opened];
            }
        }

        public Task<LinkOpenOutcome> OpenLinkedDocumentAsync(DocumentTabViewModel from, string path)
        {
            lock (_opened) _opened.Add(path);
            return Task.FromResult(LinkOpenOutcome.Document);
        }
    }
}
