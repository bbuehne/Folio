using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.Paths;
using Folio.Core.Workspace;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.QuickOpen;

/// <summary>A piece of displayed text, and whether the query matched it (the view draws matches bold).</summary>
public readonly record struct TextSegment(string Text, bool IsMatch);

/// <summary>One row of Quick Open: a file, split into name and folder with the matched characters marked.</summary>
public sealed record QuickOpenItem(
    string FullPath,
    string FileName,
    string Directory,
    IReadOnlyList<TextSegment> NameSegments,
    IReadOnlyList<TextSegment> DirectorySegments,
    bool IsRecent)
{
    /// <summary>The accessible name: file name, then its folder, then whether it was opened recently.</summary>
    public string AccessibleName =>
        FileName + (Directory.Length > 0 ? ", in " + Directory : string.Empty) + (IsRecent ? ", recently opened" : string.Empty);
}

/// <summary>
/// Quick Open's logic (SPEC 5.7, ADR 0540 to 0543): fuzzy file search over the window's workspace index
/// (<see cref="WorkspaceFileIndex"/>), selection, and opening the chosen file. Ranking runs on the thread pool and the newest
/// query wins; results are applied through <see cref="IUiDispatcher"/>. The view only binds and forwards keys.
/// </summary>
/// <remarks>
/// Without a workspace folder there is no index: the list is the recently opened files (filtered by the query) and the status
/// line says no folder is open; <see cref="OpenFolderAsync"/> offers Open Folder.
/// With an empty query the list is the recently opened files that are in the workspace, newest first, then the other files in
/// index order. At most <see cref="MaxResults"/> rows are listed.
/// </remarks>
public sealed class QuickOpenViewModel : ObservableObject, IDisposable
{
    /// <summary>The most rows listed.</summary>
    public const int MaxResults = 100;

    private readonly WorkspaceFileIndex? _index;
    private readonly string? _root;
    private readonly IReadOnlyList<string> _recent;
    private readonly Func<string, Task> _openFile;
    private readonly Func<Task>? _openFolder;
    private readonly Func<string, Exception, Task>? _reportFailure;
    private readonly IUiDispatcher _dispatcher;
    private readonly object _gate = new();
    private CancellationTokenSource? _searchCts;
    private Task _searchTask = Task.CompletedTask;
    private int _version;
    private bool _disposed;
    private string _query = string.Empty;
    private IReadOnlyList<QuickOpenItem> _items = [];
    private QuickOpenItem? _selected;
    private string _status = string.Empty;
    private string? _appliedQuery;

    /// <param name="index">The window workspace's index, or null when no folder is open.</param>
    /// <param name="recentFiles">Recently opened file paths, newest first.</param>
    /// <param name="openFile">Opens or activates the file (the window's open path).</param>
    /// <param name="dispatcher">Marshals index changes and search results onto the UI thread.</param>
    /// <param name="openFolder">Runs Open Folder; null when it cannot be offered.</param>
    /// <param name="reportFailure">Shows an open failure (path, exception) to the user.</param>
    public QuickOpenViewModel(
        WorkspaceFileIndex? index,
        IReadOnlyList<string> recentFiles,
        Func<string, Task> openFile,
        IUiDispatcher dispatcher,
        Func<Task>? openFolder = null,
        Func<string, Exception, Task>? reportFailure = null)
    {
        _index = index;
        _root = index?.Root;
        _recent = recentFiles ?? throw new ArgumentNullException(nameof(recentFiles));
        _openFile = openFile ?? throw new ArgumentNullException(nameof(openFile));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _openFolder = openFolder;
        _reportFailure = reportFailure;
        if (_index is not null)
        {
            _index.Changed += OnIndexChanged;
            _index.Start();
        }

        Search();
    }

    /// <summary>Raised when Quick Open should go away: after a file or Open Folder was chosen.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>True when the window has a workspace folder (the list is its files), false when only recent files are offered.</summary>
    public bool HasWorkspace => _index is not null;

    /// <summary>The workspace folder, or null.</summary>
    public string? Root => _root;

    /// <summary>True when Open Folder can be offered (no workspace and the shell can ask).</summary>
    public bool CanOpenFolder => _index is null && _openFolder is not null;

    /// <summary>The text in the box.</summary>
    public string Query
    {
        get => _query;
        set
        {
            if (SetProperty(ref _query, value ?? string.Empty))
            {
                Search();
            }
        }
    }

    /// <summary>The rows, best first.</summary>
    public IReadOnlyList<QuickOpenItem> Items
    {
        get => _items;
        private set => SetProperty(ref _items, value);
    }

    /// <summary>The highlighted row, or null.</summary>
    public QuickOpenItem? SelectedItem
    {
        get => _selected;
        set => SetProperty(ref _selected, value);
    }

