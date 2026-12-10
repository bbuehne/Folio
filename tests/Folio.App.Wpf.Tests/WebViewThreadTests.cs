using System.Diagnostics;
using System.Windows;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// folio-6oh, ADR 0135: WebView2's client library makes synchronous window calls (<c>SetWindowPos</c> while a
/// controller is created, <c>ShowWindow</c> when it is shown or hidden) that wait for the browser process. With the
/// controllers on the dedicated WebView2 thread, a browser process that does not run must not hold up the UI thread.
/// The browser process is frozen in a duty cycle, which reproduces deterministically what a CPU-starved CI runner
/// did by chance (CI run 48452140223: a 542 ms UI wait inside EmbeddedBrowserWebView.dll).
/// </summary>
public sealed class WebViewThreadTests(WpfUiThread ui) : IDisposable
{
    /// <summary>The same limit as the other UI-wait tests (ADR 0092).</summary>
    private const double MaxUiWaitMs = 250;

    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    [Fact]
    public Task A_frozen_browser_process_does_not_block_the_UI_thread_during_a_new_tabs_lifetime() => ui.RunAsync(async () =>
    {
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        // The browser is up with a first tab, as in the app after the first file opened.
        await using EditorHarness first = await EditorHarness.StartAsync(_env.Environment, "first");
        await first.WaitForOpenAsync(1);
        int browserPid = (int)await first.Editor.InvokeAsync(c => c.BrowserProcessId);

        UiResponsiveness probe;
        int cycles;
        long t0 = Stopwatch.GetTimestamp();
        // Frozen 1500 ms of every 1550: a UI-thread wait for the browser process lasts until the browser runs again,
        // so nearly every one exceeds 250 ms (with 600 ms frozen the old code still passed, at 230 ms).
        using (var freezer = new BrowserFreezer(browserPid, TimeSpan.FromMilliseconds(1500), TimeSpan.FromMilliseconds(50)))
        {
            probe = new UiResponsiveness(ui.Dispatcher);
            // Creation (controller, lockdown, navigation), handshake, doc.open.
            EditorHarness second = await EditorHarness.StartAsync(_env.Environment, "second tab");
            try
            {
                await second.WaitForOpenAsync(1, TimeSpan.FromMinutes(2));
                // Hidden and shown again, as on tab switches, then resized.
                for (int i = 0; i < 2; i++)
                {
                    second.Editor.Visibility = Visibility.Collapsed;
                    await Task.Delay(400);
                    second.Editor.Visibility = Visibility.Visible;
                    await Task.Delay(400);
                }

                second.Window.Width += 40;
                await Task.Delay(400);
            }
            finally
            {
                await second.DisposeAsync();
            }

            await probe.StopAsync();
            cycles = freezer.Cycles;
        }

        output?.WriteLine($"new tab, hide/show x2, resize, close with the browser frozen 1500 of every 1550 ms ({cycles} cycles, " +
            $"{Stopwatch.GetElapsedTime(t0).TotalMilliseconds:0} ms): {probe}");
        Assert.True(cycles >= 2, $"The browser was frozen only {cycles} times; the scenario did not exercise a stalled browser.");
        Assert.False(TestWindows.ForegroundIsOurs(), "A test window became the foreground window.");
        Assert.True(probe.MaxBlockedMs < MaxUiWaitMs,
            $"UI thread blocked {probe.MaxBlockedMs:0} ms while the browser process was frozen (limit {MaxUiWaitMs} ms): {probe}");

        // The first tab still works once the browser runs again.
        Assert.Equal("first", (await first.GetPageTextAsync()).Content);
    });
}
