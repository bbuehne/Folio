using System.Collections.ObjectModel;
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
    private string _client = string.Empty;
    private bool _isEnded = true;
    private string _endedText = string.Empty;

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

    /// <summary>The session's items: high priority first, then in the order they arrived.</summary>
    public ReadOnlyObservableCollection<InboxItemViewModel> Items { get; }

    /// <summary>Removes this ended session and its items from the Inbox.</summary>
    public IRelayCommand DismissCommand { get; }

    /// <summary>The way back to this session while it is connected; null once ended. Never exposed outside the Inbox model.</summary>
    internal IInboxSessionPeer? Peer => IsEnded ? null : _peer;

    internal object Connect(SessionHello hello, IInboxSessionPeer peer)
    {
        _connection = new object();
        _peer = peer;
        Name = hello.Name;
        Cwd = hello.Cwd;
        Client = hello.Client;
        EndedText = string.Empty;
        IsEnded = false;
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
                    Report(SessionBridgeProtocol.ErrorCodes.UnknownItem, "Folio has no open item with this id.", update.Id);
                }

                break;
            case SessionItemRemove remove:
                if (Find(remove.Id) is { } removed)
                {
                    _items.Remove(removed);
                }
                else
                {
                    Report(SessionBridgeProtocol.ErrorCodes.UnknownItem, "Folio has no item with this id.", remove.Id);
                }

                break;
            case SessionAnswerDelivered delivered:
                if (Find(delivered.Id) is not { } deliveredItem || !deliveredItem.MarkDelivered())
                {
                    Report(SessionBridgeProtocol.ErrorCodes.UnknownItem, "Folio sent no answer to this item.", delivered.Id);
                }

                break;
            case SessionAnswerFailed failed:
                if (Find(failed.Id) is not { } failedItem || !failedItem.MarkFailed(failed.Reason))
                {
                    Report(SessionBridgeProtocol.ErrorCodes.UnknownItem, "Folio sent no answer to this item.", failed.Id);
                }

                break;
        }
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
                Report(SessionBridgeProtocol.ErrorCodes.DuplicateItem, "An open item already has this id.", add.Id);
                return;
            }

            // Left over from an earlier connection of this session: the session sent it again.
            _items.Remove(existing);
        }

        if (_items.Count(i => !i.IsSessionEnded) >= InboxViewModel.MaxItemsPerSession)
        {
            Report(SessionBridgeProtocol.ErrorCodes.TooManyItems, $"Folio keeps at most {InboxViewModel.MaxItemsPerSession} items per session.", add.Id);
            return;
        }

        var item = new InboxItemViewModel(this, add, ++_sequence);
        _items.Insert(IndexFor(item), item);
    }

    private InboxItemViewModel? Find(string id) => _items.FirstOrDefault(i => i.Id == id);

    private void Reposition(InboxItemViewModel item)
    {
        int from = _items.IndexOf(item);
        _items.RemoveAt(from);
        int to = IndexFor(item);
        _items.Insert(to, item);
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

    private void Report(string code, string message, string id)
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
