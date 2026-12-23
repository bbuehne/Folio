using System.Xml.Linq;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The shell's pieces of the lasting change marks (folio-d64.2.2, ADR 0834), read from the XAML so no window or WebView2 is
/// needed: the View menu items and their access keys, the status bar item, and the Settings card with its three choices.
/// </summary>
public sealed class ChangeMarksChromeTests
{
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    private static XDocument Load(string file) => XDocument.Load(Path.Combine(RepoRoot(), "src", "Folio.App.Wpf", file));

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

    [Fact]
    public void The_Changes_menu_has_the_change_commands_each_with_an_access_key()
    {
        // In the Changes menu since folio-tdo (they were in View).
        XElement changes = Load("MainWindow.xaml").Descendants(Wpf + "MenuItem").Single(m => (string?)m.Attribute("Header") == "_Changes");
        var items = changes.Elements(Wpf + "MenuItem").ToDictionary(m => (string?)m.Attribute("Tag") ?? "", m => (string)m.Attribute("Header")!);

        Assert.Equal("_Next Change", items["view.nextChange"]);
        Assert.Equal("_Previous Change", items["view.previousChange"]);
        Assert.Equal("_Clear Change Marks", items["view.clearChangeMarks"]);
        Assert.Equal("_Show What Changed", items["view.showWhatChanged"]); // ADR 0868
        Assert.Equal("Show Changes Since _Last Commit", items["view.showChangesSinceCommit"]); // ADR 0873
        string[] headers = [.. changes.Elements(Wpf + "MenuItem").Select(m => (string)m.Attribute("Header")!)];
        string[] keys = [.. headers.Select(h => h[(h.IndexOf('_', StringComparison.Ordinal) + 1)..][..1].ToUpperInvariant())];
        Assert.Equal(keys.Length, keys.Distinct().Count()); // the Changes menu's access keys are unique
    }

    [Fact]
    public void The_status_bar_item_is_named_for_screen_readers_and_hidden_without_marks()
    {
        XElement item = Load("MainWindow.xaml").Descendants(Wpf + "TextBlock").Single(e => AutomationId(e) == "StatusChangeMarks");

        Assert.Contains("ChangeMarksAccessibleName", (string)item.Attributes().Single(a => a.Name.LocalName == "AutomationProperties.Name"), StringComparison.Ordinal);
        Assert.Contains("ChangeMarksDisplay", (string)item.Attribute("Text")!, StringComparison.Ordinal);
        Assert.Contains("ChangeMarksDisplay", (string)item.Attribute("Visibility")!, StringComparison.Ordinal);
    }

    [Fact]
    public void The_status_bar_says_why_Show_What_Changed_shows_nothing_and_announces_it()
    {
        XElement item = Load("MainWindow.xaml").Descendants(Wpf + "TextBlock").Single(e => AutomationId(e) == "StatusWhatChanged");

        foreach (string attribute in new[] { "Text", "ToolTip", "Visibility" })
        {
            Assert.Contains("WhatChangedText", (string)item.Attribute(attribute)!, StringComparison.Ordinal);
        }

        Assert.Equal("Polite", (string)item.Attributes().Single(a => a.Name.LocalName == "LiveAnnounce.Setting"));
    }

    [Fact]
    public void The_settings_card_offers_the_three_modes_in_the_changes_group()
    {
        XDocument doc = Load(Path.Combine("Settings", "SettingsWindow.xaml"));
        XElement card = doc.Descendants().Single(e => e.Name.LocalName == "SettingCard" && ((string?)e.Attribute("Row"))?.Contains("editor.changeMarks", StringComparison.Ordinal) == true);
        string[] ids = [.. card.Descendants(Wpf + "RadioButton").Select(r => AutomationId(r)!)];

        Assert.Equal(["Setting_ChangeMarks_UntilNextWrite", "Setting_ChangeMarks_UntilCleared", "Setting_ChangeMarks_Fade"], ids);
        // The card sits in the "When a file changes on disk" group, next to the default watch mode (which replaced Reload
        // automatically, ADR 0838).
        Assert.Contains("files.changes", (string)card.Parent!.Elements().First().Attribute("Text")!, StringComparison.Ordinal);
        Assert.Contains(card.Parent.Elements(), e => e.Name.LocalName == "SettingCard" && ((string?)e.Attribute("Row"))?.Contains("watchMode.default", StringComparison.Ordinal) == true);
    }
}
