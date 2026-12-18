using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.SessionBridge;
using Folio.Core.Settings;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Connections;

/// <summary>
/// "A Claude session asks to connect" (ADR 0844 amendment, owner answer q52, folio-ltg.13): while the Claude sessions connector is
/// off, a session's hello waits in the <see cref="InboxGate"/> and this model asks the person, one request at a time, in a bar in
/// the active Folio window. The answers: <b>Allow this session</b> (that connection only; the setting stays off), <b>Always allow
/// Claude sessions</b> (turns <c>connections.claudeSessions</c> on, which admits every waiting session) and <b>Deny</b>. Unanswered
/// requests are refused by the gate after two minutes and leave the queue.
/// <para>It never activates, restores or focuses a window: the only way it draws attention is <see cref="ITaskbarAttention"/>
/// (the taskbar button flashes without activation) and the Inbox badge (<see cref="PendingCount"/>). Session text (name, folder,
/// client) is display text as the session reported it, never opened or followed. Gate events arrive on any thread; the state
/// changes on the UI thread.</para>
/// </summary>
public sealed class SessionPermissionPromptViewModel : ObservableObject, IDisposable
{
    private readonly InboxGate _gate;
    private readonly SettingsStore _store;
    private readonly IUiDispatcher _dispatcher;
    private readonly ITaskbarAttention? _attention;
    private IReadOnlyList<InboxConnectRequest> _requests = [];
    private long _newestSeen;
    private string? _errorText;
    private bool _disposed;

    /// <param name="gate">The pipe's gate, whose waiting hellos this model shows.</param>
    /// <param name="store">The settings (Always allow turns the connector on).</param>
    /// <param name="dispatcher">The UI thread.</param>
    /// <param name="attention">Flashes the taskbar button without activation; null flashes nothing.</param>
    public SessionPermissionPromptViewModel(InboxGate gate, SettingsStore store, IUiDispatcher dispatcher, ITaskbarAttention? attention = null)
    {
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _attention = attention;
        AllowSessionCommand = new RelayCommand(AllowSession, () => HasRequest);
        AlwaysAllowCommand = new RelayCommand(AlwaysAllow, () => HasRequest);
        DenyCommand = new RelayCommand(Deny, () => HasRequest);
        _gate.WaitingChanged += OnWaitingChanged;
        Refresh();
    }

    /// <summary>The request shown now (the oldest that waits), or null.</summary>
    public InboxConnectRequest? Current => _requests.Count > 0 ? _requests[0] : null;

    /// <summary>True while a session waits for the person's answer (the bar is shown).</summary>
    public bool HasRequest => _requests.Count > 0;

    /// <summary>How many sessions wait, the shown one included (counted by the Inbox badge).</summary>
    public int PendingCount => _requests.Count;

    /// <summary>The bar's heading.</summary>
    public string Heading => HasRequest ? "A Claude session asks to connect to Folio" : string.Empty;

    /// <summary>The session's name, as it reported it.</summary>
    public string SessionName => Current?.Name ?? string.Empty;

    /// <summary>The session's folder, as it reported it (display text only).</summary>
    public string Folder => Current?.Cwd ?? string.Empty;

    /// <summary>"Session: Work on Folio  Folder: C:\src\folio  (folio-link/0.1)".</summary>
    public string DetailText => Current is { } r ? $"Session: {r.Name}    Folder: {r.Cwd}    ({r.Client})" : string.Empty;

    /// <summary>"Request 1 of 3" when more than one waits; empty otherwise.</summary>
    public string QueueText => PendingCount > 1
        ? string.Format(CultureInfo.CurrentCulture, "Request 1 of {0}", PendingCount)
        : string.Empty;

    /// <summary>What happens without an answer.</summary>
    public string TimeoutText => HasRequest
        ? "Claude sessions are off in Settings, Connections. Without an answer within 2 minutes, Folio refuses it."
        : string.Empty;

