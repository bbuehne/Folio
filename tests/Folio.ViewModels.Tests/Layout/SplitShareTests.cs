using Folio.ViewModels.Layout;
using Xunit;

namespace Folio.ViewModels.Tests.Layout;

/// <summary>The editor's share of the width in Split (folio-7kw.10, ADR 0877).</summary>
public class SplitShareTests
{
    [Theory]
    [InlineData(0.3, 0.3)]
    [InlineData(0.33333, 0.333)]
    [InlineData(0, 0.15)]
    [InlineData(-4, 0.15)]
    [InlineData(1, 0.85)]
    [InlineData(double.NaN, 0.5)]
    [InlineData(double.PositiveInfinity, 0.5)]
    public void A_share_stays_within_its_limits(double wanted, double expected) => Assert.Equal(expected, SplitShare.Clamp(wanted));

    [Theory]
    [InlineData(250, 1000, 0.25)]
    [InlineData(990, 1000, 0.85)]
    [InlineData(-20, 1000, 0.15)]
    [InlineData(10, 0, 0.5)]
    [InlineData(10, -5, 0.5)]
    public void A_place_becomes_a_share(double position, double available, double expected) => Assert.Equal(expected, SplitShare.At(position, available));

    [Fact]
    public void A_tab_starts_in_the_middle_and_keeps_its_share_when_the_view_changes()
    {
        DocumentTabViewModel tab = DocumentTabViewModel.CreateUntitled(1, new FakeDialogs());
        Assert.Equal(SplitShare.Default, tab.SplitShare);
        tab.SplitShare = 0.3;
        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Split;
        tab.ViewMode = Folio.ViewModels.Documents.ViewMode.Raw;
        Assert.Equal(0.3, tab.SplitShare);
        tab.SplitShare = 7;
        Assert.Equal(SplitShare.Maximum, tab.SplitShare);
    }
}
