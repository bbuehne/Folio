using System.Text.RegularExpressions;
using Xunit;

namespace Folio.Architecture.Tests;

/// <summary>
/// The guides that ship with Folio, as text: a tool that read <c>\n</c>, <c>\r</c> or <c>\b</c> in a name as a control character once
/// broke lines and took letters out of the user guide (folio-3jda).
/// </summary>
public class GuideTextTests
{
    [Theory]
    [InlineData("USER_GUIDE.md")]
    [InlineData("USER_GUIDE_MAC.md")]
    [InlineData("GETTING_STARTED.md")]
    [InlineData("GETTING_STARTED_MAC.md")]
    public void A_guide_has_no_control_characters_and_no_list_item_broken_in_two(string name)
    {
        string[] lines = File.ReadAllText(Path.Combine(ArchitectureRules.FindRepoRoot(), "docs", name)).ReplaceLineEndings("\n").Split('\n');

        Assert.DoesNotContain(lines, line => line.Any(c => char.IsControl(c) && c != '\t'));
        // In the guides an item is one line, so the line after it is empty, indented or the next item.
        Assert.DoesNotContain(lines.Zip(lines.Skip(1)), pair => Regex.IsMatch(pair.First, @"^\s*(-|\d+\.) ") && !Regex.IsMatch(pair.Second, @"^(\s|-|\d+\. |$)"));
    }
}
