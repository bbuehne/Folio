using Folio.Core.CommandLine;
using Folio.Core.Session;
using Xunit;

namespace Folio.Core.Tests.CommandLine;

public class TestMonitorTests
{
    // The owner's layout, listed primary first as Windows reports it: two landscape monitors and a portrait one on the right.
    private static readonly PlacementRect Primary = new(0, 0, 2560, 1392);
    private static readonly PlacementRect Middle = new(2560, 0, 2560, 1392);
    private static readonly PlacementRect Portrait = new(5120, 0, 1440, 2512);
    private static readonly PlacementRect[] Monitors = [Middle, Portrait, Primary];

    [Theory]
    [InlineData("1", 0)]
    [InlineData("2", 2560)]
    [InlineData("3", 5120)]
    [InlineData(" 3 ", 5120)]
    [InlineData("last", 5120)]
    [InlineData("LAST", 5120)]
    public void Numbers_count_monitors_left_to_right(string value, double expectedLeft)
    {
        PlacementRect? chosen = TestMonitor.Choose(value, Monitors);

        Assert.NotNull(chosen);
        Assert.Equal(expectedLeft, chosen.Value.Left);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("4")]
    [InlineData("-1")]
    [InlineData("off")]
    [InlineData("2.5")]
    public void Anything_else_leaves_placement_alone(string? value) => Assert.Null(TestMonitor.Choose(value, Monitors));

    [Fact]
    public void A_single_monitor_is_always_last()
    {
        Assert.Equal(Primary, TestMonitor.Choose("last", [Primary]));
        Assert.Null(TestMonitor.Choose("2", [Primary]));
        Assert.Null(TestMonitor.Choose("last", []));
    }

    [Fact]
    public void Monitors_stacked_vertically_count_top_to_bottom()
    {
        var upper = new PlacementRect(0, -1080, 1920, 1040);
        Assert.Equal(upper, TestMonitor.Choose("1", [Primary with { Width = 1920 }, upper]));
    }

    [Fact]
    public void Centres_a_window_in_the_area()
    {
        Assert.Equal((5120 + 170, 0 + 896), TestMonitor.CentreIn(Portrait, 1100, 720));
    }

    [Fact]
    public void A_window_larger_than_the_area_starts_at_its_corner()
    {
        Assert.Equal((5120, 0), TestMonitor.CentreIn(Portrait, 2000, 3000));
    }
}
