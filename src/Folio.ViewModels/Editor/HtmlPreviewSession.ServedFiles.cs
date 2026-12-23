using Folio.Core.Changes;
using Folio.Core.Preview;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels.Editor;

/// <summary>
/// Reload when a file the page loaded changes on disk (folio-7kw.9, ADR 0402 addendum). The view reports every local file the
/// request filter served for the page it shows (<see cref="NoteServedFile"/>); <see cref="ServedFileWatch"/> watches their folders by
/// stamps; a change to one of them is handled by the tab's watch mode (ADR 0838):
/// <list type="bullet">
/// <item><b>Live</b>: the view reloads (the same reload as Reload, which keeps the reader's place, ADR 0402) after
/// <see cref="HtmlPreviewSessionOptions.ServedFileDelay"/> of quiet, at most <see cref="HtmlPreviewSessionOptions.ServedFileMaxDelay"/>
/// after the first change, so an agent writing a stylesheet and a script together costs one reload.</item>
/// <item><b>Monitored</b>: nothing reloads; the view's notice says which file changed, and Reload shows it. The document's own
/// "Changed on disk" banner is not used: its Reload, Show changes and Keep mine are about the document's text, which did not change.</item>
/// <item><b>Static</b>: nothing is watched.</item>
/// <item>A Live tab on hold (ADR 0872) behaves as Monitored.</item>
/// </list>
/// Every new load forgets the set (it is collected again as the page asks for files) and clears a waiting change.
/// </summary>
public sealed partial class HtmlPreviewSession
{
    private ServedFileWatch? _servedWatch;
    private ITimer? _servedTimer;
    private DateTimeOffset? _servedFirstChange;
    private string? _servedChangedName; // the newest changed file not yet shown (Live: until the reload; Monitored: until Reload)
    private string? _staleNotice;
    private bool _servedCapLogged;

    /// <summary>
    /// Completes when every folder watched for the current page has taken its first listing; a file changed before that is part of
    /// the baseline and not seen (ADR 0402 addendum). Tests await it instead of sleeping (folio-r78). UI thread.
    /// </summary>
    public Task WatchedFilesListedAsync() => _servedWatch?.WhenBaselinedAsync() ?? Task.CompletedTask;

    /// <summary>Files of the current page the view watches (tests, diagnostics). UI thread.</summary>
    public int WatchedFileCount => _servedWatch?.Count ?? 0;

    /// <summary>
    /// The request filter served <paramref name="path"/> from disk for the page of <paramref name="revision"/> (not the document
    /// itself, which is the buffer). Ignored when that is no longer the current revision (a request of the page being replaced).
    /// Any thread.
    /// </summary>
    public void NoteServedFile(long revision, string path)
    {
        if (_servedWatch is null || string.IsNullOrEmpty(path))
        {
            return;
        }

        _dispatcher.Post(() =>
        {
            if (_disposed || _servedWatch is not { } watch || revision != State.Revision)
            {
                return;
            }

            ServedFileAddResult added = watch.Add(path);
            if (added == ServedFileAddResult.OverCap && !_servedCapLogged)
            {
                _servedCapLogged = true;
                _log.LogInformation("HTML view of {Title}: the page loaded more than {Files} files or {Folders} folders; the rest are not watched for changes",
                    _tab.Title, watch.MaxFiles, watch.MaxFolders);
            }
        });
    }

    private void CreateServedWatch()
    {
        if (_context.HtmlServedFiles is { } watcher)
        {
            _servedWatch = new ServedFileWatch(watcher, OnServedFileChanged, _options.MaxServedFiles, _options.MaxServedFolders)
            {
                Enabled = _tab.EffectiveWatchMode != WatchMode.Static,
            };
        }
    }

    /// <summary>Monitor thread: hand the change to the UI thread.</summary>
    private void OnServedFileChanged(string path) => _dispatcher.Post(() => ServedFileChanged(path));

