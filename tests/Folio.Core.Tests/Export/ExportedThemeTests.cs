using Folio.Core.Export;
using Xunit;

namespace Folio.Core.Tests.Export;

/// <summary>Reading the theme of an exported document (folio-u6y.1, ADR 0610): only an explicit light root counts as light.</summary>
public sealed class ExportedThemeTests
{
    private static string Document(string root) => $"<!DOCTYPE html>\n{root}\n<head>\n<meta charset=\"utf-8\">\n" + new string('x', 100_000);

    [Fact]
    public void The_light_root_is_light()
    {
        Assert.True(ExportedTheme.IsLight(Document("<html data-folio-theme=\"light\">")));
    }

    [Theory]
    [InlineData("<html data-folio-theme=\"dark\">")]
    [InlineData("<html data-folio-theme=\"highContrast\">")]
    [InlineData("<html>")]
    public void Anything_else_is_not_light_so_it_is_printed_with_its_backgrounds(string root)
    {
        Assert.False(ExportedTheme.IsLight(Document(root)));
    }

    [Fact]
    public void Only_the_start_of_the_file_decides_so_page_text_cannot_fake_it()
    {
        string quoted = "<!DOCTYPE html>\n<html data-folio-theme=\"dark\">\n<head>" + new string(' ', 400) + "<p>&lt;html data-folio-theme=\"light\"&gt;</p>";

        Assert.False(ExportedTheme.IsLight(quoted));
    }

    [Fact]
    public void A_short_or_empty_document_is_not_light()
    {
        Assert.False(ExportedTheme.IsLight(""));
        Assert.False(ExportedTheme.IsLight("<html"));
    }

    private static string Exported(string theme, string styles, string text = "") =>
        $"<!DOCTYPE html>\n<html data-folio-theme=\"{theme}\">\n<head>\n<style>\nbody {{ color: red; }}\n</style>\n{styles}</head>\n<body>{text}</body>\n</html>\n";

    [Fact]
    public void The_sheet_of_a_dark_document_has_the_colour_the_file_states()
    {
        // As pageStyle in document.ts writes it (its own test holds the same text).
        string html = Exported("dark", "<style>\n@page { background: #1e1e1e; }\n</style>\n");

        Assert.Equal(new SheetColor(30 / 255.0, 30 / 255.0, 30 / 255.0), ExportedTheme.SheetColor(html));
        Assert.Equal(new SheetColor(0, 0, 0), ExportedTheme.SheetColor(html.Replace("#1e1e1e", "#000000", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<style>\n@page { background: #1e1e; }\n</style>\n")]
    [InlineData("<style>\n@page { background: #zzzzzz; }\n</style>\n")]
    [InlineData("<style>\n@page { background: #1e1e1e")]
    public void Without_such_a_rule_the_sheet_stays_white(string styles)
    {
        Assert.Null(ExportedTheme.SheetColor(Exported("light", styles)));
    }

    [Fact]
    public void The_rule_in_the_text_of_a_document_colours_nothing()
    {
        Assert.Null(ExportedTheme.SheetColor(Exported("light", "", "<code>@page { background: #1e1e1e; }</code>")));
    }

    [Fact]
    public void A_document_folio_did_not_write_colours_nothing()
    {
        Assert.Null(ExportedTheme.SheetColor("<html><head><style>@page { background: #1e1e1e; }</style></head></html>"));
        Assert.Null(ExportedTheme.SheetColor(""));
    }
}
