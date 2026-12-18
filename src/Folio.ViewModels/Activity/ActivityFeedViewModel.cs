using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.History;
using Folio.Core.Watching;
using Folio.Core.Workspace;
using Folio.ViewModels.History;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Activity;

/// <summary>
/// The activity feed of one window (ADR 0835): which files under the window's folder changed in this session, newest activity
/// first, one row per file. Fed by the window's folder watch (<see cref="FolderEntryChange"/>, ADR 0523) and by the open tabs' file
/// events (<see cref="FileChange"/>); no file is read for it. Without a folder only the window's own tabs' activity is listed.
/// </summary>
/// <remarks>
/// <para><b>Sources, without double counting.</b> A file that is open in a tab is followed by the tab's own watch, which confirms
/// content changes by hash and never reports Folio's own saves: for such a file a folder "changed" event is ignored and the tab's
/// "changed" counts. Creations, deletions and renames always come from the folder watch when it covers the path; a tab's own
/// deleted/reappeared events count only for files the folder watch does not cover (outside the folder, or no folder open).</para>
/// <para><b>Filtering.</b> Folders are not listed, nor files the window's tree hides (its own rules, <see cref="IActivityFeedHost.TreeHides"/>),
/// nor anything under the always-skipped folders (<see cref="WorkspaceDefaults.ExcludedDirectoryNames"/>, which the watch does not
/// enter either). <see cref="FilterText"/> narrows the shown rows by path.</para>
/// <para><b>Coalescing and order.</b> A change updates its file's row at once (count, kind, time); the list is re-ordered, and new
/// rows appear, at most every <see cref="SortInterval"/>. At most <see cref="MaxFiles"/> files are kept; the file with the oldest
/// activity is dropped first. Opening another folder or closing it clears the feed.</para>
/// <para>UI thread only. The re-order timer posts through <see cref="IUiDispatcher"/>.</para>
/// </remarks>
public sealed class ActivityFeedViewModel : ObservableObject, IDisposable
{
    /// <summary>The most files the feed keeps.</summary>
    public const int MaxFiles = 1000;

    /// <summary>The list re-orders at most this often.</summary>
    public static readonly TimeSpan SortInterval = TimeSpan.FromMilliseconds(250);

    private readonly IActivityFeedHost _host;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly Dictionary<string, ActivityRowViewModel> _byPath = new(PathPolicy.Comparer);
    private readonly ObservableCollection<ActivityRowViewModel> _rows = [];
    private string? _root;
    private string _filterText = string.Empty;
    private string _statusText = string.Empty;
    private long _sequence;
    private DateTimeOffset? _lastSort;
    private bool _dirty;
    private ITimer? _sortTimer;
    private int _showChangesGeneration;
    private bool _disposed;