    /// <summary>The bar's accessible name and live-region announcement.</summary>
    public string AnnouncementText => Current is { } r
        ? $"Claude session {r.Name} in {r.Cwd} asks to connect to Folio. Allow this session, Always allow Claude sessions, or Deny."
          + (PendingCount > 1 ? string.Format(CultureInfo.CurrentCulture, " {0} more waiting.", PendingCount - 1) : string.Empty)
        : string.Empty;

    /// <summary>Why "Always allow" could not turn the setting on, or null.</summary>
    public string? ErrorText
    {
        get => _errorText;
        private set => SetProperty(ref _errorText, value);
    }

    /// <summary>Admits only the shown session's connection; the setting stays off.</summary>
    public IRelayCommand AllowSessionCommand { get; }

    /// <summary>Turns the Claude sessions connector on: the shown session and every other waiting one connect.</summary>
    public IRelayCommand AlwaysAllowCommand { get; }

    /// <summary>Refuses the shown session's connection (it does not ask again on that connection).</summary>
    public IRelayCommand DenyCommand { get; }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _gate.WaitingChanged -= OnWaitingChanged;
        if (HasRequest)
        {
            _attention?.Stop();
        }
    }

    private void AllowSession()
    {
        if (Current is { } request)
        {
            _gate.AllowOnce(request.Id);
            Refresh();
        }
    }

    private void Deny()
    {
        if (Current is { } request)
        {
            _gate.Deny(request.Id);
            Refresh();
        }
    }

    private void AlwaysAllow()
    {
        if (!HasRequest)
        {
            return;
        }

        SettingsUpdateResult result = _store.Update(s => s with { Connections = s.Connections with { ClaudeSessions = true } });
        if (!result.Success)
        {
            // The request stays: the person can still allow it once or deny it.
            ErrorText = "Folio could not turn on Claude sessions: " + (result.Error ?? "the settings could not be written.");
            return;
        }

        ErrorText = null;

        // The settings change opens the gate (ConnectionsViewModel follows the setting); opening it here too does not wait for
        // that, and opening an open gate changes nothing.
        _gate.Set(true);
        Refresh();
    }

    private void OnWaitingChanged(object? sender, EventArgs e) => _dispatcher.Post(Refresh);

    private void Refresh()
    {
        if (_disposed)
        {
            return;
        }

        IReadOnlyList<InboxConnectRequest> requests = _gate.Waiting;
        bool hadRequest = HasRequest;
        long? previous = Current?.Id;
        int previousCount = PendingCount;
        _requests = requests;

        bool arrived = requests.Any(r => r.Id > _newestSeen);
        if (requests.Count > 0)
        {
            _newestSeen = Math.Max(_newestSeen, requests.Max(r => r.Id));
        }

        if (Current?.Id != previous)
        {
            ErrorText = null;
            OnPropertyChanged(nameof(Current));
            OnPropertyChanged(nameof(SessionName));
            OnPropertyChanged(nameof(Folder));
            OnPropertyChanged(nameof(DetailText));
        }

        if (PendingCount != previousCount || Current?.Id != previous)
        {
            OnPropertyChanged(nameof(PendingCount));
            OnPropertyChanged(nameof(QueueText));
            OnPropertyChanged(nameof(AnnouncementText));
        }

        if (HasRequest != hadRequest)
        {
            OnPropertyChanged(nameof(HasRequest));
            OnPropertyChanged(nameof(Heading));
            OnPropertyChanged(nameof(TimeoutText));
            AllowSessionCommand.NotifyCanExecuteChanged();
            AlwaysAllowCommand.NotifyCanExecuteChanged();
            DenyCommand.NotifyCanExecuteChanged();
        }

        // A new session asking flashes the taskbar button (never activating); an empty queue stops it.
        if (arrived)
        {
            _attention?.Flash();
        }
        else if (!HasRequest && hadRequest)
        {
            _attention?.Stop();
        }
    }
}
