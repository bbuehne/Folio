using Folio.Core.Export;
using Xunit;

namespace Folio.Core.Tests.Export;

/// <summary>The sheet of a print job laid out by the shell (ADR 0892).</summary>
public sealed class PrintSheetTests
{
    [Fact]
    public void The_sheet_is_the_layout_in_points()
    {
        PrintSheet sheet = PrintSheet.From(new PdfPageLayout(8.5, 11, 1, Backgrounds: true, HeaderAndFooter: false));

        Assert.Equal(new PrintSheet(612, 792, 72, false), sheet);
    }

    [Theory]
    [InlineData(0, false, 0)]
    [InlineData(0, true, PrintSheet.HeaderMargin)]
    [InlineData(1, true, 72)]
    public void A_narrow_margin_grows_only_for_a_header(double inches, bool header, double expected)
    {
        Assert.Equal(expected, PrintSheet.From(new PdfPageLayout(8.5, 11, inches, true, header)).Margin);
    }

    [Fact]
    public void Pages_are_counted_from_one()
    {
        Assert.Equal("1 / 12", PrintSheet.PageNumber(0, 12));
    }

    [Theory]
    [InlineData(0.1, 0.1, 0.1, true)]
    [InlineData(0.9, 0.9, 0.9, false)]
    [InlineData(1, 1, 0, false)]
    [InlineData(0, 0, 1, true)]
    public void Text_on_a_dark_sheet_is_light(double red, double green, double blue, bool dark)
    {
        Assert.Equal(dark, new SheetColor(red, green, blue).IsDark);
    }

    [Theory]
    [InlineData("https://example.com/a?b#c", true)]
    [InlineData("HTTP://example.com", true)]
    [InlineData("mailto:someone@example.com", true)]
    [InlineData("folio-print://document/other.md", false)]
    [InlineData("file:///etc/hosts", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("other.md", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_web_and_mail_addresses_become_links_of_the_pdf(string? address, bool expected)
    {
        Assert.Equal(expected, PrintSheet.IsPdfLink(address));
    }
}
