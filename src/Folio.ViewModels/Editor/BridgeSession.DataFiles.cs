using Folio.Core.Bridge.Protocol;
using Folio.Core.Changes;
using Folio.Core.Paths;
using Folio.Core.Preview;
using Folio.Core.Watching;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels.Editor;

/// <summary>
/// Charts follow their data files (folio-dw5, ADR 0310 addendum). The files <c>content.readData</c> served to the page (or would
/// serve: missing, too large) are followed by stamps with <see cref="ServedFileWatch"/>; the page never names a file to watch. A change
/// is handled by the tab's <see cref="DocumentTabViewModel.EffectiveWatchMode"/>:
/// <list type="bullet">
/// <item><b>Live</b>: <c>content.dataChanged</c> after <see cref="BridgeSessionOptions.DataFileDelay"/> of quiet, at most
/// <see cref="BridgeSessionOptions.DataFileMaxDelay"/> after the first change; the page draws those blocks again.</item>
/// <item><b>Monitored</b>, and a tab on hold: the page is told nothing; the words of the watch mode say that a data file is newer. Live,
/// Resume updates or a Reload of the document sends what waited.</item>
/// <item><b>Static</b>: no folder is watched. Afterwards every file counts as changed, because nobody looked.</item>
/// </list>
/// All state is the UI thread's.
/// </summary>
public sealed partial class BridgeSession
{
    /// <summary>How many spellings of one file the page is told about (<c>a.csv</c>, <c>A.csv</c>, <c>%61.csv</c>).</summary>
    internal const int MaxDataFileSpellings = 16;

    private readonly Dictionary<string, HashSet<string>> _dataUrls = new(PathIdentity.Comparer); // followed file -> as the page spelled it
    private readonly HashSet<string> _changedData = new(PathIdentity.Comparer); // changed since the page was told
    private ServedFileWatch? _dataWatch;
    private ITimer? _dataTimer;
    private DateTimeOffset? _dataFirstChange;
    private bool _dataUnwatched; // files were served, or kept, while nothing was watched
    private bool _dataCapLogged;

    /// <summary>The data files followed for the page (tests, diagnostics). UI thread.</summary>
    internal int FollowedDataFileCount => _dataWatch?.Count ?? 0;

    private void CreateDataWatch()
    {
        if (_context.ServedFiles is { } watcher)
        {
            _dataWatch = new ServedFileWatch(watcher, path => Post(() => OnDataFileChanged(path)), _options.MaxDataFiles, _options.MaxDataFolders)
            {
                Enabled = _tab.EffectiveWatchMode != WatchMode.Static,
            };
        }
    }

