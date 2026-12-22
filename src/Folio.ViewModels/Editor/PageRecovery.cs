namespace Folio.ViewModels.Editor;

/// <summary>What a view does after its page was lost (its renderer or browser process ended).</summary>
public enum PageLossAction
{
    /// <summary>Load the page again now.</summary>
    Reload,

    /// <summary>The view is hidden: load the page when it is shown next.</summary>
    WaitUntilShown,

    /// <summary>The page was lost too often: do not load it again until the user asks.</summary>
    Stop,
}

/// <summary>
/// Decides whether a view whose page crashed loads it again (ADR 0865). A shown page is loaded again at most
/// <see cref="MaxReloads"/> times within <see cref="Window"/>; the next crash in that time stops the view until the user asks for
/// another try. Crashes older than the window no longer count, so a page that then works for a while has all its tries again.
/// A hidden view loads nothing and uses no try: it may only share the process of the page that crashed, and a hidden page that
/// crashes on its own cannot loop. One object per view; used on one thread.
/// </summary>
public sealed class PageRecovery
{
    /// <summary>How often a page is loaded again within <see cref="DefaultWindow"/>.</summary>
    public const int DefaultMaxReloads = 3;

    /// <summary>The time in which crashes count together. Long enough that a page that dies after a minute each time stops too.</summary>
    public static readonly TimeSpan DefaultWindow = TimeSpan.FromMinutes(5);

    private readonly TimeProvider _time;
    private readonly Queue<long> _crashes = new();
    private State _state;

    public PageRecovery(TimeProvider? time = null, int maxReloads = DefaultMaxReloads, TimeSpan? window = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxReloads);
        _time = time ?? TimeProvider.System;
        MaxReloads = maxReloads;
        Window = window ?? DefaultWindow;
    }

    private enum State
    {
        Running,
        Waiting,
        Stopped,
    }

    public int MaxReloads { get; }

    public TimeSpan Window { get; }

    /// <summary>False while the view waits to be shown or has stopped: then nothing but <see cref="Shown"/> or <see cref="TryAgain"/> loads the page.</summary>
    public bool MayLoad => _state == State.Running;

    /// <summary>True after <see cref="PageLossAction.Stop"/> or <see cref="Fail"/>, until <see cref="TryAgain"/>.</summary>
    public bool IsStopped => _state == State.Stopped;

    /// <summary>The page is gone.</summary>
    /// <param name="shown">The view is on screen.</param>
    public PageLossAction PageLost(bool shown)
    {
        if (_state == State.Stopped)
        {
            return PageLossAction.Stop;
        }

        if (!shown)
        {
            _state = State.Waiting;
            return PageLossAction.WaitUntilShown;
        }

        while (_crashes.TryPeek(out long oldest) && _time.GetElapsedTime(oldest) >= Window)
        {
            _crashes.Dequeue();
        }

        if (_crashes.Count >= MaxReloads)
        {
            _state = State.Stopped;
            return PageLossAction.Stop;
        }

        _crashes.Enqueue(_time.GetTimestamp());
        _state = State.Running;
        return PageLossAction.Reload;
    }

    /// <summary>The view came on screen. True when its page was lost while hidden and must be loaded now.</summary>
    public bool Shown()
    {
        if (_state != State.Waiting)
        {
            return false;
        }

        _state = State.Running;
        return true;
    }

    /// <summary>The page could not be started again at all: stop until the user asks.</summary>
    public void Fail() => _state = State.Stopped;

    /// <summary>The user asks for the page again: all tries are given back. True when it must be loaded now; false when the view
    /// had not stopped, or is hidden and loads when it is shown.</summary>
    public bool TryAgain(bool shown)
    {
        if (_state != State.Stopped)
        {
            return false;
        }

        _crashes.Clear();
        _state = shown ? State.Running : State.Waiting;
        return shown;
    }
}
