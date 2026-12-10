using System.Diagnostics;
using System.Text;
using System.Windows;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// folio-72m.27 (ADR 0018, 0130): is a pre-warmed spare WebView worth keeping? Measures, through real WebView2 in
/// off-screen non-activating windows, the time from "new tab requested" to the page's first <c>view.ready</c>
/// (render-complete, ADR 0124) and to the <c>doc.open</c> acknowledgement, for a small and a 1 MB document:
/// <list type="bullet">
/// <item><b>new WebView</b>: what the shell does today (ADR 0130): create the WebView2 from the ready environment,
/// lock it down, load the editor page (Monaco boots before the handshake), handshake, <c>doc.open</c>.</item>
/// <item><b>spare</b>: a WebView created, navigated and handshaken in advance, collapsed, whose <c>doc.open</c> is
/// held back until the tab is requested; the request makes it visible and releases <c>doc.open</c>.</item>
/// </list>
/// Also the UI thread's longest foreground wait (<see cref="UiResponsiveness"/>) during each window, during the spare's
/// own creation and during environment creation (folio-6oh), and the private bytes one idle spare adds.
/// Timing is written to the test output, never asserted (machine-dependent); the asserts check that every document
/// arrived and that the spare really waited, handshaken, with no document.
/// </summary>
/// <remarks><c>FOLIO_SPARE_SAMPLES</c> (1-10, default 3) sets the samples per scenario and size.</remarks>
public sealed class SpareWebViewMeasurementTests(WpfUiThread ui) : IDisposable
{
    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(1500);
    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    [Fact]
    public Task New_tab_to_first_render_with_and_without_a_prewarmed_spare() => ui.RunAsync(async () =>
    {
        ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
        int samples = int.TryParse(Environment.GetEnvironmentVariable("FOLIO_SPARE_SAMPLES"), out int n) && n is >= 1 and <= 10 ? n : 3;
        string small = "# Small\r\n\r\nA short Markdown document.\r\n";
        string oneMb = CreateText(1_000_000);
        var results = new List<Sample>();

        // Environment creation: the work PrewarmWhenIdle does at startup (folio-6oh).
        var envProbe = new UiResponsiveness(ui.Dispatcher);
        long e0 = Stopwatch.GetTimestamp();
        await _env.Environment.GetAsync();
        double envMs = Stopwatch.GetElapsedTime(e0).TotalMilliseconds;
        await envProbe.StopAsync();
        output?.WriteLine($"environment creation: {envMs:0} ms; max UI wait {envProbe.MaxBlockedMs:0} ms; {envProbe}");

        // The first tab: browser process up, no renderer yet. It stays open as the user's existing tab.
        (EditorHarness resident, Sample first) = await NewWebViewAsync(small, "first tab");
        results.Add(first);
        var spares = new List<EditorHarness>();
        try
        {
            await Task.Delay(SettleTime);
            for (int i = 0; i < samples; i++)
            {
                foreach ((string size, string text) in new[] { ("small", small), ("1 MB", oneMb) })
                {
                    (EditorHarness fresh, Sample s1) = await NewWebViewAsync(text, $"new WebView, {size}");
                    results.Add(s1);
                    await fresh.DisposeAsync();
                    await Task.Delay(SettleTime);

                    (EditorHarness adopted, Sample s2) = await SpareAsync(text, $"spare, {size}", output);
                    results.Add(s2);
                    await adopted.DisposeAsync();
                    await Task.Delay(SettleTime);
                }
            }

            // Memory of one idle, handshaken spare beside the resident tab.
            Dictionary<string, (int Count, long Private)> before = await ByKindAsync(_env.Environment);
            EditorHarness idle = await StartSpareAsync(new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
            spares.Add(idle);
            await idle.Handshakes.WaitForAsync(_ => true, EditorHarness.Timeout, "the idle spare's handshake");
            await Task.Delay(TimeSpan.FromSeconds(3));
            Dictionary<string, (int Count, long Private)> after = await ByKindAsync(_env.Environment);
            output?.WriteLine("memory, resident tab only: " + Format(before));
            output?.WriteLine("memory, resident tab + one idle spare: " + Format(after));
            output?.WriteLine("memory added by the spare: " + string.Join(", ", after.Keys.Union(before.Keys).Order(StringComparer.Ordinal).Select(k =>
            {
                before.TryGetValue(k, out var b);
                after.TryGetValue(k, out var a);
                return $"{k} {a.Count - b.Count:+0;-0;0} processes, {(a.Private - b.Private) / 1048576.0:+0.0;-0.0;0.0} MiB";
            })));
        }
        finally
        {
            foreach (EditorHarness spare in spares) await spare.DisposeAsync();
            await resident.DisposeAsync();
        }

        output?.WriteLine("");
        output?.WriteLine($"{Environment.ProcessorCount} logical processors; affinity mask 0x{Process.GetCurrentProcess().ProcessorAffinity:X}");
        output?.WriteLine("scenario | n | to view.ready median / max | to doc.open ack median / max | max UI wait median / max | spare creation max UI wait median / max");
        foreach (IGrouping<string, Sample> g in results.GroupBy(s => s.Scenario))
        {
            Sample[] s = [.. g];
            output?.WriteLine(
                $"{g.Key} | {s.Length} | {Median(s, x => x.RenderMs):0} / {s.Max(x => x.RenderMs):0} ms | {Median(s, x => x.OpenMs):0} / {s.Max(x => x.OpenMs):0} ms | " +
                $"{Median(s, x => x.MaxUiWaitMs):0} / {s.Max(x => x.MaxUiWaitMs):0} ms | " +
                (s[0].CreationMaxUiWaitMs is null ? "-" : $"{Median(s, x => x.CreationMaxUiWaitMs!.Value):0} / {s.Max(x => x.CreationMaxUiWaitMs!.Value):0} ms"));
        }

        Assert.All(results, r => Assert.True(r.RenderMs > 0));
    });

    /// <summary>What the shell does today: a new WebView2 for the new tab.</summary>
    private async Task<(EditorHarness, Sample)> NewWebViewAsync(string text, string scenario)
    {
        UiResponsiveness? probe = null;
        long t0 = 0;
        EditorHarness h = await EditorHarness.StartAsync(_env.Environment, text, afterWindowShown: () =>
        {
            probe = new UiResponsiveness(ui.Dispatcher);
            t0 = Stopwatch.GetTimestamp();
        });
        Stamped<DocumentOpenedInfo> opened = await h.OpenedAt.WaitForAsync(o => o.Value.Generation == 1, TimeSpan.FromMinutes(2), "doc.open");
        Stamped<Folio.Core.Bridge.Protocol.ViewReadyPayload> rendered = await h.Rendered.WaitForAsync(_ => true, TimeSpan.FromMinutes(2), "view.ready");
        await probe!.StopAsync();
        Stamped<Folio.Core.Bridge.Protocol.HelloPayload> hello = h.Handshakes.Items[0];
        Assert.Equal(text.Length, opened.Value.ContentLength);
        var sample = new Sample(
            scenario,
            RenderMs: Ms(t0, rendered.At),
            OpenMs: Ms(t0, opened.At),
            MaxUiWaitMs: probe.MaxBlockedMs,
            CreationMaxUiWaitMs: null);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{scenario}: view.ready {sample.RenderMs:0} ms, doc.open ack {sample.OpenMs:0} ms (InitializeAsync {h.InitializeTime.TotalMilliseconds:0} ms, " +
            $"hello at {Ms(t0, hello.At):0} ms); max UI wait {probe.MaxBlockedMs:0} ms; {probe}");
        return (h, sample);
    }

    /// <summary>A spare created, navigated and handshaken in advance, collapsed, then adopted for the new tab.</summary>
    private async Task<(EditorHarness, Sample)> SpareAsync(string text, string scenario, ITestOutputHelper? output)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        UiResponsiveness? creationProbe = null;
        long c0 = 0;
        EditorHarness h = await StartSpareAsync(gate, () =>
        {
            creationProbe = new UiResponsiveness(ui.Dispatcher);
            c0 = Stopwatch.GetTimestamp();
        });
        Stamped<Folio.Core.Bridge.Protocol.HelloPayload> hello = await h.Handshakes.WaitForAsync(_ => true, EditorHarness.Timeout, "the spare's handshake");
        await creationProbe!.StopAsync();
        double creationMs = Ms(c0, hello.At);

        // The spare idles, as it would between being created and the next new tab.
        await Task.Delay(SettleTime);
        Assert.Empty(h.Opened.Items);
        Assert.Empty(h.Rendered.Items);

        // "New tab requested": show it and hand it the document.
        var probe = new UiResponsiveness(ui.Dispatcher);
        long t0 = Stopwatch.GetTimestamp();
        h.DocumentText = text;
        h.Editor.Visibility = Visibility.Visible;
        gate.SetResult();
        Stamped<DocumentOpenedInfo> opened = await h.OpenedAt.WaitForAsync(o => o.Value.Generation == 1, TimeSpan.FromMinutes(2), "doc.open");
        Stamped<Folio.Core.Bridge.Protocol.ViewReadyPayload> rendered = await h.Rendered.WaitForAsync(_ => true, TimeSpan.FromMinutes(2), "view.ready");
        await probe.StopAsync();
        Assert.Equal(text.Length, opened.Value.ContentLength);
        var sample = new Sample(
            scenario,
            RenderMs: Ms(t0, rendered.At),
            OpenMs: Ms(t0, opened.At),
            MaxUiWaitMs: probe.MaxBlockedMs,
            CreationMaxUiWaitMs: creationProbe.MaxBlockedMs);
        output?.WriteLine(
            $"{scenario}: view.ready {sample.RenderMs:0} ms, doc.open ack {sample.OpenMs:0} ms; max UI wait {probe.MaxBlockedMs:0} ms; {probe}");
        output?.WriteLine(
            $"  spare creation (collapsed) to handshake {creationMs:0} ms; max UI wait {creationProbe.MaxBlockedMs:0} ms; {creationProbe}");
        return (h, sample);
    }

