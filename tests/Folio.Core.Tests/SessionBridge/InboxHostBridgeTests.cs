using Folio.Core.SessionBridge;
using Xunit;

namespace Folio.Core.Tests.SessionBridge;

/// <summary>What stands in for the Inbox until the app has built it (ADR 0844, 0902).</summary>
public sealed class InboxHostBridgeTests
{
    private static readonly SessionHello Hello = new("s-1", "shelf", "/work/shelf", "test", 3);

    [Fact]
    public async Task A_session_waits_until_the_inbox_is_there()
    {
        var bridge = new InboxHostBridge();
        var inbox = new FakeInboxHost();
        Task<InboxAttachResult> attached = bridge.AttachAsync(Hello, null!, TestContext.Current.CancellationToken);
        Assert.False(attached.IsCompleted);
        Assert.False(bridge.Gate.IsDecided);

        bridge.Attach(inbox);

        Assert.NotNull((await attached.WaitAsync(Ipc.IpcTestSupport.Guard, TestContext.Current.CancellationToken)).Sink);
        Assert.Same(Hello, Assert.Single(inbox.Hellos));
    }

    [Fact]
    public async Task A_session_that_goes_away_stops_waiting()
    {
        using var gone = new CancellationTokenSource();
        Task<InboxAttachResult> attached = new InboxHostBridge().AttachAsync(Hello, null!, gone.Token);

        await gone.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => attached);
    }
}
