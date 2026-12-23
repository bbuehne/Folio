using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Xml.Linq;
using Folio.App.Wpf.Controls;
using Folio.Core.Help;
using Folio.Core.Integration;
using Folio.ViewModels.Session;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The menu bar as reorganised in folio-tdo (docs/design/menu-reorganisation.md, owner decisions q64-q66): the seven menus in
/// order, the commands in each in order, every command in the registry, the help documents the Help menu opens shipped in
/// the build output with every picture they show, and the first-run notice that replaced the Welcome window (ADR 0731
/// amendment) loaded without a window.
/// </summary>
public sealed partial class MenuStructureTests
{
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    /// <summary>What each top-level menu holds, in order: a command id, a submenu id ("&gt;id"), or "|" for a separator.</summary>
    private static readonly (string Id, string Header, string[] Items)[] Expected =
    [
        ("Menu_File", "_File",
        [
            "file.new", "file.newWindow", "|",
            "file.open", "workspace.openFolder", ">Menu_File_OpenRecent", "|",
            "file.save", "file.saveAs", "file.saveAll", "file.revert", "encoding.reopenWith", "|",
            ">Menu_File_Export", "file.print", "|",
            "file.close", "workspace.closeFolder", "file.closeWindow", "|",
            "file.exit",
        ]),
        ("Menu_Edit", "_Edit",
        [
            "edit.undo", "edit.redo", "|",
            "edit.cut", "edit.copy", "edit.paste", "edit.selectAll", "|",
            "markdown.copyRichText", "file.copyPath", "|",
            "edit.addComment", "edit.copyOpenComments", "|",
            "search.find", "search.findNext", "search.findPrevious", "search.replace", "|",
            "search.findInFiles", "search.replaceInFiles",
        ]),
        ("Menu_View", "_View",
        [
            "view.raw", "view.rendered", "view.split", "view.cycle", "|",
            "view.toggleOutline", "view.history", "view.comments", "view.activity", "view.problems", "view.inbox", "|",
            "workspace.toggleSidebar", ">Menu_View_FolderTree", "|",
            "view.zoomIn", "view.zoomOut", "view.zoomReset", "|",
            "app.quickOpen", "view.showInPdf",
        ]),
        ("Menu_Changes", "_Changes",
        [
            ">Menu_Changes_WatchMode", "view.holdUpdates", "|",
            "view.followChanges", "view.followEnd", "|",
            "view.nextChange", "view.previousChange", "view.clearChangeMarks", "view.showWhatChanged", "view.showChangesSinceCommit",
        ]),
        ("Menu_Tools", "_Tools",
        [
            "app.commandPalette", "markdown.formatTable", ">Menu_Tools_Encoding", "|",
            "app.settings",
        ]),
        ("Menu_Window", "_Window",
        [
            "tab.next", "tab.previous", "window.focusNextRegion", "window.focusPreviousRegion", "|",
            "tab.moveLeft", "tab.moveRight", "tab.moveToNewWindow", "window.mergeAll",
        ]),
        ("Menu_Help", "_Help",
        [
            "help.userGuide", "help.keyboardShortcuts", "help.gettingStarted", "|",
            "app.checkForUpdates", "|",
            "help.about",
        ]),
    ];

    private static readonly (string Id, string[] Items)[] ExpectedSubmenus =
    [
        ("Menu_File_Export", ["file.exportHtml", "file.exportPdf"]),
        ("Menu_View_FolderTree", ["workspace.toggleHidden", "workspace.toggleIgnored", "workspace.toggleSupportedOnly"]),
        ("Menu_Changes_WatchMode", ["view.watchLive", "view.watchMonitored", "view.watchStatic"]),
        ("Menu_Tools_Encoding", ["encoding.change", "encoding.saveWith", "lineEnding.lf", "lineEnding.crlf"]),
    ];

    private static XElement MainMenu() =>
        XDocument.Load(Path.Combine(RepoRoot(), "src", "Folio.App.Wpf", "MainWindow.xaml"))
            .Descendants(Wpf + "Menu").Single(m => (string?)m.Attribute("AutomationProperties.AutomationId") == "MainMenu");

    private static string Describe(XElement e) => e.Name == Wpf + "Separator"
        ? "|"
        : (string?)e.Attribute("Tag") ?? ">" + (string?)e.Attribute("AutomationProperties.AutomationId");

    [Fact]
    public void The_menu_bar_is_File_Edit_View_Changes_Tools_Window_Help_with_each_command_in_its_place()
    {
        XElement[] tops = [.. MainMenu().Elements(Wpf + "MenuItem")];

        Assert.Equal(Expected.Select(m => m.Id), tops.Select(t => (string?)t.Attribute("AutomationProperties.AutomationId")));
        Assert.Equal(Expected.Select(m => m.Header), tops.Select(t => (string?)t.Attribute("Header")));
        for (int i = 0; i < Expected.Length; i++)
        {
            Assert.Equal(Expected[i].Items, tops[i].Elements().Where(e => e.Name == Wpf + "MenuItem" || e.Name == Wpf + "Separator").Select(Describe));
        }

        foreach ((string id, string[] items) in ExpectedSubmenus)
        {
            XElement sub = MainMenu().Descendants(Wpf + "MenuItem").Single(m => (string?)m.Attribute("AutomationProperties.AutomationId") == id);
            Assert.Equal(items, sub.Elements(Wpf + "MenuItem").Select(Describe));
        }
    }

