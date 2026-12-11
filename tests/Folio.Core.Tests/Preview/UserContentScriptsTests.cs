using System.Globalization;
using Folio.Core.Preview;
using Xunit;

namespace Folio.Core.Tests.Preview;

/// <summary>
/// <see cref="UserContentScripts"/> (folio-y2u.7, ADR 0533): the script the host runs in the isolated HTML view is a constant
/// template with one integer, whatever the culture, and its answer is read as exactly <c>true</c> or not.
/// </summary>
public class UserContentScriptsTests
{
    private const string Template =
        "(() => { const h = document.querySelectorAll('h1,h2,h3,h4,h5,h6')[#]; if (!h) return false; "
        + "h.scrollIntoView({ block: 'start', inline: 'nearest', behavior: 'instant' }); return true; })()";

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(1234567)]
    [InlineData(UserContentScripts.MaxHeadingIndex)]
    public void The_script_is_the_template_with_only_the_index_put_in(int index)
    {
        Assert.Equal(Template.Replace("#", index.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal), UserContentScripts.RevealHeading(index));
    }

    [Fact]
    public void The_index_is_formatted_without_culture_separators()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            // A culture with a group separator and non-Latin digits must not change the script.
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA") { NumberFormat = { NumberGroupSeparator = "'", DigitSubstitution = DigitShapes.NativeNational } };
            Assert.Contains("[1234567]", UserContentScripts.RevealHeading(1234567), StringComparison.Ordinal);
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Contains("[1234567]", UserContentScripts.RevealHeading(1234567), StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    [InlineData(UserContentScripts.MaxHeadingIndex + 1)]
    [InlineData(int.MaxValue)]
    public void An_index_out_of_range_builds_no_script(int index)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => UserContentScripts.RevealHeading(index));
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("null", false)]
    [InlineData("\"true\"", false)]
    [InlineData("True", false)]
    [InlineData(" true", false)]
    [InlineData("1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_the_json_true_counts_as_revealed(string? result, bool revealed)
    {
        Assert.Equal(revealed, UserContentScripts.IsRevealed(result));
    }
}
