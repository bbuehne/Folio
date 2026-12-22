using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.SessionBridge;

namespace Folio.ViewModels.Inbox;

/// <summary>
/// One Claude session in the Inbox (ADR 0840): its name and folder as it gave them (display text only), its open items, most
/// urgent first, and whether it is still connected. When the session ends (<c>bye</c>, or the connection is lost) its items stay
/// visible but can no longer be answered. If the same session connects again, it is live again: items it sends anew replace
/// the ended ones with the same id. UI thread only.
/// </summary>
public sealed class InboxSessionViewModel : ObservableObject
{
    private readonly InboxViewModel _owner;
    private readonly ObservableCollection<InboxItemViewModel> _items = [];
    private object? _connection;
    private IInboxSessionPeer? _peer;
    private long _sequence;
    private string _name = string.Empty;
    private string _cwd = string.Empty;
    private string? _projectRoot;
    private string _client = string.Empty;
    private bool _isEnded = true;
    private string _endedText = string.Empty;
    private SessionState? _state;
    private string? _report;
    private DateTimeOffset? _statusAsOf;

    internal InboxSessionViewModel(InboxViewModel owner, string sessionId)
    {
        _owner = owner;
        SessionId = sessionId;
        Items = new ReadOnlyObservableCollection<InboxItemViewModel>(_items);
        DismissCommand = new RelayCommand(() => _owner.Dismiss(this), () => IsEnded);
    }

    /// <summary>The session's id (answers are addressed with it).</summary>
    public string SessionId { get; }

    /// <summary>The session's readable name, as it gave it.</summary>
    public string Name
    {
        get => _name;
        private set => SetProperty(ref _name, value);
    }

    /// <summary>The session's working folder, as text (never opened).</summary>
    public string Cwd
    {
        get => _cwd;
        private set => SetProperty(ref _cwd, value);
    }

    /// <summary>The session's project root (ADR 0847) as its hello gave it (protocol 3), normalized as text
    /// (<see cref="Folio.Core.Paths.ProjectIdentity.Normalize(string)"/>, no disk access); null when the hello had none. Display and
    /// grouping data only: never opened, resolved or followed, and Folio does not compute it from <see cref="Cwd"/> (a session's
    /// folder is never resolved). Compare roots with <see cref="Folio.Core.Paths.ProjectIdentity.Equals(string?, string?)"/>.</summary>
    public string? ProjectRoot
    {
        get => _projectRoot;
        private set
        {
            if (SetProperty(ref _projectRoot, value))
            {
                OnPropertyChanged(nameof(HasProjectRoot));
            }
        }
    }

    /// <summary>True when the session said which project it works in.</summary>
    public bool HasProjectRoot => ProjectRoot is not null;

    /// <summary>What connected it (e.g. <c>folio-link/0.1</c>).</summary>
    public string Client
    {
        get => _client;
        private set => SetProperty(ref _client, value);
    }

