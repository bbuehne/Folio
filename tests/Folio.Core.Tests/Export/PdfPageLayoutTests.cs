using Folio.Core.Export;
using Folio.Core.Settings;
using Xunit;

namespace Folio.Core.Tests.Export;

/// <summary>Page layout of Export to PDF and Print (folio-u6y.1, ADR 0610): paper, orientation, margins, region default.</summary>
public sealed class PdfPageLayoutTests
{
    [Theory]
    [InlineData(PrintPageSize.Letter, 8.5, 11.0)]
    [InlineData(PrintPageSize.Legal, 8.5, 14.0)]
    [InlineData(PrintPageSize.A4, 8.2677, 11.6929)]
    [InlineData(PrintPageSize.A3, 11.6929, 16.5354)]
    [InlineData(PrintPageSize.A5, 5.8268, 8.2677)]
    public void Paper_sizes_are_the_standard_sheets_in_inches(PrintPageSize size, double width, double height)
    {
        (double w, double h) = PdfPageLayout.Paper(size);

        Assert.Equal(width, w, 3);
        Assert.Equal(height, h, 3);
    }

    [Fact]
    public void Auto_has_no_sheet_of_its_own()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfPageLayout.Paper(PrintPageSize.Auto));
    }

    [Theory]
    [InlineData("US", PrintPageSize.Letter)]
    [InlineData("us", PrintPageSize.Letter)]
    [InlineData("CA", PrintPageSize.Letter)]
    [InlineData("MX", PrintPageSize.Letter)]
    [InlineData("GB", PrintPageSize.A4)]
    [InlineData("DE", PrintPageSize.A4)]
    [InlineData("JP", PrintPageSize.A4)]
    [InlineData("", PrintPageSize.A4)]
    [InlineData(null, PrintPageSize.A4)]
    public void Auto_picks_letter_in_the_americas_and_a4_elsewhere(string? region, PrintPageSize expected)
    {
        Assert.Equal(expected, PdfPageLayout.ResolveAuto(region));
    }

    [Fact]
    public void Defaults_are_portrait_with_a_20_mm_margin_and_backgrounds_without_header_and_footer()
    {
        PdfPageLayout layout = PdfPageLayout.From(new PrintSettings(), regionName: "US");

        Assert.Equal(8.5, layout.WidthInches);
        Assert.Equal(11.0, layout.HeightInches);
        Assert.Equal(20 / 25.4, layout.MarginInches, 6);
        Assert.True(layout.Backgrounds);
        Assert.False(layout.HeaderAndFooter);
    }

    [Fact]
    public void Defaults_in_a_metric_region_are_a4()
    {
        PdfPageLayout layout = PdfPageLayout.From(new PrintSettings(), regionName: "FR");

        Assert.Equal(8.2677, layout.WidthInches, 3);
        Assert.Equal(11.6929, layout.HeightInches, 3);
    }

    [Fact]
    public void A_named_size_ignores_the_region()
    {
        PdfPageLayout layout = PdfPageLayout.From(new PrintSettings { PageSize = PrintPageSize.A4 }, regionName: "US");

        Assert.Equal(8.2677, layout.WidthInches, 3);
    }

    [Fact]
    public void Landscape_swaps_the_sides_so_the_engine_is_always_asked_for_a_portrait_oriented_sheet_of_that_size()
    {
        PdfPageLayout layout = PdfPageLayout.From(new PrintSettings { PageSize = PrintPageSize.Letter, Orientation = PrintOrientation.Landscape }, "US");

        Assert.Equal(11.0, layout.WidthInches);
        Assert.Equal(8.5, layout.HeightInches);
    }

    [Theory]
    [InlineData(0, 0.0)]
    [InlineData(25, 25 / 25.4)]
    [InlineData(50, 50 / 25.4)]
    public void Margin_is_millimetres_converted_to_inches(int mm, double inches)
    {
        Assert.Equal(inches, PdfPageLayout.From(new PrintSettings { MarginMm = mm }, "US").MarginInches, 9);
    }

    [Theory]
    [InlineData(-5, 0.0)]
    [InlineData(500, 50 / 25.4)]
    public void An_out_of_range_margin_is_clamped_never_negative(int mm, double inches)
    {
        // The settings file validates the range; a record built in code is held to it here too, since the engine throws on a negative margin.
        Assert.Equal(inches, PdfPageLayout.From(new PrintSettings { MarginMm = mm }, "US").MarginInches, 9);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public void A_dark_document_is_printed_with_backgrounds_whatever_the_setting_says(bool setting, bool force, bool expected)
    {
        Assert.Equal(expected, PdfPageLayout.From(new PrintSettings { Backgrounds = setting }, "US", forceBackgrounds: force).Backgrounds);
    }

    [Fact]
    public void Header_and_footer_follow_the_setting()
    {
        Assert.True(PdfPageLayout.From(new PrintSettings { HeaderAndFooter = true }, "US").HeaderAndFooter);
    }
}
