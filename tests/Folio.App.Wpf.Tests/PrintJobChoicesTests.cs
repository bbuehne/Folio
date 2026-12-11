using System.Printing;
using System.Windows.Controls;
using Folio.App.Wpf.WebHost;
using Microsoft.Web.WebView2.Core;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// What the system print dialog's answer becomes for the print engine (folio-u6y.1, ADR 0611). The mapping is pure: a print
/// ticket (as the dialog fills it) in, WebView2's terms out, so no printer and no dialog are needed.
/// </summary>
public sealed class PrintJobChoicesTests
{
    private const double Dip = 96;

    private static PrintJobChoices Map(PrintTicket ticket, PageRangeSelection selection = PageRangeSelection.AllPages, PageRange range = default) =>
        PrintJobChoices.FromDialog("Office Printer", ticket, selection, range);

    [Fact]
    public void An_empty_ticket_means_one_copy_and_everything_the_printers_default()
    {
        PrintJobChoices job = Map(new PrintTicket());

        Assert.Equal("Office Printer", job.PrinterName);
        Assert.Equal(1, job.Copies);
        Assert.Equal(CoreWebView2PrintCollation.Default, job.Collate);
        Assert.Equal(CoreWebView2PrintDuplex.Default, job.Duplex);
        Assert.Equal(CoreWebView2PrintColorMode.Default, job.ColorMode);
        Assert.False(job.Landscape);
        Assert.Null(job.PaperWidthInches);
        Assert.Null(job.PaperHeightInches);
        Assert.Equal(string.Empty, job.PageRanges);
    }

    [Fact]
    public void Copies_duplex_collation_colour_and_landscape_carry_over()
    {
        var ticket = new PrintTicket
        {
            CopyCount = 3,
            Collation = Collation.Collated,
            Duplexing = Duplexing.TwoSidedLongEdge,
            OutputColor = OutputColor.Grayscale,
            PageOrientation = PageOrientation.Landscape,
        };

        PrintJobChoices job = Map(ticket);

        Assert.Equal(3, job.Copies);
        Assert.Equal(CoreWebView2PrintCollation.Collated, job.Collate);
        Assert.Equal(CoreWebView2PrintDuplex.TwoSidedLongEdge, job.Duplex);
        Assert.Equal(CoreWebView2PrintColorMode.Grayscale, job.ColorMode);
        Assert.True(job.Landscape);
    }

    [Theory]
    [InlineData(Duplexing.OneSided, CoreWebView2PrintDuplex.OneSided)]
    [InlineData(Duplexing.TwoSidedLongEdge, CoreWebView2PrintDuplex.TwoSidedLongEdge)]
    [InlineData(Duplexing.TwoSidedShortEdge, CoreWebView2PrintDuplex.TwoSidedShortEdge)]
    [InlineData(Duplexing.Unknown, CoreWebView2PrintDuplex.Default)]
    public void Duplex_maps_each_ticket_value(Duplexing duplex, CoreWebView2PrintDuplex expected)
    {
        Assert.Equal(expected, Map(new PrintTicket { Duplexing = duplex }).Duplex);
    }

    [Theory]
    [InlineData(OutputColor.Color, CoreWebView2PrintColorMode.Color)]
    [InlineData(OutputColor.Grayscale, CoreWebView2PrintColorMode.Grayscale)]
    [InlineData(OutputColor.Monochrome, CoreWebView2PrintColorMode.Grayscale)]
    [InlineData(OutputColor.Unknown, CoreWebView2PrintColorMode.Default)]
    public void Colour_maps_each_ticket_value(OutputColor color, CoreWebView2PrintColorMode expected)
    {
        Assert.Equal(expected, Map(new PrintTicket { OutputColor = color }).ColorMode);
    }

