using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Xml.Linq;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.Core.Watching;
using Folio.ViewModels;
using Folio.ViewModels.Activity;
using Folio.ViewModels.Commands;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The Activity panel (folio-d64.3.2, ADR 0835) bound to a real window's feed on the test UI thread with the real WPF dispatcher
/// (no WebView2): a named pane with named, ordered rows and actions, the filter, the Follow switch, Close; its brushes in every
/// Fluent theme; and the menu and window structure read from the XAML. The window is off-screen and never activated; no input is sent.
/// </summary>
public sealed class ActivityPanelTests(WpfUiThread ui) : IDisposable
{
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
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

    private static string RepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Folio.slnx")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? throw new InvalidOperationException("Folio.slnx not found above the test folder.");
    }

    private static string? AutomationId(XElement e) =>
        e.Attributes().FirstOrDefault(a => a.Name.LocalName == "AutomationProperties.AutomationId")?.Value;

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
            string[] missing = [.. ActivityPanel.ThemeResourceKeys.Where(k => !fluent.Contains(k))];
            Assert.True(missing.Length == 0, $"Fluent.{theme} lacks: {string.Join(", ", missing)}");
        });
    }

    [Fact]
    public Task The_panel_is_a_named_pane_with_ordered_named_rows_and_the_actions_work_through_UI_Automation() => ui.RunAsync(async () =>
    {
        Directory.CreateDirectory(_dir);
        string root = Path.Combine(_dir, "ws");
        Directory.CreateDirectory(root);
        string older = Path.Combine(root, "older.md");
        string newer = Path.Combine(root, "docs", "newer.md");
        Directory.CreateDirectory(Path.GetDirectoryName(newer)!);
        File.WriteAllText(older, "# older\n");
        File.WriteAllText(newer, "# newer\n");
        AppPaths paths = AppPaths.Resolve(Path.Combine(_dir, "data"), _ => null, _ => Path.Combine(_dir, "data"));
        using var recent = new RecentStore(paths);
        using var app = new AppViewModel(new NoDialogs(), new WpfUiDispatcher(ui.Dispatcher), new NullClipboard(), new FixedTheme(), new NoWindows(), recent);
        WindowViewModel window = app.NewWindow();
        await window.OpenFolderAsync(root);
        ActivityFeedViewModel feed = window.ActivityFeed;
        DateTimeOffset now = DateTimeOffset.UtcNow;
        feed.OnFolderChange(new FolderEntryChange(now.AddSeconds(-30), PathPolicy.Normalize(root), older, FolderEntryChangeKind.Changed, false, Length: 8));
        feed.OnFolderChange(new FolderEntryChange(now, PathPolicy.Normalize(root), newer, FolderEntryChangeKind.Created, false, Length: 2048));
        for (int i = 0; i < 300 && feed.Rows.Count < 2; i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken); // new rows appear on the feed's 250 ms re-order timer
        }

        var panel = new ActivityPanel { DataContext = feed };
        var host = TestWindows.MakeNonActivating(new Window { Width = 340, Height = 600, Content = panel });
        host.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.Light.xaml", UriKind.Absolute),
        });
        host.Show();
        try
        {
            host.UpdateLayout();
            var peer = (FrameworkElementAutomationPeer)UIElementAutomationPeer.CreatePeerForElement(panel);
            Assert.Equal(("ActivityPanel", AutomationControlType.Pane, "Activity"), (peer.GetAutomationId(), peer.GetAutomationControlType(), peer.GetName()));

            Dictionary<string, FrameworkElement> parts = Index(panel);
            foreach (string id in new[] { "ActivityClose", "ActivityFollow", "ActivityFilter", "ActivityList" })
            {
                Assert.True(parts.ContainsKey(id), $"no element named {id}");
            }

            var list = (ListBox)parts["ActivityList"];
            Assert.Equal("Changed files, newest first", AutomationProperties.GetName(list));
            Assert.Equal(["newer.md", "older.md"], feed.Rows.Select(r => r.Name)); // newest first
            Assert.Equal(2, list.Items.Count);
            var first = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);
            Assert.Equal(feed.Rows[0].AccessibleName, AutomationProperties.GetName(first));
            Assert.StartsWith("newer.md, docs, Created", AutomationProperties.GetName(first), StringComparison.Ordinal);
            Assert.False(parts.ContainsKey("ActivityEmpty") && parts["ActivityEmpty"].IsVisible);
            Assert.Contains("Not open", AutomationProperties.GetHelpText(first), StringComparison.Ordinal); // the unopened-file note

            // The Follow switch is the model's switch.
            var follow = (CheckBox)parts["ActivityFollow"];
            Assert.False(follow.IsChecked);
            var toggle = (IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(follow).GetPattern(PatternInterface.Toggle);
            toggle.Toggle();
            Assert.True(feed.Follow.IsOn);
            toggle.Toggle();
            Assert.False(feed.Follow.IsOn);

            // The filter narrows the rows and an empty result says so.
            var filter = (TextBox)parts["ActivityFilter"];
            filter.Text = "older";
            Assert.Equal(["older.md"], feed.Rows.Select(r => r.Name));
            filter.Text = "nothing-matches";
            host.UpdateLayout();
            Assert.Equal("No changed file matches the filter.", ((TextBlock)Index(panel)["ActivityEmpty"]).Text);
            Assert.True(Index(panel)["ActivityEmpty"].IsVisible);
            filter.Text = string.Empty;
            host.UpdateLayout();
            Assert.Equal(2, feed.Rows.Count);

            // Open, through UI Automation as a screen reader would: the file opens in a tab of the window.
            list = (ListBox)Index(panel)["ActivityList"];
            var item = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(1); // older.md
            Button open = FindByAutomationId<Button>(item, "ActivityOpen");
            Assert.Equal("Open older.md", AutomationProperties.GetName(open));
            ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(open).GetPattern(PatternInterface.Invoke)).Invoke();
            for (int i = 0; i < 300 && window.Tabs.Count == 0; i++)
            {
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }

            Assert.Equal(older, Assert.Single(window.Tabs).FilePath, ignoreCase: true);

            // Close raises the panel's request; the window decides.
            int closes = 0;
            panel.CloseRequested += (_, _) => closes++;
            ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(parts["ActivityClose"]).GetPattern(PatternInterface.Invoke)).Invoke();
            for (int i = 0; i < 200 && closes == 0; i++)
            {
                await Task.Delay(10, TestContext.Current.CancellationToken); // Invoke clicks through the dispatcher
            }

            Assert.Equal(1, closes);
            // Focus Next Region skips a panel that is not shown; giving the keyboard to a shown one needs an active window (not
            // available here by design: nothing in this suite takes the foreground), so that is left to the UI test.
            panel.Visibility = Visibility.Collapsed;
            Assert.False(panel.FocusList());
        }
        finally
        {
            host.Close();
        }
    });

    private static T FindByAutomationId<T>(DependencyObject root, string id)
        where T : FrameworkElement
    {
        var queue = new Queue<DependencyObject>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            DependencyObject node = queue.Dequeue();
            if (node is T match && AutomationProperties.GetAutomationId(match) == id)
            {
                return match;
            }

            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(node); i++)
            {
                queue.Enqueue(System.Windows.Media.VisualTreeHelper.GetChild(node, i));
            }
        }

        throw new InvalidOperationException($"no {typeof(T).Name} named {id}");
    }

    [Fact]
    public void The_View_and_Changes_menus_and_the_window_carry_the_panel_the_menu_items_and_the_key_is_recorded()
    {
        XDocument main = XDocument.Load(Path.Combine(RepoRoot(), "src", "Folio.App.Wpf", "MainWindow.xaml"));
        // The panel is in View; Follow Changes moved to the Changes menu in folio-tdo.
        var items = main.Descendants(Wpf + "MenuItem")
            .Where(m => (string?)m.Attribute("Header") is "_View" or "_Changes")
            .SelectMany(m => m.Elements(Wpf + "MenuItem"))
            .Where(m => m.Attribute("Tag") is not null) // submenus (Folder Tree, Watch This File) have none
            .ToDictionary(m => (string)m.Attribute("Tag")!, m => m);
        Assert.Equal("_View", (string?)items[CommandIds.ViewActivity].Parent!.Attribute("Header"));
        Assert.Equal("_Changes", (string?)items[CommandIds.ViewFollowChanges].Parent!.Attribute("Header"));

        Assert.Equal("_Activity", (string)items[CommandIds.ViewActivity].Attribute("Header")!);
        Assert.Equal("_Follow Changes", (string)items[CommandIds.ViewFollowChanges].Attribute("Header")!);
        Assert.Contains("Window.IsActivityPanelOpen", (string)items[CommandIds.ViewActivity].Attribute("IsChecked")!, StringComparison.Ordinal);
        Assert.Contains("Follow.IsOn", (string)items[CommandIds.ViewFollowChanges].Attribute("IsChecked")!, StringComparison.Ordinal);

        // The panel sits in the window's own column right of the document area, bound to the window's feed, shown with the setting.
        XElement panel = main.Descendants().Single(e => e.Name.LocalName == "ActivityPanel");
        Assert.Equal("4", (string)panel.Attribute("Grid.Column")!);
        Assert.Contains("Window.ActivityFeed", (string)panel.Attribute("DataContext")!, StringComparison.Ordinal);
        Assert.Contains("IsActivityPanelOpen", (string)panel.Attribute("Visibility")!, StringComparison.Ordinal);
        // Seven columns since the Comments panel (folio-d64.6) is right of the document and the Problems panel (folio-d64.10) sits between Activity and the Inbox, which keeps the right-most one:
        // sidebar, splitter, document, Comments, Activity, Problems, Inbox.
        Assert.Equal(7, panel.Parent!.Element(Wpf + "Grid.ColumnDefinitions")!.Elements().Count());
        Assert.Equal("3", (string)main.Descendants().Single(e => e.Name.LocalName == "CommentsPanel").Attribute("Grid.Column")!);
        Assert.Equal("6", (string)main.Descendants().Single(e => e.Name.LocalName == "InboxPanel").Attribute("Grid.Column")!);
    }

    [Fact]
    public void The_panel_names_every_control_and_keeps_the_row_buttons_out_of_the_tab_order()
    {
        XDocument doc = XDocument.Load(Path.Combine(RepoRoot(), "src", "Folio.App.Wpf", "Controls", "ActivityPanel.xaml"));
        XElement[] ids = [.. doc.Descendants().Where(e => AutomationId(e) is not null)];
        Assert.Contains(ids, e => AutomationId(e) == "ActivityPanel");
        Assert.Contains(ids, e => AutomationId(e) == "ActivityEmpty");

        // Every button and the filter have a UI Automation name (their content, or an explicit one).
        foreach (XElement e in doc.Descendants().Where(e => e.Name.LocalName is "Button" or "TextBox" or "CheckBox"))
        {
            bool named = e.Attributes().Any(a => a.Name.LocalName == "AutomationProperties.Name") || e.Elements().Any(c => c.Name.LocalName == "AutomationProperties.Name")
                         || e.Attribute("Content") is not null;
            Assert.True(named, $"{e.Name.LocalName} {AutomationId(e)} has no accessible name");
        }

        // Tab walks the list once, not two buttons per file: the row buttons are for the mouse and for screen readers.
        XElement rowButton = doc.Descendants(Wpf + "Style").Single(s => (string?)s.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml")) == "RowButton");
        Assert.Contains(rowButton.Elements(Wpf + "Setter"), s => (string?)s.Attribute("Property") == "IsTabStop" && (string?)s.Attribute("Value") == "False");
    }
}