    /// <summary>
    /// Follows the file a read allowed under <paramref name="folder"/> is about, before it is read, and waits for the first listing of
    /// its folder, so no change falls between the read and the watch. A path a rule refuses is not followed. Any thread.
    /// </summary>
    private async Task FollowDataFileAsync(string folder, string url, CancellationToken cancellationToken)
    {
        if (_dataWatch is null)
        {
            return;
        }

        DocumentFileResult file = await Task.Run(() => DocumentDataFiles.Resolve(folder, url), cancellationToken).ConfigureAwait(false);
        if ((file.Path ?? file.WatchPath) is not { } path)
        {
            return;
        }

        Task listed = Task.CompletedTask;
        await _dispatcher.InvokeAsync(() => listed = NoteDataFile(folder, path, url)).ConfigureAwait(false);
        try
        {
            await listed.WaitAsync(_options.DataFileListTimeout, _options.TimeProvider, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is TimeoutException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            _log.LogDebug("Reading chart data before its folder was listed ({Reason})", e.GetType().Name); // a slow place, or released meanwhile
        }
    }

    private Task NoteDataFile(string folder, string path, string url)
    {
        if (_disposed || _dataWatch is not { } watch || !string.Equals(folder, _policy?.Folder, StringComparison.Ordinal))
        {
            return Task.CompletedTask; // closed, or moved to another folder since the page asked
        }

        string key = PathPolicy.Normalize(path);
        if (watch.Add(key) == ServedFileAddResult.OverCap)
        {
            LogDataCap(watch);
            return Task.CompletedTask;
        }

        if (!_dataUrls.TryGetValue(key, out HashSet<string>? urls))
        {
            _dataUrls[key] = urls = new HashSet<string>(StringComparer.Ordinal);
        }

        if (!urls.Contains(url))
        {
            if (urls.Count < MaxDataFileSpellings)
            {
                urls.Add(url);
            }
            else
            {
                LogDataCap(watch);
            }
        }

        _dataUnwatched |= !watch.Enabled;
        return watch.WhenBaselinedAsync();
    }

    private void LogDataCap(ServedFileWatch watch)
    {
        if (!_dataCapLogged)
        {
            _dataCapLogged = true;
            _log.LogInformation("{Title}: its charts read more than {Files} data files, {Folders} folders or {Spellings} spellings of one; the rest are not followed",
                _tab.Title, watch.MaxFiles, watch.MaxFolders, MaxDataFileSpellings);
        }
    }

    private void OnDataFileChanged(string path)
    {
        if (_disposed || !_dataUrls.ContainsKey(path))
        {
            return; // released since
        }

        switch (_tab.EffectiveWatchMode)
        {
            case WatchMode.Live:
                _changedData.Add(path);
                DateTimeOffset now = _options.TimeProvider.GetUtcNow();
                _dataFirstChange ??= now;
                TimeSpan left = _dataFirstChange.Value + _options.DataFileMaxDelay - now;
                TimeSpan due = left < _options.DataFileDelay ? left : _options.DataFileDelay;
                _dataTimer?.Dispose();
                _dataTimer = _options.TimeProvider.CreateTimer(
                    _ => Post(OnDataTimer), null, due < TimeSpan.Zero ? TimeSpan.Zero : due, Timeout.InfiniteTimeSpan);
                break;
            case WatchMode.Monitored:
                _changedData.Add(path);
                NoteWaitingData();
                break;
            default:
                break; // Static: a change that was already on its way
        }
    }

    private void OnDataTimer()
    {
        if (!_disposed && _dataTimer is not null && _tab.EffectiveWatchMode == WatchMode.Live)
        {
            SendChangedData();
        }
    }

    /// <summary>The page draws the blocks again whose files changed since it was told (or may have, while nothing was watched).</summary>
    private void SendChangedData()
    {
        StopDataTimer();
        string[] urls = [.. (_dataUnwatched ? _dataUrls.Keys : _dataUrls.Keys.Where(_changedData.Contains)).SelectMany(p => _dataUrls[p])];
        _dataUnwatched = _dataWatch is { Enabled: false } && _dataUrls.Count > 0;
        _changedData.Clear();
        NoteWaitingData();
        if (urls.Length > 0)
        {
            Send(BridgeMessages.ContentDataChanged, new ContentDataChangedPayload { DocId = DocId, Urls = urls });
        }
    }

    private void OnDataWatchModeChanged()
    {
        if (_dataWatch is not { } watch)
        {
            return;
        }

        WatchMode mode = _tab.EffectiveWatchMode;
        watch.Enabled = mode != WatchMode.Static; // before the page reads again
        switch (mode)
        {
            case WatchMode.Live when _dataUnwatched || _changedData.Count > 0:
                SendChangedData();
                break;
            case WatchMode.Static:
                _dataUnwatched |= _dataUrls.Count > 0;
                _changedData.Clear();
                break;
            default:
                break;
        }

        StopDataTimer(); // Live to another mode: what was about to be sent waits
        NoteWaitingData();
    }

    /// <summary>The user loaded the document's version on disk: that shows waiting data too. In Live it comes by itself.</summary>
    private void OnDocumentLoadedFromDisk()
    {
        if (_tab.EffectiveWatchMode != WatchMode.Live && (_dataUnwatched || _changedData.Count > 0))
        {
            SendChangedData();
        }
    }

    /// <summary><c>content.dataFiles</c>: the files the shown preview uses. Only ever releases files: what is followed is what was served.</summary>
    private void OnDataFilesUsed(ContentDataFilesPayload payload)
    {
        if (_disposed || !string.Equals(payload.DocId, DocId, StringComparison.Ordinal))
        {
            return;
        }

        var used = new HashSet<string>(payload.Urls, StringComparer.Ordinal);
        foreach ((string path, HashSet<string> urls) in _dataUrls.ToList())
        {
            urls.IntersectWith(used);
            if (urls.Count == 0)
            {
                _dataUrls.Remove(path);
                _changedData.Remove(path);
                _dataWatch?.Remove(path);
            }
        }

        NoteWaitingData();
    }

    /// <summary>The words of the watch mode name what waits in Monitored or on hold.</summary>
    private void NoteWaitingData()
    {
        string? waiting = _tab.EffectiveWatchMode != WatchMode.Monitored ? null : _changedData.Count switch
        {
            0 => null,
            1 => Path.GetFileName(_changedData.First()),
            int n => $"{n} data files",
        };
        _tab.NoteWaitingChartData(waiting);
    }

    private void StopDataTimer()
    {
        _dataTimer?.Dispose();
        _dataTimer = null;
        _dataFirstChange = null;
    }

    /// <summary>A new page load, or the document moved to another folder: nothing served before counts.</summary>
    private void ResetDataFiles()
    {
        StopDataTimer();
        _dataWatch?.Reset();
        _dataUrls.Clear();
        _changedData.Clear();
        _dataUnwatched = false;
        _dataCapLogged = false;
        NoteWaitingData();
    }

    private void DisposeDataFiles()
    {
        ResetDataFiles();
        _dataWatch?.Dispose();
    }
}
