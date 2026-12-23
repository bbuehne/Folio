using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Xml.Linq;
using Folio.App.Wpf.Controls;
using Folio.Core.Changes;
using Folio.ViewModels;
using Folio.ViewModels.Commands;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The watch mode chrome (folio-q81.2, ADR 0838): the tab's right-click submenu (three checkable items, the current one checked,
/// a click sets the mode of the right-clicked tab), and the structure of the tab header marks, the status bar item and the Changes
/// menu in MainWindow.xaml (ids, bindings to the view model, commands that exist in the registry).
/// </summary>
public sealed class WatchModeChromeTests
{
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void The_tab_menu_has_a_Watch_for_changes_submenu_with_the_current_mode_checked_and_a_click_sets_it()
    {
        Sta.Run(() =>
        {
            using var t = new TestAppViewModel();
            WindowViewModel window = t.App.NewWindow();
            DocumentTabViewModel first = window.NewDocument();
            DocumentTabViewModel second = window.NewDocument();
            var menu = new ContextMenu();
            TabContextMenu.Populate(menu, first);

            MenuItem watch = menu.Items.OfType<MenuItem>().Single(i => AutomationProperties.GetAutomationId(i) == "TabMenu_WatchMode");
            Assert.Equal("_Watch for changes", watch.Header);
            MenuItem[] items = watch.Items.OfType<MenuItem>().ToArray();
            Assert.Equal(["TabMenu_WatchMode_Live", "TabMenu_WatchMode_Monitored", "TabMenu_WatchMode_Static"],
                items.Select(AutomationProperties.GetAutomationId));
            Assert.Equal(["_Live", "_Monitored", "_Static"], items.Select(i => (string)i.Header));
            Assert.Equal([true, false, false], items.Select(i => i.IsChecked)); // a new tab is Live
            Assert.All(items, i => Assert.False(string.IsNullOrEmpty(AutomationProperties.GetHelpText(i))));

            // What a click runs (the FlaUI test clicks for real): Static, for the right-clicked tab only.
            Assert.True(items[2].Command.CanExecute(items[2].CommandParameter));
            items[2].Command.Execute(items[2].CommandParameter);
            Assert.Equal(WatchMode.Static, first.WatchMode);
            Assert.NotEqual(WatchMode.Static, second.WatchMode);

            TabContextMenu.Populate(menu, first); // rebuilt on each open: now Static is checked
            watch = menu.Items.OfType<MenuItem>().Single(i => AutomationProperties.GetAutomationId(i) == "TabMenu_WatchMode");
            Assert.Equal([false, false, true], watch.Items.OfType<MenuItem>().Select(i => i.IsChecked));
        });
    }

    [Fact]
    public void The_Changes_menu_submenu_uses_the_three_registry_commands()
    {
        Sta.Run(() =>
        {
            using var t = new TestAppViewModel();
            // In the Changes menu since folio-tdo (it was View > Watch for Changes).
            XElement changes = XDocument.Load(MainWindowPath()).Descendants(Wpf + "MenuItem").Single(m => (string?)m.Attribute("Header") == "_Changes");
            XElement sub = changes.Elements(Wpf + "MenuItem").Single(m => (string?)m.Attribute("Header") == "_Watch This File");
            Assert.Equal("Menu_Changes_WatchMode", AutomationId(sub));
            XElement[] items = sub.Elements(Wpf + "MenuItem").ToArray();
            Assert.Equal([CommandIds.ViewWatchLive, CommandIds.ViewWatchMonitored, CommandIds.ViewWatchStatic], items.Select(i => (string)i.Attribute("Tag")!));
            foreach (XElement item in items)
            {
                Assert.True(t.App.Commands.TryGet((string)item.Attribute("Tag")!, out _));
                Assert.Contains("Window.ActiveTab.WatchMode", (string)item.Attribute("IsChecked")!, StringComparison.Ordinal);
            }
        });
    }

