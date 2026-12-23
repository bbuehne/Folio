using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.Search;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Search;

/// <summary>What the Find in Files panel needs from its window (tests pass a fake).</summary>
internal interface IFindInFilesHost
{
    /// <summary>The window's workspace root (<see cref="WindowViewModel.WorkspaceRoot"/>), or null when no folder is open.</summary>
    string? Root { get; }

    /// <summary>Opens a file in the window (or activates its tab, in any window) as File > Open does; null when it was not opened.</summary>
    Task<DocumentTabViewModel?> OpenFileAsync(string path);

    /// <summary>The tab showing <paramref name="fullPath"/> in any window, or null (Replace in Files changes its buffer, ADR 0825).</summary>
    DocumentTabViewModel? FindOpenTab(string fullPath) => null;

    /// <summary>Where Replace in Files keeps originals for Undo (ADR 0825); null: no Undo.</summary>
    Folio.Core.Search.ReplaceUndoStore? UndoStore => null;

    /// <summary>Whose keyboard the keys named in messages are from (ADR 0871).</summary>
    ShortcutPlatform ShortcutPlatform => ShortcutPlatform.Windows;

    /// <summary>Folder names every search skips (<c>search.excludedFolders</c>), read when a search starts; the default four unless the host has settings.</summary>
    IReadOnlyList<string> ExcludedFolders => Folio.Core.Workspace.WorkspaceDefaults.ExcludedDirectoryNames;
}

/// <summary>
/// The Find in Files panel of one window (SPEC 5.7, folio-y2u.6, ADR 0504 to 0507), on top of the Core engine
/// (<see cref="FindInFilesSession"/>, ADR 0503). Typing or changing an option starts a new search after
/// <see cref="TypingDelay"/> (Enter starts it at once); a new search cancels the previous one. Results stream from the
/// engine's thread pool and reach the UI thread in coalesced batches (at most one queued delivery, at most
/// <see cref="MaxFilesPerDelivery"/> files each, ADR 0505), so a search with 10,000 matches never floods the UI thread. Files
/// are kept sorted by relative path. Activating a match opens the file (or activates its tab) and asks the editor to reveal the
/// match (ADR 0506).
/// </summary>
/// <remarks>
/// UI thread only, like the other view models. Nothing here opens or reads a file: the engine reads on the thread pool, and
/// opening a match goes through the window's normal (asynchronous) open path.
/// </remarks>
public sealed class FindInFilesViewModel : ObservableObject, IDisposable
{
    /// <summary>Quiet time after the last keystroke or option change before a search starts.</summary>
    public static readonly TimeSpan TypingDelay = TimeSpan.FromMilliseconds(300);

    /// <summary>Most files one UI-thread delivery adds; the rest go in the next delivery (ADR 0505).</summary>
    internal const int MaxFilesPerDelivery = 200;

    /// <summary>
    /// Longest one UI-thread delivery keeps adding files before it queues the rest (folio-00c, ADR 0505). Each insert updates the
    /// results tree, and a file builds its match rows, so on a slow machine 200 files took about 450 ms and held up input and
    /// rendering; with this budget a delivery stops after the file that crossed it.
    /// </summary>
    internal static readonly TimeSpan DeliveryBudget = TimeSpan.FromMilliseconds(15);

    private readonly IFindInFilesHost _host;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly Func<FindInFilesEngine> _engineFactory;
    private readonly ObservableCollection<FindInFilesFileViewModel> _files = [];
    private readonly Lock _pendingLock = new();

    // Guarded by _pendingLock: results read by the pump for _pendingGeneration and not yet on the UI thread.
    private readonly List<FileSearchResult> _pending = [];
    private int _pendingGeneration;
    private bool _deliveryPosted;

    private FindInFilesSession? _session;
    private ITimer? _typingTimer;
    private object? _typingToken;
    private int _generation;
    private FindInFilesSummary? _summary;
    private TaskCompletionSource _idle = Completed();
    private string _query = string.Empty;
    private bool _isRegex;
    private bool _matchCase;
    private bool _wholeWord;
    private string _include = string.Empty;
    private string _exclude = string.Empty;
    private bool _isOpen;
    private bool _isSearching;
    private bool _wasCancelled;
    private int _matchCount;
    private string _statusText = string.Empty;
    private string _detailText = string.Empty;
    private string? _errorText;
    private object? _selectedItem;
    private bool _disposed;
    private bool _isReplaceVisible;
    private string _replaceText = string.Empty;

