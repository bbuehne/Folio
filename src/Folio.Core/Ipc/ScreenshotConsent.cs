using System.Text;

namespace Folio.Core.Ipc;

/// <summary>What <see cref="ScreenshotConsent.RequestAsync"/> decided for one screenshot request.</summary>
public enum ScreenshotConsentAnswer
{
    /// <summary>The person chose "Allow screenshots for this session" (now or earlier for the same session).</summary>
    Allowed,

    /// <summary>The person chose Deny for this session (now or earlier); it is not asked again.</summary>
    Denied,

    /// <summary>Nobody answered within <see cref="ScreenshotConsent.AnswerTimeout"/>. Nothing is recorded: a later request asks again.</summary>
    NotAnswered,

    /// <summary><see cref="ScreenshotConsent.MaxWaiting"/> sessions wait already; this one is refused without asking.</summary>
    TooManyWaiting,
}

/// <summary>
/// One MCP session's first screenshot request, waiting for the person's answer (ADR 0715 amendment, owner answer q55).
/// </summary>
/// <param name="Id">This request's number (unique for the broker's life).</param>
/// <param name="Session">The session's id (one per <c>folio mcp</c> process, that is one per MCP client connection).</param>
/// <param name="Client">The MCP client's name as it reported it (display text only, cleaned by <see cref="ScreenshotConsent.CleanClientName"/>).</param>
/// <param name="AskedAt">When the first request arrived.</param>
/// <param name="ExpiresAt">When it is refused as not answered.</param>
public sealed record ScreenshotConsentRequest(long Id, string Session, string Client, DateTimeOffset AskedAt, DateTimeOffset ExpiresAt);

/// <summary>
/// Per-session consent for the MCP <c>screenshot</c> tool (ADR 0715 amendment, owner answer q55). The first request of a session
/// (one <c>folio mcp</c> process, so one MCP client connection) waits while Folio asks the person; the answer holds for that session
/// only, in memory (a new connection, or a restarted Folio, asks again):
/// <list type="bullet">
/// <item><see cref="Allow"/>: this and later requests of the session are allowed.</item>
/// <item><see cref="Deny"/>: this and later requests of the session are refused without asking again.</item>
/// <item>No answer within <see cref="AnswerTimeout"/>: refused as not answered; nothing is recorded, so the next request asks again.</item>
/// <item>Requests of a session that already waits join the same question (one prompt per session, however many calls).</item>
/// <item>A request whose caller goes away stops waiting; when no caller of a question is left, the question leaves the queue.</item>
/// </list>
/// Nothing here shows anything or captures anything: the shell shows <see cref="Waiting"/> and captures only after
/// <see cref="ScreenshotConsentAnswer.Allowed"/>. Thread-safe.
/// </summary>
public sealed class ScreenshotConsent
{
    /// <summary>The most sessions that wait for an answer at once.</summary>
    public const int MaxWaiting = 16;

    /// <summary>The most sessions whose answer is remembered; beyond it the oldest answer is forgotten (that session asks again).</summary>
    public const int MaxRemembered = 256;

    /// <summary>Longest client name shown; longer names are cut.</summary>
    public const int MaxClientNameLength = 80;

    /// <summary>How long a request waits for the person before it is refused as not answered.</summary>
    public static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(60);

    private readonly Lock _lock = new();
    private readonly List<Pending> _waiting = [];
    private readonly Dictionary<string, bool> _decisions = new(StringComparer.Ordinal);
    private readonly Queue<string> _decisionOrder = new();
    private readonly TimeProvider _time;
    private long _nextId;

    public ScreenshotConsent()
        : this(TimeProvider.System)
    {
    }

