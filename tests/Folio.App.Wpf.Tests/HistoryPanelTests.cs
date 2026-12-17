using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Settings;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.Core.History;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.Core.Settings;
using Folio.ViewModels;
using Folio.ViewModels.History;
using Folio.ViewModels.Settings;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The History panel (folio-d64.1.4, ADR 0833 panel addendum) bound to a real tab's view model over a real history store in a
/// temp folder, on the test UI thread with the real WPF dispatcher (no WebView2): a named pane with named rows and actions, the
/// list's selection reaching the view model, Restore enabled by a selection, Close and Escape; its brushes in every Fluent
/// theme; and the Settings "Stored history" card. The window is off-screen and never activated; no real input is sent.
/// </summary>
public sealed class HistoryPanelTests(WpfUiThread ui) : IDisposable
{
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

    private static Dictionary<string, FrameworkElement> Index(DependencyObject root)
    {
        var found = new Dictionary<string, FrameworkElement>();
        void Walk(DependencyObject node)
        {
            if (node is FrameworkElement element && AutomationProperties.GetAutomationId(element) is { Length: > 0 } id)
            {
                found.TryAdd(id, element);
            }

            foreach (object child in LogicalTreeHelper.GetChildren(node))
            {
                if (child is DependencyObject d)
                {
                    Walk(d);
                }
            }
        }

        Walk(root);
        return found;
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    [InlineData("HC")]
    public void The_panel_brushes_exist_in_every_Fluent_theme(string theme)
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack; // registers pack:// without an Application
        Sta.Run(() =>
        {
            var fluent = new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.{theme}.xaml", UriKind.Absolute),
            };
            string[] missing = [.. HistoryPanel.ThemeResourceKeys.Where(k => !fluent.Contains(k))];
            Assert.True(missing.Length == 0, $"Fluent.{theme} lacks: {string.Join(", ", missing)}");
        });
    }

    [Fact]
    public Task The_panel_is_a_named_pane_with_named_rows_and_actions_and_the_list_selection_drives_the_view_model() => ui.RunAsync(async () =>
    {
        string file = Path.Combine(_dir, "notes.md");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(file, "one\n");
        AppPaths paths = AppPaths.Resolve(Path.Combine(_dir, "data"), _ => null, _ => Path.Combine(_dir, "data"));
        using var recent = new RecentStore(paths);
        using var app = new AppViewModel(new NoDialogs(), new WpfUiDispatcher(ui.Dispatcher), new NullClipboard(), new FixedTheme(), new NoWindows(), recent);
        var store = HistoryStore.For(paths);
        var recorder = new HistoryRecorder(store);
        app.AttachHistory(recorder);
        try
        {
            WindowViewModel window = app.NewWindow();
            DocumentTabViewModel tab = (await window.OpenDocumentAsync(file, TestContext.Current.CancellationToken)).Tab!;
            await recorder.WhenIdleAsync(TestContext.Current.CancellationToken);
            await store.RecordAsync(HistoryRecordRequest.WithBytes(file, HistoryVersionKind.External, Encoding.UTF8.GetBytes("one\ntwo\n")), TestContext.Current.CancellationToken);

            HistoryPanelViewModel model = tab.HistoryPanel;
            var panel = new HistoryPanel { DataContext = model };
            var host = TestWindows.MakeNonActivating(new Window { Width = 320, Height = 600, Content = panel });
            host.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.Light.xaml", UriKind.Absolute),
            });
            host.Show();
            try
            {
                model.Open();
                await model.RefreshAsync(); // public; Open started the same read
                host.UpdateLayout();

                var peer = (FrameworkElementAutomationPeer)UIElementAutomationPeer.CreatePeerForElement(panel);
                Assert.Equal(("HistoryPanel", AutomationControlType.Pane, "History"), (peer.GetAutomationId(), peer.GetAutomationControlType(), peer.GetName()));

                Dictionary<string, FrameworkElement> parts = Index(panel);
                foreach (string id in new[] { "HistoryClose", "HistoryCompareCurrent", "HistoryComparePrevious", "HistoryRestore", "HistoryClear", "HistoryList" })
                {
                    Assert.True(parts.ContainsKey(id), $"no element named {id}");
                }

                var list = (ListBox)parts["HistoryList"];
                Assert.Equal(SelectionMode.Extended, list.SelectionMode);
                Assert.Equal("Versions, newest first", AutomationProperties.GetName(list));
                Assert.Equal(2, list.Items.Count);
                var first = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);
                Assert.Equal(model.Items[0].Name, AutomationProperties.GetName(first));
                Assert.StartsWith("Changed outside Folio, ", model.Items[0].Name, StringComparison.Ordinal);

                Assert.False(parts["HistoryRestore"].IsEnabled); // nothing selected yet
                Assert.True(parts["HistoryClear"].IsEnabled);

                list.SelectedItem = model.Items[1];
                Assert.Same(model.Items[1], Assert.Single(model.Selected));
                Assert.True(parts["HistoryRestore"].IsEnabled);
                Assert.True(parts["HistoryCompareCurrent"].IsEnabled);
                Assert.False(parts["HistoryComparePrevious"].IsEnabled); // the oldest has no previous

                // Close through UI Automation, as a screen reader would.
                var close = (IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(parts["HistoryClose"]).GetPattern(PatternInterface.Invoke);
                close.Invoke();
                for (int i = 0; i < 200 && model.IsOpen; i++) await Task.Delay(10, TestContext.Current.CancellationToken); // Invoke clicks through the dispatcher
                Assert.False(model.IsOpen);
            }
            finally
            {
                host.Close();
            }
        }
        finally
        {
            await recorder.ShutdownAsync(TimeSpan.FromSeconds(5));
        }
    });

    [Fact]
    public void The_stored_history_card_shows_the_space_used_the_folder_and_clear_history()
    {
        string dir = Path.Combine(_dir, "settings");
        AppPaths paths = AppPaths.Resolve(dir, _ => null, _ => dir);
        Sta.Run(() =>
        {
            using var store = new SettingsStore(paths);
            using var model = new SettingsViewModel(store, new InlineDispatcher(), new NoDialogs(), services: new SettingsWindowServices
            {
                HistoryFolder = @"C:\Data\FolioApp\History",
                GetHistorySpaceUsed = () => Task.FromResult(new HistorySpaceUsed(3 * 1024 * 1024, 4, 2048, 2)),
                ClearHistory = () => Task.FromResult(new HistoryMaintenanceResult(HistoryMaintenanceStatus.Done, 0, 0, 0, 0, 0, 0)),
                RevealInExplorer = _ => Task.CompletedTask,
            });
            var window = new SettingsWindow(model);
            model.ShowPage("files");
            var root = (FrameworkElement)window.Content;
            root.Measure(new Size(900, 640));
            root.Arrange(new Rect(0, 0, 900, 640));
            root.UpdateLayout();

            Dictionary<string, FrameworkElement> parts = Index(window);
            Assert.Equal("3 MB used, for 2 files.", ((TextBlock)parts["Settings_HistorySpace"]).Text);
            Assert.Equal(@"C:\Data\FolioApp\History", ((TextBlock)parts["Settings_HistoryFolder"]).Text);
            Assert.True(parts["Settings_ClearHistory"].IsEnabled);
            Assert.True(parts["Settings_OpenHistoryFolder"].IsEnabled);
            Assert.True(model.Rows["#historyStorage"].IsVisible);
        });
    }
}
