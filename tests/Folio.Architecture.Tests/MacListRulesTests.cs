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

    private static string Read(string path) => File.ReadAllText(path);
}
