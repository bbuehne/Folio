using Folio.Core.OpenRequests;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Folio.Core.Tests.OpenRequests;

/// <summary>How often a connector may ask (ADR 0881 section 3, rule 2).</summary>
public sealed class OpenRequestGateTests
{
    private readonly FakeTimeProvider _time = new();

    [Fact]
    public void OneAtATime_AndOneASecond()
    {
        var gate = new OpenRequestGate(_time);
        Assert.True(gate.TryTake());
        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.False(gate.TryTake()); // the first is still being handled

        gate.Finish(saidNo: false);
        Assert.True(gate.TryTake());
        gate.Finish(saidNo: false);
        _time.Advance(TimeSpan.FromMilliseconds(999));
        Assert.False(gate.TryTake());
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.True(gate.TryTake());
    }

    [Fact]
    public void AfterANo_ItIsQuietFor30Seconds()
    {
        var gate = new OpenRequestGate(_time);
        Assert.True(gate.TryTake());
        _time.Advance(TimeSpan.FromMinutes(1));
        gate.Finish(saidNo: true);
        _time.Advance(TimeSpan.FromSeconds(29.9));
        Assert.False(gate.TryTake());
        _time.Advance(TimeSpan.FromSeconds(0.1));
        Assert.True(gate.TryTake());
    }
}
