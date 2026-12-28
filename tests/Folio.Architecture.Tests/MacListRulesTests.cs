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

    private static string Read(string path) => File.ReadAllText(path);
}
