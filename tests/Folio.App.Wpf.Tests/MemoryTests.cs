using System.Diagnostics;
using System.Text;
using System.Windows;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.App.Wpf.WebHost;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.Tests;

/// <summary>ADR 0018: memory of 20 open tabs, one WebView2 each, before and after suspending the hidden ones.</summary>
public sealed class MemoryTests(WpfUiThread ui) : IDisposable
{
    private const int Tabs = 20;
    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    /// <summary>Private bytes and working set of every process of <paramref name="environment"/>, by kind.</summary>
    internal static async Task<string> MeasureAsync(AppWebEnvironment environment)
    {
        long privateBytes = 0, workingSet = 0;
        var byKind = new SortedDictionary<string, (int Count, long Private)>(StringComparer.Ordinal);
        // Process infos belong to the WebView2 thread (ADR 0135): copy the ids and kinds there.
        (int ProcessId, CoreWebView2ProcessKind Kind)[] infos = await environment.InvokeAsync(e => e.GetProcessInfos().Select(i => (i.ProcessId, i.Kind)).ToArray());
        foreach ((int processId, CoreWebView2ProcessKind processKind) in infos)
        {
            try
            {
                using Process p = Process.GetProcessById(processId);
                privateBytes += p.PrivateMemorySize64;
                workingSet += p.WorkingSet64;
                string kind = processKind.ToString();
                byKind.TryGetValue(kind, out var sum);
                byKind[kind] = (sum.Count + 1, sum.Private + p.PrivateMemorySize64);
            }
            catch (ArgumentException)
            {
                // Process exited between listing and reading.
            }
        }

        var sb = new StringBuilder();
        sb.Append($"private {privateBytes / 1048576} MiB, working set {workingSet / 1048576} MiB (");
        sb.AppendJoin(", ", byKind.Select(k => $"{k.Key} x{k.Value.Count}: {k.Value.Private / 1048576} MiB"));
        sb.Append(')');
        return sb.ToString();
    }

    [Fact]
    public Task Twenty_tabs_memory_before_and_after_suspending_hidden_tabs() => ui.RunAsync(async () =>
    {
        string text = string.Concat(Enumerable.Repeat("A line of Markdown text for the memory test.\r\n", 200));
        var tabs = new List<EditorHarness>();
        try
        {
            for (int i = 0; i < Tabs; i++) tabs.Add(await EditorHarness.StartAsync(_env.Environment, text));
            foreach (EditorHarness tab in tabs) await tab.WaitForOpenAsync(1);
            string allVisible = await MeasureAsync(_env.Environment);

            int suspended = 0;
            foreach (EditorHarness tab in tabs.Skip(1))
            {
                tab.Editor.Visibility = Visibility.Collapsed;
                await ui.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);
                if (await tab.Editor.TrySuspendAsync()) suspended++;
            }

            string afterSuspend = await MeasureAsync(_env.Environment);
            ITestOutputHelper? output = TestContext.Current.TestOutputHelper;
            output?.WriteLine($"{Tabs} tabs, all visible: {allVisible}");
            output?.WriteLine($"{Tabs} tabs, {Tabs - 1} hidden, {suspended} suspended: {afterSuspend}");
            Assert.Equal(Tabs, tabs.Count(t => t.Opened.Items.Count == 1));
        }
        finally
        {
            foreach (EditorHarness tab in tabs) await tab.DisposeAsync();
        }
    });
}