    /// <summary>A collapsed editor whose <c>doc.open</c> waits for <paramref name="gate"/>.</summary>
    private Task<EditorHarness> StartSpareAsync(TaskCompletionSource gate, Action? afterWindowShown = null)
    {
        EditorHarness? spare = null;
        return EditorHarness.StartAsync(
            _env.Environment,
            "",
            configure: o => o with
            {
                OpenDocument = async ct =>
                {
                    await gate.Task.WaitAsync(ct).ConfigureAwait(false);
                    return spare!.CreateOpenPayload();
                },
            },
            afterWindowShown: afterWindowShown,
            beforeInitialize: h =>
            {
                spare = h;
                h.Editor.Visibility = Visibility.Collapsed;
            });
    }

    private static async Task<Dictionary<string, (int Count, long Private)>> ByKindAsync(AppWebEnvironment environment)
    {
        var byKind = new Dictionary<string, (int Count, long Private)>(StringComparer.Ordinal);
        // Process infos belong to the WebView2 thread (ADR 0135).
        (int ProcessId, CoreWebView2ProcessKind Kind)[] infos = await environment.InvokeAsync(e => e.GetProcessInfos().Select(i => (i.ProcessId, i.Kind)).ToArray());
        foreach ((int processId, CoreWebView2ProcessKind processKind) in infos)
        {
            try
            {
                using Process p = Process.GetProcessById(processId);
                string kind = processKind.ToString();
                byKind.TryGetValue(kind, out var sum);
                byKind[kind] = (sum.Count + 1, sum.Private + p.PrivateMemorySize64);
            }
            catch (ArgumentException)
            {
                // Exited between listing and reading.
            }
        }

        return byKind;
    }

