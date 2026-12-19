using Xunit;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Tests;

public sealed class TaskbarAttentionCoordinatorTests
{
    private sealed class Fake : ITaskbarAttention
    {
        public int Flashes { get; private set; }
        public int Stops { get; private set; }
        public void Flash() => Flashes++;
        public void Stop() => Stops++;
    }

    [Fact]
    public void One_owner_stopping_keeps_the_flash_while_another_waits()
    {
        var inner = new Fake();
        var c = new TaskbarAttentionCoordinator(inner);
        var a = c.CreateOwner();
        var b = c.CreateOwner();
        a.Flash();
        b.Flash();
        a.Stop();
        Assert.Equal(0, inner.Stops);
    }

    [Fact]
    public void Both_owners_stopping_stops_the_flash_once()
    {
        var inner = new Fake();
        var c = new TaskbarAttentionCoordinator(inner);
        var a = c.CreateOwner();
        var b = c.CreateOwner();
        a.Flash();
        b.Flash();
        a.Stop();
        b.Stop();
        b.Stop(); // repeat is harmless
        Assert.Equal(1, inner.Stops);
    }

    [Fact]
    public void A_new_request_flashes_again_even_while_another_owner_holds()
    {
        var inner = new Fake();
        var c = new TaskbarAttentionCoordinator(inner);
        var a = c.CreateOwner();
        var b = c.CreateOwner();
        a.Flash();
        b.Flash();
        a.Flash(); // second request from the same owner
        Assert.Equal(3, inner.Flashes);
        a.Stop(); // still one hold per owner, not per call
        Assert.Equal(0, inner.Stops);
        b.Stop();
        Assert.Equal(1, inner.Stops);
    }

    [Fact]
    public void Disposing_an_owner_releases_its_hold()
    {
        var inner = new Fake();
        var c = new TaskbarAttentionCoordinator(inner);
        var a = c.CreateOwner();
        var b = c.CreateOwner();
        a.Flash();
        b.Flash();
        a.Dispose();
        Assert.Equal(0, inner.Stops);
        b.Dispose();
        Assert.Equal(1, inner.Stops);
    }

    [Fact]
    public void Stop_without_a_hold_does_not_stop_the_inner_flash()
    {
        var inner = new Fake();
        var c = new TaskbarAttentionCoordinator(inner);
        var a = c.CreateOwner();
        var b = c.CreateOwner();
        b.Flash();
        a.Stop(); // a never asked
        Assert.Equal(0, inner.Stops);
    }
}
