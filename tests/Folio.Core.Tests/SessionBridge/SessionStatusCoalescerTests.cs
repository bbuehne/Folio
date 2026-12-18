using Folio.Core.SessionBridge;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Folio.Core.Tests.SessionBridge;

/// <summary>The per-session rate limit on <c>session.status</c> (folio-ltg.11): at most one status per interval reaches the Inbox,
/// the latest one; other messages pass straight through; nothing reaches the sink after Close.</summary>
public sealed class SessionStatusCoalescerTests
{
    private static readonly TimeSpan Interval = SessionBridgeProtocol.StatusMinInterval;

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero));
    private readonly RecordingSink _sink = new();

    private static SessionStatus Status(int n) => new("s-1", SessionState.Working, "report " + n);

    [Fact]
    public void TheFirstStatus_PassesAtOnce_AndAFloodBecomesOneUpdatePerInterval_TheLatest()
    {
        using var coalescer = new SessionStatusCoalescer(_sink, _time);
        Assert.Equal(TimeSpan.FromSeconds(1), Interval);

        coalescer.Offer(Status(0));
        Assert.Equal<SessionMessage>([Status(0)], _sink.Received);

        for (int i = 1; i <= 10_000; i++)
        {
            coalescer.Offer(Status(i));
        }

        Assert.Single(_sink.Received); // nothing more until the interval ends
        _time.Advance(Interval - TimeSpan.FromMilliseconds(1));
        Assert.Single(_sink.Received);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal<SessionMessage>([Status(0), Status(10_000)], _sink.Received); // latest wins
        Assert.Equal(9_999, coalescer.Dropped);

        _time.Advance(Interval * 5);
        Assert.Equal(2, _sink.Received.Count); // nothing was waiting
    }

    [Fact]
    public void AStatusAfterAQuietInterval_PassesAtOnce()
    {
        using var coalescer = new SessionStatusCoalescer(_sink, _time);

        coalescer.Offer(Status(1));
        _time.Advance(Interval);
        coalescer.Offer(Status(2));
        _time.Advance(TimeSpan.FromMilliseconds(400));
        coalescer.Offer(Status(3)); // too soon: waits 600 ms
        Assert.Equal<SessionMessage>([Status(1), Status(2)], _sink.Received);

        _time.Advance(TimeSpan.FromMilliseconds(600));
        Assert.Equal<SessionMessage>([Status(1), Status(2), Status(3)], _sink.Received);
    }

    [Fact]
    public void OtherMessages_PassStraightThrough_InOrder()
    {
        using var coalescer = new SessionStatusCoalescer(_sink, _time);
        var add = new SessionItemAdd("s-1", "q1", InboxItemKind.Note, "t", null, [], null, null, InboxPriority.Medium, false);

        coalescer.Offer(Status(1));
        coalescer.Offer(Status(2));
        coalescer.Deliver(add);
        coalescer.Deliver(add);

        Assert.Equal<SessionMessage>([Status(1), add, add], _sink.Received);
        _time.Advance(Interval);
        Assert.Equal<SessionMessage>([Status(1), add, add, Status(2)], _sink.Received);
    }

    [Fact]
    public void AfterClose_NothingReachesTheSink_AndAWaitingStatusIsDropped()
    {
        var coalescer = new SessionStatusCoalescer(_sink, _time);
        coalescer.Offer(Status(1));
        coalescer.Offer(Status(2)); // waits

        coalescer.Close();
        _time.Advance(Interval * 3);
        coalescer.Offer(Status(3));
        coalescer.Deliver(Status(4));

        Assert.Equal<SessionMessage>([Status(1)], _sink.Received);
        coalescer.Dispose(); // twice is fine
    }

    private sealed class RecordingSink : IInboxSessionSink
    {
        private readonly Lock _gate = new();
        private readonly List<SessionMessage> _received = [];

        public List<SessionMessage> Received
        {
            get
            {
                lock (_gate)
                {
                    return [.. _received];
                }
            }
        }

        public void Receive(SessionMessage message)
        {
            lock (_gate)
            {
                _received.Add(message);
            }
        }

        public void End(InboxSessionEnd reason)
        {
        }
    }
}
