using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Folio.Core.Bridge.Protocol;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Host-to-page messages and <c>TrySuspendAsync</c> (ADR 0018 open question, ADR 0091).
/// </summary>
public sealed class SuspensionTests(WpfUiThread ui) : IDisposable
{
    /// <summary>How long the raw-behaviour test watches for a reply from a suspended page.</summary>
    private static readonly TimeSpan SuspendedWatch = TimeSpan.FromSeconds(3);

    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    private static async Task SuspendOrSkipAsync(EditorHarness h)
    {
        h.Editor.Visibility = Visibility.Collapsed;
        await ui_Yield();
        if (!await h.Editor.TrySuspendAsync()) Assert.Skip("WebView2 declined TrySuspendAsync (best effort); nothing to observe.");
        Assert.True(await h.Editor.IsSuspendedAsync());
    }

    // Lets the WebView2 control see the visibility change (it updates the controller on IsVisibleChanged).
    private static Task ui_Yield() => System.Windows.Threading.Dispatcher.CurrentDispatcher
        .InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background).Task;

    /// <summary>
    /// Documents what WebView2 itself does with a message posted to a suspended page: it is never lost. Usually it is held
    /// until the page resumes (seen locally), but on CI (run 48613034583) WebView2 handled one while still suspended, so
    /// which of the two happens is not something to rely on. Folio does not: the transport resumes first (ADR 0091), tested
    /// by the next test.
    /// </summary>
    [Fact]
    public Task Raw_post_to_a_suspended_page_is_never_lost() => ui.RunAsync(async () =>
    {
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "held");
        await h.WaitForOpenAsync(1);
        await SuspendOrSkipAsync(h);

        var replies = new EventLog<string>();
        // On the WebView2 thread, where the CoreWebView2 lives (ADR 0135).
        await h.Editor.InvokeAsync(core => { core.WebMessageReceived += (_, e) => replies.Add(e.WebMessageAsJson); return true; });
        // Bypasses WebViewBridgeTransport (which would resume the page) and posts directly.
        string request = JsonSerializer.Serialize(new { v = 1, id = "h-raw-1", kind = "request", type = "doc.getText", payload = new { docId = h.DocId } });
        await h.Editor.InvokeAsync(core => { core.PostWebMessageAsJson(request); return true; });

        var watch = Stopwatch.StartNew();
        Task<string> reply = replies.WaitForAsync(j => j.Contains("\"correlationId\":\"h-raw-1\"", StringComparison.Ordinal), EditorHarness.Timeout, "the reply to h-raw-1");
        Task first = await Task.WhenAny(reply, Task.Delay(SuspendedWatch));
        bool repliedWhileSuspended = ReferenceEquals(first, reply);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"raw post while suspended: replied={repliedWhileSuspended} within {SuspendedWatch.TotalSeconds:0} s; still suspended={await h.Editor.IsSuspendedAsync()}");
        h.Editor.Resume();
        string answered = await reply;
        TestContext.Current.TestOutputHelper?.WriteLine($"reply arrived {watch.ElapsedMilliseconds} ms after the post, after Resume()");
        Assert.Contains("\"content\":\"held\"", answered, StringComparison.Ordinal);
    });

    /// <summary>The safe behaviour Folio implements: the transport wakes the page, the request is answered, the page sleeps again.</summary>
    [Fact]
    public Task Bridge_request_to_a_suspended_page_resumes_it_is_answered_and_the_page_is_suspended_again() => ui.RunAsync(async () =>
    {
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "awake on demand",
            o => o with { ResuspendDelay = TimeSpan.FromMilliseconds(300) });
        await h.WaitForOpenAsync(1);
        await SuspendOrSkipAsync(h);

        var watch = Stopwatch.StartNew();
        DocGetTextResult result = await h.GetPageTextAsync().WaitAsync(TimeSpan.FromSeconds(5));
        long answeredMs = watch.ElapsedMilliseconds;
        Assert.Equal("awake on demand", result.Content);

        // Re-suspended after the quiet period (condition wait, bounded).
        while (!await h.Editor.IsSuspendedAsync())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), "The page was not suspended again after ResuspendDelay.");
            await Task.Delay(50);
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"doc.getText to a suspended page answered in {answeredMs} ms; suspended again after {watch.ElapsedMilliseconds} ms");

        // An explicit Resume stops the automatic re-suspension.
        h.Editor.Resume();
        Assert.False(await h.Editor.IsSuspendedAsync());
    });

    [Fact]
    public Task Visible_page_is_not_suspended() => ui.RunAsync(async () =>
    {
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "visible");
        await h.WaitForOpenAsync(1);
        Assert.False(await h.Editor.TrySuspendAsync());
        Assert.False(await h.Editor.IsSuspendedAsync());
    });
}
