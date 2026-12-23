using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Threading;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The side panels and the document share the window's width (folio-5xd.4, ADR 0859), checked on the real main window on the test
/// UI thread (no WebView2: the window has no editor host). The window is off-screen and never activated; no input is sent.
/// </summary>
public sealed class PanelLayoutTests(WpfUiThread ui) : IDisposable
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

    private static double DocumentWidth(MainWindow window) => window.ContentGrid.ColumnDefinitions[2].ActualWidth;

    private static double PaneWidth(FrameworkElement pane) => pane.Visibility == Visibility.Visible ? pane.ActualWidth : 0;

    private AppViewModel NewApp(out RecentStore recent)
    {
        Directory.CreateDirectory(_dir);
        AppPaths paths = AppPaths.Resolve(Path.Combine(_dir, "data"), _ => null, _ => Path.Combine(_dir, "data"));
        recent = new RecentStore(paths);
        return new AppViewModel(new NoDialogs(), new WpfUiDispatcher(ui.Dispatcher), new NullClipboard(), new FixedTheme(), new NoWindows(), recent);
    }

    /// <summary>The main window's XAML takes its styles and converters from the application's resources (App.xaml): give the test UI thread an application that has them.</summary>
    internal static void EnsureApplicationResources()
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack; // registers pack:// without a running app
        Application app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        if (!app.Resources.Contains("EnumEquals"))
        {
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Folio;component/Themes/Shell.xaml", UriKind.Absolute) });
        }
    }

    private MainWindow Show(AppViewModel app, WindowViewModel model, double width)
    {
        EnsureApplicationResources();
        var window = TestWindows.MakeNonActivating(new MainWindow(app, model, NullLogger.Instance));
        window.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.Light.xaml", UriKind.Absolute),
        });
        window.Width = width;
        window.Height = 700;
        window.Show();
        window.UpdateLayout();
        return window;
    }

    [Theory]
    [InlineData(560)]
    [InlineData(800)]
    [InlineData(1000)]
    [InlineData(1400)]
    public Task Opening_every_panel_keeps_the_document_wide_enough_and_the_last_opened_panel_shown(double width) => ui.RunAsync(async () =>
    {
        using AppViewModel app = NewApp(out RecentStore recent);
        using (recent)
        {
            WindowViewModel model = app.NewWindow();
            MainWindow window = Show(app, model, width);
            try
            {
                model.IsActivityPanelOpen = true;
                window.UpdateLayout();
                model.IsProblemsPanelOpen = true;
                window.UpdateLayout();
                model.IsInboxPanelOpen = true;
                window.UpdateLayout();

                Assert.True(model.IsInboxPanelOpen, "the panel opened last stays open");
                Assert.True(window.InboxPane.IsVisible);
                Assert.True(DocumentWidth(window) >= 320 - 0.5, $"document {DocumentWidth(window)}");
                double used = PaneWidth(window.ActivityPane) + PaneWidth(window.ProblemsPane) + PaneWidth(window.InboxPane);
                Assert.True(DocumentWidth(window) + used <= window.ContentGrid.ActualWidth + 0.5);
                Assert.All(new FrameworkElement[] { window.ActivityPane, window.ProblemsPane, window.InboxPane }.Where(p => p.IsVisible), p => Assert.True(p.ActualWidth >= 200 - 0.5, $"{p.Name} is {p.ActualWidth} wide"));
            }
            finally
            {
                window.CloseFromViewModel(); // Close() only asks the view model
                Assert.False(window.IsVisible);
            }
        }

        await Task.CompletedTask;
    });

    /// <summary>Hold updates (folio-d64.4, ADR 0872): the bar comes below the page, so the page's top edge stays where it is.</summary>
    [Fact]
    public Task Holding_updates_shows_the_bar_below_the_page_and_does_not_move_its_top() => ui.RunAsync(async () =>
    {
        using AppViewModel app = NewApp(out RecentStore recent);
        using (recent)
        {
            string file = Path.Combine(_dir, "notes.md");
            await File.WriteAllTextAsync(file, "one\n", TestContext.Current.CancellationToken);
            using var monitor = new Folio.Core.Watching.FileChangeMonitor();
            app.AttachChangeMonitor(monitor, NullLogger.Instance); // the bar follows a tab whose file is watched, as in the app
            WindowViewModel model = app.NewWindow();
            DocumentTabViewModel tab = (await model.OpenDocumentAsync(file, TestContext.Current.CancellationToken)).Tab!;
            MainWindow window = Show(app, model, 1000);
            try
            {
                await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
                FrameworkElement page = Descendants(window).First(e => AutomationProperties.GetAutomationId(e) == "EditorHost");
                ExternalChangeBanner bar = Descendants(window).OfType<ExternalChangeBanner>().Single();
                double top = page.TranslatePoint(default, window).Y;
                double height = page.ActualHeight;
                Assert.False(bar.IsVisible);

                tab.SetHold(true);
                await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);

                Assert.True(bar.IsVisible);
                Assert.Equal(top, page.TranslatePoint(default, window).Y, 1.0);
                Assert.Equal(top + page.ActualHeight, bar.TranslatePoint(default, window).Y, 1.0);
                Assert.True(page.ActualHeight < height);

                tab.SetHold(false);
                await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
                Assert.False(bar.IsVisible);
                Assert.Equal(height, page.ActualHeight, 1.0);
            }
            finally
            {
                window.CloseFromViewModel();
            }
        }
    });

    private static IEnumerable<FrameworkElement> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement element)
            {
                yield return element;
            }

            foreach (FrameworkElement nested in Descendants(child))
            {
                yield return nested;
            }
        }
    }

    [Fact]
    public Task The_panel_opened_longest_ago_closes_and_widening_the_window_brings_nothing_back_but_the_widths() => ui.RunAsync(async () =>
    {
        using AppViewModel app = NewApp(out RecentStore recent);
        using (recent)
        {
            WindowViewModel model = app.NewWindow();
            MainWindow window = Show(app, model, 800);
            try
            {
                model.IsActivityPanelOpen = true;
                window.UpdateLayout();
                model.IsProblemsPanelOpen = true;
                window.UpdateLayout();
                model.IsInboxPanelOpen = true;
                window.UpdateLayout();

                Assert.False(model.IsActivityPanelOpen, "Activity was opened first, so it closes");
                Assert.True(model.IsProblemsPanelOpen);
                Assert.True(model.IsInboxPanelOpen);
                double narrowProblems = window.ProblemsPane.ActualWidth;

                window.Width = 1800;
                window.UpdateLayout();

                Assert.False(model.IsActivityPanelOpen, "widening the window does not reopen what closed");
                Assert.Equal(340, window.ProblemsPane.ActualWidth);
                Assert.Equal(340, window.InboxPane.ActualWidth);
                Assert.True(narrowProblems < 340);
            }
            finally
            {
                window.CloseFromViewModel(); // Close() only asks the view model
                Assert.False(window.IsVisible);
            }
        }

        await Task.CompletedTask;
    });

    [Fact]
    public Task The_folder_tree_gives_way_first_and_comes_back_at_the_width_the_person_gave_it() => ui.RunAsync(async () =>
    {
        string root = Path.Combine(_dir, "ws");
        Directory.CreateDirectory(root);
        using AppViewModel app = NewApp(out RecentStore recent);
        using (recent)
        {
            WindowViewModel model = app.NewWindow();
            await model.OpenFolderAsync(root);
            MainWindow window = Show(app, model, 1400);
            try
            {
                window.UpdateLayout();
                double wide = window.SidebarColumn.ActualWidth;
                Assert.Equal(260, wide);

                window.Width = 760;
                window.UpdateLayout();
                model.IsActivityPanelOpen = true;
                window.UpdateLayout();

                Assert.True(window.SidebarColumn.ActualWidth < 260, "the tree is narrower while the panel needs the room");
                Assert.True(window.SidebarColumn.ActualWidth >= 140 - 0.5);
                Assert.True(DocumentWidth(window) >= 320 - 0.5, $"document {DocumentWidth(window)}");

                window.Width = 1400;
                window.UpdateLayout();
                Assert.Equal(260, window.SidebarColumn.ActualWidth);
            }
            finally
            {
                window.CloseFromViewModel(); // Close() only asks the view model
                Assert.False(window.IsVisible);
            }
        }

        await Task.CompletedTask;
    });

    [Fact]
    public Task The_folder_tree_can_be_made_wider_and_keeps_that_width() => ui.RunAsync(async () =>
    {
        string root = Path.Combine(_dir, "ws");
        Directory.CreateDirectory(root);
        using AppViewModel app = NewApp(out RecentStore recent);
        using (recent)
        {
            WindowViewModel model = app.NewWindow();
            await model.OpenFolderAsync(root);
            MainWindow window = Show(app, model, 1400);
            try
            {
                // 300 fits beside the Activity panel on every screen: Windows keeps a window no wider than its screen, and a CI
                // runner's is 1024 wide (there a tree of 400 rightly gives way to the document).
                window.SidebarColumn.Width = new GridLength(300); // what the splitter does, by mouse or arrow keys
                window.UpdateLayout();
                Assert.Equal(300, window.SidebarColumn.ActualWidth);

                model.IsActivityPanelOpen = true;
                window.UpdateLayout();
                Assert.Equal(300, window.SidebarColumn.ActualWidth);

                window.Width = 760;
                window.UpdateLayout();
                Assert.True(window.SidebarColumn.ActualWidth < 300);
                window.Width = 1400;
                window.UpdateLayout();
                Assert.Equal(300, window.SidebarColumn.ActualWidth);

                window.SidebarColumn.Width = new GridLength(5000); // never past what the document can spare
                window.UpdateLayout();
                Assert.True(DocumentWidth(window) >= 320 - 0.5, $"document {DocumentWidth(window)}");
            }
            finally
            {
                window.CloseFromViewModel(); // Close() only asks the view model
                Assert.False(window.IsVisible);
            }
        }
    });

    [Fact]
    public Task Switching_to_a_tab_with_its_history_open_closes_no_panel_of_the_window() => ui.RunAsync(async () =>
    {
        using AppViewModel app = NewApp(out RecentStore recent);
        using (recent)
        {
            WindowViewModel model = app.NewWindow();
            DocumentTabViewModel withHistory = model.NewDocument();
            DocumentTabViewModel other = model.NewDocument();
            MainWindow window = Show(app, model, 700);
            try
            {
                model.ActiveTab = withHistory;
                withHistory.HistoryPanel.Open();
                window.UpdateLayout();
                Assert.True(withHistory.IsHistoryPanelOpen);
                model.ActiveTab = other;
                model.IsActivityPanelOpen = true;
                window.UpdateLayout();

                model.ActiveTab = withHistory;
                window.UpdateLayout();

                Assert.True(model.IsActivityPanelOpen);
                Assert.False(withHistory.IsHistoryPanelOpen);
            }
            finally
            {
                window.CloseFromViewModel(); // Close() only asks the view model
                Assert.False(window.IsVisible);
            }
        }

        await Task.CompletedTask;
    });
}
