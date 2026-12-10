namespace Folio.Core.Preview;

/// <summary>Why <see cref="ExternalLinkGate.TryPass"/> let a link through or not.</summary>
public enum ExternalLinkVerdict
{
    /// <summary>Open it.</summary>
    Open,

    /// <summary>The page started it without a user gesture (a timer, a load handler, a meta refresh, a script redirect).</summary>
    NotUserInitiated,

    /// <summary>Another link was opened less than <see cref="ExternalLinkGate.MinimumInterval"/> ago.</summary>
    TooSoon,
}

/// <summary>
/// Decides whether a link out of the isolated HTML view may reach the system browser (SPEC 5.6, ADR 0403): only when the
/// browser says the navigation came from a user gesture, and at most one per <see cref="MinimumInterval"/>, so a page can
/// never open browser tabs on its own or in a loop. Thread-safe.
/// </summary>
public sealed class ExternalLinkGate
{
    /// <summary>The shortest time between two links handed to the system.</summary>
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromSeconds(1);

    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private long _last = long.MinValue;

    public ExternalLinkGate(TimeProvider? timeProvider = null)
    {
        _time = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Records and returns the verdict for one link the page asked to open.</summary>
    public ExternalLinkVerdict TryPass(bool isUserInitiated)
    {
        if (!isUserInitiated)
        {
            return ExternalLinkVerdict.NotUserInitiated;
        }

        long now = _time.GetTimestamp();
        lock (_gate)
        {
            if (_last != long.MinValue && _time.GetElapsedTime(_last, now) < MinimumInterval)
            {
                return ExternalLinkVerdict.TooSoon;
            }

            _last = now;
            return ExternalLinkVerdict.Open;
        }
    }
}
