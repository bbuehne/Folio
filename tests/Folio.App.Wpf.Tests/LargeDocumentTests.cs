using System.Diagnostics;
using System.Text;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// SPEC 5.10 "open a 50 MB text file without freezing", through real WebView2 messaging
/// (ADR 0045 owed this measurement to folio-7aq.2).
/// </summary>
public sealed class LargeDocumentTests(WpfUiThread ui) : IDisposable
{
    /// <summary>
    /// Longest acceptable wait of an input-priority UI operation while 50 MB moves through the
    /// bridge (ADR 0092). SPEC 5.10 asks for "no freeze"; 250 ms is a clearly felt hitch, well short
    /// of a freeze, and leaves room for slower CI machines and GC pauses. Measured on the
    /// development machine: 8 to 73 ms. A regression to a real freeze (seconds) fails it.
    /// </summary>
    private const double MaxUiWaitMs = 250;

    private const int TargetLength = 50_000_000;

    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    /// <summary>50 000 000 UTF-16 units of Markdown-like text with CRLF, non-ASCII, emoji and control-free JSON escapes.</summary>
    internal static string CreateLargeText()
    {
        const string block = "# Heading \"quoted\" \\ backslash\r\nPlain ASCII line with some words in it.\r\n" +
                             "Ünïcödé line: äöü ß € 漢字 かな 한국어\r\nEmoji line 🙂🚀 and tab\there\r\n\r\n";
        var sb = new StringBuilder(TargetLength + block.Length);
        while (sb.Length + block.Length <= TargetLength) sb.Append(block);
        sb.Append('x', TargetLength - sb.Length);
        return sb.ToString();
    }

    [Fact]
    public Task Open_and_read_back_a_50_MB_document_without_freezing_the_UI_thread() => ui.RunAsync(async () =>
    {
        string big = await Task.Run(CreateLargeText);
        Assert.Equal(TargetLength, big.Length);
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;

        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, "small first");
        await h.WaitForOpenAsync(1);

        // Host -> page: doc.open with 50 MB, the way a reload or a large file open sends it.
        h.DocumentText = big;
        h.DocumentVersion = 2;
        var openProbe = new UiLatencyProbe(ui.Dispatcher);
        long t0 = Stopwatch.GetTimestamp();
        DocOpenResult opened = await Task.Run(() => h.Editor.Endpoint.RequestAsync(BridgeMessages.DocOpen, h.CreateOpenPayload()));
        TimeSpan openTime = Stopwatch.GetElapsedTime(t0);
        await openProbe.StopAsync();
        Assert.Equal(2, opened.Version);

        // Page -> host: doc.getText returns the same 50 MB (chunked by the page, reassembled by Core).
        var readProbe = new UiLatencyProbe(ui.Dispatcher);
        t0 = Stopwatch.GetTimestamp();
        DocGetTextResult back = await h.GetPageTextAsync();
        TimeSpan readTime = Stopwatch.GetElapsedTime(t0);
        await readProbe.StopAsync();
        Assert.Equal(2, back.Version);
        Assert.True(string.Equals(big, back.Content, StringComparison.Ordinal), "The text read back differs from the text sent.");

        output?.WriteLine($"doc.open 50 MB host->page: {openTime.TotalMilliseconds:0} ms end to end; {openProbe}");
        output?.WriteLine($"doc.getText 50 MB page->host: {readTime.TotalMilliseconds:0} ms end to end; {readProbe}");
        Assert.True(openProbe.MaxMs < MaxUiWaitMs, $"UI thread blocked {openProbe.MaxMs:0} ms during doc.open (limit {MaxUiWaitMs} ms).");
        Assert.True(readProbe.MaxMs < MaxUiWaitMs, $"UI thread blocked {readProbe.MaxMs:0} ms during doc.getText (limit {MaxUiWaitMs} ms).");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task New_tab_creation_and_first_doc_open(bool large) => ui.RunAsync(async () =>
    {
        string big = large ? await Task.Run(CreateLargeText) : "small";
        // The probe starts once the (test-only) window is shown: creating a WPF window is the
        // shell's cost, not the web host's. From then on: WebView2 creation, lockdown, page load,
        // handshake and doc.open.
        UiLatencyProbe? probe = null;
        long t0 = 0;
        await using EditorHarness h = await EditorHarness.StartAsync(_env.Environment, big, afterWindowShown: () =>
        {
            probe = new UiLatencyProbe(ui.Dispatcher);
            t0 = Stopwatch.GetTimestamp();
        });
        DocumentOpenedInfo opened = await h.WaitForOpenAsync(1, TimeSpan.FromMinutes(2));
        TimeSpan total = Stopwatch.GetElapsedTime(t0);
        await probe!.StopAsync();

        Assert.Equal(big.Length, opened.ContentLength);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"new tab with {big.Length} chars: {total.TotalMilliseconds:0} ms from creating the WebView to doc.open acknowledged " +
            $"(doc.open itself {opened.Elapsed.TotalMilliseconds:0} ms; InitializeAsync {h.InitializeTime.TotalMilliseconds:0} ms); {probe}; " +
            $"not measured: test window Show() {h.WindowShowTime.TotalMilliseconds:0} ms");
        Assert.True(probe.MaxMs < MaxUiWaitMs, $"UI thread blocked {probe.MaxMs:0} ms while creating the WebView and opening the document (limit {MaxUiWaitMs} ms).");
    });
}
