using System.Diagnostics;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.Tests;

/// <summary>Process failures: the page comes back with Core's text (ADR 0014, 0090).</summary>
public sealed class RecoveryTests(WpfUiThread ui) : IDisposable
{
    private readonly TestEnvironment _env = new(); // own browser process per test

    public void Dispose() => _env.Dispose();

    [Fact]
    public Task Killed_renderer_is_reported_and_the_page_reloads_with_the_text_from_core() => ui.RunAsync(async () =>
    {
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "before the crash");
        await h.WaitForOpenAsync(1);
        CoreWebView2 core = await h.Editor.InvokeAsync(c => c); // compared by reference only, never used here

        // Core's text moved on (e.g. an auto-reload) and the page never got it before dying.
        h.DocumentText = "after the crash, from Core";
        h.DocumentVersion = 2;

        int[] renderers = await _env.Environment.InvokeAsync(e => e.GetProcessInfos().Where(p => p.Kind == CoreWebView2ProcessKind.Renderer).Select(p => p.ProcessId).ToArray());
        Assert.NotEmpty(renderers);
        foreach (int pid in renderers) Process.GetProcessById(pid).Kill();

        WebHostActivity failed = await h.WaitForActivityAsync(
            a => a.Kind == WebHostActivityKind.ProcessFailed && a.Detail!.StartsWith(nameof(CoreWebView2ProcessFailedKind.RenderProcessExited), StringComparison.Ordinal),
            "the render process failure report");
        await h.WaitForActivityAsync(a => a.Kind == WebHostActivityKind.Recovered, "the reload");
        DocumentOpenedInfo reopened = await h.WaitForOpenAsync(2);

        Assert.Equal(2, reopened.Version);
        Assert.Same(core, await h.Editor.InvokeAsync(c => c)); // same WebView, reloaded page
        Assert.Equal("after the crash, from Core", (await h.GetPageTextAsync()).Content);
        TestContext.Current.TestOutputHelper?.WriteLine($"reported: {failed.Detail}");
    });

    [Fact]
    public Task Killed_browser_process_recreates_the_webview_and_reopens_the_document() => ui.RunAsync(async () =>
    {
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "browser crash");
        await h.WaitForOpenAsync(1);
        CoreWebView2 before = await h.Editor.InvokeAsync(c => c); // compared by reference only
        object hostBefore = h.Editor.Child;
        Process.GetProcessById((int)await h.Editor.InvokeAsync(c => c.BrowserProcessId)).Kill(entireProcessTree: true);

        await h.WaitForActivityAsync(
            a => a.Kind == WebHostActivityKind.ProcessFailed && a.Detail!.StartsWith(nameof(CoreWebView2ProcessFailedKind.BrowserProcessExited), StringComparison.Ordinal),
            "the browser process failure report");
        await h.WaitForActivityAsync(a => a.Kind == WebHostActivityKind.Recovered, "the WebView to be recreated");
        await h.WaitForOpenAsync(2);

        Assert.NotSame(before, await h.Editor.InvokeAsync(c => c));
        Assert.Equal("browser crash", (await h.GetPageTextAsync()).Content);
        // The new controller lives in the same host window of the same EditorWebView element (ADR 0135).
        Assert.IsType<WebViewHostWindow>(h.Editor.Child);
        Assert.Same(hostBefore, h.Editor.Child);
        Assert.True(h.Editor.HasWebView);
    });
}