    private static string Format(Dictionary<string, (int Count, long Private)> byKind) =>
        $"private {byKind.Values.Sum(v => v.Private) / 1048576.0:0.0} MiB (" +
        string.Join(", ", byKind.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => $"{k.Key} x{k.Value.Count}: {k.Value.Private / 1048576.0:0.0} MiB")) + ")";

    /// <summary>About <paramref name="length"/> UTF-16 units of Markdown with CRLF and non-ASCII text.</summary>
    private static string CreateText(int length)
    {
        const string block = "## Section\r\nPlain ASCII line with some words in it, and a [link](https://example.invalid).\r\n" +
                             "Ünïcödé: äöü ß € 漢字 かな 한국어 🙂\r\n- item one\r\n- item two\r\n\r\n";
        var sb = new StringBuilder(length + block.Length);
        while (sb.Length + block.Length <= length) sb.Append(block);
        return sb.ToString();
    }

    private static double Ms(long from, long to) => Stopwatch.GetElapsedTime(from, to).TotalMilliseconds;

    private static double Median(Sample[] samples, Func<Sample, double> value)
    {
        double[] sorted = [.. samples.Select(value).Order()];
        return sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;
    }

    private sealed record Sample(string Scenario, double RenderMs, double OpenMs, double MaxUiWaitMs, double? CreationMaxUiWaitMs);
}
