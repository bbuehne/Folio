using System.Diagnostics;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Export;
using Xunit;

namespace Folio.Core.Tests.Export;

/// <summary>
/// Copy as Rich Text of a selection nested deeper than any page (folio-yzu.2, ADR 0623 addendum): the cleaner and the RTF and text
/// writers walk the tree recursively, so its depth is capped when it is parsed. Deeper content is flattened, never lost.
/// </summary>
public sealed class HtmlSelectionCleanerBoundsTests
{
    private const string Nonce = "0123456789abcdef0123456789abcdef";
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(30);

    [Theory]
    [InlineData("<div>")]
    [InlineData("<b>")]
    [InlineData("<span>")]
    [InlineData("<blockquote>")]
    [InlineData("<ul><li>")]
    [InlineData("<table><tr><td>")]
    [InlineData("<a href=\"https://example.com/\"><div>")]
    [InlineData("<x-y>")]
    public void Deeply_nested_markup_is_cleaned_on_an_ordinary_thread_and_keeps_its_text(string open)
    {
        string html = string.Concat(Enumerable.Repeat(open, 20_000)) + "the deepest text";
        var clock = Stopwatch.StartNew();
        ClipboardRichSelectionResult result = HtmlSelectionCleaner.Clean(html, null, Nonce);

        Assert.True(clock.Elapsed < Generous, clock.Elapsed.ToString());
        Assert.False(result.Empty);
        Assert.Contains("the deepest text", result.Html, StringComparison.Ordinal);
        Assert.Contains("the deepest text", result.Text, StringComparison.Ordinal);
        Assert.Contains("the deepest text", result.Rtf, StringComparison.Ordinal);
    }

    [Fact]
    public void Nesting_a_real_page_can_have_is_kept_as_it_is()
    {
        string html = string.Concat(Enumerable.Repeat("<blockquote>", 40)) + "quoted" + string.Concat(Enumerable.Repeat("</blockquote>", 40));
        ClipboardRichSelectionResult result = HtmlSelectionCleaner.Clean(html, null, Nonce);
        Assert.Equal(40, result.Html.Split("<blockquote").Length - 1);
        Assert.Equal(string.Concat(Enumerable.Repeat("> ", 40)) + "quoted\n", result.Text);
    }
}