    [Fact]
    public void The_tab_header_has_the_Monitored_dot_and_the_mode_icon_bound_to_the_view_model()
    {
        XElement dot = Find("Tab_WatchModeDot");
        Assert.Contains("ExternalChange.HasNewerVersionOnDisk", (string)dot.Attribute("Visibility")!, StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty((string?)dot.Attribute("AutomationProperties.Name")));
        Assert.False(string.IsNullOrEmpty((string?)dot.Attribute("AutomationProperties.HelpText")));

        XElement icon = Find("Tab_WatchModeIcon");
        Assert.Contains("WatchModeAccessibleName", (string)icon.Attribute("AutomationProperties.Name")!, StringComparison.Ordinal);
        Assert.Contains("WatchModeDescription", (string)icon.Attribute("ToolTip")!, StringComparison.Ordinal);
        XElement[] triggers = XDocument.Load(MainWindowPath()).Descendants(Wpf + "DataTrigger")
            .Where(d => ((string?)d.Attribute("Binding"))?.Contains("WatchModeDiffersFromDefault", StringComparison.Ordinal) == true).ToArray();
        Assert.Single(triggers); // the icon is shown only when the mode differs from the default
    }

    [Fact]
    public void Hold_Updates_is_a_checked_item_of_the_Changes_menu_and_a_held_tab_shows_the_pause_icon_and_its_bar_below_the_page()
    {
        Sta.Run(() =>
        {
            using var t = new TestAppViewModel();
            // By its command: the window gives every such item the command's id as its automation id.
            XElement item = Assert.Single(XDocument.Load(MainWindowPath()).Descendants(Wpf + "MenuItem"), m => (string?)m.Attribute("Tag") == CommandIds.ViewHoldUpdates);
            Assert.EndsWith("Changes", (string?)item.Parent!.Attribute("Header"), StringComparison.Ordinal);
            Assert.True(t.App.Commands.TryGet(CommandIds.ViewHoldUpdates, out _));
            Assert.Contains("Window.ActiveTab.IsOnHold", (string)item.Attribute("IsChecked")!, StringComparison.Ordinal);

            XDocument window = XDocument.Load(MainWindowPath());
            XElement[] triggers = [.. window.Descendants(Wpf + "DataTrigger").Where(d => (string?)d.Attribute("Binding") == "{Binding IsOnHold}")];
            XElement icon = Assert.Single(triggers, d => d.Elements().Any(s => (string?)s.Attribute("TargetName") == "WatchModeIcon"));
            Assert.Empty(icon.ElementsAfterSelf(Wpf + "DataTrigger")); // the last one: it wins over the sync glyph of Live
            Assert.Contains(icon.Elements(), s => (string?)s.Attribute("Property") == "Visibility" && (string?)s.Attribute("Value") == "Visible");

            // The bar's place comes from its style: a value set on the element itself would win over the trigger.
            XElement banner = window.Descendants().Single(e => e.Name.LocalName == "ExternalChangeBanner");
            Assert.Null(banner.Attribute("DockPanel.Dock"));
            XElement dock = Assert.Single(triggers, d => d.Elements().Any(s => (string?)s.Attribute("Property") == "DockPanel.Dock"));
            Assert.Equal("Bottom", (string?)dock.Elements().Single().Attribute("Value"));
            Assert.Contains(banner, dock.Ancestors());
        });
    }

    [Fact]
    public void The_status_bar_item_has_a_name_with_the_value_and_a_description()
    {
        XElement item = Find("StatusBar_WatchMode");
        Assert.Equal("Button", item.Name.LocalName);
        Assert.Contains("WatchModeAccessibleName", (string)item.Attribute("AutomationProperties.Name")!, StringComparison.Ordinal);
        Assert.Contains("WatchModeDescription", (string)item.Attribute("AutomationProperties.HelpText")!, StringComparison.Ordinal);
        Assert.Contains("WatchModeLabel", (string)item.Attribute("Content")!, StringComparison.Ordinal);
    }

    private static XElement Find(string id) =>
        XDocument.Load(MainWindowPath()).Descendants().Single(e => AutomationId(e) == id);

    private static string? AutomationId(XElement e) => (string?)e.Attribute("AutomationProperties.AutomationId");

    private static string MainWindowPath()
    {
        string dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Folio.slnx")))
        {
            dir = Path.GetDirectoryName(dir)!;
        }

        return Path.Combine(dir!, "src", "Folio.App.Wpf", "MainWindow.xaml");
    }
}