    [Theory]
    [InlineData(PageOrientation.Portrait, false)]
    [InlineData(PageOrientation.ReversePortrait, false)]
    [InlineData(PageOrientation.Landscape, true)]
    [InlineData(PageOrientation.ReverseLandscape, true)]
    public void Orientation_is_landscape_for_either_landscape_value(PageOrientation orientation, bool landscape)
    {
        Assert.Equal(landscape, Map(new PrintTicket { PageOrientation = orientation }).Landscape);
    }

    [Theory]
    [InlineData(2, 2)]
    [InlineData(5000, 999)]
    public void Copies_from_the_dialog_stay_in_the_range_the_engine_accepts(int copies, int expected)
    {
        Assert.Equal(expected, Map(new PrintTicket { CopyCount = copies }).Copies);
    }

    // A PrintTicket refuses a count below 1, so the lower bound is tested on the helper itself.
    [Theory]
    [InlineData(null, 1)]
    [InlineData(0, 1)]
    [InlineData(-4, 1)]
    [InlineData(1, 1)]
    [InlineData(999, 999)]
    [InlineData(1000, 999)]
    public void Copies_are_clamped_to_one_to_999(int? copies, int expected)
    {
        Assert.Equal(expected, PrintJobChoices.ClampCopies(copies));
    }

    [Fact]
    public void Paper_size_is_converted_from_device_units_to_inches()
    {
        var ticket = new PrintTicket { PageMediaSize = new PageMediaSize(PageMediaSizeName.NorthAmericaLetter, 8.5 * Dip, 11 * Dip) };

        PrintJobChoices job = Map(ticket);

        Assert.Equal(8.5, job.PaperWidthInches!.Value, 6);
        Assert.Equal(11.0, job.PaperHeightInches!.Value, 6);
    }

    [Fact]
    public void A_ticket_without_a_paper_size_uses_the_printers_default_paper()
    {
        PrintJobChoices job = Map(new PrintTicket());

        Assert.Null(job.PaperWidthInches);
        Assert.Null(job.PaperHeightInches);
    }

    // PageMediaSize refuses a side that is not positive, so those cases are tested on the helper itself.
    [Theory]
    [InlineData(0.0, 11.0)]
    [InlineData(8.5, 0.0)]
    [InlineData(-1.0, -1.0)]
    [InlineData(null, 11.0)]
    [InlineData(8.5, null)]
    public void A_paper_size_without_both_sides_is_dropped_so_the_printers_default_paper_is_used(double? width, double? height)
    {
        (double? w, double? h) = PrintJobChoices.PaperInches(width * Dip, height * Dip);

        Assert.Null(w);
        Assert.Null(h);
    }

    [Fact]
    public void A_paper_known_only_by_name_is_dropped_too()
    {
        PrintJobChoices job = Map(new PrintTicket { PageMediaSize = new PageMediaSize(PageMediaSizeName.NorthAmericaLetter) });

        Assert.Null(job.PaperWidthInches);
        Assert.Null(job.PaperHeightInches);
    }

    [Theory]
    [InlineData(2, 4, "2-4")]
    [InlineData(3, 3, "3")]
    [InlineData(5, 2, "2-5")] // a reversed range is read the way a person meant it
    [InlineData(0, 3, "1-3")]
    [InlineData(1, 1, "1")]
    public void A_page_range_becomes_the_engines_range_text(int from, int to, string expected)
    {
        Assert.Equal(expected, PrintJobChoices.RangeText(new PageRange(from, to)));
        Assert.Equal(expected, Map(new PrintTicket(), PageRangeSelection.UserPages, new PageRange(from, to)).PageRanges);
    }

    [Fact]
    public void All_pages_ignores_the_range_in_the_dialog()
    {
        Assert.Equal(string.Empty, Map(new PrintTicket(), PageRangeSelection.AllPages, new PageRange(2, 4)).PageRanges);
    }

    [Fact]
    public void A_missing_printer_name_is_refused()
    {
        Assert.Throws<ArgumentException>(() => PrintJobChoices.FromDialog("", new PrintTicket(), PageRangeSelection.AllPages, default));
    }
}