    internal FindInFilesViewModel(IFindInFilesHost host, IUiDispatcher dispatcher, TimeProvider? time = null, Func<FindInFilesEngine>? engineFactory = null)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _time = time ?? TimeProvider.System;
        _engineFactory = engineFactory ?? (() => new FindInFilesEngine());
        Files = new ReadOnlyObservableCollection<FindInFilesFileViewModel>(_files);
        Replace = new ReplaceInFilesViewModel(host, dispatcher);
        Replace.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ReplaceInFilesViewModel.Stage))
            {
                OnPropertyChanged(nameof(CanPreviewReplace));
            }
        };
        UpdateStatus();
    }

    /// <summary>Raised when the shell should put the keyboard in the Replace box (Ctrl+Shift+H).</summary>
    public event EventHandler? ReplaceFocusRequested;

    /// <summary>Replace in Files (folio-5al, ADR 0825): the preview, the write, the summary and Undo.</summary>
    public ReplaceInFilesViewModel Replace { get; }

    /// <summary>Whether the Replace box is shown (Ctrl+Shift+H, or the panel's toggle).</summary>
    public bool IsReplaceVisible
    {
        get => _isReplaceVisible;
        set => SetProperty(ref _isReplaceVisible, value);
    }

    /// <summary>
    /// The Replace box: literal text, or with <see cref="IsRegex"/> a .NET replacement pattern (<c>$1</c>, <c>${name}</c>,
    /// <c>$$</c> for a dollar sign). Changing it does not search.
    /// </summary>
    public string ReplaceText
    {
        get => _replaceText;
        set => SetProperty(ref _replaceText, value ?? string.Empty);
    }

    /// <summary>
    /// True when "Replace..." can make a preview: a finished search (not cancelled, no newer search scheduled) has results, and
    /// no replace is in progress.
    /// </summary>
    public bool CanPreviewReplace =>
        !_disposed
        && _host.Root is not null
        && !IsSearching
        && _typingTimer is null
        && _files.Count > 0
        && _summary is { Status: FindInFilesStatus.Completed }
        && CurrentRun is not null
        && Replace.Stage == ReplaceStage.Idle;

    /// <summary>Shows the panel with the Replace box (Ctrl+Shift+H) and asks the shell to focus it; a seed searches as <see cref="Open"/> does.</summary>
    public void OpenReplace(string? seed = null)
    {
        IsReplaceVisible = true;
        Open(seed);
        ReplaceFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>"Replace...": makes the preview of replacing the shown matches with <see cref="ReplaceText"/>. Nothing is written.</summary>
    public Task PreviewReplaceAsync() =>
        CanPreviewReplace ? Replace.PreviewAsync(CurrentRun!.Query, _replaceText, [.. _files]) : Task.CompletedTask;

    /// <summary>Raised when the shell should put the keyboard in the query box and select its text (Ctrl+Shift+F).</summary>
    public event EventHandler? FocusRequested;

    /// <summary>Whether the panel is shown.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        private set => SetProperty(ref _isOpen, value);
    }

    /// <summary>The folder searched (the window's workspace root), or null when no folder is open.</summary>
    public string? Root => _host.Root;

    /// <summary>True when a folder is open, so there is something to search.</summary>
    public bool HasRoot => _host.Root is not null;

    /// <summary>The text or regular expression to find. Changing it starts a search after <see cref="TypingDelay"/>.</summary>
    public string Query
    {
        get => _query;
        set
        {
            if (SetProperty(ref _query, value ?? string.Empty))
            {
                ScheduleSearch();
            }
        }
    }

    /// <summary>Treat <see cref="Query"/> as a .NET regular expression.</summary>
    public bool IsRegex
    {
        get => _isRegex;
        set
        {
            if (SetProperty(ref _isRegex, value))
            {
                ScheduleSearch();
            }
        }
    }

    /// <summary>Match case.</summary>
    public bool MatchCase
    {
        get => _matchCase;
        set
        {
            if (SetProperty(ref _matchCase, value))
            {
                ScheduleSearch();
            }
        }
    }

    /// <summary>Match whole words only (ADR 0502).</summary>
    public bool WholeWord
    {
        get => _wholeWord;
        set
        {
            if (SetProperty(ref _wholeWord, value))
            {
                ScheduleSearch();
            }
        }
    }

    /// <summary>"Files to include": comma-separated globs; empty for all files.</summary>
    public string Include
    {
        get => _include;
        set
        {
            if (SetProperty(ref _include, value ?? string.Empty))
            {
                ScheduleSearch();
            }
        }
    }

    /// <summary>"Files to exclude": comma-separated globs; empty for none.</summary>
    public string Exclude
    {
        get => _exclude;
        set
        {
            if (SetProperty(ref _exclude, value ?? string.Empty))
            {
                ScheduleSearch();
            }
        }
    }

    /// <summary>The files with matches shown so far, sorted by relative path (ordinal, ignoring case).</summary>
    public ReadOnlyObservableCollection<FindInFilesFileViewModel> Files { get; }

    /// <summary>Matches shown so far.</summary>
    public int MatchCount
    {
        get => _matchCount;
        private set => SetProperty(ref _matchCount, value);
    }

    /// <summary>True from the start of a search until its last result and summary are shown.</summary>
    public bool IsSearching
    {
        get => _isSearching;
        private set => SetProperty(ref _isSearching, value);
    }

    /// <summary>The summary line: "Searching...", counts, "stopped at 10,000 matches", "cancelled", or what to do first.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>What the search left out: skipped binary, large and unreadable files, files where the regex timed out. Empty when nothing.</summary>
    public string DetailText
    {
        get => _detailText;
        private set => SetProperty(ref _detailText, value);
    }

    /// <summary>Why the query could not run (invalid regex with its position, missing folder), or null.</summary>
    public string? ErrorText
    {
        get => _errorText;
        private set => SetProperty(ref _errorText, value);
    }

    /// <summary>The selected row (a <see cref="FindInFilesFileViewModel"/> or <see cref="FindInFilesMatchViewModel"/>), or null.</summary>
    public object? SelectedItem
    {
        get => _selectedItem;
        set => SetProperty(ref _selectedItem, value);
    }

    /// <summary>The summary of the last finished search, or null while one runs or before the first.</summary>
    public FindInFilesSummary? LastSummary => _summary;

    /// <summary>The engine run of the newest search, or null before the first (tests).</summary>
    internal FindInFilesRun? CurrentRun => _session?.Current;

    /// <summary>Completes when no search is running and every result of the last one is shown (tests).</summary>
    internal Task WhenIdle => _idle.Task;

    /// <summary>
    /// Shows the panel and asks the shell to focus the query box (Ctrl+Shift+F). A non-empty single-line
    /// <paramref name="seed"/> (the editor's selection) replaces the query and searches at once.
    /// </summary>
    public void Open(string? seed = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        IsOpen = true;
        if (!string.IsNullOrEmpty(seed) && seed.IndexOfAny(['\r', '\n']) < 0 && seed != _query)
        {
            _query = seed;
            OnPropertyChanged(nameof(Query));
            SearchNow();
        }
        else if (_files.Count == 0 && !IsSearching && _query.Length > 0)
        {
            SearchNow(); // reopened after the folder changed: search the new folder
        }

        UpdateStatus();
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Hides the panel; a running search is cancelled, the results stay for the next open.</summary>
    public void Close()
    {
        CancelTypingTimer();
        Cancel();
        IsOpen = false;
    }

    /// <summary>
    /// Escape in the panel: cancels a running (or scheduled) search and returns true; returns false when nothing was running,
    /// so the shell can close the panel instead (ADR 0507).
    /// </summary>
    public bool Escape()
    {
        if (Replace.Stage is ReplaceStage.Planning or ReplaceStage.Preview)
        {
            Replace.Cancel(); // back to the results; nothing was written
            return true;
        }

        if (Replace.Stage == ReplaceStage.Summary)
        {
            Replace.Close();
            return true;
        }

        if (Replace.Stage == ReplaceStage.Applying)
        {
            return true; // writing cannot be stopped; the panel stays until the summary
        }

        bool scheduled = _typingTimer is not null;
        CancelTypingTimer();
        if (IsSearching)
        {
            Cancel();
            return true;
        }

        return scheduled;
    }

    /// <summary>Stops the running search; results shown so far stay.</summary>
    public void Cancel()
    {
        if (IsSearching)
        {
            _wasCancelled = true;
            _session?.Cancel();
            UpdateStatus();
        }
    }

    /// <summary>
    /// Starts a search now with the current query and options, cancelling the previous one. An empty query or no folder clears
    /// the results instead.
    /// </summary>
    public void SearchNow()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CancelTypingTimer();
        int generation = BeginGeneration();
        string? root = _host.Root;
        if (root is null || _query.Length == 0)
        {
            _session?.Cancel();
            UpdateStatus();
            return;
        }

        var query = new FindInFilesQuery
        {
            Root = root,
            Pattern = _query,
            IsRegex = _isRegex,
            MatchCase = _matchCase,
            WholeWord = _wholeWord,
            Include = _include,
            Exclude = _exclude,
            ExcludedDirectoryNames = _host.ExcludedFolders,
        };

        _session ??= new FindInFilesSession(_engineFactory());
        FindInFilesRun run = _session.Start(query);
        IsSearching = true;
        _idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        UpdateStatus();
        _ = Task.Run(() => PumpAsync(run, generation));
    }

    /// <summary>The window's folder changed (opened, closed, replaced): drop the old results and search the new folder if the panel is open.</summary>
    public void OnRootChanged()
    {
        if (_disposed)
        {
            return;
        }

        OnPropertyChanged(nameof(Root));
        OnPropertyChanged(nameof(HasRoot));
        if (_isOpen && _host.Root is not null && _query.Length > 0)
        {
            SearchNow();
        }
        else
        {
            CancelTypingTimer();
            BeginGeneration();
            _session?.Cancel();
            UpdateStatus();
        }
    }

    /// <summary>
    /// Activates a row (double click, Enter, UI Automation Invoke): a match opens its file (or activates its tab) and reveals
    /// the match in the editor. A file row does nothing here: the tree itself folds and unfolds it (double click, arrow keys,
    /// UI Automation ExpandCollapse), and doing it here too would undo the tree's own double-click toggle (ADR 0507).
    /// </summary>
    public async Task ActivateAsync(object? item)
    {
        if (item is FindInFilesMatchViewModel match)
        {
            await OpenMatchAsync(match).ConfigureAwait(true);
        }
    }

    /// <summary>
    /// Opens the match's file through the window's open path (a tab that already shows it is activated) and asks the editor to
    /// put the caret at the match and scroll it into the middle (<c>view.reveal</c>, ADR 0506). A tab showing only the rendered
    /// view is switched to Split so the editor is visible. Returns the tab, or null when the file could not be opened.
    /// </summary>
    public async Task<DocumentTabViewModel?> OpenMatchAsync(FindInFilesMatchViewModel match)
    {
        ArgumentNullException.ThrowIfNull(match);
        SelectedItem = match;
        DocumentTabViewModel? tab = await _host.OpenFileAsync(match.File.FullPath).ConfigureAwait(true);
        if (tab is null)
        {
            return null;
        }

        tab.ShowEditorForReveal(); // Rendered becomes Split (ADR 0506, 0733)
        tab.RequestReveal(match.Line, match.Column, match.EndLine, match.EndColumn); // the whole match is selected (ADR 0532)
        return tab;
    }

    /// <summary>The text to seed the query with from a tab: its editor selection when it lies on one line, else null.</summary>
    public static string? SeedFrom(DocumentTabViewModel? tab) =>
        tab is null ? null : EditorViewStates.SingleLineSelectionText(tab.ViewState, tab.Document);

    /// <summary>Cancels the search; the panel cannot be used afterwards.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CancelTypingTimer();
        lock (_pendingLock)
        {
            _pendingGeneration = -1;
            _pending.Clear();
        }

        _session?.Dispose();
        Replace.Dispose();
        _idle.TrySetResult();
    }

    internal static string Count(int n, string one, string many) =>
        string.Create(CultureInfo.CurrentCulture, $"{n:N0} {(n == 1 ? one : many)}");

    private static TaskCompletionSource Completed()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        done.SetResult();
        return done;
    }

    /// <summary>Starts a new result set: later deliveries of older runs are dropped.</summary>
    private int BeginGeneration()
    {
        int generation = ++_generation;
        lock (_pendingLock)
        {
            _pendingGeneration = generation;
            _pending.Clear();
        }

        if (Replace.Stage is ReplaceStage.Planning or ReplaceStage.Preview or ReplaceStage.Summary)
        {
            Replace.Cancel(); // the preview was made from the results being replaced; nothing was written
        }

        _files.Clear();
        MatchCount = 0;
        SelectedItem = null;
        _summary = null;
        _wasCancelled = false;
        ErrorText = null;
        IsSearching = false;
        _idle.TrySetResult();
        return generation;
    }

    private void ScheduleSearch()
    {
        if (_disposed || !_isOpen)
        {
            return;
        }

        CancelTypingTimer();
        var token = new object();
        _typingToken = token;
        _typingTimer = _time.CreateTimer(
            _ => _dispatcher.Post(() =>
            {
                // Only the newest timer acts; one replaced or cancelled meanwhile does nothing.
                if (!_disposed && ReferenceEquals(_typingToken, token))
                {
                    SearchNow();
                }
            }),
            null,
            TypingDelay,
            Timeout.InfiniteTimeSpan);
        OnPropertyChanged(nameof(CanPreviewReplace)); // the shown results no longer match the query
    }

    private void CancelTypingTimer()
    {
        bool had = _typingTimer is not null;
        _typingTimer?.Dispose();
        _typingTimer = null;
        _typingToken = null;
        if (had)
        {
            OnPropertyChanged(nameof(CanPreviewReplace));
        }
    }

    /// <summary>Thread pool: reads the run's results and hands them to the UI thread; then its summary.</summary>
    private async Task PumpAsync(FindInFilesRun run, int generation)
    {
        await foreach (FileSearchResult result in run.Results.ConfigureAwait(false))
        {
            bool post;
            lock (_pendingLock)
            {
                if (_pendingGeneration != generation)
                {
                    continue; // a newer search started; this run is being cancelled
                }

                _pending.Add(result);
                post = !_deliveryPosted;
                _deliveryPosted = true;
            }

            if (post)
            {
                _dispatcher.Post(Deliver);
            }
        }

        FindInFilesSummary summary = await run.Completion.ConfigureAwait(false);
        _dispatcher.Post(() => Complete(generation, summary));
    }

    /// <summary>UI thread: adds up to <see cref="MaxFilesPerDelivery"/> pending files, in path order; queues itself again for the rest.</summary>
    private void Deliver()
    {
        FileSearchResult[] batch;
        bool more;
        lock (_pendingLock)
        {
            int take = Math.Min(_pending.Count, MaxFilesPerDelivery);
            batch = [.. _pending.GetRange(0, take)];
            _pending.RemoveRange(0, take);
            more = _pending.Count > 0;
            _deliveryPosted = more;
        }

        if (more)
        {
            _dispatcher.Post(Deliver);
        }

        if (_disposed || batch.Length == 0)
        {
            TryFinish();
            return;
        }

        int added = 0;
        int used = 0;
        long started = _time.GetTimestamp();
        foreach (FileSearchResult result in batch)
        {
            var file = new FindInFilesFileViewModel(result);
            _files.Insert(InsertionIndex(file.RelativePath), file);
            added += file.MatchCount;
            used++;
            if (_time.GetElapsedTime(started) >= DeliveryBudget)
            {
                break;
            }
        }

        if (used < batch.Length)
        {
            // Out of time: the rest goes back to the front of the queue, in order, for the next delivery.
            bool post;
            lock (_pendingLock)
            {
                _pending.InsertRange(0, batch[used..]);
                post = !_deliveryPosted;
                _deliveryPosted = true;
            }

            if (post)
            {
                _dispatcher.Post(Deliver);
            }
        }

        MatchCount += added;
        UpdateStatus();
        TryFinish();
    }

    private int InsertionIndex(string relativePath)
    {
        int lo = 0;
        int hi = _files.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) >>> 1;
            if (ComparePaths(_files[mid].RelativePath, relativePath) <= 0)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }

    private static int ComparePaths(string a, string b)
    {
        int c = StringComparer.OrdinalIgnoreCase.Compare(a, b);
        return c != 0 ? c : StringComparer.Ordinal.Compare(a, b);
    }

    /// <summary>UI thread: the run ended; shown once its last results are shown.</summary>
    private void Complete(int generation, FindInFilesSummary summary)
    {
        if (_disposed || generation != _generation)
        {
            return;
        }

        _summary = summary;
        TryFinish();
    }

    private void TryFinish()
    {
        if (_summary is null || !IsSearching)
        {
            return;
        }

        lock (_pendingLock)
        {
            if (_pending.Count > 0 || _deliveryPosted)
            {
                return;
            }
        }

        IsSearching = false;
        ErrorText = _summary.Status is FindInFilesStatus.InvalidQuery or FindInFilesStatus.Failed ? _summary.ErrorMessage : null;
        OnPropertyChanged(nameof(LastSummary));
        UpdateStatus();
        _idle.TrySetResult();
    }

    private void UpdateStatus()
    {
        OnPropertyChanged(nameof(CanPreviewReplace));
        int files = _files.Count;
        string counts = $"{Count(_matchCount, "match", "matches")} in {Count(files, "file", "files")}";
        DetailText = _summary is { } s && !IsSearching ? Detail(s) : string.Empty;
        if (_host.Root is null)
        {
            StatusText = "Open a folder (File > Open Folder) to search in its files.";
        }
        else if (IsSearching)
        {
            StatusText = _wasCancelled ? $"Cancelling... {counts} so far." : files == 0 ? "Searching..." : $"Searching... {counts} so far.";
        }
        else if (_summary is null)
        {
            StatusText = _query.Length == 0 ? "Type text to find in the folder's files." : string.Empty;
        }
        else
        {
            StatusText = _summary.Status switch
            {
                FindInFilesStatus.InvalidQuery or FindInFilesStatus.Failed => "No search was run.",
                FindInFilesStatus.Cancelled => $"Search cancelled: {counts} found before it stopped.",
                _ when _matchCount == 0 => $"No matches in {Count(_summary.FilesSearched, "file", "files")} searched.",
                _ when _summary.Truncated => $"{counts}. Stopped at {Count(_matchCount, "match", "matches")}: narrow the search to see the rest.",
                _ => $"{counts}.",
            };
        }
    }

    private static string Detail(FindInFilesSummary s)
    {
        var parts = new List<string>();
        if (s.SkippedBinaryFiles > 0)
        {
            parts.Add($"{Count(s.SkippedBinaryFiles, "binary file", "binary files")} skipped");
        }

        if (s.SkippedLargeFiles > 0)
        {
            parts.Add($"{Count(s.SkippedLargeFiles, "file", "files")} over 10 MB skipped");
        }

        if (s.UnreadableFiles > 0)
        {
            parts.Add($"{Count(s.UnreadableFiles, "file", "files")} could not be read");
        }

        if (s.UnreadableDirectories > 0)
        {
            parts.Add($"{Count(s.UnreadableDirectories, "folder", "folders")} could not be listed");
        }

        if (s.TimedOutFiles.Count > 0)
        {
            string names = string.Join(", ", s.TimedOutFiles.Take(3)) + (s.TimedOutFiles.Count > 3 ? ", ..." : string.Empty);
            parts.Add($"the regular expression timed out in {Count(s.TimedOutFiles.Count, "file", "files")} ({names}); their earlier matches are shown");
        }

        return parts.Count == 0 ? string.Empty : char.ToUpperInvariant(parts[0][0]) + string.Join("; ", parts)[1..] + ".";
    }
}
