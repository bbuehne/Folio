namespace Folio.Core.SessionBridge;

/// <summary>
/// One session connection's way into its <see cref="IInboxSessionSink"/> (ADR 0840 amendment, folio-ltg.11): every message goes
/// through <see cref="Deliver"/>, and <c>session.status</c> goes through <see cref="Offer"/>, which passes on at most one status per
/// <see cref="SessionBridgeProtocol.StatusMinInterval"/>. A status that arrives sooner waits for the end of the interval; a newer
/// one replaces it (latest wins), so a session that sends thousands of statuses a second costs Folio one update per interval.
/// </summary>
/// <remarks>
/// Calls into the sink are serialized by one lock (a waiting status is delivered from a timer thread), and none happens after
/// <see cref="Close"/> returns, so the endpoint can call <see cref="IInboxSessionSink.End"/> last, as its contract says.
/// </remarks>
internal sealed class SessionStatusCoalescer : IDisposable
{
    private readonly IInboxSessionSink _sink;
    private readonly TimeProvider _time;
    private readonly TimeSpan _interval;
    private readonly Lock _gate = new();
    private long? _lastDelivered;
    private SessionStatus? _waiting;
    private ITimer? _timer;
    private bool _closed;

    public SessionStatusCoalescer(IInboxSessionSink sink, TimeProvider time, TimeSpan? interval = null)
    {
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _interval = interval ?? SessionBridgeProtocol.StatusMinInterval;
    }

    /// <summary>How many statuses were replaced by a newer one before they were passed on (for tests and logs).</summary>
    public int Dropped { get; private set; }

    /// <summary>Passes <paramref name="message"/> to the sink now (any message but a status).</summary>
    public void Deliver(SessionMessage message)
    {
        lock (_gate)
        {
            if (!_closed)
            {
                _sink.Receive(message);
            }
        }
    }

    /// <summary>Passes <paramref name="status"/> on now if the last one was passed on at least an interval ago; otherwise keeps it
    /// (replacing one that waits) until the interval ends.</summary>
    public void Offer(SessionStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        lock (_gate)
        {
            if (_closed)
            {
                return;
            }

            if (_waiting is not null)
            {
                _waiting = status;
                Dropped++;
                return;
            }

            long now = _time.GetTimestamp();
            TimeSpan since = _lastDelivered is { } last ? _time.GetElapsedTime(last, now) : TimeSpan.MaxValue;
            if (since >= _interval)
            {
                _lastDelivered = now;
                _sink.Receive(status);
                return;
            }

            _waiting = status;
            _timer ??= _time.CreateTimer(_ => Flush(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _timer.Change(_interval - since, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Drops a waiting status and stops; nothing reaches the sink after this returns.</summary>
    public void Close()
    {
        lock (_gate)
        {
            _closed = true;
            _waiting = null;
            _timer?.Dispose();
            _timer = null;
        }
    }

    public void Dispose() => Close();

    private void Flush()
    {
        lock (_gate)
        {
            if (_closed || _waiting is not { } status)
            {
                return;
            }

            _waiting = null;
            _lastDelivered = _time.GetTimestamp();
            _sink.Receive(status);
        }
    }
}
