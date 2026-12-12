using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.ViewModels;
using Folio.ViewModels.Search;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The Find in Files panel (folio-y2u.6, ADR 0505, 0507) bound to a real window view model on the test UI thread, with the
/// real WPF dispatcher and the real engine over a temp folder: a search that hits the 10,000-match cap streams into the shown
/// results tree without blocking the UI thread (SPEC 5.7 "must stay responsive"), and the panel's parts are named for UI
/// Automation. The window is off-screen and never activated (TestWindows); no real input is sent.
/// </summary>
public sealed class FindInFilesPanelTests(WpfUiThread ui) : IDisposable
{
    /// <summary>The same bound as the large-document test (ADR 0092, 0134): a clearly felt hitch, well short of a freeze.</summary>
    private const double MaxUiWaitMs = 250;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "folio-wpf-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
            // Best effort.
        }
    }

    [Fact]
    public Task Ten_thousand_matches_stream_into_the_shown_panel_without_blocking_the_UI_thread() => ui.RunAsync(async () =>
    {
        // 400 files of 30 matches each: 12,000 matches, over the engine's 10,000 cap.
        string root = Path.Combine(_dir, "ws");
        Directory.CreateDirectory(root);
        string line = string.Concat(Enumerable.Repeat("hit ", 30)) + "\n";
        await Task.Run(() =>
        {
            for (int i = 0; i < 400; i++)
            {
                File.WriteAllText(Path.Combine(root, $"f{i:D3}.txt"), line);
            }
        });

        AppPaths paths = AppPaths.Resolve(Path.Combine(_dir, "data"), _ => null, _ => Path.Combine(_dir, "data"));
        using var recent = new RecentStore(paths);
        using var app = new AppViewModel(new NoDialogs(), new WpfUiDispatcher(ui.Dispatcher), new NullClipboard(), new FixedTheme(), new NoWindows(), recent);
        WindowViewModel window = app.NewWindow();
        await window.OpenFolderAsync(root);
        FindInFilesViewModel vm = window.FindInFiles;

        var panel = new FindInFilesPanel { DataContext = vm };
        var host = TestWindows.MakeNonActivating(new Window { Width = 360, Height = 900, Content = panel });
        host.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.Light.xaml", UriKind.Absolute),
        });
        host.Show();
        try
        {
            var probe = new UiResponsiveness(ui.Dispatcher);
            long openStart = System.Diagnostics.Stopwatch.GetTimestamp();
            vm.Open("hit");
            double openMs = System.Diagnostics.Stopwatch.GetElapsedTime(openStart).TotalMilliseconds;
            DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
            while (vm.IsSearching || vm.LastSummary is null)
            {
                Assert.True(DateTime.UtcNow < deadline, "The search did not finish in 60 s.");
                await Task.Delay(10);
            }

            await probe.StopAsync();
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"10,000 matches in {vm.Files.Count} files, search {vm.LastSummary.Elapsed.TotalMilliseconds:0} ms, Open on the UI thread {openMs:0} ms; " +
                $"startup warm-up {ui.Warmup.Modules.Count} framework images, {ui.Warmup.Bytes / (1024 * 1024)} MB, " +
                $"{ui.Warmup.Elapsed.TotalMilliseconds:0} ms; {probe}");

            Assert.Equal(10_000, vm.MatchCount);
            Assert.True(vm.LastSummary.Truncated);
            Assert.True(probe.MaxBlockedMs < MaxUiWaitMs, $"UI thread blocked {probe.MaxBlockedMs:0} ms while results streamed in (limit {MaxUiWaitMs} ms): {probe}");

            // The tree shows the results (virtualized: only the visible rows are realized). About 25 rows fit; the bound is
            // well under the ~300 that one layout realized when the rows' bindings attached after their first measure
            // (folio-00c): that pass blocked the UI thread for 320-370 ms here and 480 ms on CI, and the latency probe above
            // can miss it when the stall falls on its Input-priority sample, so this count is the deterministic check.
            host.UpdateLayout();
            var tree = (TreeView)panel.FindName("ResultsTree");
            Assert.Equal(vm.Files.Count, tree.Items.Count);
            Assert.True(Realized(tree) is > 0 and < 100, $"{Realized(tree)} rows realized: the results tree should virtualize");

            // The panel is a named pane, its parts named for UI Automation.
            var peer = (FrameworkElementAutomationPeer)UIElementAutomationPeer.CreatePeerForElement(panel);
            Assert.Equal(("FindInFilesPanel", AutomationControlType.Pane, "Find in Files"), (peer.GetAutomationId(), peer.GetAutomationControlType(), peer.GetName()));
            Assert.Equal(vm.StatusText, ((TextBlock)Named(panel, "FindStatus")).Text);
        }
        finally
        {
            host.Close();
        }
    });

    private static int Realized(DependencyObject node)
    {
        int count = node is TreeViewItem ? 1 : 0;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            count += Realized(VisualTreeHelper.GetChild(node, i));
        }

        return count;
    }

    private static FrameworkElement Named(DependencyObject node, string automationId)
    {
        if (node is FrameworkElement element && System.Windows.Automation.AutomationProperties.GetAutomationId(element) == automationId)
        {
            return element;
        }

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            try
            {
                return Named(VisualTreeHelper.GetChild(node, i), automationId);
            }
            catch (InvalidOperationException)
            {
                // Not under this child.
            }
        }

        throw new InvalidOperationException($"No element '{automationId}'.");
    }
}
