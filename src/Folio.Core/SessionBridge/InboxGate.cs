namespace Folio.Core.SessionBridge;

/// <summary>
/// The on/off switch of the Claude sessions connector at the pipe (ADR 0841 decision 3, ADR 0844). The <see cref="Ipc.InboxEndpoint"/>
/// asks it at every <c>hello</c>: while it is off the hello is refused with <c>error connectorOff</c>, and turning it off ends every
/// live session the same way. The app sets it from the <c>connections.claudeSessions</c> setting.
/// <para>A gate starts <em>undecided</em>: the pipe server starts before the settings are read, and a quiet start by <c>folio
/// bridge</c> sends its hello at once. A hello waits (with the connection's own cancellation) until <see cref="Set"/> was called
/// once, so it is neither accepted nor refused on a guess.</para>
/// Thread-safe.
/// </summary>
public sealed class InboxGate
{
    private readonly TaskCompletionSource _decided = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Lock _lock = new();
    private volatile bool _isOpen;

    /// <summary>A gate that is undecided until <see cref="Set"/>.</summary>
    public InboxGate()
    {
    }

    /// <summary>A gate decided from the start (tests, and callers that know the setting already).</summary>
    public InboxGate(bool isOpen)
    {
        Set(isOpen);
    }

    /// <summary>True when sessions are accepted. False while undecided.</summary>
    public bool IsOpen => _isOpen;

    /// <summary>True once <see cref="Set"/> has been called.</summary>
    public bool IsDecided => _decided.Task.IsCompleted;

    /// <summary>Raised (on the caller's thread of <see cref="Set"/>) when the gate closes after being open: live sessions end.</summary>
    public event EventHandler? Closed;

    /// <summary>Opens or closes the gate. Closing it ends every live session (<see cref="Closed"/>).</summary>
    public void Set(bool isOpen)
    {
        bool closed;
        lock (_lock)
        {
            closed = _isOpen && !isOpen;
            _isOpen = isOpen;
        }

        _decided.TrySetResult();
        if (closed)
        {
            Closed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Waits until the gate was set once, then says whether it is open.</summary>
    public async Task<bool> IsOpenAsync(CancellationToken cancellationToken)
    {
        await _decided.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        return _isOpen;
    }
}
