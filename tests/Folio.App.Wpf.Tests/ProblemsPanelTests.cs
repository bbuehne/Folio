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
using Folio.ViewModels;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Links;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The Problems panel (folio-d64.10, ADR 0845) without a window: the control bound to a real window view model's panel on the test UI
/// thread (laid out by Measure and Arrange, never shown), its UI Automation names, its brushes in every Fluent theme, and the menu and
/// window structure read from the XAML. Nothing is activated and no input is sent.
/// </summary>
public sealed class ProblemsPanelTests(WpfUiThread ui) : IDisposable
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

    private static T Find<T>(DependencyObject root, string automationId)
        where T : FrameworkElement
    {
        var queue = new Queue<DependencyObject>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            DependencyObject node = queue.Dequeue();
            if (node is T match && AutomationProperties.GetAutomationId(match) == automationId)
            {
                return match;
            }

            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < count; i++)
            {
                queue.Enqueue(System.Windows.Media.VisualTreeHelper.GetChild(node, i));
            }

            foreach (object child in LogicalTreeHelper.GetChildren(node))
            {
                if (child is DependencyObject d && count == 0)
                {
                    queue.Enqueue(d);
                }
            }
        }

        throw new InvalidOperationException($"no {typeof(T).Name} named {automationId}");
    }

    private static void Layout(FrameworkElement element)
    {
        element.Measure(new Size(340, 600));
        element.Arrange(new Rect(0, 0, 340, 600));
        element.UpdateLayout();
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
            string[] missing = [.. ProblemsPanel.ThemeResourceKeys.Where(k => !fluent.Contains(k))];
            Assert.True(missing.Length == 0, $"Fluent.{theme} lacks: {string.Join(", ", missing)}");
        });
    }

    [Fact]
    public Task The_panel_is_a_named_pane_whose_rows_are_named_and_open_the_file() => ui.RunAsync(async () =>
    {
        string root = Path.Combine(_dir, "ws");
        Directory.CreateDirectory(Path.Combine(root, "docs"));
        File.WriteAllText(Path.Combine(root, "docs", "index.md"), "# Index\n\nSee [gone](gone.md) and [guide](../guide.md).\n");
        File.WriteAllText(Path.Combine(root, "guide.md"), "# Guide\n");
        AppPaths paths = AppPaths.Resolve(Path.Combine(_dir, "data"), _ => null, _ => Path.Combine(_dir, "data"));
        using var recent = new RecentStore(paths);
        using var app = new AppViewModel(new NoDialogs(), new WpfUiDispatcher(ui.Dispatcher), new NullClipboard(), new FixedTheme(), new NoWindows(), recent);
        WindowViewModel window = app.NewWindow();
        await window.OpenFolderAsync(root);
        window.ToggleProblemsPanel();
        ProblemsPanelViewModel model = window.Problems;
        for (int i = 0; i < 500 && model.Problems.Count == 0; i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken); // the index runs on the pool; rows arrive through the dispatcher
        }

        var panel = new ProblemsPanel { DataContext = model };
        panel.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.Light.xaml", UriKind.Absolute),
        });
        Layout(panel);

        var peer = (FrameworkElementAutomationPeer)UIElementAutomationPeer.CreatePeerForElement(panel);
        Assert.Equal(("ProblemsPanel", AutomationControlType.Pane, "Problems"), (peer.GetAutomationId(), peer.GetAutomationControlType(), peer.GetName()));

        var list = Find<ListBox>(panel, "ProblemsList");
        Assert.Equal("Problems by file and line", AutomationProperties.GetName(list));
        ProblemRowViewModel row = Assert.Single(model.Problems);
        var item = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);
        Assert.Equal("index.md, docs, line 3: Broken link: File not found: gone.md", AutomationProperties.GetName(item));
        Assert.Equal(row.AccessibleName, AutomationProperties.GetName(item));
        Assert.Equal("Problems (1)", AutomationProperties.GetName(Find<TabItem>(panel, "ProblemsTab")));
        Assert.Equal(model.ProblemsSummary, Find<TextBlock>(panel, "ProblemsSummary").Text);

        // The shown section follows the model, and the model follows the tab the user picks.
        model.Section = LinksSection.Backlinks;
        Layout(panel);
        var backlinksTab = Find<TabItem>(panel, "BacklinksTab");
        Assert.True(backlinksTab.IsSelected);
        Find<TabItem>(panel, "ProblemsTab").IsSelected = true;
        Assert.Equal(LinksSection.Problems, model.Section);

        // Opening the row opens its file in the window, as Enter or a double click does.
        await row.OpenCommand.ExecuteAsync(null);
        Assert.Equal(Path.Combine(root, "docs", "index.md"), Assert.Single(window.Tabs).FilePath, ignoreCase: true);
        Assert.Equal(3, window.Tabs[0].PendingRevealLine);

        // Close raises the panel's request; the window decides. Focus Next Region skips a panel that is not shown.
        int closes = 0;
        panel.CloseRequested += (_, _) => closes++;
        ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(Find<Button>(panel, "ProblemsClose")).GetPattern(PatternInterface.Invoke)).Invoke();
        for (int i = 0; i < 200 && closes == 0; i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken); // Invoke clicks through the dispatcher
        }

        Assert.Equal(1, closes);
        Assert.False(panel.FocusList()); // never shown in a window
    });

    [Fact]
    public void The_View_menu_and_the_window_carry_the_panel_and_its_item()
    {
        XDocument main = XDocument.Load(Path.Combine(RepoRoot(), "src", "Folio.App.Wpf", "MainWindow.xaml"));
        XElement view = main.Descendants(Wpf + "MenuItem").Single(m => (string?)m.Attribute("Header") == "_View");
        XElement item = view.Elements(Wpf + "MenuItem").Single(m => (string?)m.Attribute("Tag") == CommandIds.ViewProblems);
        Assert.Equal("Problems and Bac_klinks", (string)item.Attribute("Header")!); // access keys reassigned in folio-tdo
        Assert.Contains("Window.IsProblemsPanelOpen", (string)item.Attribute("IsChecked")!, StringComparison.Ordinal);

        XElement panel = main.Descendants().Single(e => e.Name.LocalName == "ProblemsPanel");
        Assert.Equal("5", (string)panel.Attribute("Grid.Column")!); // one further since the Comments panel (ADR 0869)
        Assert.Contains("Window.Problems", (string)panel.Attribute("DataContext")!, StringComparison.Ordinal);
        Assert.Contains("IsProblemsPanelOpen", (string)panel.Attribute("Visibility")!, StringComparison.Ordinal);
        // In the element tree after the Activity panel and before the Inbox, so Tab and F6 reach it in drawn order.
        List<string> order = [.. panel.Parent!.Elements().Select(e => e.Name.LocalName).Where(n => n is "ActivityPanel" or "ProblemsPanel" or "InboxPanel")];
        Assert.Equal(["ActivityPanel", "ProblemsPanel", "InboxPanel"], order);
    }

    [Fact]
    public void The_panel_names_every_control()
    {
        XDocument doc = XDocument.Load(Path.Combine(RepoRoot(), "src", "Folio.App.Wpf", "Controls", "ProblemsPanel.xaml"));
        string[] ids = [.. doc.Descendants().Select(AutomationId).OfType<string>()];
        foreach (string id in new[] { "ProblemsPanel", "ProblemsClose", "ProblemsStatus", "ProblemsSections", "ProblemsTab", "ProblemsSummary", "ProblemsList", "BacklinksTab", "BacklinksSummary", "BacklinksList" })
        {
            Assert.Contains(id, ids);
        }

        foreach (XElement e in doc.Descendants().Where(e => e.Name.LocalName is "Button" or "ListBox" or "TabItem" or "TabControl"))
        {
            Assert.True(e.Attributes().Any(a => a.Name.LocalName == "AutomationProperties.Name"), $"{e.Name.LocalName} {AutomationId(e)} has no accessible name");
        }
    }
}
