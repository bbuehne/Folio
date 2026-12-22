using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.SessionBridge;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Inbox;

/// <summary>
/// The Inbox model (ADR 0840, concept docs/design/claude-session-bridge.md): the questions, tasks and notes that connected Claude
/// sessions have for the person, grouped by session, and the answers the person gives. It is the <see cref="IInboxHost"/> of the
/// primary's <c>inbox</c> pipe capability. The Inbox panel of every window shows it (ADR 0844).
/// </summary>
/// <remarks>
/// <para><b>Trust rules (concept section 6), enforced here by construction.</b></para>
/// <list type="bullet">
/// <item>Only what the person typed or chose becomes an answer: an answer is composed solely from an item's
/// <see cref="InboxItemViewModel.DraftText"/> (the text box) and the options the person marked
/// (<see cref="InboxOptionViewModel.IsChosen"/>), sent by that item's <see cref="InboxItemViewModel.SendAnswerCommand"/>. No member
/// takes text to send, and the way back to a session (<see cref="IInboxSessionPeer"/>) is never exposed.</item>
/// <item>Messages, never approvals: the protocol's only outgoing message is <c>answer</c>.</item>
/// <item>No cross-talk: an item's answer goes to the peer of the session that added it, named with that session's id; the pipe
/// endpoint refuses an answer for another session as well.</item>
/// <item>Nothing here activates or shows a window: the model depends on <see cref="IUiDispatcher"/> only (the browser and clipboard
/// seams of <see cref="AttachShell"/> are used by the Open and Copy commands of an address or snippet alone), and raises nothing
/// but property and collection changes (a badge can bind to <see cref="OpenItemCount"/>).</item>
/// <item>Incoming text is never interpreted: titles, bodies, options, names, folders and status reports are kept and shown as
/// given (plain text in the panel, ADR 0844 decision 2); nothing opens a path, and Folio opens or copies nothing on its own: the web
/// addresses and snippets found in an item (<see cref="InboxItemViewModel.Parts"/>) act only on the person's command (ADR 0844
/// amendment folio-zsd), and no session's text is sent to any session.</item>
/// </list>
/// <para>Threading: <see cref="IInboxHost.AttachAsync"/> and the sinks are called on pipe threads and marshal through the
/// dispatcher, in order; everything else runs on the UI thread.</para>
/// </remarks>
public sealed class InboxViewModel : ObservableObject, IInboxHost
{
    /// <summary>The most sessions kept (live and ended). When full, the oldest ended session makes room; with none ended, a new
    /// session is refused (<c>tooManySessions</c>).</summary>
    public const int MaxSessions = 32;

    /// <summary>The most items one session may have at a time (<c>tooManyItems</c> beyond).</summary>
    public const int MaxItemsPerSession = 200;

    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly ObservableCollection<InboxSessionViewModel> _sessions = [];