    internal ActivityFeedViewModel(IActivityFeedHost host, IUiDispatcher dispatcher, TimeProvider? time = null)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _time = time ?? TimeProvider.System;
        _root = host.Root;
        Rows = new ReadOnlyObservableCollection<ActivityRowViewModel>(_rows);
        Follow = new FollowModeViewModel(host, dispatcher, _time);
    }

    /// <summary>The rows shown: files matching <see cref="FilterText"/>, newest activity first.</summary>
    public ReadOnlyObservableCollection<ActivityRowViewModel> Rows { get; }

    /// <summary>The window's follow mode.</summary>
    public FollowModeViewModel Follow { get; }

    /// <summary>How many files the feed holds (shown or filtered out by name).</summary>
    public int FileCount => _byPath.Count;

    /// <summary>True when no row is shown.</summary>
    public bool IsEmpty => _rows.Count == 0;

    /// <summary>What the list says when it is empty.</summary>
    public string EmptyText => _byPath.Count > 0
        ? "No changed file matches the filter."
        : _root is null
            ? "No folder is open. Changes to the files open in this window's tabs are listed here."
            : "No file in this folder has changed since it was opened.";

    /// <summary>The toolbar's filter: rows whose path contains it (case-insensitive). Empty shows every row.</summary>
    public string FilterText
    {
        get => _filterText;
        set
        {
            value ??= string.Empty;
            if (SetProperty(ref _filterText, value))
            {
                foreach (ActivityRowViewModel row in _byPath.Values)
                {
                    row.MatchesFilter = Matches(row);
                }

                Sort(); // the user's own action: applied at once
            }
        }
    }

    /// <summary>The outcome of the last row action ("No outside write of a.md is in local history yet."), empty when none.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>Recomputes the rows' relative times ("12 s ago"). The panel calls it on a slow timer while shown; a re-order calls it too.</summary>
    public void RefreshTimes()
    {
        DateTimeOffset now = _time.GetUtcNow();
        foreach (ActivityRowViewModel row in _rows)
        {
            row.UpdateTime(now);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _sortTimer?.Dispose();
        _sortTimer = null;
        Follow.Dispose();
    }

    // ---- inputs from the window ----

    /// <summary>
    /// The window's folder changed (<see cref="WindowViewModel.OpenFolderAsync"/>, <see cref="WindowViewModel.CloseFolder"/>): the feed
    /// is the session's record of the folder it was opened on, so another folder, or none, clears it, and a pending follow switch
    /// is dropped.
    /// </summary>
    internal void OnRootChanged()
    {
        string? root = _host.Root;
        if (_root is not null && root is not null && PathPolicy.Comparer.Equals(PathPolicy.Normalize(_root), PathPolicy.Normalize(root)))
        {
            return;
        }

        _root = root;
        Clear();
    }

    /// <summary>
    /// A change under the window's watched folder (routed by <see cref="AppViewModel"/>, ADR 0523). A skipped folder itself
    /// appearing, going or renamed (node_modules, folio-844) lists nothing: folders are never rows, nothing inside a skipped folder
    /// is ever a row, and rows moved into one leave the feed (<see cref="MoveRowsUnder"/>).
    /// </summary>
    internal void OnFolderChange(FolderEntryChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (_disposed || _root is null)
        {
            return;
        }

        switch (change.Kind)
        {
            case FolderEntryChangeKind.Renamed when change.OldPath is { } old:
                if (change.IsDirectory)
                {
                    MoveRowsUnder(old, change.Path);
                }
                else
                {
                    Rename(old, change.Path, change.ObservedAtUtc, change.Length);
                }

                break;
            case FolderEntryChangeKind.Deleted when change.IsDirectory:
                DeleteRowsUnder(change.Path, change.ObservedAtUtc);
                break;
            case FolderEntryChangeKind.Deleted:
                Record(change.Path, ActivityKind.Deleted, null, change.ObservedAtUtc, null);
                break;
            case FolderEntryChangeKind.Created when !change.IsDirectory:
                Record(change.Path, ActivityKind.Created, null, change.ObservedAtUtc, change.Length);
                break;
            case FolderEntryChangeKind.Changed when !change.IsDirectory:
                if (_host.FindOpenTab(change.Path) is { } open && (open.WatchMode != WatchMode.Static || IsOwnWrite(open, change.Path)))
                {
                    // The tab's own watch reports this write with its content hash (and stays quiet for Folio's own saves). A
                    // Static tab has no watch (ADR 0838), so the folder watch lists its file like any other, except Folio's own
                    // save of it: the file still has the write time the tab recorded when it wrote (or read) it.
                    break;
                }

                Record(change.Path, ActivityKind.Changed, null, change.ObservedAtUtc, change.Length);
                break;
        }
    }

    /// <summary>
    /// An open tab's file changed outside Folio (<see cref="ExternalChanges.ExternalChangeService"/>, after the tab handled it). Counted
    /// when the file is in this window's folder (content changes only; the folder watch reports the rest) or the tab is in this window.
    /// </summary>
    internal void OnWatchedFileChange(FileChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (_disposed)
        {
            return;
        }

        bool covered = IsCoveredByFolderWatch(change.Path);
        if (!covered && (_host.FindOpenTab(change.Path) is not { } tab || !_host.IsInThisWindow(tab)))
        {
            return;
        }

        switch (change.Kind)
        {
            case FileChangeKind.Changed:
                Record(change.Path, ActivityKind.Changed, null, change.ObservedAtUtc, change.Content?.Length);
                break;
            case FileChangeKind.Deleted when !covered && change.RenamedTo is { } renamedTo:
                Rename(change.Path, renamedTo, change.ObservedAtUtc, null);
                break;
            case FileChangeKind.Deleted when !covered:
                Record(change.Path, ActivityKind.Deleted, null, change.ObservedAtUtc, null);
                break;
            case FileChangeKind.Reappeared when !covered:
                Record(change.Path, ActivityKind.Created, null, change.ObservedAtUtc, change.Content?.Length);
                break;
        }
    }

    /// <summary>A tab opened, closed, moved or changed its file in any window: the rows' open flags follow.</summary>
    internal void OnTabsChanged()
    {
        foreach (ActivityRowViewModel row in _byPath.Values)
        {
            UpdateOpenState(row);
        }
    }

    /// <summary>
    /// The tree's rules changed (a filter was toggled, an ignore file changed): rows the tree now hides are dropped. Rows of files it
    /// shows again do not come back; the next change of such a file adds it.
    /// </summary>
    internal void OnTreeRulesChanged()
    {
        bool removed = false;
        foreach (ActivityRowViewModel row in _byPath.Values.ToList())
        {
            if (IsExcluded(row.FullPath))
            {
                _byPath.Remove(row.FullPath);
                removed = true;
            }
        }

        if (removed)
        {
            Sort();
            OnPropertyChanged(nameof(FileCount));
        }
    }

    // ---- row actions ----

    /// <summary>Open: as File, Open (an open file's tab is selected, its window brought forward).</summary>
    internal async Task OpenAsync(ActivityRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        StatusText = string.Empty;
        if (row.Kind == ActivityKind.Deleted && _host.FindOpenTab(row.FullPath) is null)
        {
            StatusText = $"{row.Name} was deleted, so it cannot be opened.";
            return;
        }

        await _host.OpenAsync(row.FullPath).ConfigureAwait(true);
        UpdateOpenState(row);
    }

    /// <summary>
    /// Show changes (open files only): the version before the file's newest outside write, from local history (ADR 0833), against the
    /// tab's current text, in the page's read-only diff (<see cref="Editor.BridgeSession.OpenVersionDiffAsync"/> through the tab's page).
    /// The tab is put in front first. What happened is in <see cref="StatusText"/>.
    /// </summary>
    internal async Task ShowChangesAsync(ActivityRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        int generation = ++_showChangesGeneration;
        StatusText = string.Empty;
        if (_host.FindOpenTab(row.FullPath) is not { } tab || tab.FilePath is not { } path)
        {
            StatusText = $"{row.Name} is not open. Open it to see its changes from the next write on.";
            return;
        }

        if (tab.History is not { } capture)
        {
            StatusText = $"Local history is not available for {row.Name}, so its changes cannot be shown.";
            return;
        }

        HistoryListResult list = await capture.Store.ListAsync(path).ConfigureAwait(true);
        if (generation != _showChangesGeneration)
        {
            return;
        }

        if (!list.Succeeded)
        {
            StatusText = $"The history of {row.Name} could not be read: {list.Error}";
            return;
        }

        int newest = -1;
        for (int i = 0; i < list.Entries.Count; i++)
        {
            if (list.Entries[i].Kind == HistoryVersionKind.External)
            {
                newest = i;
                break;
            }
        }

        if (newest < 0)
        {
            StatusText = $"No outside write of {row.Name} is in local history yet. Changes are kept from the next write on.";
            return;
        }

        HistoryEntry write = list.Entries[newest];
        string? before = await ReadBeforeAsync(capture, list.Entries, newest).ConfigureAwait(true);
        if (generation != _showChangesGeneration)
        {
            return;
        }

        if (before is null)
        {
            StatusText = $"The version of {row.Name} before its last outside write is not in local history.";
            return;
        }

        _host.ShowTabForUser(tab);
        TextDocument current = tab.Document;
        string when = write.Time.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture);
        var older = new HistoryVersion { Text = before, Label = "Before the outside write at " + when, LanguageId = tab.Format.LanguageId };
        var newer = new HistoryVersion { Text = current.Text, Label = tab.IsDirty ? "Current, not saved" : "Current", LanguageId = tab.Format.LanguageId };
        bool onlyEncoding = !string.Equals(before, current.Text, StringComparison.Ordinal) && HistoryPanelViewModel.SameLines(before, current.Text);
        if (tab.PageLink is not { } page || await page.OpenVersionDiffAsync(older, newer, onlyEncoding, CancellationToken.None).ConfigureAwait(true) is null)
        {
            if (generation == _showChangesGeneration)
            {
                StatusText = "The editor could not show the comparison. Try again once the document has loaded.";
            }

            return;
        }

        if (generation == _showChangesGeneration)
        {
            StatusText = $"Showing what the outside write at {when} changed in {row.Name}.";
        }
    }

    // ---- internals ----

    /// <summary>The text before the write at <paramref name="index"/>: its previous hash, else the next older version with content.</summary>
    private static async Task<string?> ReadBeforeAsync(HistoryCapture capture, IReadOnlyList<HistoryEntry> entries, int index)
    {
        var candidates = new List<string>();
        if (entries[index].PreviousHash is { } previous)
        {
            candidates.Add(previous);
        }

        for (int i = index + 1; i < entries.Count; i++)
        {
            if (entries[i].Hash is { } hash && !candidates.Contains(hash, StringComparer.Ordinal))
            {
                candidates.Add(hash);
                break;
            }
        }

        foreach (string hash in candidates)
        {
            HistoryReadResult read = await capture.Store.ReadAsync(hash).ConfigureAwait(true);
            if (read is { Status: HistoryReadStatus.Ok, Bytes: { } bytes })
            {
                DocumentLoadResult decoded = await Task.Run(() => DocumentCodec.Decode(bytes)).ConfigureAwait(true);
                if (decoded is { Status: DocumentLoadStatus.Loaded, Document: { } document })
                {
                    return document.Text;
                }
            }
        }

        return null;
    }

    private bool IsUnderRoot(string fullPath) =>
        _root is { } root && WorkspaceFileOperations.IsSameOrUnder(fullPath, root) && !PathPolicy.Comparer.Equals(PathPolicy.Normalize(fullPath), PathPolicy.Normalize(root));

    private bool IsCoveredByFolderWatch(string fullPath) => IsUnderRoot(fullPath) && !IsUnderSkippedFolder(fullPath);

    private bool IsUnderSkippedFolder(string fullPath)
    {
        string relative = Path.GetRelativePath(_root!, fullPath);
        string[] segments = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return segments.Take(segments.Length - 1).Any(s => WorkspaceDefaults.ExcludedDirectoryNames.Contains(s, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>True when the feed does not list the file: Folio's scratch files, the skipped folders, what the tree hides.</summary>
    private bool IsExcluded(string fullPath)
    {
        if (PathPolicy.IsFolioScratchFile(fullPath))
        {
            return true;
        }

        if (!IsUnderRoot(fullPath))
        {
            return false; // an open tab's file outside the folder: the tree's rules do not apply to it
        }

        return IsUnderSkippedFolder(fullPath) || _host.TreeHides(fullPath, isDirectory: false);
    }

    private string RelativeOf(string fullPath) =>
        IsUnderRoot(fullPath) ? Path.GetRelativePath(_root!, fullPath) : fullPath;

    private void Record(string fullPath, ActivityKind kind, string? renamedFrom, DateTimeOffset time, long? size)
    {
        string path = PathPolicy.Normalize(fullPath);
        if (IsExcluded(path))
        {
            if (_byPath.Remove(path))
            {
                ScheduleSort();
            }

            return;
        }

        if (!_byPath.TryGetValue(path, out ActivityRowViewModel? row))
        {
            row = new ActivityRowViewModel(this, path, RelativeOf(path));
            _byPath[path] = row;
            row.MatchesFilter = Matches(row);
        }

        row.Record(kind, renamedFrom, time, size, ++_sequence);
        UpdateOpenState(row);
        Trim();
        OnPropertyChanged(nameof(FileCount));
        ScheduleSort();
        if (kind is not ActivityKind.Deleted)
        {
            Follow.OnOutsideWrite(path);
        }
    }

    private void Rename(string oldPath, string newPath, DateTimeOffset time, long? size)
    {
        string from = PathPolicy.Normalize(oldPath);
        string to = PathPolicy.Normalize(newPath);
        if (_byPath.Remove(from, out ActivityRowViewModel? row) && !IsExcluded(to))
        {
            _byPath.Remove(to); // the rename replaced a file the feed listed: one row for the path, the moved one
            row.MoveTo(to, RelativeOf(to));
            row.MatchesFilter = Matches(row);
            _byPath[to] = row;
        }

        Record(to, ActivityKind.Renamed, RelativeOf(from), time, size);
    }

    private void MoveRowsUnder(string oldFolder, string newFolder)
    {
        foreach (ActivityRowViewModel row in _byPath.Values.Where(r => WorkspaceFileOperations.IsSameOrUnder(r.FullPath, oldFolder)).ToList())
        {
            if (WorkspaceFileOperations.MapMovedPath(row.FullPath, oldFolder, newFolder) is not { } moved)
            {
                continue;
            }

            _byPath.Remove(row.FullPath);
            string to = PathPolicy.Normalize(moved);
            if (IsExcluded(to))
            {
                continue;
            }

            row.MoveTo(to, RelativeOf(to));
            row.MatchesFilter = Matches(row);
            _byPath[to] = row;
        }

        OnPropertyChanged(nameof(FileCount));
        ScheduleSort();
    }

    private void DeleteRowsUnder(string folder, DateTimeOffset time)
    {
        foreach (ActivityRowViewModel row in _byPath.Values.Where(r => WorkspaceFileOperations.IsSameOrUnder(r.FullPath, folder)).ToList())
        {
            if (row.Kind != ActivityKind.Deleted)
            {
                Record(row.FullPath, ActivityKind.Deleted, null, time, null);
            }
        }
    }

    private void Trim()
    {
        while (_byPath.Count > MaxFiles)
        {
            ActivityRowViewModel oldest = _byPath.Values.MinBy(r => r.Sequence)!;
            _byPath.Remove(oldest.FullPath);
        }
    }

    /// <summary>
    /// True when the file still has the last write time <paramref name="tab"/> recorded for it (its own save, or the version it
    /// read): the change the folder watch saw is Folio's own. Metadata only; the file is not opened. False when it cannot be read.
    /// </summary>
    private static bool IsOwnWrite(DocumentTabViewModel tab, string path)
    {
        if (tab.Document.Disk is not { } disk)
        {
            return false;
        }

        try
        {
            return File.GetLastWriteTimeUtc(path) == disk.LastWriteTimeUtc;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private void UpdateOpenState(ActivityRowViewModel row)
    {
        DocumentTabViewModel? tab = _host.FindOpenTab(row.FullPath);
        row.SetOpenState(tab is not null, tab?.History is not null, tab?.WatchMode);
    }

    private bool Matches(ActivityRowViewModel row) =>
        _filterText.Length == 0 || row.RelativePath.Contains(_filterText.Trim(), StringComparison.OrdinalIgnoreCase);

    private void Clear()
    {
        _byPath.Clear();
        _sortTimer?.Dispose();
        _sortTimer = null;
        _dirty = false;
        _rows.Clear();
        StatusText = string.Empty;
        Follow.Reset();
        OnPropertyChanged(nameof(FileCount));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyText));
    }

    /// <summary>Re-orders now when the last re-order is at least <see cref="SortInterval"/> old, else once that much time has passed.</summary>
    private void ScheduleSort()
    {
        _dirty = true;
        if (_sortTimer is not null || _disposed)
        {
            return; // already due
        }

        DateTimeOffset now = _time.GetUtcNow();
        TimeSpan wait = _lastSort is { } last ? last + SortInterval - now : TimeSpan.Zero;
        if (wait <= TimeSpan.Zero)
        {
            Sort();
            return;
        }

        _sortTimer = _time.CreateTimer(_ => _dispatcher.Post(OnSortTimer), null, wait, Timeout.InfiniteTimeSpan);
    }

    private void OnSortTimer()
    {
        _sortTimer?.Dispose();
        _sortTimer = null;
        if (_dirty && !_disposed)
        {
            Sort();
        }
    }

    /// <summary>Makes <see cref="Rows"/> the shown files, newest activity first, keeping the row objects (and the list's selection).</summary>
    private void Sort()
    {
        _dirty = false;
        _lastSort = _time.GetUtcNow();
        List<ActivityRowViewModel> wanted = [.. _byPath.Values.Where(r => r.MatchesFilter).OrderByDescending(r => r.Sequence)];
        var keep = new HashSet<ActivityRowViewModel>(wanted);
        for (int i = _rows.Count - 1; i >= 0; i--)
        {
            if (!keep.Contains(_rows[i]))
            {
                _rows.RemoveAt(i);
            }
        }

        for (int i = 0; i < wanted.Count; i++)
        {
            if (i < _rows.Count && ReferenceEquals(_rows[i], wanted[i]))
            {
                continue;
            }

            int at = _rows.IndexOf(wanted[i]);
            if (at < 0)
            {
                _rows.Insert(i, wanted[i]);
            }
            else
            {
                _rows.Move(at, i);
            }
        }

        RefreshTimes();
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyText));
    }
}
