using System.ComponentModel;
using Folio.ViewModels.Connections;

namespace Folio.ViewModels.Settings;

/// <summary>The Connections page (ADR 0841 decision 3, ADR 0844): each known connector, its switch, what it may do and its state.</summary>
public sealed partial class SettingsViewModel
{
    /// <summary>Claude sessions may connect (<c>connections.claudeSessions</c>, off by default). Off: Folio asks the person before one connects (ADR 0844 amendment).</summary>
    public bool ClaudeSessionsConnection
    {
        get => _shown.Connections.ClaudeSessions;
        set => Commit(_shown.Connections.ClaudeSessions == value, s => s with { Connections = s.Connections with { ClaudeSessions = value } }, nameof(ClaudeSessionsConnection));
    }

    /// <summary>Windows notifications for urgent Inbox items (<c>connections.inboxToasts</c>, off by default, owner answer q54). Takes effect without a restart.</summary>
    public bool InboxToasts
    {
        get => _shown.Connections.InboxToasts;
        set => Commit(_shown.Connections.InboxToasts == value, s => s with { Connections = s.Connections with { InboxToasts = value } }, nameof(InboxToasts));
    }

    /// <summary>What the Claude sessions connector may do ("Show items in the Inbox and receive your answers").</summary>
    public string ClaudeSessionsCapabilities => ConnectorCatalog.ClaudeSessions.Capabilities;

    /// <summary>
    /// "On, 2 sessions connected", "Off: Folio asks you before a Claude session connects": from the running app's connectors; without them (tests,
    /// Folio.Snap) only the switch is known, so the line says that no session can be counted here.
    /// </summary>
    public string ClaudeSessionsStateText => _services.Connections is { } connections
        ? connections.ClaudeSessionsStateText
        : ClaudeSessionsConnection ? "On (connected sessions are not counted in this window)" : ConnectionsViewModel.StateText(false, 0);

    private void InitializeConnections()
    {
        if (_services.Connections is { } connections)
        {
            connections.PropertyChanged += OnConnectionsChanged;
        }
    }

    private void DisposeConnections()
    {
        if (_services.Connections is { } connections)
        {
            connections.PropertyChanged -= OnConnectionsChanged;
        }
    }

    private void OnConnectionsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ConnectionsViewModel.ClaudeSessionsStateText))
        {
            _dispatcher.Post(() => OnPropertyChanged(nameof(ClaudeSessionsStateText)));
        }
    }
}
