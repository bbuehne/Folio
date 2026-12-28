using System.Text.RegularExpressions;
using Xunit;

namespace Folio.Architecture.Tests;

/// <summary>
/// Source check for the Mac shell's own lists (ADR 0896): a list that has the keyboard and uses the arrow keys for its selection turns the
/// system's own two uses of them off. With keyboard scrolling left on, a list longer than its room scrolled and its selection stood still.
/// </summary>
public class MacListRulesTests
{
    [Fact]
    public void Every_native_list_keeps_the_arrow_keys_for_its_selection()
    {
        string views = Path.Combine(ArchitectureRules.FindRepoRoot(), "src", "Folio.App.Maui", "Views");
        string[] lists = Directory.GetFiles(views, "*.cs").Where(f => Regex.IsMatch(Read(f), @"class \w+ : UITableView\b")).ToArray();

        Assert.NotEmpty(lists);
        Assert.All(lists, f =>
        {
            Assert.Contains("AllowsFocus = false;", Read(f), StringComparison.Ordinal);
            Assert.Contains("AllowsKeyboardScrolling = false;", Read(f), StringComparison.Ordinal);
        });
    }

    /// <summary>The Problems panel first took the keyboard, which chose and showed its first row, and then opened what was under the pointer.</summary>
    [Fact]
    public void A_click_finds_its_row_before_the_list_takes_the_keyboard()
    {
        string views = Path.Combine(ArchitectureRules.FindRepoRoot(), "src", "Folio.App.Maui", "Views");
        string[] clicks = Directory.GetFiles(views, "*.cs")
            .Select(f => Regex.Match(Read(f), @"void OnClick\(UITapGestureRecognizer.*?\n    \}", RegexOptions.Singleline).Value)
            .Where(m => m.Length > 0).ToArray();

        Assert.NotEmpty(clicks);
        Assert.All(clicks, click =>
        {
            int place = click.IndexOf("LocationInView(this)", StringComparison.Ordinal);
            int keyboard = click.IndexOf("Keyboard();", StringComparison.Ordinal);
            Assert.True(place >= 0 && (keyboard < 0 || place < keyboard), click);
        });
    }

    /// <summary>
    /// macOS also asks the views around the one with the keyboard for their keys. A comment answered with Return for the text box in it, and
    /// a new line saved the comment (ADR 0900). A text box, a button or a list holds nothing else that types, a plain view may.
    /// The panel for a choice is left out: its keys are meant for its search box.
    /// </summary>
    [Fact]
    public void A_view_that_holds_others_has_keys_only_while_it_has_the_keyboard()
    {
        string views = Path.Combine(ArchitectureRules.FindRepoRoot(), "src", "Folio.App.Maui", "Views");
        string[] holders = Directory.GetFiles(views, "*.cs").Where(f => Path.GetFileName(f) != "ChoicePanel.cs")
            .SelectMany(f => Regex.Matches(Read(f), @"class \w+(?:\([^)]*\))? : (?<base>\w+)(?:(?!\bclass \w+).)*?UIKeyCommand\[\] KeyCommands\s*=>(?<keys>[^;]*);", RegexOptions.Singleline))
            .Where(m => m.Groups["base"].Value is "UIView" or "CommentFrame").Select(m => m.Groups["keys"].Value.Trim()).ToArray();

        Assert.True(holders.Length >= 2, $"{holders.Length} found");
        Assert.All(holders, keys => Assert.StartsWith("IsFirstResponder ?", keys, StringComparison.Ordinal));
    }

    /// <summary>
    /// A panel takes the keyboard by itself when the row that had it is gone. While the user was in Settings that made the document window
    /// the one in use, and Command+W closed its tabs behind Settings (ADR 0900).
    /// </summary>
    [Fact]
    public void A_panel_makes_its_window_the_one_in_use_only_when_macOS_gives_it_the_keyboard()
    {
        string views = Path.Combine(ArchitectureRules.FindRepoRoot(), "src", "Folio.App.Maui", "Views");
        string page = Read(Path.Combine(views, "FolioWindowPage.cs"));

        Assert.Matches(@"void TookKeyboard\(\)\s*\{\s*if \(HasMacKeyboard\(\)\) Used\?\.Invoke", page);
        Assert.Contains("MacAppKit.IsKey(_native)", Read(Path.Combine(views, "FolioWindow.cs")), StringComparison.Ordinal);
        Assert.Contains("_page.HasMacKeyboard =", Read(Path.Combine(views, "FolioWindow.cs")), StringComparison.Ordinal);
    }

    private static string Read(string path) => File.ReadAllText(path);
}