    /// <summary>A broker whose answer time limit runs on <paramref name="time"/> (tests).</summary>
    public ScreenshotConsent(TimeProvider time)
    {
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    /// <summary>The sessions that wait for the person's answer, in arrival order (a snapshot).</summary>
    public IReadOnlyList<ScreenshotConsentRequest> Waiting
    {
        get
        {
            lock (_lock)
            {
                return [.. _waiting.Select(p => p.Request)];
            }
        }
    }

    /// <summary>Raised, on any thread, when a session starts or stops waiting for the person. Read <see cref="Waiting"/>.</summary>
    public event EventHandler? WaitingChanged;

    /// <summary>The recorded answer of <paramref name="session"/>: true allowed, false denied, null not decided.</summary>
    public bool? DecisionFor(string session)
    {
        ArgumentNullException.ThrowIfNull(session);
        lock (_lock)
        {
            return _decisions.TryGetValue(session, out bool allowed) ? allowed : null;
        }
    }

    /// <summary>
    /// Decides whether <paramref name="session"/> may take a screenshot now. Returns at once when the session's answer is recorded;
    /// otherwise asks (or joins the session's question that already waits) and waits for the answer or the time limit. Cancelling
    /// <paramref name="cancellationToken"/> (the caller went away, Folio shuts down) stops this caller waiting and throws.
    /// </summary>
    /// <param name="session">The session's id.</param>
    /// <param name="client">The MCP client's name, as it reported it (cleaned here).</param>
    public async Task<ScreenshotConsentAnswer> RequestAsync(string session, string? client, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(session);
        cancellationToken.ThrowIfCancellationRequested();
        Pending pending;
        bool asked = false;
        lock (_lock)
        {
            if (_decisions.TryGetValue(session, out bool allowed))
            {
                return allowed ? ScreenshotConsentAnswer.Allowed : ScreenshotConsentAnswer.Denied;
            }

            Pending? existing = _waiting.Find(p => string.Equals(p.Request.Session, session, StringComparison.Ordinal));
            if (existing is not null)
            {
                pending = existing;
            }
            else
            {
                if (_waiting.Count >= MaxWaiting)
                {
                    return ScreenshotConsentAnswer.TooManyWaiting;
                }

                DateTimeOffset now = _time.GetUtcNow();
                pending = new Pending(new ScreenshotConsentRequest(++_nextId, session, CleanClientName(client), now, now + AnswerTimeout));
                _waiting.Add(pending);
                long id = pending.Request.Id;
                pending.Timer = _time.CreateTimer(_ => Decide(id, ScreenshotConsentAnswer.NotAnswered), null, AnswerTimeout, Timeout.InfiniteTimeSpan);
                asked = true;
            }

            pending.Waiters++;
        }

        if (asked)
        {
            WaitingChanged?.Invoke(this, EventArgs.Empty);
        }

        try
        {
            return await pending.Decided.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            bool removed = false;
            lock (_lock)
            {
                pending.Waiters--;
                if (pending.Waiters <= 0 && _waiting.Remove(pending))
                {
                    removed = true;
                }
            }

            if (removed)
            {
                pending.Timer?.Dispose();
                pending.Decided.TrySetResult(ScreenshotConsentAnswer.NotAnswered);
                WaitingChanged?.Invoke(this, EventArgs.Empty);
            }

            throw;
        }
    }

    /// <summary>"Allow screenshots for this session": request <paramref name="requestId"/>'s session may take screenshots until it
    /// disconnects. False when it no longer waits (answered, timed out, gone).</summary>
    public bool Allow(long requestId) => Decide(requestId, ScreenshotConsentAnswer.Allowed);

    /// <summary>"Deny": refuses request <paramref name="requestId"/>'s session, now and for its later requests, without asking again.
    /// False when it no longer waits.</summary>
    public bool Deny(long requestId) => Decide(requestId, ScreenshotConsentAnswer.Denied);

    /// <summary>
    /// The client name as display text: control and format characters (bidirectional overrides included) become spaces, runs of
    /// white space become one, and it is cut to <see cref="MaxClientNameLength"/>. Empty or missing gives "an unnamed client".
    /// </summary>
    public static string CleanClientName(string? client)
    {
        if (string.IsNullOrWhiteSpace(client))
        {
            return "an unnamed client";
        }

        var text = new StringBuilder(Math.Min(client.Length, MaxClientNameLength + 1));
        bool space = false;
        foreach (char c in client)
        {
            System.Globalization.UnicodeCategory category = char.GetUnicodeCategory(c);
            bool blank = char.IsWhiteSpace(c) || char.IsControl(c)
                || category is System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.Surrogate
                    or System.Globalization.UnicodeCategory.OtherNotAssigned or System.Globalization.UnicodeCategory.LineSeparator
                    or System.Globalization.UnicodeCategory.ParagraphSeparator;
            if (blank)
            {
                space = text.Length > 0;
                continue;
            }

            if (space)
            {
                text.Append(' ');
                space = false;
            }

            text.Append(c);
            if (text.Length > MaxClientNameLength)
            {
                break;
            }
        }

        if (text.Length == 0)
        {
            return "an unnamed client";
        }

        return text.Length > MaxClientNameLength ? text.ToString(0, MaxClientNameLength) + "…" : text.ToString();
    }

    private bool Decide(long requestId, ScreenshotConsentAnswer answer)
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
            if (answer is ScreenshotConsentAnswer.Allowed or ScreenshotConsentAnswer.Denied)
            {
                Remember(pending.Request.Session, answer == ScreenshotConsentAnswer.Allowed);
            }
        }

        pending.Timer?.Dispose();
        pending.Decided.TrySetResult(answer);
        WaitingChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private void Remember(string session, bool allowed)
    {
        if (!_decisions.ContainsKey(session))
        {
            _decisionOrder.Enqueue(session);
        }

        _decisions[session] = allowed;
        while (_decisions.Count > MaxRemembered && _decisionOrder.TryDequeue(out string? oldest))
        {
            _decisions.Remove(oldest);
        }
    }

    private sealed class Pending(ScreenshotConsentRequest request)
    {
        public ScreenshotConsentRequest Request { get; } = request;

        public TaskCompletionSource<ScreenshotConsentAnswer> Decided { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ITimer? Timer { get; set; }

        public int Waiters { get; set; }
    }
}
