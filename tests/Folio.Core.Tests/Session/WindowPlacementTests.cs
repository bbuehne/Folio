using Folio.Core.Session;
using Xunit;

namespace Folio.Core.Tests.Session;

public sealed class WindowPlacementTests
{
    private static readonly PlacementRect Primary = new(0, 0, 1920, 1040);
    private static readonly PlacementRect Left = new(-1600, 100, 1600, 860);

    [Fact]
    public void FullyVisible_IsUnchanged()
    {
        var placement = new WindowPlacement(new PlacementRect(100, 100, 800, 600), false, Primary);
        Assert.Equal(placement.Bounds, placement.FitTo([Primary, Left]).Bounds);
    }

    [Fact]
    public void PartlyOffScreen_IsMovedInside()
    {
        var placement = new WindowPlacement(new PlacementRect(1500, -50, 800, 600), false, Primary);
        Assert.Equal(new PlacementRect(1120, 0, 800, 600), placement.FitTo([Primary]).Bounds);
    }

    [Fact]
    public void LargerThanTheMonitor_IsShrunk()
    {
        var placement = new WindowPlacement(new PlacementRect(10, 10, 3000, 2000), true, Primary);
        WindowPlacement fitted = placement.FitTo([Primary]);
        Assert.Equal(Primary, fitted.Bounds);
        Assert.True(fitted.IsMaximized);
    }

    [Fact]
    public void MonitorGone_KeepsRelativeOffsetOnPrimary()
    {
        var placement = new WindowPlacement(new PlacementRect(-1500, 200, 800, 600), false, Left);
        WindowPlacement fitted = placement.FitTo([Primary]);
        Assert.Equal(new PlacementRect(100, 100, 800, 600), fitted.Bounds);
        Assert.Equal(Primary, fitted.WorkArea);
    }

    [Fact]
    public void OffEveryMonitorWithoutWorkArea_GoesToPrimaryCorner()
    {
        var placement = new WindowPlacement(new PlacementRect(9000, 9000, 800, 600), false);
        Assert.Equal(new PlacementRect(0, 0, 800, 600), placement.FitTo([Primary, Left]).Bounds);
    }

    [Fact]
    public void OverlapsTwoMonitors_FitsTheOneItCoversMost()
    {
        var placement = new WindowPlacement(new PlacementRect(-300, 200, 800, 600), false, Primary);
        WindowPlacement fitted = placement.FitTo([Primary, Left]);
        Assert.Equal(new PlacementRect(0, 200, 800, 600), fitted.Bounds);
    }

    [Fact]
    public void NoMonitors_IsUnchanged()
    {
        var placement = new WindowPlacement(new PlacementRect(9000, 9000, 800, 600), false);
        Assert.Same(placement, placement.FitTo([]));
    }
}