    /// <param name="dispatcher">The UI thread.</param>
    /// <param name="history">Where answers are kept 30 days (ADR 0844); null keeps them for this run only.</param>
    /// <param name="time">The clock of the answer history (tests pass a fake one).</param>
    public InboxViewModel(IUiDispatcher dispatcher, InboxHistoryStore? history = null, TimeProvider? time = null)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _time = time ?? TimeProvider.System;
        Sessions = new ReadOnlyObservableCollection<InboxSessionViewModel>(_sessions);
        History = new InboxHistoryViewModel(_dispatcher, history, _time);
    }

    /// <summary>
    /// Gives the panel's Open and Copy buttons (ADR 0844 decision 2, amended) the system's browser and clipboard. Both are used only
    /// when the person presses one of those buttons on an address or snippet of an item; null leaves that button reporting that it
    /// cannot. Call once at startup.
    /// </summary>
    public void AttachShell(IExternalLauncher? launcher, IClipboard? clipboard)
    {
        Launcher = launcher;
        Clipboard = clipboard;
    }

    internal IExternalLauncher? Launcher { get; private set; }

    internal IClipboard? Clipboard { get; private set; }

    /// <summary>The answers the person gave, kept 30 days (ADR 0844).</summary>
    public InboxHistoryViewModel History { get; }

    /// <summary>Sessions that are connected now.</summary>
    public int LiveSessionCount => _sessions.Count(s => !s.IsEnded);

    /// <summary>Connected and ended sessions, in the order they first connected.</summary>
    public ReadOnlyObservableCollection<InboxSessionViewModel> Sessions { get; }

    /// <summary>Items of live sessions that still wait for the person (not answered, or the answer failed).</summary>
    public int OpenItemCount => _sessions.Where(s => !s.IsEnded).Sum(s => s.Items.Count(i => i.IsWaitingForPerson));

    async Task<InboxAttachResult> IInboxHost.AttachAsync(SessionHello hello, IInboxSessionPeer peer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hello);
        ArgumentNullException.ThrowIfNull(peer);
        InboxAttachResult? result = null;
        await _dispatcher.InvokeAsync(() => result = Attach(hello, peer)).WaitAsync(cancellationToken).ConfigureAwait(false);
        return result!;
    }

    /// <summary>Removes an ended session and its items from the list.</summary>
    internal void Dismiss(InboxSessionViewModel session)
    {
        if (session.IsEnded && _sessions.Remove(session))
        {
            Refresh();
        }
    }

    internal void Refresh()
    {
        OnPropertyChanged(nameof(OpenItemCount));
        OnPropertyChanged(nameof(LiveSessionCount));
    }

    /// <summary>An answer of <paramref name="item"/> was handed to its session: keep it in the history.</summary>
    internal void AnswerSent(InboxSessionViewModel session, InboxItemViewModel item, SessionAnswer answer) =>
        History.Record(new InboxHistoryEntry(
            History.Now, session.SessionId, session.Name, session.Cwd, item.Id, item.Kind, item.Title, answer.Text, answer.Choices));

    private InboxAttachResult Attach(SessionHello hello, IInboxSessionPeer peer)
    {
        InboxSessionViewModel? session = _sessions.FirstOrDefault(s => s.SessionId == hello.Session);
        if (session is { IsEnded: false })
        {
            return InboxAttachResult.Refuse(SessionBridgeCodec.Error(
                SessionBridgeProtocol.ErrorCodes.SessionInUse, "Another connection is open for this session in Folio."));
        }

        if (session is null)
        {
            if (_sessions.Count >= MaxSessions)
            {
                InboxSessionViewModel? oldestEnded = _sessions.FirstOrDefault(s => s.IsEnded);
                if (oldestEnded is null)
                {
                    return InboxAttachResult.Refuse(SessionBridgeCodec.Error(
                        SessionBridgeProtocol.ErrorCodes.TooManySessions, $"Folio already has {MaxSessions} sessions connected."));
                }

                _sessions.Remove(oldestEnded);
            }

            session = new InboxSessionViewModel(this, hello.Session);
            _sessions.Add(session);
        }

        object connection = session.Connect(hello, peer);
        Refresh();
        return InboxAttachResult.Accept(new Sink(this, session, connection));
    }

    /// <summary>One connection's messages, posted to the UI thread in order. A late message of an earlier connection of the
    /// same session (after it reconnected) is ignored. Statuses are coalesced here too: while one waits for the UI thread, a newer
    /// one replaces it instead of queuing a second update (latest wins), so a busy UI thread never falls behind on them.</summary>
    private sealed class Sink(InboxViewModel owner, InboxSessionViewModel session, object connection) : IInboxSessionSink
    {
        private readonly Lock _statusGate = new();
        private SessionStatus? _waitingStatus;

        public void Receive(SessionMessage message)
        {
            ArgumentNullException.ThrowIfNull(message);
            if (message is SessionStatus status)
            {
                ReceiveStatus(status);
                return;
            }

            owner._dispatcher.Post(() =>
            {
                session.Apply(connection, message);
                owner.Refresh();
            });
        }

        private void ReceiveStatus(SessionStatus status)
        {
            lock (_statusGate)
            {
                bool posted = _waitingStatus is not null;
                _waitingStatus = status;
                if (posted)
                {
                    return;
                }
            }

            owner._dispatcher.Post(() =>
            {
                SessionStatus latest;
                lock (_statusGate)
                {
                    latest = _waitingStatus!;
                    _waitingStatus = null;
                }

                session.ApplyStatus(connection, latest, owner._time.GetUtcNow());
            });
        }

        public void End(InboxSessionEnd reason) =>
            owner._dispatcher.Post(() =>
            {
                session.End(connection, reason);
                owner.Refresh();
            });
    }
}