    [Fact]
    public void Every_menu_command_is_registered_and_the_Welcome_command_is_gone()
    {
        Sta.Run(() =>
        {
            using var t = new TestAppViewModel();
            string[] tags = [.. MainMenu().Descendants(Wpf + "MenuItem").Select(m => (string?)m.Attribute("Tag")).OfType<string>()];
            Assert.All(tags, tag => Assert.True(t.App.Commands.TryGet(tag, out _), $"'{tag}' is not a registered command"));
            Assert.Equal(tags.Length, tags.Distinct(StringComparer.Ordinal).Count()); // each command has one place
            Assert.DoesNotContain("app.welcome", tags);
            Assert.False(t.App.Commands.TryGet("app.welcome", out _));
        });
    }

    [Fact]
    public void Exit_closes_File_Settings_closes_Tools_and_About_closes_Help()
    {
        Assert.Equal("file.exit", Expected[0].Items[^1]);
        Assert.Equal("app.settings", Expected.Single(m => m.Id == "Menu_Tools").Items[^1]);
        Assert.Equal("Menu_Help", Expected[^1].Id);
        Assert.Equal("help.about", Expected[^1].Items[^1]);
    }

    // ---- the help documents the Help menu opens ----

    [Theory]
    [InlineData(HelpDocuments.UserGuideFileName)]
    [InlineData(HelpDocuments.GettingStartedFileName)]
    public void The_help_documents_ship_in_the_build_output_with_every_picture_they_show(string fileName)
    {
        string shipped = Path.Combine(AppContext.BaseDirectory, HelpDocuments.FolderName, fileName);
        Assert.True(File.Exists(shipped), $"{shipped} is missing: list it in Folio.App.Wpf.csproj");
        Assert.Equal(File.ReadAllBytes(Path.Combine(RepoRoot(), "docs", fileName)), File.ReadAllBytes(shipped));

        string text = Code().Replace(File.ReadAllText(shipped), string.Empty); // an example in code is not a picture
        string[] missing =
        [
            .. PictureLink().Matches(text).Select(m => m.Groups[1].Value)
                .Where(link => !File.Exists(Path.Combine(AppContext.BaseDirectory, HelpDocuments.FolderName, link.Replace('/', Path.DirectorySeparatorChar)))),
        ];
        Assert.True(missing.Length == 0, $"Pictures {fileName} links but the build does not ship (add them to Folio.App.Wpf.csproj): {string.Join(", ", missing)}");
    }

    [GeneratedRegex(@"!\[[^\]]*\]\(([^)\s:]+)\)")]
    private static partial Regex PictureLink();

    [GeneratedRegex(@"```.*?```|`[^`\n]*`", RegexOptions.Singleline)]
    private static partial Regex Code();

    // ---- the first-run notice (ADR 0731 amendment) ----

    [Fact]
    public void The_first_run_notice_shows_its_button_and_tooltip_never_takes_focus_and_is_a_polite_live_region()
    {
        Sta.Run(() =>
        {
            var model = new RecoveryNoticeViewModel(_ => true, @"C:\logs");
            var banner = new RecoveryBanner { DataContext = model };
            Assert.Equal(Visibility.Collapsed, banner.Visibility);

            Assert.True(model.ShowFirstRun(
                new WelcomeInstallInfo(@"C:\Users\Ada\AppData\Local\FolioApp", @"C:\Users\Ada\AppData\Local\FolioApp\current\bin", "Folio", new Uri("https://github.com/bbuehne/Folio/releases"), Simulated: true),
                () => Task.CompletedTask));
            Pump();

            Assert.Equal(Visibility.Visible, banner.Visibility);
            Assert.False(banner.Focusable);
            Assert.False(banner.IsTabStop);
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(banner));
            Button details = Find<Button>(banner, "Recovery_ShowDetails");
            Assert.Equal("_Windows integration...", details.Content);
            Assert.Equal(model.DetailsToolTip, details.ToolTip);
            Assert.Equal(model.DetailsToolTip, AutomationProperties.GetHelpText(details));
            Assert.Contains("did not change your file associations", Find<TextBlock>(banner, "Recovery_Detail").Text, StringComparison.Ordinal);

            Find<Button>(banner, "Recovery_Dismiss").Command.Execute(null);
            Pump();
            Assert.Equal(Visibility.Collapsed, banner.Visibility);
        });
    }

    private static void Pump() =>
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

    private static T Find<T>(DependencyObject root, string automationId)
        where T : DependencyObject
    {
        T? Walk(DependencyObject node)
        {
            if (node is T match && AutomationProperties.GetAutomationId(node) == automationId)
            {
                return match;
            }

            foreach (object child in LogicalTreeHelper.GetChildren(node))
            {
                if (child is DependencyObject d && Walk(d) is { } found)
                {
                    return found;
                }
            }

            return null;
        }

        return Walk(root) ?? throw new InvalidOperationException($"No {typeof(T).Name} '{automationId}'.");
    }

    private static string RepoRoot()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "Folio.slnx"))) return d.FullName;
        }

        throw new InvalidOperationException("Folio.slnx not found above the test assembly.");
    }
}
