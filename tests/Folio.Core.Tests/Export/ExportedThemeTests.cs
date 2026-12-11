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
}