    private void ServedFileChanged(string path)
    {
        if (_disposed || _servedWatch is not { } watch || !watch.Contains(path))
        {
            return; // a change of the previous page's file, reported after the new load began
        }

        string name = Path.GetFileName(path);
        switch (_tab.EffectiveWatchMode)
        {
            case WatchMode.Live when !State.LiveReloadPaused:
                _servedChangedName = name;
                DateTimeOffset now = _options.TimeProvider.GetUtcNow();
                _servedFirstChange ??= now;
                TimeSpan due = _options.ServedFileDelay;
                TimeSpan cap = _servedFirstChange.Value + _options.ServedFileMaxDelay - now;
                if (cap < due)
                {
                    due = cap < TimeSpan.Zero ? TimeSpan.Zero : cap;
                }

                _servedTimer?.Dispose();
                _servedTimer = _options.TimeProvider.CreateTimer(
                    _ => _dispatcher.Post(ReloadForServedFile), null, due, Timeout.InfiniteTimeSpan);
                break;
            case WatchMode.Live:
            case WatchMode.Monitored:
                // Monitored, or Live while live reload is paused above the preview limit (folio-8gx.9): say so, load on Reload.
                _log.LogDebug("HTML view of {Title}: {Name} changed on disk; not reloaded ({Mode})", _tab.Title, name,
                    State.LiveReloadPaused ? "live reload paused" : "monitored");
                ShowStale(name);
                break;
            default:
                break; // Static: the watch is off; a change already on its way is dropped
        }
    }

    private void ReloadForServedFile()
    {
        if (_disposed || _servedChangedName is not { } name)
        {
            return;
        }

        if (_tab.EffectiveWatchMode != WatchMode.Live || State.LiveReloadPaused)
        {
            CancelServedReload(keepAsNotice: true); // paused above the preview limit since the change: the notice says it
            return;
        }

        Recompute(reload: true, why: $"{name} changed on disk");
    }

    private void ShowStale(string name)
    {
        _servedChangedName = name;
        string notice = $"{name}, which this page loaded, changed on disk. Reload shows it.";
        if (!string.Equals(notice, _staleNotice, StringComparison.Ordinal))
        {
            _staleNotice = notice;
            OnPropertyChanged(nameof(Notice));
        }
    }

    /// <summary>Stops a waiting automatic reload; the change stays visible as the notice when <paramref name="keepAsNotice"/>.</summary>
    private void CancelServedReload(bool keepAsNotice)
    {
        _servedTimer?.Dispose();
        _servedTimer = null;
        _servedFirstChange = null;
        if (keepAsNotice && _servedChangedName is { } name)
        {
            ShowStale(name);
        }
    }

    /// <summary>The tab's watch mode changed (ADR 0838).</summary>
    private void OnWatchModeChanged()
    {
        if (_servedWatch is not { } watch)
        {
            return;
        }

        WatchMode mode = _tab.EffectiveWatchMode;
        watch.Enabled = mode != WatchMode.Static;
        switch (mode)
        {
            case WatchMode.Live when _staleNotice is not null && !State.LiveReloadPaused:
                // As for the document: in Live a change shows up by itself, so one the notice was holding back loads now.
                Recompute(reload: true, why: "watch mode Live with a changed file waiting");
                break;
            case WatchMode.Live:
                break;
            default:
                // Live to Monitored or Static: the waiting automatic reload stops; the change it was for stays as the notice.
                if (_servedTimer is not null)
                {
                    CancelServedReload(keepAsNotice: true);
                }

                break;
        }
    }

    /// <summary>A new load (any new revision): the page asks for its files again, and it shows every change made so far.</summary>
    private void ResetServedFiles()
    {
        _servedWatch?.Reset();
        _servedTimer?.Dispose();
        _servedTimer = null;
        _servedFirstChange = null;
        _servedChangedName = null;
        _servedCapLogged = false;
        _staleNotice = null; // Recompute raises Notice after this
    }

    private void DisposeServedFiles()
    {
        _servedTimer?.Dispose();
        _servedTimer = null;
        _servedWatch?.Dispose();
    }
}
