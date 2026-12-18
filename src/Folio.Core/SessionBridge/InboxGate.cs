namespace Folio.Core.SessionBridge;

/// <summary>What <see cref="InboxGate.AdmitAsync"/> decided for one session's hello.</summary>
public enum InboxAdmission
{
    /// <summary>The session may connect: the connector is on, it was switched on while the hello waited ("Always allow"), or the
    /// person allowed this session's connection ("Allow this session").</summary>
    Admitted,

    /// <summary>The person chose Deny for this session's connection.</summary>
    Denied,

    /// <summary>Nobody answered within <see cref="SessionBridgeProtocol.PermissionAnswerTimeout"/>.</summary>
    NotAnswered,

    /// <summary><see cref="InboxGate.MaxWaiting"/> hellos wait already; this one is refused without asking.</summary>
    TooManyWaiting,
}

/// <summary>
/// One session's hello that waits for the person's answer while the Claude sessions connector is off (ADR 0844 amendment, owner
/// answer q52). Every string is the session's own display text, as it reported it: never a path to open or a command.
/// </summary>
/// <param name="Id">This request's number (unique for the gate's life; one per connection's hello).</param>
/// <param name="Session">The session id.</param>
/// <param name="Name">The session's name.</param>
/// <param name="Cwd">The session's folder, as text.</param>
/// <param name="Client">What sent it, for example <c>folio-link/0.1</c>.</param>
/// <param name="AskedAt">When the hello arrived.</param>
/// <param name="ExpiresAt">When it is refused as not answered.</param>
public sealed record InboxConnectRequest(long Id, string Session, string Name, string Cwd, string Client, DateTimeOffset AskedAt, DateTimeOffset ExpiresAt);

/// <summary>
/// The on/off switch of the Claude sessions connector at the pipe (ADR 0841 decision 3, ADR 0844 and its amendment). The
/// <see cref="Ipc.InboxEndpoint"/> asks it at every <c>hello</c> (<see cref="AdmitAsync"/>):
/// <list type="bullet">
/// <item>On: the hello is admitted.</item>
/// <item>Off: the hello <b>waits</b> while Folio asks the person (<see cref="Waiting"/>, <see cref="WaitingChanged"/>). The person
/// answers with <see cref="AllowOnce"/> (only that connection; the setting stays off), "Always allow" (the app turns the setting
/// on, which calls <see cref="Set"/> and admits every waiting hello) or <see cref="Deny"/>. No answer within
/// <see cref="SessionBridgeProtocol.PermissionAnswerTimeout"/> refuses it as not answered. A hello whose connection goes away
/// stops waiting (its cancellation) and leaves the queue.</item>
/// <item>Undecided (before the settings are read): the hello waits until <see cref="Set"/> was called once, so it is neither
/// accepted nor refused on a guess.</item>
/// </list>
/// Turning the gate off ends every live session (<see cref="Closed"/>). The gate never shows anything itself. Thread-safe.
/// </summary>
public sealed class InboxGate
{
    /// <summary>The most hellos that wait for an answer at once (the Inbox's session limit).</summary>
    public const int MaxWaiting = 32;

    private readonly TaskCompletionSource _decided = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Lock _lock = new();
    private readonly List<Pending> _waiting = [];
    private readonly TimeProvider _time;
    private volatile bool _isOpen;
    private long _nextId;

    /// <summary>A gate that is undecided until <see cref="Set"/>.</summary>
    public InboxGate()
        : this(TimeProvider.System)
    {
    }

