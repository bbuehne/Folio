using Folio.ViewModels.Editor;
using Xunit;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>How often a crashed page is loaded again (folio-927.9, ADR 0865).</summary>
public sealed class PageRecoveryTests
{
    private readonly FakeTimeProvider _time = new();

    [Fact]
    public void AShownPageThatKeepsCrashing_IsLoadedAFewTimes_ThenStops()
    {
        var recovery = new PageRecovery(_time);
        for (int i = 0; i < PageRecovery.DefaultMaxReloads; i++)
        {
            Assert.Equal(PageLossAction.Reload, recovery.PageLost(shown: true));
            _time.Advance(TimeSpan.FromSeconds(50)); // dies late each time: still the same trouble
        }

        Assert.Equal(PageLossAction.Stop, recovery.PageLost(shown: true));
        Assert.True(recovery.IsStopped);
        Assert.False(recovery.MayLoad);

        _time.Advance(TimeSpan.FromHours(1)); // time alone does not start it again
        Assert.False(recovery.Shown());
        Assert.False(recovery.MayLoad);
        Assert.Equal(PageLossAction.Stop, recovery.PageLost(shown: true));
    }

    [Fact]
    public void APageThatWorkedForTheWindow_HasItsTriesBack()
    {
        var recovery = new PageRecovery(_time, maxReloads: 2, window: TimeSpan.FromMinutes(5));
        for (int round = 0; round < 5; round++)
        {
            Assert.Equal(PageLossAction.Reload, recovery.PageLost(shown: true));
            Assert.Equal(PageLossAction.Reload, recovery.PageLost(shown: true));
            _time.Advance(TimeSpan.FromMinutes(5));
        }
    }

    [Fact]
    public void AHiddenView_LoadsNothing_UsesNoTry_AndLoadsOnceWhenShown()
    {
        var recovery = new PageRecovery(_time, maxReloads: 1);
        for (int i = 0; i < 10; i++)
        {
            Assert.Equal(PageLossAction.WaitUntilShown, recovery.PageLost(shown: false));
            Assert.False(recovery.MayLoad);
            Assert.True(recovery.Shown());
            Assert.False(recovery.Shown());
            Assert.True(recovery.MayLoad);
        }

        Assert.Equal(PageLossAction.Reload, recovery.PageLost(shown: true)); // its one try is still there
        Assert.Equal(PageLossAction.Stop, recovery.PageLost(shown: true));
        Assert.Equal(PageLossAction.Stop, recovery.PageLost(shown: false)); // a stopped view stays stopped
    }

    [Fact]
    public void TryAgain_GivesAllTriesBack_AndAHiddenViewWaitsToBeShown()
    {
        var recovery = new PageRecovery(_time, maxReloads: 1);
        Assert.False(recovery.TryAgain(shown: true)); // nothing to try again
        recovery.PageLost(shown: true);
        recovery.PageLost(shown: true);
        Assert.True(recovery.TryAgain(shown: true));
        Assert.Equal(PageLossAction.Reload, recovery.PageLost(shown: true));
        Assert.Equal(PageLossAction.Stop, recovery.PageLost(shown: true));

        Assert.False(recovery.TryAgain(shown: false));
        Assert.False(recovery.MayLoad);
        Assert.True(recovery.Shown());
    }

    [Fact]
    public void APageThatCannotBeStarted_Stops()
    {
        var recovery = new PageRecovery(_time);
        recovery.Fail();
        Assert.True(recovery.IsStopped);
        Assert.True(recovery.TryAgain(shown: true));
        Assert.True(recovery.MayLoad);
    }
}
