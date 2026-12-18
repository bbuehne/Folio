using Folio.Core.SessionBridge;
using Folio.Core.Settings;
using Folio.ViewModels.Connections;
using Folio.ViewModels.Inbox;
using Folio.ViewModels.Notifications;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels;

/// <summary>The app's Inbox (ADR 0840, 0844): one model for every window, its notifications and its connector switch.</summary>
public sealed partial class AppViewModel
{
    private InboxViewModel? _inbox;
    private InboxNotifications? _inboxNotifications;
    private ConnectionsViewModel? _connections;
    private SessionPermissionPromptViewModel? _sessionPermission;

    /// <summary>The Inbox of Claude sessions, or null until <see cref="AttachInbox"/> (tests, Folio.Snap without it).</summary>
    public InboxViewModel? Inbox => _inbox;

    /// <summary>The Inbox's badge count and toast rule, or null without an Inbox.</summary>
    public InboxNotifications? InboxNotifications => _inboxNotifications;

    /// <summary>The connectors and their state (Settings, Connections), or null without an Inbox.</summary>
    public ConnectionsViewModel? Connections => _connections;

    /// <summary>Sessions that ask to connect while the connector is off (ADR 0844 amendment), or null without an Inbox. The shell
    /// shows it as a bar in the most recently active window only.</summary>
    public SessionPermissionPromptViewModel? SessionPermission => _sessionPermission;

    /// <summary>
    /// Attaches the Inbox that the primary's <c>inbox</c> pipe capability feeds (ADR 0840 decision 7, ADR 0844), the pipe's
    /// <paramref name="gate"/> (kept in step with <c>connections.claudeSessions</c> from now on) and the toast seam. Reads the kept
    /// answer history. Call once at startup, after <see cref="AttachSettings"/> and before the first window opens.
    /// </summary>
    /// <param name="inbox">The app's Inbox.</param>
    /// <param name="gate">The pipe's gate.</param>
    /// <param name="toasts">Shows high-priority toasts; null shows none.</param>
    /// <param name="attention">Flashes the taskbar button, without activation, when a session asks to connect; null flashes nothing.</param>
    public void AttachInbox(InboxViewModel inbox, InboxGate gate, IInboxToastPresenter? toasts = null, ITaskbarAttention? attention = null)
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
        _connections = new ConnectionsViewModel(store, gate, inbox, _dispatcher);
        _sessionPermission = new SessionPermissionPromptViewModel(gate, store, _dispatcher, attention);
        _inboxNotifications = new InboxNotifications(inbox, toasts, _sessionPermission);
        _ = inbox.History.LoadAsync(); // reports its own failure in the panel
        OnPropertyChanged(nameof(Inbox));
        OnPropertyChanged(nameof(InboxNotifications));
        OnPropertyChanged(nameof(Connections));
        OnPropertyChanged(nameof(SessionPermission));
    }

    private void DisposeInbox()
    {
        _inboxNotifications?.Dispose();
        _sessionPermission?.Dispose();
        _connections?.Dispose();
    }
}
