using System.Xml.Linq;

namespace Folio.App.Wpf.Tests;

/// <summary>Git status in the window (folio-d64.7, ADR 0873): words for screen readers beside every short sign, and no meaning by colour.</summary>
public sealed class GitStatusChromeTests
{
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    [Fact]
    public void The_status_bar_item_is_a_word_with_a_sentence_behind_it_and_hidden_without_a_repository()
    {
        XElement item = Load("MainWindow.xaml").Descendants(Wpf + "TextBlock").Single(e => Attached(e, "AutomationProperties.AutomationId") == "StatusGit");
        Assert.Equal("{Binding GitStatusText}", (string?)item.Attribute("Text"));
        Assert.Equal("{Binding GitStatusDescription}", (string?)item.Attribute("ToolTip"));
        Assert.Equal("{Binding GitStatusDescription}", Attached(item, "AutomationProperties.Name"));
        Assert.Contains("GitStatusText", (string?)item.Attribute("Visibility"), StringComparison.Ordinal);
        Assert.Null(Attached(item, "LiveAnnounce.Setting")); // it changes while an agent writes
        Assert.Null(item.Attribute("Foreground"));
    }

    [Fact]
    public void The_trees_mark_is_text_in_the_rows_own_colour_and_the_row_says_it_in_words()
    {
        XElement mark = Load("MainWindow.xaml").Descendants(Wpf + "TextBlock").Single(e => Attached(e, "AutomationProperties.AutomationId") == "WorkspaceGitMark");
        Assert.Equal("{Binding GitMark}", (string?)mark.Attribute("Text"));
        Assert.Contains("GitMark", (string?)mark.Attribute("Visibility"), StringComparison.Ordinal);
        Assert.Null(mark.Attribute("Foreground"));
        Assert.Equal("{Binding AccessibleName}", Attached(mark.Parent!, "AutomationProperties.Name"));
        Assert.Equal("{Binding ToolTipText}", (string?)mark.Parent!.Attribute("ToolTip"));
    }

    [Fact]
    public void The_setting_is_a_switch_in_its_own_group_of_the_files_page()
    {
        XElement card = Load(Path.Combine("Settings", "SettingsWindow.xaml")).Descendants()
            .Single(e => e.Name.LocalName == "SettingCard" && ((string?)e.Attribute("Row"))?.Contains("git.status", StringComparison.Ordinal) == true);
        XElement box = card.Elements(Wpf + "CheckBox").Single();
        Assert.Equal("Setting_GitStatus", Attached(box, "AutomationProperties.AutomationId"));
        Assert.Contains("ShowGitStatus", (string?)box.Attribute("IsChecked"), StringComparison.Ordinal);
        Assert.Contains("files.git", (string?)card.Parent!.Elements().First().Attribute("Text"), StringComparison.Ordinal);
    }

    private static XDocument Load(string file)
    {
        string? folder = AppContext.BaseDirectory;
        while (folder is not null && !File.Exists(Path.Combine(folder, "Folio.slnx")))
        {
            folder = Path.GetDirectoryName(folder);
        }

        return XDocument.Load(Path.Combine(folder ?? throw new InvalidOperationException("Folio.slnx not found above the test folder."), "src", "Folio.App.Wpf", file));
    }

    private static string? Attached(XElement element, string name) => element.Attributes().SingleOrDefault(a => a.Name.LocalName == name)?.Value;
}