    /// <summary>An undecided gate whose answer time limit runs on <paramref name="time"/> (tests).</summary>
    public InboxGate(TimeProvider time)
    {
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    /// <summary>A gate decided from the start (tests, and callers that know the setting already).</summary>
    public InboxGate(bool isOpen)
        : this(isOpen, TimeProvider.System)
    {
    }

    /// <summary>A gate decided from the start whose answer time limit runs on <paramref name="time"/>.</summary>
    public InboxGate(bool isOpen, TimeProvider time)
        : this(time)
    {
        Set(isOpen);
    }

    /// <summary>True when sessions are accepted. False while undecided.</summary>
    public bool IsOpen => _isOpen;

    /// <summary>True once <see cref="Set"/> has been called.</summary>
    public bool IsDecided => _decided.Task.IsCompleted;

    /// <summary>The hellos that wait for the person's answer, in arrival order (a snapshot).</summary>
    public IReadOnlyList<InboxConnectRequest> Waiting
    {
        get
        {
            lock (_lock)
            {
                return [.. _waiting.Select(p => p.Request)];
            }
        }
    }

    /// <summary>Raised (on the caller's thread of <see cref="Set"/>) when the gate closes after being open: live sessions end.</summary>
    public event EventHandler? Closed;

    /// <summary>Raised, on any thread, when a hello starts or stops waiting for the person. Read <see cref="Waiting"/>.</summary>
    public event EventHandler? WaitingChanged;

    /// <summary>Opens or closes the gate. Opening it admits every waiting hello; closing it ends every live session
    /// (<see cref="Closed"/>).</summary>
    public void Set(bool isOpen)
    {
        bool closed;
        List<Pending> admitted = [];
        lock (_lock)
        {
            closed = _isOpen && !isOpen;
            _isOpen = isOpen;
            if (isOpen)
            {
                admitted.AddRange(_waiting);
                _waiting.Clear();
            }
        }

        _decided.TrySetResult();
        foreach (Pending pending in admitted)
        {
            pending.Resolve(InboxAdmission.Admitted);
        }

        if (admitted.Count > 0)
        {
            WaitingChanged?.Invoke(this, EventArgs.Empty);
        }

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

    /// <summary>
    /// Decides whether <paramref name="hello"/>'s connection may go on. Waits while the gate is undecided; admits at once when it
    /// is open; otherwise queues the hello for the person and calls <paramref name="onWaiting"/> once (the endpoint tells the
    /// session it waits), then waits for the answer or the time limit. Cancelling <paramref name="cancellationToken"/> (the
    /// connection went away, Folio shuts down) removes the hello from the queue and throws.
    /// </summary>
    public async Task<InboxAdmission> AdmitAsync(SessionHello hello, Action? onWaiting, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hello);
        await _decided.Task.WaitAsync(cancellationToken).ConfigureAwait(false);

        Pending pending;
        lock (_lock)
        {
            if (_isOpen)
            {
                return InboxAdmission.Admitted;
            }

            if (_waiting.Count >= MaxWaiting)
            {
                return InboxAdmission.TooManyWaiting;
            }

            DateTimeOffset now = _time.GetUtcNow();
            TimeSpan limit = SessionBridgeProtocol.PermissionAnswerTimeout;
            pending = new Pending(new InboxConnectRequest(++_nextId, hello.Session, hello.Name, hello.Cwd, hello.Client, now, now + limit));
            _waiting.Add(pending);
            pending.Timer = _time.CreateTimer(_ => Decide(pending.Request.Id, InboxAdmission.NotAnswered), null, limit, Timeout.InfiniteTimeSpan);
        }

        WaitingChanged?.Invoke(this, EventArgs.Empty);
        onWaiting?.Invoke();
        try
        {
            return await pending.Decided.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (Remove(pending))
            {
                WaitingChanged?.Invoke(this, EventArgs.Empty);
            }

            throw;
        }
        finally
        {
            pending.Timer?.Dispose();
        }
    }

    /// <summary>"Allow this session": admits only request <paramref name="requestId"/>'s connection; the gate stays off. False when
    /// it no longer waits (answered, timed out, gone).</summary>
    public bool AllowOnce(long requestId) => Decide(requestId, InboxAdmission.Admitted);

    /// <summary>"Deny": refuses request <paramref name="requestId"/>'s connection (it does not ask again on that connection; a new
    /// connection asks again). False when it no longer waits.</summary>
    public bool Deny(long requestId) => Decide(requestId, InboxAdmission.Denied);

    private bool Decide(long requestId, InboxAdmission admission)
    {
        Pending? pending;
        lock (_lock)
        {
            pending = _waiting.Find(p => p.Request.Id == requestId);
            if (pending is null)
            {
                return false;
            }

            _waiting.Remove(pending);
        }

        pending.Resolve(admission);
        WaitingChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private bool Remove(Pending pending)
    {
        lock (_lock)
        {
            return _waiting.Remove(pending);
        }
    }

    private sealed class Pending(InboxConnectRequest request)
    {
        public InboxConnectRequest Request { get; } = request;

        public TaskCompletionSource<InboxAdmission> Decided { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ITimer? Timer { get; set; }

        public void Resolve(InboxAdmission admission) => Decided.TrySetResult(admission);
    }
}
