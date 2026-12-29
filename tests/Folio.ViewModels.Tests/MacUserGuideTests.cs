using System.Text.RegularExpressions;
using Folio.Core.Git;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Git;
using Folio.ViewModels.Settings;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>The user guide and Getting Started of Folio for Mac name only what the Mac has, by the names and keys it has there (ADR 0895). Runs on every platform.</summary>
public sealed partial class MacUserGuideTests : IDisposable
{
    private const string GuideName = "USER_GUIDE_MAC.md";
    private const string StartName = "GETTING_STARTED_MAC.md";

    private static readonly string Guide = Text(GuideName);

    /// <summary>What a menu shows that is not a command: a submenu.</summary>
    private static readonly string[] NotCommands = ["Open Recent"];

    private readonly TestApp _t = new(ShortcutPlatform.Mac);

    public void Dispose() => _t.Dispose();

    [GeneratedRegex(@"\*\*(?:File|Edit|View|Changes|Folder|Tab|Window|Help|Folio) > (?<name>[^*]+)\*\*(?: \((?<keys>[^),]+)[,)])?")]
    private static partial Regex MenuItem();

    [GeneratedRegex(@"^\| (?<name>[^|]+) \| (?<keys>(?:(?:Control|Option|Shift|Command)\+|F\d)[^|]*) \|\r?$", RegexOptions.Multiline)]
    private static partial Regex ShortcutRow();

    [GeneratedRegex(@"\]\(#(?<id>[^)]+)\)")]
    private static partial Regex Jump();

    [Theory]
    [InlineData(GuideName)]
    [InlineData(StartName)]
    public void It_names_nothing_the_Mac_does_not_have(string name)
    {
        string text = Text(name);
        string[] foreign =
        [
            "Windows Settings", "in Windows", "Windows'", "Explorer", "Ctrl", "Alt+", "AppData", "%", ".exe", "Recycle", "taskbar", "registry", "PATH",
            "Quick Open", "Setup", "Tools >", "MCP", "screenshots/",
        ];
        Assert.All(foreign, word => Assert.DoesNotContain(word, text, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(GuideName, 30)]
    [InlineData(StartName, 15)]
    public void Every_menu_item_is_a_command_with_the_keys_it_has(string document, int atLeast)
    {
        MatchCollection items = MenuItem().Matches(Text(document));
        Assert.True(items.Count > atLeast, $"{items.Count} menu items found");
        foreach (Match item in items)
        {
            string name = item.Groups["name"].Value;
            if (NotCommands.Contains(name)) continue;
            FolioCommand command = Named(name);
            if (item.Groups["keys"].Success) AssertKeys(command, item.Groups["keys"].Value);
        }
    }

    [Fact]
    public void The_table_of_shortcuts_has_the_keys_of_the_commands()
    {
        MatchCollection rows = ShortcutRow().Matches(Guide);
        Assert.True(rows.Count > 30, $"{rows.Count} rows found");
        Assert.All(rows, row => AssertKeys(Named(row.Groups["name"].Value), row.Groups["keys"].Value));
        Assert.Equal(rows.Count, rows.Select(r => r.Groups["name"].Value).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void The_marks_of_the_sidebar_are_all_explained()
    {
        string[] marks = [.. Enum.GetValues<GitFileState>().Select(s => GitWords.Mark(new GitFileStatus(s))).Where(m => m.Length > 0)];
        Assert.Equal(6, marks.Length);
        Assert.All(marks, m => Assert.Contains($"| **{m}** | ", Guide, StringComparison.Ordinal));
    }

    [Fact]
    public void The_pages_of_the_settings_are_those_of_the_Mac()
    {
        int start = Guide.IndexOf("| Page | What is on it |", StringComparison.Ordinal);
        string table = Guide[start..Guide.IndexOf("**To change a shortcut**", StringComparison.Ordinal)];
        string[] pages = [.. table.Split('\n').Where(l => l.StartsWith("| **", StringComparison.Ordinal)).Select(l => l.Split("**")[1])];
        Assert.Equal(SettingsCatalog.For(ShortcutPlatform.Mac).Pages.Select(p => p.Title), pages);
    }

    [Fact]
    public void Every_jump_goes_to_a_heading()
    {
        HashSet<string> headings =
        [
            .. Guide.Split('\n').Where(l => l.StartsWith("## ", StringComparison.Ordinal))
                .Select(l => Regex.Replace(l[3..].Trim().ToLowerInvariant(), "[^a-z0-9 -]", string.Empty).Replace(' ', '-')),
        ];
        string[] jumps = [.. Jump().Matches(Guide).Select(m => m.Groups["id"].Value)];
        Assert.Equal(headings.Count, jumps.Length);
        Assert.All(jumps, id => Assert.Contains(id, headings));
    }

    [Fact]
    public async Task Without_its_guide_the_message_names_nothing_of_Windows()
    {
        Assert.False(await _t.App.ShowHelpAsync(Folio.Core.Help.HelpDocument.UserGuide).WaitAsync(Ct));
        Assert.DoesNotContain(".exe", Assert.Single(_t.Dialogs.Errors).Message, StringComparison.Ordinal);
    }

    private FolioCommand Named(string name) =>
        Assert.Single(_t.App.Commands.Commands, c => string.Equals(c.DisplayName.TrimEnd('.'), name, StringComparison.Ordinal));

    private static void AssertKeys(FolioCommand command, string keys)
    {
        string[] shown = [.. keys.Split('+').Select(k => k switch { "Command" => "Ctrl", "Control" => "Win", "Option" => "Alt", _ => k }).Order(StringComparer.Ordinal)];
        Assert.True(command.ShownShortcut is not null, $"{command.DisplayName} has no shortcut");
        Assert.Equal(command.ShownShortcut!.Split('+').Order(StringComparer.Ordinal), shown);
    }

    private static string Text(string name) => File.ReadAllText(Path.Combine(RepoRoot(), "docs", name));

    private static string RepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "docs", "USER_GUIDE_MAC.md"))) return dir.FullName;
        }

        throw new DirectoryNotFoundException("The repository with docs/USER_GUIDE_MAC.md was not found.");
    }
}
