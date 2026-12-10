using System.Text.Json;
using System.Windows;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Folio.Core.Bridge;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Folio.App.Wpf.Tests;

/// <summary>Real WebView2: requests, navigations, popups and foreign-origin messages are refused (ARCHITECTURE 5.3, 6.4).</summary>
public sealed class LockdownTests(WpfUiThread ui) : IDisposable
{
    private const string ExampleImage = "https://example.com/folio-request-block-test.png";
    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    private static string LoadImage(string url) =>
        $$"""new Promise(r => { const i = new Image(); i.onload = () => r('loaded'); i.onerror = () => r('error'); i.src = {{JsonSerializer.Serialize(url)}}; })""";

    [Fact]
    public Task Request_to_a_remote_host_is_answered_403_by_the_host_filter() => ui.RunAsync(async () =>
    {
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "x");
        await h.WaitForOpenAsync(1);

        // img-src allows https: in the page CSP (ARCHITECTURE 5.3 item 5), so only the host filter stops this.
        Assert.Equal("error", (await h.EvaluateAsync(LoadImage(ExampleImage))).GetString());
        await h.WaitForActivityAsync(a => a.Kind == WebHostActivityKind.RequestBlocked && a.Uri == ExampleImage, "the example.com image to be blocked");
    });

    [Fact]
    public Task Request_to_a_file_url_fails() => ui.RunAsync(async () =>
    {
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "x");
        await h.WaitForOpenAsync(1);

        string file = new Uri(Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts")).AbsoluteUri;
        Assert.Equal("error", (await h.EvaluateAsync(LoadImage(file))).GetString());
        string fetched = (await h.EvaluateAsync($"fetch({JsonSerializer.Serialize(file)}).then(() => 'loaded', () => 'error')")).GetString()!;
        Assert.Equal("error", fetched);
        TestContext.Current.TestOutputHelper?.WriteLine(
            "file: request seen by the host filter: " + h.Activities.Items.Any(a => a.Kind == WebHostActivityKind.RequestBlocked && a.Uri == file));
    });

    [Fact]
    public Task Navigation_away_from_the_app_origin_is_cancelled_and_popups_are_denied() => ui.RunAsync(async () =>
    {
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "still here");
        await h.WaitForOpenAsync(1);
        string source = await h.Editor.InvokeAsync(c => c.Source);

        // Page-initiated file: navigation: Chromium refuses it from an https page before NavigationStarting
        // ("Not allowed to load local resource"). The example.com navigation after it is the sync point:
        // once that one is cancelled, the file: attempt has been dealt with too.
        await h.EvaluateAsync("location.href = 'file:///C:/Windows/win.ini'; 0");
        await h.EvaluateAsync("location.href = 'https://example.com/'; 0");
        await h.WaitForActivityAsync(a => a.Kind == WebHostActivityKind.NavigationBlocked && a.Uri == "https://example.com/", "navigation to example.com to be cancelled");

        // Host-initiated file: navigation does raise NavigationStarting, and the guard cancels it.
        await h.Editor.InvokeAsync(c => { c.Navigate("file:///C:/Windows/win.ini"); return true; });
        await h.WaitForActivityAsync(a => a.Kind == WebHostActivityKind.NavigationBlocked && a.Uri!.StartsWith("file:", StringComparison.Ordinal), "navigation to a file: URL to be cancelled");

        Assert.Equal("null", (await h.EvaluateAsync("String(window.open('https://example.com/popup'))")).GetString());
        await h.WaitForActivityAsync(a => a.Kind == WebHostActivityKind.NewWindowBlocked, "the popup to be denied");

        // The page is still the same app page and still answers on the bridge.
        Assert.Equal(source, await h.Editor.InvokeAsync(c => c.Source));
        Assert.Equal("still here", (await h.GetPageTextAsync()).Content);
        Assert.Single(h.Opened.Items);
        Assert.DoesNotContain(h.Activities.Items, a => a.Kind == WebHostActivityKind.PageLoadFailed);
    });

    /// <summary>
    /// A page on another origin, with the production request filter and message pump attached but no
    /// navigation lock (that is what would have to fail first). Its postMessage never reaches the
    /// endpoint, and its requests to remote hosts get 403 without a CSP in the way.
    /// </summary>
    [Fact]
    public Task Message_from_a_non_app_origin_never_reaches_the_bridge_endpoint() => _env.Environment.WebThread.InvokeAsync(async () =>
    {
        // On the WebView2 thread, where the environment and the production filter and pump live (ADR 0135).
        string site = Path.Combine(_env.Root, "evil-site");
        Directory.CreateDirectory(site);
        File.WriteAllText(Path.Combine(site, "evil.html"), "<!doctype html><title>evil</title><p>not an app page</p>");

        CoreWebView2Environment environment = await _env.Environment.GetAsync();
        var control = new WebView2();
        var window = TestWindows.MakeNonActivating(new Window { Width = 400, Height = 300, WindowStyle = WindowStyle.None, Content = control });
        window.Show();
        var activities = new EventLog<WebHostActivity>();
        var sinkCalls = new EventLog<string>();
        var diagnostics = new EventLog<BridgeDiagnostic>();
        var transport = new CountingTransport();
        await using var endpoint = new BridgeEndpoint(transport, new BridgeEndpointOptions { HostBuildId = "dev", Diagnostics = diagnostics.Add });
        endpoint.SetHelloHandler((_, _) => ValueTask.FromResult(EditorHarness.HelloResult));
        try
        {
            await control.EnsureCoreWebView2Async(environment);
            CoreWebView2 core = control.CoreWebView2;
            AppPageLockdown.ApplySettings(core.Settings);
            core.SetVirtualHostNameToFolderMapping("evil.folio.invalid", site, CoreWebView2HostResourceAccessKind.Deny);
            using var requests = new RequestBlocker(core, environment, activities.Add);
            using var pump = new WebMessagePump(core, (source, json) => { sinkCalls.Add(source); return endpoint.ReceiveAsync(source, json); }, activities.Add);

            var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            core.NavigationCompleted += (_, e) => loaded.TrySetResult(e.IsSuccess);
            core.Navigate("https://evil.folio.invalid/evil.html");
            Assert.True(await loaded.Task.WaitAsync(EditorHarness.Timeout));

            const string hello = """{v:1,id:'w-1',kind:'request',type:'bridge.hello',payload:{protocolVersion:1,buildId:'dev',page:'editor'}}""";
            await Cdp.EvaluateAsync(core, $"chrome.webview.postMessage({hello}); 0");
            WebHostActivity dropped = await activities.WaitForAsync(a => a.Kind == WebHostActivityKind.WebMessageDropped, EditorHarness.Timeout, "the message to be dropped");
            Assert.Equal("https://evil.folio.invalid/evil.html", dropped.Uri);
            Assert.Equal(nameof(WebMessageVerdict.WrongOrigin), dropped.Detail);
            Assert.Equal(1, pump.DroppedCount);
            Assert.Empty(sinkCalls.Items);
            Assert.Empty(diagnostics.Items); // the endpoint never saw it, not even to reject it
            Assert.False(endpoint.IsReady);
            Assert.Equal(0, transport.Count); // no reply of any kind

            string fetched = (await Cdp.EvaluateAsync(core, "fetch('https://example.com/folio-fetch-test', {mode: 'no-cors'}).then(() => 'answered', () => 'error')")).GetString()!;
            await activities.WaitForAsync(a => a.Kind == WebHostActivityKind.RequestBlocked && a.Uri == "https://example.com/folio-fetch-test", EditorHarness.Timeout, "the fetch to be blocked");
            TestContext.Current.TestOutputHelper?.WriteLine($"no-cors fetch to example.com from a page without CSP: {fetched} (host filter answered 403)");
        }
        finally
        {
            control.Dispose();
            window.Close();
        }
    });

    private sealed class CountingTransport : IBridgeTransport
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public ValueTask SendAsync(string json, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _count);
            return ValueTask.CompletedTask;
        }
    }
}
