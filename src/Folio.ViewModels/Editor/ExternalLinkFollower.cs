using Folio.Core.Logging;
using Folio.Core.Preview;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels.Editor;

/// <summary>
/// Links out of one document's view, the HTML view or the LaTeX PDF view (ADR 0857): the document writes the address, so the user
/// sees the whole of it and decides. Holds the document's <see cref="ExternalLinkGate"/> and the note the view shows about it.
/// UI thread.
/// </summary>
internal sealed class ExternalLinkFollower : IDisposable
{
    private readonly string _view;
    private readonly Func<string> _title;
    private readonly EditorHostContext _context;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly ILogger _log;
    private readonly Action _noticeChanged;
    private readonly ExternalLinkGate _gate;
    private ITimer? _noticeTimer;
    private bool _disposed;

    /// <param name="view">The view's name in the log, such as "HTML view".</param>
    /// <param name="title">The document's title now.</param>
    /// <param name="context">Has the launcher, the prompt and the sites opened without asking.</param>
    /// <param name="dispatcher">Brings the end of a note to the UI thread.</param>
    /// <param name="time">The clock of the gate and the note.</param>
    /// <param name="log">The view's log.</param>
    /// <param name="noticeChanged">Called when <see cref="Notice"/> changed.</param>
    public ExternalLinkFollower(
        string view, Func<string> title, EditorHostContext context, IUiDispatcher dispatcher, TimeProvider time, ILogger log, Action noticeChanged)
    {
        _view = view;
        _title = title;
        _context = context;
        _dispatcher = dispatcher;
        _time = time;
        _log = log;
        _noticeChanged = noticeChanged;
        _gate = new ExternalLinkGate(time);
    }

    /// <summary>What the view says about a link that did nothing, or null.</summary>
    public string? Notice { get; private set; }

    /// <summary>
    /// The rules for every link the document wants followed, inside Folio too: a user gesture, at most one a second (ADR 0403), and
    /// none while a link prompt is open.
    /// </summary>
    public bool Admit(Uri target, bool isUserInitiated)
    {
        ExternalLinkVerdict verdict = _gate.TryPass(isUserInitiated);
        if (verdict != ExternalLinkVerdict.Open)
        {
            _log.LogInformation("{View} of {Title}: link to {Uri} not followed ({Verdict})", _view, _title(), LogPrivacy.SiteOf(target), verdict);
            return false;
        }

        if (_context.LinkConsent is { IsAsking: true })
        {
            _log.LogInformation("{View} of {Title}: link not followed (a link prompt is open)", _view, _title());
            return false;
        }

        return true;
    }

    /// <summary>Opens an admitted web or mail link: at once for a site the user always opens, else after asking. True when it was opened.</summary>
    public async Task<bool> OpenAsync(Uri target)
    {
        if (_disposed || _context.ExternalLauncher is not { } launcher || _context.LinkConsent is not { } consent || ExternalLink.From(target) is not { } link)
        {
            _log.LogInformation("{View} of {Title}: external link not followed (it cannot be opened)", _view, _title());
            return false;
        }

        if (!link.IsAlwaysOpened(_context.SitesOpenedWithoutAsking))
        {
            if (_gate.TryAsk() != ExternalLinkVerdict.Open)
            {
                _log.LogInformation("{View} of {Title}: external link not followed (one was cancelled a moment ago)", _view, _title());
                SetNotice($"You cancelled a link, so links from this document are ignored for {ExternalLinkGate.QuietAfterCancel.TotalSeconds:0} seconds.");
                return false;
            }

            ExternalLinkChoice choice = await consent.AskAsync(new ExternalLinkRequest(link, _title())).ConfigureAwait(true);
            _gate.NoteAnswer(cancelled: choice == ExternalLinkChoice.Cancel);
            if (_disposed || choice == ExternalLinkChoice.Cancel)
            {
                _log.LogInformation("{View} of {Title}: external link cancelled", _view, _title());
                return false;
            }

            ClearNotice();
            if (choice == ExternalLinkChoice.AlwaysOpenSite && link.Site is { } site && !consent.Remember(site))
            {
                _log.LogWarning("{View} of {Title}: a site to always open could not be saved", _view, _title());
                SetNotice("The link was opened, but the site could not be added to the list in Settings. Folio will ask again.");
            }
        }

        bool opened = launcher.TryOpen(link.Target);
        _log.LogInformation("{View} of {Title}: external link opened {Opened}", _view, _title(), opened);
        return opened;
    }

    public void Dispose()
    {
        _disposed = true;
        ClearNotice();
    }

    private void SetNotice(string text)
    {
        ClearNotice();
        Notice = text;
        _noticeTimer = _time.CreateTimer(
            _ => _dispatcher.Post(() =>
            {
                if (!_disposed)
                {
                    ClearNotice();
                }
            }),
            null,
            ExternalLinkGate.QuietAfterCancel,
            Timeout.InfiniteTimeSpan);
        _noticeChanged();
    }

    private void ClearNotice()
    {
        _noticeTimer?.Dispose();
        _noticeTimer = null;
        if (Notice is not null)
        {
            Notice = null;
            _noticeChanged();
        }
    }
}
