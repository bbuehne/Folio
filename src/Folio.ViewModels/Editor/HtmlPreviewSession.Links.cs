using Folio.Core.Preview;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels.Editor;

/// <summary>
/// Links out of the HTML view (ADR 0857): the document writes the address, so the user sees the whole of it and decides.
/// </summary>
public sealed partial class HtmlPreviewSession
{
    private string? _linkNotice;
    private ITimer? _linkNoticeTimer;

    private async Task<HtmlLinkOutcome> OpenExternalAsync(Uri target)
    {
        if (_context.ExternalLauncher is not { } launcher || _context.LinkConsent is not { } consent || ExternalLink.From(target) is not { } link)
        {
            _log.LogInformation("HTML view of {Title}: external link not followed (it cannot be opened)", _tab.Title);
            return HtmlLinkOutcome.Refused;
        }

        if (!link.IsAlwaysOpened(_context.SitesOpenedWithoutAsking))
        {
            if (_links.TryAsk() != ExternalLinkVerdict.Open)
            {
                _log.LogInformation("HTML view of {Title}: external link not followed (one was cancelled a moment ago)", _tab.Title);
                ShowLinkNotice();
                return HtmlLinkOutcome.Refused;
            }

            ExternalLinkChoice choice = await consent.AskAsync(new ExternalLinkRequest(link, _tab.Title)).ConfigureAwait(true);
            _links.NoteAnswer(cancelled: choice == ExternalLinkChoice.Cancel);
            if (_disposed || choice == ExternalLinkChoice.Cancel)
            {
                _log.LogInformation("HTML view of {Title}: external link cancelled", _tab.Title);
                return HtmlLinkOutcome.Refused;
            }

            ClearLinkNotice();
            if (choice == ExternalLinkChoice.AlwaysOpenSite && link.Site is { } site && !consent.Remember(site))
            {
                _log.LogWarning("HTML view of {Title}: a site to always open could not be saved", _tab.Title);
                SetLinkNotice("The link was opened, but the site could not be added to the list in Settings. Folio will ask again.");
            }
        }

        bool opened = launcher.TryOpen(link.Target);
        _log.LogInformation("HTML view of {Title}: external link opened {Opened}", _tab.Title, opened);
        return opened ? HtmlLinkOutcome.OpenedExternally : HtmlLinkOutcome.Refused;
    }

    private void ShowLinkNotice() => SetLinkNotice(
        $"You cancelled a link, so links from this document are ignored for {ExternalLinkGate.QuietAfterCancel.TotalSeconds:0} seconds.");

    /// <summary>Shows <paramref name="text"/> in the view's notice bar until the quiet time is over.</summary>
    private void SetLinkNotice(string text)
    {
        ClearLinkNotice();
        _linkNotice = text;
        _linkNoticeTimer = _options.TimeProvider.CreateTimer(
            _ => _dispatcher.Post(() =>
            {
                if (!_disposed)
                {
                    ClearLinkNotice();
                }
            }),
            null,
            ExternalLinkGate.QuietAfterCancel,
            Timeout.InfiniteTimeSpan);
        OnPropertyChanged(nameof(Notice));
    }

    private void ClearLinkNotice()
    {
        _linkNoticeTimer?.Dispose();
        _linkNoticeTimer = null;
        if (_linkNotice is not null)
        {
            _linkNotice = null;
            OnPropertyChanged(nameof(Notice));
        }
    }
}
