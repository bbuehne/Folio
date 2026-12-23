using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.History;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.History;

/// <summary>
/// The History panel of one tab (local history, ADR 0833 and its panel addendum): the versions Folio kept of the tab's file,
/// newest first. Selecting one shows it read-only in the editor page (rendered for Markdown, CSV and TSV, else as text);
/// selecting two, or "Compare with previous", shows a read-only diff; "Compare with current" shows the diff in which single changes
/// can be put back into the tab (ADR 0868). "Restore" puts a version into the
/// tab as an unsaved change (one undo step, owner decision q41), as the text the preview showed (folio-yzu.4); "Clear this file's history" removes the file's versions after
/// a confirmation. The list follows new versions as the recorder stores them.
/// </summary>
/// <remarks>
/// UI thread only. Reading and decoding versions runs on the thread pool; a newer selection makes the answer of an older one
/// stale, and stale answers are dropped (a generation counter), so arrowing through the list never shows an old version last.
/// Nothing here writes the user's file.
/// </remarks>
public sealed class HistoryPanelViewModel : ObservableObject
{
    private readonly DocumentTabViewModel _tab;
    private readonly IDialogService _dialogs;
    private readonly ObservableCollection<HistoryItemViewModel> _items = [];
    private HistoryCapture? _capture;
    private IReadOnlyList<HistoryItemViewModel> _selected = [];
    private bool _isOpen;
    private bool _isLoading;
    private bool _isBusy;
    private string _noteText = string.Empty;
    private string _statusText = string.Empty;
    private string _viewStatusText = string.Empty;
    private string _emptyText = string.Empty;
    private int _listGeneration;
    private int _viewGeneration;
    private string _versionViewText = string.Empty;
    private string _comparisonText = string.Empty;
    private Task _idle = Task.CompletedTask;

    internal HistoryPanelViewModel(DocumentTabViewModel tab, IDialogService dialogs)
    {
        _tab = tab ?? throw new ArgumentNullException(nameof(tab));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        Items = new ReadOnlyObservableCollection<HistoryItemViewModel>(_items);
        _tab.PropertyChanged += OnTabPropertyChanged;
        OnCaptureChanged();
    }

    /// <summary>Raised when the shell should put the keyboard in the version list (the panel was opened by the user).</summary>
    public event EventHandler? FocusRequested;

    /// <summary>The clock for relative times ("5 min ago"); tests set a fixed one.</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>The versions, newest first.</summary>
    public ReadOnlyObservableCollection<HistoryItemViewModel> Items { get; }

