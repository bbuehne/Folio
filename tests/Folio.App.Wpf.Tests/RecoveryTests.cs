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
        CoreWebView2 core = h.Editor.CoreWebView2!;

        // Core's text moved on (e.g. an auto-reload) and the page never got it before dying.
        h.DocumentText = "after the crash, from Core";
        h.DocumentVersion = 2;

        CoreWebView2Environment environment = await _env.Environment.GetAsync();
        int[] renderers = [.. environment.GetProcessInfos().Where(p => p.Kind == CoreWebView2ProcessKind.Renderer).Select(p => p.ProcessId)];
        Assert.NotEmpty(renderers);
        foreach (int pid in renderers) Process.GetProcessById(pid).Kill();

        WebHostActivity failed = await h.WaitForActivityAsync(
            a => a.Kind == WebHostActivityKind.ProcessFailed && a.Detail!.StartsWith(nameof(CoreWebView2ProcessFailedKind.RenderProcessExited), StringComparison.Ordinal),
            "the render process failure report");
        await h.WaitForActivityAsync(a => a.Kind == WebHostActivityKind.Recovered, "the reload");
        DocumentOpenedInfo reopened = await h.WaitForOpenAsync(2);

        Assert.Equal(2, reopened.Version);
        Assert.Same(core, h.Editor.CoreWebView2); // same WebView, reloaded page
        Assert.Equal("after the crash, from Core", (await h.GetPageTextAsync()).Content);
        TestContext.Current.TestOutputHelper?.WriteLine($"reported: {failed.Detail}");
    });

    [Fact]
    public Task Killed_browser_process_recreates_the_webview_and_reopens_the_document() => ui.RunAsync(async () =>
    {
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "browser crash");
        await h.WaitForOpenAsync(1);
        CoreWebView2 before = h.Editor.CoreWebView2!;
        Process.GetProcessById((int)before.BrowserProcessId).Kill(entireProcessTree: true);

        await h.WaitForActivityAsync(
            a => a.Kind == WebHostActivityKind.ProcessFailed && a.Detail!.StartsWith(nameof(CoreWebView2ProcessFailedKind.BrowserProcessExited), StringComparison.Ordinal),
            "the browser process failure report");
        await h.WaitForActivityAsync(a => a.Kind == WebHostActivityKind.Recovered, "the WebView to be recreated");
        await h.WaitForOpenAsync(2);

        Assert.NotSame(before, h.Editor.CoreWebView2);
        Assert.Equal("browser crash", (await h.GetPageTextAsync()).Content);
        // The new control replaced the old one inside the same EditorWebView element.
        var child = Assert.IsType<Microsoft.Web.WebView2.Wpf.WebView2>(h.Editor.Child);
        Assert.Same(h.Editor.CoreWebView2, child.CoreWebView2);
    });
}
