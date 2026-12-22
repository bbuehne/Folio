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

    /// <summary>The user cancelled the link prompt less than <see cref="ExternalLinkGate.QuietAfterCancel"/> ago (ADR 0857).</summary>
    Quiet,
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

    /// <summary>How long a document's links are dropped after its user cancelled the link prompt, so a page cannot keep asking.</summary>
    public static readonly TimeSpan QuietAfterCancel = TimeSpan.FromSeconds(30);

    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private long _last = long.MinValue;
    private long _cancelled = long.MinValue;

    public ExternalLinkGate(TimeProvider? timeProvider = null)
    {
        _time = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Whether the user may be asked about a link now (ADR 0857): <see cref="ExternalLinkVerdict.Quiet"/> for
    /// <see cref="QuietAfterCancel"/> after <see cref="NoteAnswer"/> reported a Cancel. Asked after <see cref="TryPass"/>, and not
    /// for a site the user always opens.
    /// </summary>
    public ExternalLinkVerdict TryAsk()
    {
        lock (_gate)
        {
            return _cancelled != long.MinValue && _time.GetElapsedTime(_cancelled) < QuietAfterCancel
                ? ExternalLinkVerdict.Quiet
                : ExternalLinkVerdict.Open;
        }
    }

    /// <summary>
    /// The user answered the link prompt. The one-second interval starts again now, so a link that waited behind the prompt does
    /// not follow at once; after a Cancel the document is quiet for <see cref="QuietAfterCancel"/>.
    /// </summary>
    public void NoteAnswer(bool cancelled)
    {
        lock (_gate)
        {
            _last = _time.GetTimestamp();
            _cancelled = cancelled ? _last : long.MinValue;
        }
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