    /// <summary>Whether the panel is shown.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        private set
        {
            if (SetProperty(ref _isOpen, value))
            {
                _tab.NoteHistoryPanelOpen();
            }
        }
    }

    /// <summary>True while the list is being read.</summary>
    public bool IsLoading
    {
        get => _isLoading;
        private set => SetProperty(ref _isLoading, value);
    }

    /// <summary>True when the list has versions.</summary>
    public bool HasItems => _items.Count > 0;

    /// <summary>What the list says when it is empty: why there are no versions.</summary>
    public string EmptyText
    {
        get => _emptyText;
        private set => SetProperty(ref _emptyText, value);
    }

    /// <summary>A standing note above the list: history is off, the file is unsaved, a change was too large to keep. Empty when none.</summary>
    public string NoteText
    {
        get => _noteText;
        private set => SetProperty(ref _noteText, value);
    }

    /// <summary>The outcome of the last action ("Restored the version from 14:02 ..."), announced politely. Empty when none.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>What the editor page shows: "Showing the version from 14:02, read-only", "Comparing: 3 changes". Empty when nothing.</summary>
    public string ViewStatusText
    {
        get => _viewStatusText;
        private set => SetProperty(ref _viewStatusText, value);
    }

    /// <summary>The selected versions, newest first, as the list last reported them.</summary>
    public IReadOnlyList<HistoryItemViewModel> Selected => _selected;

    /// <summary>
    /// The pattern the tab's file name matches when local history never records it: a built-in one (such files usually hold
    /// secrets) or one the user added in Settings (<see cref="HistoryExclusionGroup.User"/>), see <see cref="HistoryExclusions"/>;
    /// else null.
    /// </summary>
    public HistoryExclusionPattern? Exclusion => HistoryExclusions.Match(_tab.FilePath, _capture?.ExcludedPatterns);

    /// <summary>"Restore" applies: exactly one version with content is selected and the tab can be edited.</summary>
    public bool CanRestore => !_isBusy && _selected is [{ HasContent: true }] && !_tab.IsReadOnly;

    /// <summary>"Compare with current" applies: exactly one version with content is selected.</summary>
    public bool CanCompareWithCurrent => !_isBusy && _selected is [{ HasContent: true }];

    /// <summary>"Compare with previous" applies: one version with content is selected and an older one with content exists.</summary>
    public bool CanCompareWithPrevious => !_isBusy && _selected is [{ HasContent: true } item] && PreviousWithContent(item) is not null;

    /// <summary>"Clear this file's history" applies: the tab has a file, history is attached and the list is not empty.</summary>
    public bool CanClear => !_isBusy && _capture is not null && _tab.FilePath is not null && _items.Count > 0;

    /// <summary>Whether the read-only diff asked for last has the same lines on both sides; its status then says what does differ.</summary>
    internal bool LastDiffOnlyEncoding { get; set; }

    /// <summary>Completes when the last started list read, view or action has finished (tests).</summary>
    internal Task Idle => _idle;

    /// <summary>Shows the panel, reads the list and asks the shell to focus it.</summary>
    public void Open()
    {
        IsOpen = true;
        StatusText = string.Empty;
        Track(RefreshAsync());
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Hides the panel and the version view it opened in the page.</summary>
    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        _viewGeneration++;
        CloseView();
    }

    /// <summary>View, History (Ctrl+Alt+H): opens the panel, or closes it when it is open.</summary>
    public void Toggle()
    {
        if (IsOpen)
        {
            Close();
        }
        else
        {
            Open();
        }
    }

    /// <summary>Reads the file's versions again and updates the list in place (selected rows stay selected).</summary>
    public async Task RefreshAsync()
    {
        int generation = ++_listGeneration;
        UpdateNote();
        if (_capture is not { } capture || _tab.FilePath is not { } path)
        {
            Sync([]);
            EmptyText = _capture is null
                ? "Local history is not available for this tab."
                : "Folio keeps the history of saved files. Save this document to start its history.";
            return;
        }

        IsLoading = true;
        try
        {
            HistoryListResult list = await capture.Store.ListAsync(path).ConfigureAwait(true);
            if (generation != _listGeneration)
            {
                return;
            }

            Sync(list.Entries);
            EmptyText = !list.Succeeded
                ? "The history of this file could not be read: " + list.Error
                : Exclusion is not null
                    ? "No versions are kept for this file."
                    : "No versions yet. History keeps what Folio saw while it was running: the file when it opened, changes by other programs and your saves.";
            UpdateNote(); // the secret-file note depends on whether versions from before are listed
        }
        finally
        {
            if (generation == _listGeneration)
            {
                IsLoading = false;
            }
        }
    }

    /// <summary>
    /// The list's selection changed: one version is shown read-only in the editor page, two are compared (older on the left);
    /// more than two only say what to do. An empty selection keeps what is shown.
    /// </summary>
    public Task SetSelectionAsync(IReadOnlyList<HistoryItemViewModel> selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        _selected = [.. _items.Where(selection.Contains)]; // newest first, whatever order the list reported
        RaiseCans();
        switch (_selected.Count)
        {
            case 1:
                return Track(ShowAsync(_selected[0]));
            case 2:
                return Track(CompareAsync(_selected[1], _selected[0]));
            case > 2:
                StatusText = "Select one version to see it, or two to compare them.";
                return Task.CompletedTask;
            default:
                return Task.CompletedTask;
        }
    }

    /// <summary>
    /// "Compare with current": the selected version on the left, the tab's text (saved or not) on the right, each change revertible.
    /// Read-only, and <see cref="StatusText"/> says why, when the version's text must not go into the tab (<see cref="BufferComparison"/>).
    /// </summary>
    public Task CompareWithCurrentAsync() =>
        _selected is [{ HasContent: true } item] ? Track(CompareWithCurrentCoreAsync(item)) : Task.CompletedTask;

    /// <summary>"Compare with previous": the version before the selected one on the left, the selected one on the right.</summary>
    public Task CompareWithPreviousAsync() =>
        _selected is [{ HasContent: true } item] && PreviousWithContent(item) is { } older
            ? Track(CompareAsync(older, item))
            : Task.CompletedTask;

    /// <summary>
    /// "Restore" (owner decision q41): the selected version's text becomes the tab's text as an unsaved change, one undo step.
    /// It is decoded with the detection rules, as the preview is; when that does not settle it, or the tab's encoding cannot hold the text, it asks first (<see cref="VersionReading"/>),
    /// never put in silently. The file is written only when the user saves; that save is recorded as "Restored".
    /// </summary>
    public Task RestoreAsync() => _selected is [{ HasContent: true } item] ? Track(RestoreCoreAsync(item)) : Task.CompletedTask;

    /// <summary>"Clear this file's history": asks, then removes every version of the tab's file. The file itself is not changed.</summary>
    public Task ClearFileHistoryAsync() => CanClear ? Track(ClearCoreAsync()) : Task.CompletedTask;

    /// <summary>The tab's capture was attached, moved or removed (it moved windows, or closed).</summary>
    internal void OnCaptureChanged()
    {
        if (_capture is not null)
        {
            _capture.Changed -= OnHistoryChanged;
        }

        _capture = _tab.History;
        if (_capture is not null)
        {
            _capture.Changed += OnHistoryChanged;
        }
        if (IsOpen)
        {
            Track(RefreshAsync());
        }
        else
        {
            UpdateNote();
        }

        OnPropertyChanged(nameof(CanClear));
    }

    /// <summary>The page's version view opened, moved or closed (<see cref="BridgeSession"/> via the tab).</summary>
    internal void OnPageViewChanged(HistoryViewKind? kind, int changeCount, int currentChange)
    {
        _versionViewText = kind switch
        {
            null => string.Empty,
            HistoryViewKind.Diff when changeCount == 0 => LastDiffOnlyEncoding
                ? "Comparing: the text is the same; only line endings or the encoding differ"
                : "Comparing: no differences",
            HistoryViewKind.Diff => currentChange > 0
                ? $"Comparing: change {currentChange} of {changeCount} (F8 for the next)"
                : $"Comparing: {changeCount} {(changeCount == 1 ? "change" : "changes")} (F8 for the next)",
            HistoryViewKind.Rendered => "Showing a version, rendered and read-only",
            _ => "Showing a version as text, read-only",
        };
        UpdateViewStatus();
    }

    /// <summary>The page's comparison of an older version with the buffer opened, counted its changes or closed (via the tab, ADR 0868).</summary>
    internal void OnComparisonChanged(bool isOpen, int? changeCount)
    {
        _comparisonText = (isOpen, changeCount) switch
        {
            (false, _) => string.Empty,
            (true, null) => "Comparing with your text...",
            (true, 0) => "Comparing with your text: no differences",
            (true, { } count) => $"Comparing with your text: {count} {(count == 1 ? "change" : "changes")} (F8 for the next, {Gesture.ToDisplayText("Alt+Enter", _tab.ShortcutPlatform)} puts one back)",
        };
        UpdateViewStatus();
    }

    /// <summary>A version view covers the comparison, should both be open for a moment.</summary>
    private void UpdateViewStatus() => ViewStatusText = _versionViewText.Length > 0 ? _versionViewText : _comparisonText;

    private Task Track(Task task)
    {
        Task previous = _idle;
        _idle = Task.WhenAll(previous, task);
        return task;
    }

    private void OnTabPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DocumentTabViewModel.FilePath):
                OnPropertyChanged(nameof(Exclusion));
                if (IsOpen)
                {
                    Track(RefreshAsync());
                }
                else
                {
                    UpdateNote();
                }

                break;
            case nameof(DocumentTabViewModel.IsReadOnly):
                OnPropertyChanged(nameof(CanRestore));
                break;
        }
    }

    private void OnHistoryChanged(object? sender, HistoryChangedEventArgs e)
    {
        if (e.Change == HistoryChange.Switched)
        {
            OnPropertyChanged(nameof(Exclusion));
            UpdateNote();
            _tab.ClearWhatChangedText(); // it may say that history is off
            return;
        }

        if (e.Path is not null && !SameFile(e.Path, _tab.FilePath))
        {
            return;
        }

        if (e.Change == HistoryChange.TooLarge)
        {
            UpdateNote();
            return;
        }
        if (IsOpen)
        {
            Track(RefreshAsync());
        }
    }

    private static bool SameFile(string a, string? b) =>
        b is not null && HistoryStore.FileKey(a) is { } key && string.Equals(key, HistoryStore.FileKey(b), StringComparison.Ordinal);

    private void UpdateNote()
    {
        var notes = new List<string>();
        if (_capture is { IsEnabled: false })
        {
            notes.Add("Local history is off, so new versions are not kept. Turn it on in Settings, Files, Local history.");
        }

        if (_capture is not null && Exclusion is { } exclusion)
        {
            notes.Add(ExclusionNote(exclusion, HasItems));
        }

        if (_capture?.LastNotKept(_tab.FilePath) is { } tooLarge)
        {
            string when = tooLarge.Time is { } t ? " at " + t.ToLocalTime().ToString("HH:mm", System.Globalization.CultureInfo.CurrentCulture) : string.Empty;
            string size = tooLarge.Length is { } n ? " (" + HistoryItemViewModel.FormatBytes(n) + ")" : string.Empty;
            notes.Add($"A change{when}{size} was too large to keep.");
        }

        NoteText = string.Join(" ", notes);
    }

    /// <summary>"History is off for this file: files named like .env usually hold secrets." (or, for a name the user excluded, "its name matches X, a name you excluded in Settings") and, when versions from before are listed, what to do about them.</summary>
    internal static string ExclusionNote(HistoryExclusionPattern exclusion, bool hasEarlierVersions)
    {
        ArgumentNullException.ThrowIfNull(exclusion);
        string note = exclusion.Group == HistoryExclusionGroup.User
            ? $"History is off for this file: its name matches {exclusion.Pattern}, a name you excluded in Settings, so Folio does not keep its versions."
            : $"History is off for this file: files named like {exclusion.Pattern} usually hold secrets, so Folio does not keep their versions.";
        return hasEarlierVersions
            ? note + " The versions below were kept before; they are removed as they age, or now with Clear this file's history."
            : note;
    }

    /// <summary>Makes the list hold <paramref name="entries"/> (newest first), keeping the row objects of entries already shown.</summary>
    private void Sync(IReadOnlyList<HistoryEntry> entries)
    {
        var existing = new Dictionary<HistoryEntry, Queue<HistoryItemViewModel>>();
        foreach (HistoryItemViewModel item in _items)
        {
            if (!existing.TryGetValue(item.Entry, out Queue<HistoryItemViewModel>? queue))
            {
                existing[item.Entry] = queue = new Queue<HistoryItemViewModel>();
            }

            queue.Enqueue(item);
        }

        var wanted = new List<HistoryItemViewModel>(entries.Count);
        foreach (HistoryEntry entry in entries)
        {
            wanted.Add(existing.TryGetValue(entry, out Queue<HistoryItemViewModel>? queue) && queue.Count > 0 ? queue.Dequeue() : new HistoryItemViewModel(entry));
        }

        // Remove rows that went, then move or insert so the order matches; rows that stay keep their selection in the list.
        for (int i = _items.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(_items[i]))
            {
                _items.RemoveAt(i);
            }
        }

        for (int i = 0; i < wanted.Count; i++)
        {
            int at = _items.IndexOf(wanted[i]);
            if (at < 0)
            {
                _items.Insert(i, wanted[i]);
            }
            else if (at != i)
            {
                _items.Move(at, i);
            }
        }

        DateTimeOffset now = Clock.GetUtcNow();
        for (int i = 0; i < _items.Count; i++)
        {
            _items[i].Update(now, OlderWithContent(i));
        }

        _selected = [.. _selected.Where(_items.Contains)];
        OnPropertyChanged(nameof(HasItems));
        RaiseCans();
    }

    private HistoryEntry? OlderWithContent(int index)
    {
        for (int i = index + 1; i < _items.Count; i++)
        {
            if (_items[i].HasContent)
            {
                return _items[i].Entry;
            }
        }

        return null;
    }

    private HistoryItemViewModel? PreviousWithContent(HistoryItemViewModel item)
    {
        int index = _items.IndexOf(item);
        for (int i = index + 1; index >= 0 && i < _items.Count; i++)
        {
            if (_items[i].HasContent)
            {
                return _items[i];
            }
        }

        return null;
    }

    private void RaiseCans()
    {
        OnPropertyChanged(nameof(CanRestore));
        OnPropertyChanged(nameof(CanCompareWithCurrent));
        OnPropertyChanged(nameof(CanCompareWithPrevious));
        OnPropertyChanged(nameof(CanClear));
    }

    private void SetBusy(bool busy)
    {
        _isBusy = busy;
        RaiseCans();
    }

    private void CloseView()
    {
        if (_tab.IsHistoryViewOpen)
        {
            _tab.PageLink?.CloseHistoryView();
        }

        if (_tab.IsComparisonOpen)
        {
            _tab.PageLink?.CloseDiff();
        }
    }

    // ---- showing versions ----

    /// <summary>A version's bytes and its text as the document's detection rules decode it (ADR 0833 "Exact bytes").</summary>
    private sealed record LoadedVersion(byte[] Bytes, string Text);

    /// <summary>The stored bytes of a version, or null with the reason in <see cref="StatusText"/>.</summary>
    private async Task<byte[]?> ReadAsync(HistoryItemViewModel item)
    {
        if (_capture is not { } capture || item.Entry.Hash is not { } hash)
        {
            StatusText = item.Entry.Kind == HistoryVersionKind.Deleted
                ? $"The file was deleted {item.TimeText}; there is no content to show."
                : "This version has no content to show.";
            return null;
        }

        HistoryReadResult read = await capture.Store.ReadAsync(hash).ConfigureAwait(true);
        if (read is not { Status: HistoryReadStatus.Ok, Bytes: { } bytes })
        {
            StatusText = read.Status switch
            {
                HistoryReadStatus.Missing => "This version is no longer in history (it was cleared or removed).",
                HistoryReadStatus.Corrupt => "The stored copy of this version is damaged, so it cannot be shown.",
                _ => "This version could not be read: " + read.Reason,
            };
            return null;
        }

        return bytes;
    }

    private async Task<LoadedVersion?> LoadAsync(HistoryItemViewModel item)
    {
        if (await ReadAsync(item).ConfigureAwait(true) is not { } bytes)
        {
            return null;
        }

        DocumentLoadResult decoded = await Task.Run(() => DocumentCodec.Decode(bytes)).ConfigureAwait(true);
        if (decoded is not { Status: DocumentLoadStatus.Loaded, Document: { } document })
        {
            StatusText = NotTextStatus;
            return null;
        }

        return new LoadedVersion(bytes, document.Text);
    }

    private const string NotTextStatus = "This version is not text (it looks like binary data), so it cannot be shown.";

    private const string NotShownStatus = "The editor could not show the comparison. Try again once the document has loaded.";

    private HistoryVersion Version(string text, string label) => new() { Text = text, Label = label, LanguageId = _tab.Format.LanguageId };

    private async Task ShowAsync(HistoryItemViewModel item)
    {
        int generation = ++_viewGeneration;
        StatusText = string.Empty;
        LoadedVersion? version = await LoadAsync(item).ConfigureAwait(true);
        if (generation != _viewGeneration || version is null || !IsOpen)
        {
            return;
        }

        if (_tab.PageLink is not { } page || await page.OpenVersionAsync(Version(version.Text, item.Label), CancellationToken.None).ConfigureAwait(true) is null)
        {
            if (generation == _viewGeneration)
            {
                StatusText = "The editor could not show this version. Try again once the document has loaded.";
            }
        }
    }

    private async Task CompareAsync(HistoryItemViewModel older, HistoryItemViewModel newer)
    {
        int generation = ++_viewGeneration;
        StatusText = string.Empty;
        LoadedVersion? left = await LoadAsync(older).ConfigureAwait(true);
        LoadedVersion? right = left is null ? null : await LoadAsync(newer).ConfigureAwait(true);
        if (generation != _viewGeneration || left is null || right is null || !IsOpen)
        {
            return;
        }

        bool onlyEncoding = !left.Bytes.AsSpan().SequenceEqual(right.Bytes) && SameLines(left.Text, right.Text);
        await OpenDiffAsync(generation, Version(left.Text, older.Label), Version(right.Text, newer.Label), onlyEncoding).ConfigureAwait(true);
    }

    private async Task CompareWithCurrentCoreAsync(HistoryItemViewModel item)
    {
        int generation = ++_viewGeneration;
        StatusText = string.Empty;
        byte[]? bytes = await ReadAsync(item).ConfigureAwait(true);
        if (generation != _viewGeneration || bytes is null || !IsOpen)
        {
            return;
        }

        BufferComparisonResult result = await BufferComparison.OpenAsync(_tab, bytes, item.Label, () => generation == _viewGeneration && IsOpen).ConfigureAwait(true);
        if (generation == _viewGeneration)
        {
            StatusText = result.Status switch
            {
                BufferComparisonStatus.Shown => result.Note,
                BufferComparisonStatus.NotText => NotTextStatus,
                BufferComparisonStatus.NotShown => NotShownStatus,
                _ => string.Empty,
            };
        }
    }

    private async Task OpenDiffAsync(int generation, HistoryVersion older, HistoryVersion newer, bool onlyEncoding)
    {
        LastDiffOnlyEncoding = onlyEncoding;
        if (_tab.PageLink is not { } page || await page.OpenVersionDiffAsync(older, newer, onlyEncoding, CancellationToken.None).ConfigureAwait(true) is null)
        {
            if (generation == _viewGeneration)
            {
                StatusText = NotShownStatus;
            }
        }
    }

    /// <summary>True when the two texts have the same lines and differ at most in their line terminators (Monaco compares lines).</summary>
    internal static bool SameLines(string a, string b) =>
        string.Equals(a, b, StringComparison.Ordinal) || string.Equals(Lf(a), Lf(b), StringComparison.Ordinal);

    private static string Lf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    // ---- restore and clear ----

    private async Task RestoreCoreAsync(HistoryItemViewModel item)
    {
        if (_tab.IsReadOnly)
        {
            StatusText = "This tab is read-only, so a version cannot be restored into it.";
            return;
        }

        if (_capture is not { } capture || item.Entry.Hash is not { } hash)
        {
            return;
        }

        SetBusy(true);
        _viewGeneration++;
        try
        {
            StatusText = string.Empty;
            HistoryReadResult read = await capture.Store.ReadAsync(hash).ConfigureAwait(true);
            if (read is not { Status: HistoryReadStatus.Ok, Bytes: { } bytes })
            {
                StatusText = read.Status == HistoryReadStatus.Missing
                    ? "Not restored: this version is no longer in history."
                    : "Not restored: the stored copy of this version could not be read.";
                return;
            }

            TextDocument expected = _tab.Document;
            DocumentEncoding encoding = expected.Encoding;
            VersionReading reading = await Task.Run(() => VersionReading.Of(bytes, encoding)).ConfigureAwait(true);
            if (await ChooseTextAsync(item, reading, encoding).ConfigureAwait(true) is not { } chosen)
            {
                return; // the status line says why
            }

            if (!ReferenceEquals(_tab.Document, expected))
            {
                StatusText = "Not restored: the document changed meanwhile. Your edit is kept.";
                return;
            }

            CloseView(); // show the editor again: the restored text is what the user wants to see
            TextDocument target = TextDocument.Create(chosen.Text, chosen.Encoding, expected.NewLineEnding, expected.Disk);
            PageEditOutcome outcome = await _tab.RestoreVersionAsync(expected, target).ConfigureAwait(true);
            StatusText = outcome switch
            {
                PageEditOutcome.Applied => $"Restored the version from {item.Label} as an unsaved change.{chosen.Note} Save to keep it; {Gesture.ToDisplayText("Ctrl+Z", _tab.ShortcutPlatform)} undoes it.",
                PageEditOutcome.Overtaken => "Not restored: the document changed meanwhile. Your edit is kept.",
                PageEditOutcome.Busy => "Not restored: the editor was busy. Try again.",
                _ => "Not restored: the editor did not take the change. Nothing was changed.",
            };
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>What Restore puts into the tab, the encoding the tab has afterwards, and what the status line adds.</summary>
    private sealed record RestoredText(string Text, DocumentEncoding Encoding, string Note);

    /// <summary>
    /// The text of a version to put into a tab in <paramref name="tab"/> (folio-yzu.4): what the preview showed, unless the bytes do
    /// not settle it and the user picks the other reading. Asks when the version is not valid in the tab's encoding, and when that
    /// encoding cannot hold the text: then the tab's encoding changes with it (what Save with Encoding would do) or nothing does. Null
    /// when nothing is to be restored; <see cref="StatusText"/> says why.
    /// </summary>
    private async Task<RestoredText?> ChooseTextAsync(HistoryItemViewModel item, VersionReading reading, DocumentEncoding tab)
    {
        if (reading.Kind == VersionReadingKind.NotText)
        {
            await _dialogs.ShowErrorAsync(
                "Cannot restore this version",
                $"The version from {item.Label} is not text (it looks like binary data), so it cannot be put into \"{_tab.Title}\". Nothing was changed.").ConfigureAwait(true);
            StatusText = "Not restored: the version is not text.";
            return null;
        }

        if (reading.Kind == VersionReadingKind.Same)
        {
            return new RestoredText(reading.InTabEncoding!.Text, tab, string.Empty);
        }

        if (reading.Kind == VersionReadingKind.Ambiguous)
        {
            var options = new List<ChoiceOption>();
            if (reading.Detected is { } guess)
            {
                options.Add(new ChoiceOption("detected", $"As shown in the preview: {guess.Encoding.DisplayName}{(reading.IsDetectedLossy ? ", unreadable bytes shown as �" : string.Empty)}"));
            }

            options.Add(new ChoiceOption("tab", $"As {tab.DisplayName}, the encoding of the tab"));
            string? answer = await _dialogs.PickChoiceAsync(new ChoiceRequest(
                "Restore as text?",
                $"Folio cannot tell which encoding the version from {item.Label} has, and the encodings give different text. Read it:",
                options)).ConfigureAwait(true);
            switch (answer)
            {
                case "tab":
                    return new RestoredText(reading.InTabEncoding!.Text, tab, $" It was read as {tab.DisplayName}.");
                case "detected":
                    break;
                default:
                    StatusText = "Not restored.";
                    return null;
            }
        }

        TextDocument detected = reading.Detected!;
        string readAs = reading.IsDetectedLossy
            ? $"read as {detected.Encoding.DisplayName}, with the bytes that cannot be read shown as “�”"
            : $"read as {detected.Encoding.DisplayName}";
        EncodingFitReport fit = await Task.Run(() => detected.FindUnrepresentable(tab)).ConfigureAwait(true);
        if (!fit.Fits)
        {
            DocumentEncoding other = detected.FindUnrepresentable(detected.Encoding).Fits ? detected.Encoding : DocumentEncoding.Utf8;
            bool change = await _dialogs.ConfirmAsync(new ConfirmRequest(
                "Restore and change the encoding?",
                $"The version from {item.Label}, {readAs}, does not fit the encoding of \"{_tab.Title}\". {fit.Describe(tab)} " +
                $"Folio can restore it and change the encoding of the tab to {other.DisplayName}. It becomes an unsaved change; saving writes the file as {other.DisplayName}.",
                "Restore and change")).ConfigureAwait(true);
            if (!change)
            {
                StatusText = "Not restored.";
                return null;
            }

            return new RestoredText(detected.Text, other, $" The tab is {other.DisplayName} now, because {tab.DisplayName} cannot hold this text.");
        }

        if (reading.Kind != VersionReadingKind.NotValidInTab)
        {
            string own = reading.Kind == VersionReadingKind.OwnEncoding ? ", its own encoding" : string.Empty;
            return new RestoredText(detected.Text, tab, $" It was read as {detected.Encoding.DisplayName}{own}; saving writes {tab.DisplayName}.");
        }

        bool proceed = await _dialogs.ConfirmAsync(new ConfirmRequest(
            "Restore as text?",
            $"The version from {item.Label} is not valid {tab.DisplayName}, the encoding of \"{_tab.Title}\". Folio can put it into the tab as text {readAs}. " +
            $"It becomes an unsaved change; saving writes it as {tab.DisplayName}.",
            "Restore as text")).ConfigureAwait(true);
        if (!proceed)
        {
            StatusText = "Not restored.";
            return null;
        }

        return new RestoredText(detected.Text, tab, $" It was read as {detected.Encoding.DisplayName} because it is not valid {tab.DisplayName}.");
    }

    private async Task ClearCoreAsync()
    {
        if (_capture is not { } capture || _tab.FilePath is not { } path)
        {
            return;
        }

        bool confirmed = await _dialogs.ConfirmAsync(new ConfirmRequest(
            "Clear this file's history?",
            $"Removes every version of \"{_tab.Title}\" that Folio kept on this computer. The file itself is not changed. This cannot be undone.",
            "Clear history")).ConfigureAwait(true);
        if (!confirmed)
        {
            return;
        }

        SetBusy(true);
        try
        {
            _viewGeneration++;
            CloseView();
            HistoryMaintenanceResult result = await capture.ClearFileAsync(path).ConfigureAwait(true);
            StatusText = result.Status switch
            {
                HistoryMaintenanceStatus.Done when result.Failures == 0 => "This file's history was cleared.",
                HistoryMaintenanceStatus.Done => "This file's history was cleared; some stored copies could not be removed yet and will be removed later.",
                HistoryMaintenanceStatus.Busy => "History is busy; nothing was cleared. Try again.",
                _ => "The history folder could not be changed; nothing was cleared.",
            };
            await RefreshAsync().ConfigureAwait(true);
        }
        finally
        {
            SetBusy(false);
        }
    }
}
