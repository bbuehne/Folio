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

    // ---- Keeping the reader's place across a reload (ADR 0402, folio-e6o) ----------------------------------------------------

    [Fact]
    public void The_restore_script_has_only_the_two_numbers_put_in_whatever_the_culture()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            string script = UserContentScripts.RestoreScroll(12.5, 1500.25);
            Assert.Contains("const x = 12.5, y = 1500.25,", script, StringComparison.Ordinal);
            Assert.Equal(UserContentScripts.RestoreScroll(0, 0).Replace("const x = 0, y = 0,", "const x = 12.5, y = 1500.25,", StringComparison.Ordinal), script);
            Assert.Contains("setTimeout(stop, 5000)", script, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData(double.NaN, "0")]
    [InlineData(double.PositiveInfinity, "0")]
    [InlineData(-3, "0")]
    [InlineData(1e12, "10000000")]
    [InlineData(1234567.891234, "1234567.891")]
    public void A_restore_target_out_of_range_is_clamped_to_a_plain_number(double y, string expected)
    {
        Assert.Contains($"const x = 0, y = {expected},", UserContentScripts.RestoreScroll(0, y), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[0,1500]", 0, 1500, false)]
    [InlineData("[3.5,1500.25,0]", 3.5, 1500.25, false)]
    [InlineData("[0,1500,1]", 0, 1500, true)]
    [InlineData("[0,-20,1]", 0, 0, true)]
    [InlineData("[0,1e30,0]", 0, UserContentScripts.MaxScroll, false)]
    [InlineData("[\"a\",null,1]", 0, 0, true)]
    [InlineData("[0,10,\"1\"]", 0, 10, false)]
    public void A_scroll_read_is_parsed_and_clamped(string json, double x, double y, bool pending)
    {
        Assert.Equal(new ScrollRead(x, y, pending), UserContentScripts.ParseScroll(json));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"x\":1}")]
    [InlineData("[1]")]
    [InlineData("[1,2,3,4]")]
    [InlineData("not json")]
    public void Anything_else_is_no_scroll_read(string? json)
    {
        Assert.Null(UserContentScripts.ParseScroll(json));
    }

    [Fact]
    public void The_read_script_answers_with_a_pending_restore_target_only_while_the_page_is_where_the_restore_left_it()
    {
        // A constant: no number or text is put in; it reads the restore's state and the page's position and nothing else.
        Assert.Contains("window." + UserContentScripts.RestoreKey, UserContentScripts.ReadScroll, StringComparison.Ordinal);
        Assert.Contains("Math.abs(window.scrollY - r.left[1]) <= 1) return [r.x, r.y, 1];", UserContentScripts.ReadScroll, StringComparison.Ordinal);
        Assert.EndsWith("return [window.scrollX, window.scrollY, 0];})()", UserContentScripts.ReadScroll, StringComparison.Ordinal);
    }
}
