using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.Ipc;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Connections;

/// <summary>
/// "A Claude session asks to see screenshots" (ADR 0715 amendment, owner answer q55, folio-2wu): the first <c>screenshot</c> call of
/// an MCP session waits in <see cref="ScreenshotConsent"/> while this model asks the person, one session at a time, in a bar in the
/// active Folio window. The answers: <b>Allow screenshots for this session</b> (that MCP connection only, until it ends) and
/// <b>Deny</b> (that connection is refused from now on without asking again). Unanswered requests are refused after
/// <see cref="ScreenshotConsent.AnswerTimeout"/> and leave the queue; nothing is captured while a request waits.
/// <para>Like the connection prompt (<see cref="SessionPermissionPromptViewModel"/>) it never activates, restores or focuses a
/// window: it draws attention only through <see cref="ITaskbarAttention"/> (the taskbar button flashes without activation) and the
/// Inbox badge (<see cref="PendingCount"/>). The client name is display text as the client reported it. Broker events arrive on any
/// thread; the state changes on the UI thread.</para>
/// </summary>
public sealed class ScreenshotPermissionPromptViewModel : ObservableObject, IDisposable
{
    private readonly ScreenshotConsent _consent;
    private readonly IUiDispatcher _dispatcher;
    private readonly ITaskbarAttention? _attention;
    private IReadOnlyList<ScreenshotConsentRequest> _requests = [];
    private long _newestSeen;
    private bool _disposed;

    /// <param name="consent">The display endpoint's screenshot consent, whose waiting sessions this model shows.</param>
    /// <param name="dispatcher">The UI thread.</param>
    /// <param name="attention">Flashes the taskbar button without activation; null flashes nothing.</param>
    public ScreenshotPermissionPromptViewModel(ScreenshotConsent consent, IUiDispatcher dispatcher, ITaskbarAttention? attention = null)
    {
        _consent = consent ?? throw new ArgumentNullException(nameof(consent));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _attention = attention;
        AllowCommand = new RelayCommand(Allow, () => HasRequest);
        DenyCommand = new RelayCommand(Deny, () => HasRequest);
        _consent.WaitingChanged += OnWaitingChanged;
        Refresh();
    }

    /// <summary>The request shown now (the oldest that waits), or null.</summary>
    public ScreenshotConsentRequest? Current => _requests.Count > 0 ? _requests[0] : null;

    /// <summary>True while a session waits for the person's answer (the bar is shown).</summary>
    public bool HasRequest => _requests.Count > 0;

    /// <summary>How many sessions wait, the shown one included (counted by the Inbox badge).</summary>
    public int PendingCount => _requests.Count;

    /// <summary>The bar's heading: "Claude session claude-code 2.1 asks to see screenshots of Folio's pages".</summary>
    public string Heading => Current is { } r ? $"Claude session {r.Client} asks to see screenshots of Folio's pages" : string.Empty;

    /// <summary>What an answer means and what leaves the machine.</summary>
    public string DetailText => HasRequest
        ? "This covers every file shown in Folio until the session disconnects, including files the session opens itself later. Screenshots show only the page of a Folio tab, as it is shown, and are sent to the Claude session, which may send them to its model service. Folio never brings a window forward or restores it for a screenshot."
        : string.Empty;

    /// <summary>"Request 1 of 3" when more than one session waits; empty otherwise.</summary>
    public string QueueText => PendingCount > 1
        ? string.Format(CultureInfo.CurrentCulture, "Request 1 of {0}", PendingCount)
        : string.Empty;

    /// <summary>What happens without an answer.</summary>
    public string TimeoutText => HasRequest
        ? string.Format(
            CultureInfo.CurrentCulture,
            "The answer holds until this session disconnects. Without an answer within {0} seconds, Folio refuses the screenshot.",
            (int)ScreenshotConsent.AnswerTimeout.TotalSeconds)
        : string.Empty;

    /// <summary>The bar's accessible name and live-region announcement.</summary>
    public string AnnouncementText => Current is { } r
        ? $"Claude session {r.Client} asks to see screenshots of Folio's pages. The answer covers every file shown in Folio, including files the session opens later. Allow screenshots for this session, or Deny."
          + (PendingCount > 1 ? string.Format(CultureInfo.CurrentCulture, " {0} more waiting.", PendingCount - 1) : string.Empty)
        : string.Empty;

    /// <summary>Allows screenshots for the shown session's MCP connection until it ends.</summary>
    public IRelayCommand AllowCommand { get; }

    /// <summary>Refuses the shown session's screenshots, now and later, without asking again on that connection.</summary>
    public IRelayCommand DenyCommand { get; }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _consent.WaitingChanged -= OnWaitingChanged;
        if (HasRequest)
        {
            _attention?.Stop();
        }
    }

    private void Allow()
    {
        if (Current is { } request)
        {
            _consent.Allow(request.Id);
            Refresh();
        }
    }

    private void Deny()
    {
        if (Current is { } request)
        {
            _consent.Deny(request.Id);
            Refresh();
        }
    }

    private void OnWaitingChanged(object? sender, EventArgs e) => _dispatcher.Post(Refresh);

    private void Refresh()
    {
        if (_disposed)
        {
            return;
        }

        IReadOnlyList<ScreenshotConsentRequest> requests = _consent.Waiting;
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
            OnPropertyChanged(nameof(Current));
            OnPropertyChanged(nameof(Heading));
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
            OnPropertyChanged(nameof(DetailText));
            OnPropertyChanged(nameof(TimeoutText));
            AllowCommand.NotifyCanExecuteChanged();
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