    /// <summary>One line for the footer and screen readers: counts, indexing progress, or why the list is what it is.</summary>
    public string StatusText
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    /// <summary>Completes when no search is running or scheduled (tests and automation wait on it).</summary>
    public async Task WhenIdleAsync(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            Task current;
            int version;
            lock (_gate)
            {
                current = _searchTask;
                version = _version;
            }

            await current.WaitAsync(cancellationToken).ConfigureAwait(false);
            lock (_gate)
            {
                if (version == _version)
                {
                    return;
                }
            }
        }
    }

    /// <summary>Moves the highlight by <paramref name="delta"/> rows, wrapping at both ends.</summary>
    public void MoveSelection(int delta)
    {
        if (_items.Count == 0)
        {
            return;
        }

        int current = _selected is null ? -1 : IndexOf(_selected);
        int next = current < 0
            ? (delta >= 0 ? 0 : _items.Count - 1)
            : (((current + delta) % _items.Count) + _items.Count) % _items.Count;
        SelectedItem = _items[next];
    }

    /// <summary>
    /// Opens the highlighted file: closes Quick Open first (so the file opens in the document window, not over the box), then
    /// opens or activates it. Returns false when nothing is highlighted. A failure is reported, not rethrown.
    /// </summary>
    public async Task<bool> OpenSelectedAsync()
    {
        if (_selected is not { } item)
        {
            return false;
        }

        CloseRequested?.Invoke(this, EventArgs.Empty);
        try
        {
            await _openFile(item.FullPath).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // cancelled by the user: a normal outcome
        }
        catch (Exception ex) when (_reportFailure is not null)
        {
            try
            {
                await _reportFailure(item.FullPath, ex).ConfigureAwait(true);
            }
            catch (Exception reporting)
            {
                Trace.TraceError($"Reporting the failure to open '{item.FullPath}' failed: {reporting}");
            }
        }

        return true;
    }

    /// <summary>Closes Quick Open and runs Open Folder (offered when no folder is open). Returns false when it is not offered.</summary>
    public async Task<bool> OpenFolderAsync()
    {
        if (!CanOpenFolder)
        {
            return false;
        }

        CloseRequested?.Invoke(this, EventArgs.Empty);
        try
        {
            await _openFolder!().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // cancelled: a normal outcome
        }
        catch (Exception ex) when (_reportFailure is not null)
        {
            await _reportFailure(string.Empty, ex).ConfigureAwait(true);
        }

        return true;
    }

    /// <summary>Stops listening to the index and cancels a running search. The index itself belongs to the workspace.</summary>
    public void Dispose()
    {
        CancellationTokenSource? cts;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            cts = _searchCts;
            _searchCts = null;
            _version++;
        }

        if (_index is not null)
        {
            _index.Changed -= OnIndexChanged;
        }

        cts?.Cancel();
    }

    private void OnIndexChanged(object? sender, EventArgs e) => _dispatcher.Post(Search);

    private int IndexOf(QuickOpenItem item)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (ReferenceEquals(_items[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    // Starts a search for the current query over the current index snapshot; an older search is cancelled and its result dropped.
    private void Search()
    {
        string query = _query;
        IReadOnlyList<IndexedFile> files = _index?.Files ?? [];
        bool building = _index is { IsComplete: false } || _index is { IsBuilding: true };
        string? indexError = _index?.Error;
        CancellationToken token;
        int version;

        // The search's task is published with its version, in one step (folio-hks): WhenIdleAsync must never see the new version
        // with the previous search's task, or it waits for that one, finds the version unchanged and returns before this search
        // has applied (the previous search's result is dropped as outdated, so the list stays stale).
        var searched = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _searchCts?.Cancel();
            _searchCts = new CancellationTokenSource();
            token = _searchCts.Token;
            version = ++_version;
            _searchTask = searched.Task;
        }

        _ = Task.Run(() => Compute(query, files, token), token)
            .ContinueWith(
                t =>
                {
                    try
                    {
                        if (t.Status == TaskStatus.RanToCompletion)
                        {
                            (IReadOnlyList<QuickOpenItem> items, int total) = t.Result;
                            _dispatcher.Post(() => Apply(version, items, total, files.Count, query, building, indexError));
                        }
                    }
                    catch (Exception e)
                    {
                        searched.TrySetException(e); // WhenIdleAsync reports it, as it did when it awaited this continuation itself
                        return;
                    }

                    searched.TrySetResult();
                },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default);
    }

    private (IReadOnlyList<QuickOpenItem> Items, int Total) Compute(string query, IReadOnlyList<IndexedFile> files, CancellationToken token)
    {
        // What is typed, matched and shown has one spelling of an accented letter, so that the marks fit the text; the file is opened by
        // its own path.
        query = PathIdentity.Composed(query);
        if (_index is null)
        {
            // No workspace: recently opened files, matched against their full path.
            IndexedFile[] recent = [.. _recent.Select(p => new IndexedFile(p.Replace('\\', '/'), p))];
            FuzzyRanking ranking = FuzzyMatcher.Rank(recent, f => PathIdentity.Composed(f.RelativePath), query, MaxResults, token);
            return ([.. ranking.Hits.Select(h => ToItem(recent[h.Index], h.Match, isRecent: true))], ranking.TotalMatches);
        }

        if (FuzzyMatcher.NormalizeQuery(query).Length == 0)
        {
            return RecentThenAll(files, token);
        }

        HashSet<string> recentSet = RecentSet();
        FuzzyRanking ranked = FuzzyMatcher.Rank(files, f => PathIdentity.Composed(f.RelativePath), query, MaxResults, token);
        return ([.. ranked.Hits.Select(h => ToItem(files[h.Index], h.Match, recentSet.Contains(files[h.Index].FullPath)))], ranked.TotalMatches);
    }

    private (IReadOnlyList<QuickOpenItem> Items, int Total) RecentThenAll(IReadOnlyList<IndexedFile> files, CancellationToken token)
    {
        var items = new List<QuickOpenItem>(MaxResults);
        var listed = new HashSet<string>(PathIdentity.Comparer);
        if (_recent.Count > 0)
        {
            var byPath = new Dictionary<string, IndexedFile>(files.Count, PathIdentity.Comparer);
            foreach (IndexedFile file in files)
            {
                byPath[file.FullPath] = file;
            }

            token.ThrowIfCancellationRequested();
            foreach (string path in _recent)
            {
                if (items.Count < MaxResults && byPath.TryGetValue(path, out IndexedFile? file) && listed.Add(file.FullPath))
                {
                    items.Add(ToItem(file, new FuzzyMatch(0, []), isRecent: true));
                }
            }
        }

        foreach (IndexedFile file in files)
        {
            if (items.Count >= MaxResults)
            {
                break;
            }

            if (listed.Add(file.FullPath))
            {
                items.Add(ToItem(file, new FuzzyMatch(0, []), isRecent: false));
            }
        }

        return (items, files.Count);
    }

    private HashSet<string> RecentSet() => new(_recent, PathIdentity.Comparer);

    private void Apply(int version, IReadOnlyList<QuickOpenItem> items, int total, int fileCount, string query, bool building, string? indexError)
    {
        lock (_gate)
        {
            if (_disposed || version != _version)
            {
                return; // a newer search is on its way
            }
        }

        // The highlight stays on its file when only the index changed (a file appeared); a new query starts at the top.
        QuickOpenItem? keep = string.Equals(query, _appliedQuery, StringComparison.Ordinal) && _selected is { } current ? items.FirstOrDefault(i => PathIdentity.Equals(i.FullPath, current.FullPath)) : null;
        _appliedQuery = query;
        Items = items;
        SelectedItem = keep ?? items.FirstOrDefault();
        StatusText = Describe(items.Count, total, fileCount, query, building, indexError);
    }

    private string Describe(int shown, int total, int fileCount, string query, bool building, string? indexError)
    {
        if (_index is null)
        {
            return shown == 0
                ? "No folder is open and no files were opened recently. Open a folder to search its files."
                : "No folder is open. Showing recently opened files; open a folder to search its files.";
        }

        if (indexError is not null)
        {
            return "The folder could not be read: " + indexError;
        }

        string indexing = building ? $" (indexing, {fileCount:N0} files so far)" : string.Empty;
        if (shown == 0)
        {
            return (building ? "No matching files yet" : "No matching files") + indexing;
        }

        bool blank = FuzzyMatcher.NormalizeQuery(query).Length == 0;
        string noun = shown == 1 ? "file" : "files";
        if (total > shown)
        {
            return $"Showing {shown:N0} of {total:N0} {(blank ? "files" : "matching files")}{indexing}";
        }

        return $"{shown:N0} {(blank ? string.Empty : "matching ")}{noun}{indexing}";
    }

    private static QuickOpenItem ToItem(IndexedFile file, FuzzyMatch match, bool isRecent)
    {
        string path = PathIdentity.Composed(file.RelativePath);
        int slash = path.LastIndexOf('/');
        int nameStart = slash + 1;
        string name = path[nameStart..];
        string directory = slash > 0 ? path[..slash] : string.Empty;
        return new QuickOpenItem(
            file.FullPath,
            name,
            directory,
            Segments(name, nameStart, match.Ranges),
            Segments(directory, 0, match.Ranges),
            isRecent);
    }

    // The part of 'text' (which starts at 'offset' in the matched path) cut at the edges of the matched ranges.
    private static List<TextSegment> Segments(string text, int offset, IReadOnlyList<MatchRange> ranges)
    {
        var segments = new List<TextSegment>();
        int position = 0;
        foreach (MatchRange range in ranges)
        {
            int start = Math.Max(range.Start - offset, 0);
            int end = Math.Min(range.Start + range.Length - offset, text.Length);
            if (end <= start || start < position)
            {
                continue;
            }

            if (start > position)
            {
                segments.Add(new TextSegment(text[position..start], false));
            }

            segments.Add(new TextSegment(text[start..end], true));
            position = end;
        }

        if (position < text.Length)
        {
            segments.Add(new TextSegment(text[position..], false));
        }

        return segments;
    }
}
