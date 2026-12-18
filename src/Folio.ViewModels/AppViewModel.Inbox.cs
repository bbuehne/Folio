using Folio.Core.SessionBridge;
using Folio.Core.Settings;
using Folio.ViewModels.Connections;
using Folio.ViewModels.Inbox;
using Folio.ViewModels.Notifications;

namespace Folio.ViewModels;

/// <summary>The app's Inbox (ADR 0840, 0844): one model for every window, its notifications and its connector switch.</summary>
public sealed partial class AppViewModel
{
    private InboxViewModel? _inbox;
    private InboxNotifications? _inboxNotifications;
    private ConnectionsViewModel? _connections;

    /// <summary>The Inbox of Claude sessions, or null until <see cref="AttachInbox"/> (tests, Folio.Snap without it).</summary>
    public InboxViewModel? Inbox => _inbox;

    /// <summary>The Inbox's badge count and toast rule, or null without an Inbox.</summary>
    public InboxNotifications? InboxNotifications => _inboxNotifications;

    /// <summary>The connectors and their state (Settings, Connections), or null without an Inbox.</summary>
    public ConnectionsViewModel? Connections => _connections;

    /// <summary>
    /// Attaches the Inbox that the primary's <c>inbox</c> pipe capability feeds (ADR 0840 decision 7, ADR 0844), the pipe's
    /// <paramref name="gate"/> (kept in step with <c>connections.claudeSessions</c> from now on) and the toast seam. Reads the kept
    /// answer history. Call once at startup, after <see cref="AttachSettings"/> and before the first window opens.
    /// </summary>
    public void AttachInbox(InboxViewModel inbox, InboxGate gate, IInboxToastPresenter? toasts = null)
    {
        ArgumentNullException.ThrowIfNull(inbox);
        ArgumentNullException.ThrowIfNull(gate);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_inbox is not null)
        {
            throw new InvalidOperationException("The Inbox is already attached.");
        }

        SettingsStore store = _settingsStore ?? throw new InvalidOperationException("Attach settings before the Inbox.");
        _inbox = inbox;
        _inboxNotifications = new InboxNotifications(inbox, toasts);
        _connections = new ConnectionsViewModel(store, gate, inbox, _dispatcher);
        _ = inbox.History.LoadAsync(); // reports its own failure in the panel
        OnPropertyChanged(nameof(Inbox));
        OnPropertyChanged(nameof(InboxNotifications));
        OnPropertyChanged(nameof(Connections));
    }

    private void DisposeInbox()
    {
        _inboxNotifications?.Dispose();
        _connections?.Dispose();
    }
}