    /// <summary>True when the session is not connected: its items cannot be answered.</summary>
    public bool IsEnded
    {
        get => _isEnded;
        private set
        {
            if (SetProperty(ref _isEnded, value))
            {
                DismissCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>Why the session is not connected ("Session ended", "Connection lost", ...); empty while connected.</summary>
    public string EndedText
    {
        get => _endedText;
        private set => SetProperty(ref _endedText, value);
    }

    /// <summary>What the session last said it is doing (<c>session.status</c>, protocol 2); null until it says.</summary>
    public SessionState? State
    {
        get => _state;
        private set => SetProperty(ref _state, value);
    }

    /// <summary>True once the session has sent a status.</summary>
    public bool HasStatus => State is not null;

    /// <summary>The state in words: "Working", "Waiting on you", "Idle", or "Not reported yet".</summary>
    public string StateText => State switch
    {
        SessionState.Working => "Working",
        SessionState.WaitingOnYou => "Waiting on you",
        SessionState.Idle => "Idle",
        _ => "Not reported yet",
    };

    /// <summary>The session's last report, as it gave it (display text only: never interpreted, opened, followed or passed on);
    /// null when its last status had none.</summary>
    public string? Report
    {
        get => _report;
        private set => SetProperty(ref _report, value);
    }

    /// <summary>True when the last status carried a report.</summary>
    public bool HasReport => !string.IsNullOrEmpty(Report);

    /// <summary>When the last status was true: the session's own <c>at</c> if it gave one that is not later than when Folio
    /// received the status, else when Folio received it (a session's clock cannot put a status in the future).</summary>
    public DateTimeOffset? StatusAsOf
    {
        get => _statusAsOf;
        private set => SetProperty(ref _statusAsOf, value);
    }

    /// <summary>"as of &lt;local date and time&gt;", or empty before the first status.</summary>
    public string StatusAsOfText => StatusAsOf is { } at ? "as of " + at.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) : string.Empty;

    /// <summary>The status line for screen readers and the status area's name, e.g. "Status: Working, as of ...". Once the session
    /// ended it says "Last reported status", since the session no longer reports.</summary>
    public string StatusAccessibleText =>
        !HasStatus ? "Status: not reported yet"
        : IsEnded ? $"Last reported status: {StateText}, {StatusAsOfText}"
        : $"Status: {StateText}, {StatusAsOfText}";

    /// <summary>The header of the (collapsed) last report: "Last report, as of ...".</summary>
    public string ReportHeader => HasReport ? "Last report, " + StatusAsOfText : string.Empty;

    /// <summary>The session's items: high priority first, then in the order they arrived.</summary>
    public ReadOnlyObservableCollection<InboxItemViewModel> Items { get; }

    /// <summary>Removes this ended session and its items from the Inbox.</summary>
    public IRelayCommand DismissCommand { get; }

    /// <summary>The way back to this session while it is connected; null once ended. Never exposed outside the Inbox model.</summary>
    internal IInboxSessionPeer? Peer => IsEnded ? null : _peer;

    internal InboxViewModel Owner => _owner;

    internal object Connect(SessionHello hello, IInboxSessionPeer peer)
    {
        _connection = new object();
        _peer = peer;
        Name = hello.Name;
        Cwd = hello.Cwd;
        ProjectRoot = Folio.Core.Paths.ProjectIdentity.TryNormalize(hello.Root, out string? root) ? root : null;
        Client = hello.Client;
        EndedText = string.Empty;
        IsEnded = false;
        OnPropertyChanged(nameof(StatusAccessibleText));
        return _connection;
    }

    internal void Apply(object connection, SessionMessage message)
    {
        if (connection != _connection || IsEnded)
        {
            return;
        }

        switch (message)
        {
            case SessionItemAdd add:
                Add(add);
                break;
            case SessionItemUpdate update:
                if (Find(update.Id) is { IsSessionEnded: false } updated)
                {
                    updated.Update(update);
                    Reposition(updated);
                }
                else
                {
                    ReportError(SessionBridgeProtocol.ErrorCodes.UnknownItem, "Folio has no open item with this id.", update.Id);
                }

                break;
            case SessionItemRemove remove:
                if (Find(remove.Id) is { } removed)
                {
                    _items.Remove(removed);
                }
                else
                {
                    ReportError(SessionBridgeProtocol.ErrorCodes.UnknownItem, "Folio has no item with this id.", remove.Id);
                }

                break;
            case SessionAnswerDelivered delivered:
                if (Find(delivered.Id) is not { } deliveredItem || !deliveredItem.MarkDelivered())
                {
                    ReportError(SessionBridgeProtocol.ErrorCodes.UnknownItem, "Folio sent no answer to this item.", delivered.Id);
                }

                break;
            case SessionAnswerFailed failed:
                if (Find(failed.Id) is not { } failedItem || !failedItem.MarkFailed(failed.Reason))
                {
                    ReportError(SessionBridgeProtocol.ErrorCodes.UnknownItem, "Folio sent no answer to this item.", failed.Id);
                }

                break;
        }
    }

    /// <summary>The latest status of this connection (coalesced by the endpoint and the sink), received at <paramref name="receivedAt"/>.
    /// It replaces the previous one; a status without a report clears the report shown.</summary>
    internal void ApplyStatus(object connection, SessionStatus status, DateTimeOffset receivedAt)
    {
        if (connection != _connection || IsEnded)
        {
            return;
        }

        State = status.State;
        Report = status.Report;
        StatusAsOf = status.At is { } at && at <= receivedAt ? at : receivedAt;
        OnPropertyChanged(nameof(HasStatus));
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(HasReport));
        OnPropertyChanged(nameof(StatusAsOfText));
        OnPropertyChanged(nameof(StatusAccessibleText));
        OnPropertyChanged(nameof(ReportHeader));
    }

    internal void End(object connection, InboxSessionEnd reason)
    {
        if (connection != _connection || IsEnded)
        {
            return;
        }

        _peer = null;
        EndedText = reason switch
        {
            InboxSessionEnd.Bye => "Session ended",
            InboxSessionEnd.FolioShuttingDown => "Folio is closing",
            InboxSessionEnd.SwitchedOff => "Claude sessions were switched off in Settings, Connections",
            _ => "Connection lost",
        };
        IsEnded = true;
        OnPropertyChanged(nameof(StatusAccessibleText));
        foreach (InboxItemViewModel item in _items)
        {
            item.OnSessionEnded();
        }
    }

    internal void ItemChanged() => _owner.Refresh();

    internal void AnswerSent(InboxItemViewModel item, SessionAnswer answer) => _owner.AnswerSent(this, item, answer);

    private void Add(SessionItemAdd add)
    {
        if (Find(add.Id) is { } existing)
        {
            if (!existing.IsSessionEnded)
            {
                ReportError(SessionBridgeProtocol.ErrorCodes.DuplicateItem, "An open item already has this id.", add.Id);
                return;
            }

            // Left over from an earlier connection of this session: the session sent it again.
            _items.Remove(existing);
        }

        if (_items.Count(i => !i.IsSessionEnded) >= InboxViewModel.MaxItemsPerSession)
        {
            ReportError(SessionBridgeProtocol.ErrorCodes.TooManyItems, $"Folio keeps at most {InboxViewModel.MaxItemsPerSession} items per session.", add.Id);
            return;
        }

        var item = new InboxItemViewModel(this, add, ++_sequence);
        _items.Insert(IndexFor(item), item);
    }

    private InboxItemViewModel? Find(string id) => _items.FirstOrDefault(i => i.Id == id);

    // An update that does not change the item's place leaves the list alone, so the panel keeps the item's controls (and the keyboard
    // in them); a change of priority moves the item once.
    private void Reposition(InboxItemViewModel item)
    {
        int from = _items.IndexOf(item);
        int to = 0;
        foreach (InboxItemViewModel other in _items)
        {
            if (!ReferenceEquals(other, item) && Before(other, item))
            {
                to++;
            }
            else if (!ReferenceEquals(other, item))
            {
                break;
            }
        }

        if (to != from)
        {
            _items.Move(from, to);
        }
    }

    private int IndexFor(InboxItemViewModel item)
    {
        int index = 0;
        while (index < _items.Count && Before(_items[index], item))
        {
            index++;
        }

        return index;
    }

    private static bool Before(InboxItemViewModel a, InboxItemViewModel b) =>
        a.Priority != b.Priority ? a.Priority > b.Priority : a.Sequence < b.Sequence;

    private void ReportError(string code, string message, string id)
    {
        if (Peer is { } peer)
        {
            _ = ReportAsync(peer, SessionBridgeCodec.Error(code, message, id));
        }
    }

    private static async Task ReportAsync(IInboxSessionPeer peer, SessionError error)
    {
        try
        {
            await peer.ReportAsync(error, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is Core.Ipc.IpcException or OperationCanceledException)
        {
            // The session is gone; its end arrives separately.
        }
    }
}
