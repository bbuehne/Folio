using Folio.Core.Export;
using Xunit;

namespace Folio.Core.Tests.Export;

/// <summary>
/// The stylesheet scanner of the HTML document export (folio-u6y.5, ADR 0630): only real <c>url()</c> tokens and
/// <c>@import</c> rules are touched; comments, strings and everything else are copied unchanged.
/// </summary>
public sealed class ExportCssTests
{
    private static async Task<(string Css, List<(string Url, bool Import)> Seen)> RewriteAsync(string css, Func<string, bool, string?>? replace = null)
    {
        var seen = new List<(string, bool)>();
        string result = await ExportCss.RewriteAsync(css, (url, import) =>
        {
            seen.Add((url, import));
            return Task.FromResult(replace is null ? "R" : replace(url, import));
        });
        return (result, seen);
    }

    [Theory]
    [InlineData("a { b: url(x.png) }", "x.png")]
    [InlineData("a { b: url( x.png ) }", "x.png")]
    [InlineData("a { b: url('x y.png') }", "x y.png")]
    [InlineData("a { b: url(\"x\\\"y.png\") }", "x\"y.png")]
    [InlineData("a { b: URL(x.png) }", "x.png")]
    [InlineData("a { b: url(x\\ y.png) }", "x y.png")]
    [InlineData("a { b: url(\\78.png) }", "x.png")]
    public async Task Url_tokens_are_read_with_escapes_resolved(string css, string expected)
    {
        (string result, List<(string Url, bool Import)> seen) = await RewriteAsync(css);

        Assert.Equal([(expected, false)], seen);
        Assert.Equal("a { b: url(\"R\") }", result);
    }

    [Theory]
    [InlineData("/* url(x.png) */ a { }")]
    [InlineData("a::after { content: \"url(x.png)\" }")]
    [InlineData("a::after { content: 'see @import \"x.css\";' }")]
    [InlineData("a { b: myurl(x.png) }")]
    [InlineData("a { b: url(x y.png) }")]
    [InlineData("a { b: url(x.png }")]
    public async Task Comments_strings_and_non_url_text_are_copied_unchanged(string css)
    {
        (string result, List<(string Url, bool Import)> seen) = await RewriteAsync(css);

        Assert.Empty(seen);
        Assert.Equal(css, result);
    }

    [Theory]
    [InlineData("@import \"a.css\";", "@import url(\"R\");")]
    [InlineData("@import url(a.css) screen and (min-width: 10px);", "@import url(\"R\") screen and (min-width: 10px);")]
    [InlineData("@IMPORT 'a.css' layer(base) supports(display: grid);", "@import url(\"R\") layer(base) supports(display: grid);")]
    public async Task Imports_keep_their_conditions(string css, string expected)
    {
        (string result, List<(string Url, bool Import)> seen) = await RewriteAsync(css);

        Assert.Equal([("a.css", true)], seen);
        Assert.Equal(expected, result);
    }

    [Fact]
    public async Task A_url_that_cannot_be_embedded_becomes_an_empty_data_url_and_a_failed_import_is_dropped()
    {
        (string result, _) = await RewriteAsync("@import \"gone.css\" print;\nh1 { background: url(gone.png) no-repeat; }", (_, _) => null);

        Assert.Equal("\nh1 { background: url(\"data:,\") no-repeat; }", result);
    }

    [Fact]
    public async Task Replacements_are_written_as_safe_css_strings()
    {
        (string result, _) = await RewriteAsync("a { b: url(x) }", (_, _) => "q\"b\\s\nn");

        Assert.Equal("a { b: url(\"q\\\"b\\\\s\\a n\") }", result);
    }

    [Fact]
    public void A_style_element_cannot_be_closed_early_by_stylesheet_text()
    {
        Assert.Equal("a::after { content: \"<\\/style><script>\" }", ExportCss.ForStyleElement("a::after { content: \"</STYLE><script>\" }"));
        Assert.DoesNotContain("</style", ExportCss.ForStyleElement("x</style y</Style"), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("a.png", new[] { "a.png|" })]
    [InlineData("a.png 1x, b.png 2x", new[] { "a.png|1x", "b.png|2x" })]
    [InlineData(" a.png  100w ,b.png 200w", new[] { "a.png|100w", "b.png|200w" })]
    [InlineData("a.png, b.png 2x", new[] { "a.png|", "b.png|2x" })]
    [InlineData("a.png,b.png 2x", new[] { "a.png,b.png|2x" })] // a URL ends at whitespace, so this comma is part of it (HTML spec)
    [InlineData("data:image/png;base64,AA,BB 1x, c.png 2x", new[] { "data:image/png;base64,AA,BB|1x", "c.png|2x" })]
    [InlineData("", new string[0])]
    public void Srcset_candidates_are_parsed_as_browsers_do(string srcset, string[] expected)
    {
        Assert.Equal(expected, ExportSrcSet.Parse(srcset).Select(c => c.Url + "|" + c.Descriptors));
    }
}
