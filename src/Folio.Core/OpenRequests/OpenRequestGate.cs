namespace Folio.Core.OpenRequests;

/// <summary>
/// How often connectors may ask (ADR 0881 section 3, rule 2): one request a second, one at a time in the whole app, and none for
/// <see cref="QuietTime"/> after a No. Nothing is queued: a request at the wrong time is refused as busy. Thread-safe.
/// </summary>
public sealed class OpenRequestGate(TimeProvider time)
{
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan QuietTime = TimeSpan.FromSeconds(30);

    private readonly Lock _lock = new();
    private readonly TimeProvider _time = time ?? throw new ArgumentNullException(nameof(time));
    private bool _isTaken;
    private long? _takenAt;
    private long? _refusedAt;

    /// <summary>Takes the turn for one request. False: too soon, another one is still being handled, or the quiet time runs.
    /// After true, call <see cref="Finish"/> once.</summary>
    public bool TryTake()
    {
        lock (_lock)
        {
            if (_isTaken || IsWithin(_takenAt, MinInterval) || IsWithin(_refusedAt, QuietTime))
            {
                return false;
            }

            _isTaken = true;
            _takenAt = _time.GetTimestamp();
            return true;
        }
    }

    /// <summary>The request is done. <paramref name="saidNo"/>: the person answered No or let the question pass, so the quiet time starts.</summary>
    public void Finish(bool saidNo)
    {
        lock (_lock)
        {
            _isTaken = false;
            if (saidNo)
            {
                _refusedAt = _time.GetTimestamp();
            }
        }
    }

    // The timestamp clock, not the wall clock: setting the computer's time must not end or extend the wait.
    private bool IsWithin(long? since, TimeSpan span) => since is { } start && _time.GetElapsedTime(start) < span;
}
