using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.SessionBridge;
using Folio.Core.Settings;
using Folio.ViewModels.Inbox;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Connections;

/// <summary>A connector Folio knows (ADR 0841): a program outside Folio that talks to it through a versioned protocol.</summary>
/// <param name="Id">Stable id.</param>
/// <param name="Name">What the person sees.</param>
/// <param name="Via">How it connects, for example "the folio-link mod through folio bridge".</param>
/// <param name="Capabilities">What it may do, in the person's words.</param>
/// <param name="SettingsKey">The settings key of its on/off switch.</param>
public sealed record ConnectorInfo(string Id, string Name, string Via, string Capabilities, string SettingsKey);

/// <summary>The connectors this build knows (ADR 0841 decision 3, ADR 0844). Folio knows no tool by name beyond this list.</summary>
public static class ConnectorCatalog
{
    /// <summary>Claude sessions through the <c>folio-link</c> mod and <c>folio bridge</c> (ADR 0840).</summary>
    public static ConnectorInfo ClaudeSessions { get; } = new(
        "claudeSessions",
        "Claude sessions",
        "the folio-link mod through folio bridge",
        "Show items in the Inbox and receive your answers",
        "connections.claudeSessions");

    /// <summary>Every known connector, in the order Settings lists them.</summary>
    public static IReadOnlyList<ConnectorInfo> All { get; } = [ClaudeSessions];
}

/// <summary>
/// The app's connectors and their state (ADR 0844): keeps the pipe's <see cref="InboxGate"/> in step with the
/// <c>connections.claudeSessions</c> setting (switching it off ends the connected sessions), and says what each connector is doing
/// for Settings, Connections: "Off", "On, no session connected", "On, 2 sessions connected". The switch itself is the setting
/// (the settings window writes it); this model only follows it. Store events may arrive on any thread; the state text changes on
/// the UI thread.
/// </summary>
public sealed class ConnectionsViewModel : ObservableObject, IDisposable
{
    private readonly SettingsStore _store;
    private readonly InboxGate _gate;
    private readonly InboxViewModel _inbox;
    private readonly IUiDispatcher _dispatcher;
    private bool _claudeSessionsOn;
    private bool _disposed;

    public ConnectionsViewModel(SettingsStore store, InboxGate gate, InboxViewModel inbox, IUiDispatcher dispatcher)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        _inbox = inbox ?? throw new ArgumentNullException(nameof(inbox));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _claudeSessionsOn = store.Current.Connections.ClaudeSessions;
        _gate.Set(_claudeSessionsOn);
        _store.Changed += OnSettingsChanged;
        _inbox.PropertyChanged += OnInboxPropertyChanged;
    }

    /// <summary>The Claude sessions connector.</summary>
    public ConnectorInfo ClaudeSessions => ConnectorCatalog.ClaudeSessions;

    /// <summary>True when Claude sessions may connect (the setting).</summary>
    public bool IsClaudeSessionsOn => _claudeSessionsOn;

    /// <summary>"Off: Folio asks you before a Claude session connects", "On, no session connected", "On, 1 session connected", "On, 3 sessions connected".</summary>
    public string ClaudeSessionsStateText => StateText(_claudeSessionsOn, _inbox.LiveSessionCount);

    /// <summary>The state line for a connector that is <paramref name="on"/> with <paramref name="connected"/> sessions.</summary>
    public static string StateText(bool on, int connected) => (on, connected) switch
    {
        (false, _) => "Off: Folio asks you before a Claude session connects",
        (true, 0) => "On, no session connected",
        (true, 1) => "On, 1 session connected",
        _ => "On, " + connected.ToString(CultureInfo.CurrentCulture) + " sessions connected",
    };

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _store.Changed -= OnSettingsChanged;
        _inbox.PropertyChanged -= OnInboxPropertyChanged;
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        bool on = e.NewSettings.Connections.ClaudeSessions;
        if (on == e.OldSettings.Connections.ClaudeSessions && on == _gate.IsOpen)
        {
            return;
        }

        // The gate first, on this thread: switching off must not wait for the UI thread to end the sessions.
        _gate.Set(on);
        _dispatcher.Post(() =>
        {
            if (_disposed || _claudeSessionsOn == on)
            {
                return;
            }

            _claudeSessionsOn = on;
            OnPropertyChanged(nameof(IsClaudeSessionsOn));
            OnPropertyChanged(nameof(ClaudeSessionsStateText));
        });
    }

    private void OnInboxPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(InboxViewModel.LiveSessionCount))
        {
            OnPropertyChanged(nameof(ClaudeSessionsStateText));
        }
    }
}
