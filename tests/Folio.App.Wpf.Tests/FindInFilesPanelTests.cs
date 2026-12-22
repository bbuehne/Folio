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

    /// <summary>
    /// Replace in Files (folio-5al, ADR 0825) rendered: the preview replaces the results, its rows and check boxes are named,
    /// Space on the selected row unticks it (the boxes do not take the keyboard), the totals and the summary are live regions,
    /// and Done brings the results back. Writes happen only after Replace.
    /// </summary>
    [Fact]
    public Task Replace_preview_and_summary_render_with_named_rows_and_live_regions() => ui.RunAsync(async () =>
    {
        string root = Path.Combine(_dir, "ws");
        Directory.CreateDirectory(root);
        string a = Path.Combine(root, "a.md");
        File.WriteAllText(a, "fox one\nfox two\n");

        AppPaths paths = AppPaths.Resolve(Path.Combine(_dir, "data"), _ => null, _ => Path.Combine(_dir, "data"));
        using var recent = new RecentStore(paths);
        using var undo = new Folio.Core.Search.ReplaceUndoStore(paths.ReplaceInFilesUndoDirectory);
        using var app = new AppViewModel(new NoDialogs(), new WpfUiDispatcher(ui.Dispatcher), new NullClipboard(), new FixedTheme(), new NoWindows(), recent);
        app.AttachReplaceUndoStore(undo);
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
            vm.OpenReplace("fox");
            await Until(() => vm.CanPreviewReplace, "the search");
            vm.ReplaceText = "cat";
            await vm.PreviewReplaceAsync();
            host.UpdateLayout();

            var results = (TreeView)panel.FindName("ResultsTree");
            var preview = (TreeView)panel.FindName("PreviewTree");
            Assert.Equal(Visibility.Collapsed, results.Visibility);
            Assert.True(preview.IsVisible);
            Assert.Equal("2 replacements in 1 file", ((TextBlock)Named(panel, "ReplaceTotals")).Text);
            Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Polite, System.Windows.Automation.AutomationProperties.GetLiveSetting(Named(panel, "ReplaceTotals")));

            var fileRow = (TreeViewItem)preview.ItemContainerGenerator.ContainerFromIndex(0);
            Assert.Equal("a.md, 2 replacements", System.Windows.Automation.AutomationProperties.GetName(fileRow));
            fileRow.UpdateLayout();
            var matchRow = (TreeViewItem)fileRow.ItemContainerGenerator.ContainerFromIndex(1);
            var box = (CheckBox)Named(matchRow, "ReplaceMatchCheck");
            Assert.Equal("a.md, line 2: fox two becomes cat two", System.Windows.Automation.AutomationProperties.GetName(box));
            Assert.False(box.Focusable);

            // Space on the selected row unticks it.
            matchRow.IsSelected = true;
            var space = new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(preview)!, 0, System.Windows.Input.Key.Space)
            {
                RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent,
            };
            preview.RaiseEvent(space);
            Assert.True(space.Handled);
            Assert.False(box.IsChecked);
            Assert.Equal("1 replacement in 1 file", vm.Replace.TotalsText);
            Assert.Equal("fox one\nfox two\n", File.ReadAllText(a)); // nothing written yet

            await vm.Replace.ApplyAsync();
            host.UpdateLayout();
            Assert.Equal("cat one\nfox two\n", File.ReadAllText(a));
            var summaryText = (TextBlock)Named(panel, "ReplaceSummaryText");
            Assert.StartsWith("Replaced 1 match in 1 file", summaryText.Text, StringComparison.Ordinal);
            Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Assertive, System.Windows.Automation.AutomationProperties.GetLiveSetting(summaryText));
            var list = (ListBox)panel.FindName("SummaryList");
            Assert.Single(list.Items);
            var undoButton = (Button)panel.FindName("UndoReplaceButton");
            Assert.True(undoButton.IsVisible);
            Assert.Equal("Undo Replace in Files", undoButton.Content);
            Assert.Equal(vm.Replace.UndoToolTip, undoButton.ToolTip);

            ((Button)panel.FindName("DoneButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            host.UpdateLayout();
            Assert.Equal(Visibility.Visible, results.Visibility);
            Assert.False(preview.IsVisible);
        }
        finally
        {
            host.Close();
        }
    });

    private static async Task Until(Func<bool> condition, string what)
    {
        DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for " + what);
            await Task.Delay(10);
        }
    }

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
