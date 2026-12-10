using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.Documents;
using Folio.Core.Recent;
using Folio.Core.Session;
using Folio.ViewModels.Autosave;

namespace Folio.ViewModels;

/// <summary>How an attempt to open a file ended.</summary>
public enum OpenStatus
{
    /// <summary>The file was loaded into a new tab.</summary>
    Opened = 0,

    /// <summary>The path was already open; its tab (possibly in another window) was activated.</summary>
    Activated,

    /// <summary>The file is binary and was refused (SPEC 4).</summary>
    Binary,

    /// <summary>The file is larger than the load limit.</summary>
    TooLarge,

    /// <summary>The file could not be read (missing, access denied, I/O error); the error was shown.</summary>
    Failed,

    /// <summary>The path is a folder. Opening folders arrives with the workspace (M5, ADR 0181); a message was shown and nothing opened.</summary>
    Folder,
}

/// <summary>The result of opening a path.</summary>
/// <param name="Status">What happened.</param>
/// <param name="Tab">The tab now showing the file, or null when nothing was opened.</param>
public sealed record OpenDocumentResult(OpenStatus Status, DocumentTabViewModel? Tab);

/// <summary>
/// One top-level window: an ordered set of tabs and the active one (SPEC 5.1). Created through
/// <see cref="AppViewModel.NewWindow"/>.
/// </summary>
public sealed class WindowViewModel : ObservableObject
{
    private readonly AppViewModel _app;
    private readonly ObservableCollection<DocumentTabViewModel> _tabs = [];
    private DocumentTabViewModel? _activeTab;
    private WindowPlacement? _placement;
    private bool _isClosed;

    internal WindowViewModel(AppViewModel app)
    {
        _app = app;
        Tabs = new ReadOnlyObservableCollection<DocumentTabViewModel>(_tabs);
        AutosaveStatus = new AutosaveStatusViewModel(this, app);
        _tabs.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasDirtyTabs));
            OnPropertyChanged(nameof(Title));
            RaiseStateChanged();
        };
    }

    /// <summary>Raised when anything command enablement depends on changes: tabs added, removed or reordered, the active tab, or a tab's state.</summary>
    public event EventHandler? StateChanged;

    /// <summary>Stable identity of the window.</summary>
    public Guid Id { get; } = Guid.NewGuid();

    /// <summary>What the status bar says about autosave for the active tab (folio-72m.30).</summary>
    public AutosaveStatusViewModel AutosaveStatus { get; }

    /// <summary>The tabs in display order.</summary>
    public ReadOnlyObservableCollection<DocumentTabViewModel> Tabs { get; }

    /// <summary>The selected tab, or null when the window has no tabs. Must be one of <see cref="Tabs"/>.</summary>
    /// <exception cref="ArgumentException">The tab does not belong to this window.</exception>
    public DocumentTabViewModel? ActiveTab
    {
        get => _activeTab;
        set
        {
            if (value is not null && !_tabs.Contains(value))
            {
                throw new ArgumentException("The tab does not belong to this window.", nameof(value));
            }

            if (SetProperty(ref _activeTab, value))
            {
                OnPropertyChanged(nameof(Title));
                RaiseStateChanged();
                if (value is { FilePath: not null })
                {
                    // The file's read-only attribute may have changed since the tab was last in front (ADR 0180).
                    _ = value.RefreshFileAttributesAsync();
                }
            }
        }
    }

    /// <summary>
    /// Where the window is (ADR 0081): normal bounds, maximized state and its monitor's work area, in DIPs. Set before
    /// the window is shown when it is restored from the session (the shell applies it in
    /// <see cref="Shell.IWindowManager.ShowWindow"/>), then kept current by the shell as the window moves, resizes or
    /// is maximized. Null means "unknown": the shell's default placement.
    /// </summary>
    public WindowPlacement? Placement
    {
        get => _placement;
        set => SetProperty(ref _placement, value);
    }

    /// <summary>Window title: the active tab's name (with * when dirty) and the app name.</summary>
    public string Title => _activeTab is null
        ? "Folio"
        : $"{_activeTab.Title}{(_activeTab.IsDirty ? "*" : string.Empty)} - Folio";

    /// <summary>True when at least one tab has unsaved changes.</summary>
    public bool HasDirtyTabs => _tabs.Any(t => t.IsDirty);

    /// <summary>True once the window has been closed; a closed window accepts no more tabs.</summary>
    public bool IsClosed => _isClosed;

    /// <summary>Opens a new untitled tab and activates it.</summary>
    public DocumentTabViewModel NewDocument()
    {
        ThrowIfClosed();
        DocumentTabViewModel tab = DocumentTabViewModel.CreateUntitled(_app.NextUntitledNumber(), _app.Dialogs);
        AddTab(tab, _tabs.Count);
        ActiveTab = tab;
        return tab;
    }

    /// <summary>
    /// Opens a file. A path that is already open anywhere (this window or another) is not opened twice: its
    /// tab is activated (and its window brought forward). Other outcomes (binary, too large, unreadable)
    /// show a message and leave the window as it was. Successful opens are added to the recent files.
    /// </summary>
    /// <param name="path">A path; made absolute against the current directory if relative.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    public async Task<OpenDocumentResult> OpenDocumentAsync(string path, CancellationToken cancellationToken = default)
    {
        ThrowIfClosed();
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string fullPath = IdentityOf(path)
            ?? throw new ArgumentException($"'{path}' is not a usable file path.", nameof(path));

        if (Directory.Exists(fullPath))
        {
            await _app.Dialogs.ShowErrorAsync(FolderNotice.Title, FolderNotice.MessageFor(fullPath)).ConfigureAwait(true);
            return new OpenDocumentResult(OpenStatus.Folder, null);
        }

        if (_app.ActivateExisting(fullPath) is { } existing)
        {
            _app.RecordRecent(fullPath);
            return new OpenDocumentResult(OpenStatus.Activated, existing);
        }

        // Overlapping requests for the same path (command line plus a second launch) share one load.
        return await _app.OpenOnceAsync(fullPath, () => LoadIntoNewTabAsync(fullPath, cancellationToken)).ConfigureAwait(true);
    }

    private async Task<OpenDocumentResult> LoadIntoNewTabAsync(string fullPath, CancellationToken cancellationToken)
    {
        DocumentLoadResult load;
        try
        {
            load = await DocumentFile.LoadAsync(fullPath, cancellationToken: cancellationToken).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            string name = Path.GetFileName(fullPath);
            string reason = ex is FileNotFoundException or DirectoryNotFoundException ? "The file does not exist." : ex.Message;
            await _app.Dialogs.ShowErrorAsync($"Cannot open \"{name}\"", reason).ConfigureAwait(true);
            return new OpenDocumentResult(OpenStatus.Failed, null);
        }

        switch (load.Status)
        {
            case DocumentLoadStatus.Binary:
                await _app.Dialogs.ShowErrorAsync(
                    $"Cannot open \"{Path.GetFileName(fullPath)}\"",
                    "This looks like a binary file, which Folio does not open.").ConfigureAwait(true);
                return new OpenDocumentResult(OpenStatus.Binary, null);
            case DocumentLoadStatus.TooLarge:
                await _app.Dialogs.ShowErrorAsync(
                    $"Cannot open \"{Path.GetFileName(fullPath)}\"",
                    "This file is too large to open.").ConfigureAwait(true);
                return new OpenDocumentResult(OpenStatus.TooLarge, null);
        }

        if (_isClosed)
        {
            // The window was closed while the file was loading; nothing to add the tab to.
            return new OpenDocumentResult(OpenStatus.Failed, null);
        }

        // Another request may have opened the same file while this one was loading.
        if (_app.ActivateExisting(fullPath) is { } raced)
        {
            return new OpenDocumentResult(OpenStatus.Activated, raced);
        }

        var tab = new DocumentTabViewModel(load.Document!, _app.Dialogs);
        // Read before the tab is shown, so a read-only file never appears editable first (ADR 0180).
        if (await Task.Run(() => DocumentTabViewModel.ReadsAsReadOnly(fullPath)).ConfigureAwait(true) is true)
        {
            tab.SetFileReadOnly(true);
        }

        if (_isClosed)
        {
            return new OpenDocumentResult(OpenStatus.Failed, null);
        }

        if (_app.ActivateExisting(fullPath) is { } racedAfterProbe)
        {
            return new OpenDocumentResult(OpenStatus.Activated, racedAfterProbe);
        }

        AddTab(tab, _tabs.Count);
        ActiveTab = tab;
        _app.RecordRecent(fullPath);
        return new OpenDocumentResult(OpenStatus.Opened, tab);
    }

    /// <summary>
    /// Closes one tab. A dirty tab asks first (Save / Don't save / Cancel). Returns false when the user
    /// cancelled or a save failed; the tab stays open. Closing the last tab leaves an empty window.
    /// </summary>
    public async Task<bool> CloseTabAsync(DocumentTabViewModel tab, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tab);
        if (!_tabs.Contains(tab))
        {
            throw new ArgumentException("The tab does not belong to this window.", nameof(tab));
        }

        if (!await tab.ConfirmCloseAsync(cancellationToken).ConfigureAwait(true))
        {
            return false;
        }

        // The tab may have moved or closed while the prompt was open.
        if (_tabs.Contains(tab))
        {
            RemoveTab(tab);
        }

        return true;
    }

    /// <summary>
    /// Closes the window. If any tab is dirty ONE prompt lists them all; Save saves them all, and the first
    /// failure aborts the close. Returns true when the window closed. On true the window manager has been
    /// told to close the view; the shell must not call this again from its own close handler.
    /// </summary>
    /// <remarks>
    /// With a session attached (<see cref="Session.SessionCoordinator"/>), closing the only open window is exiting the
    /// application (<see cref="AppViewModel.ExitAsync"/>): with hot exit on, its dirty tabs are kept for the next launch
    /// instead of prompting (ADR 0101). Closing one of several windows always prompts for that window's dirty tabs,
    /// because the window and its tabs are gone for good.
    /// </remarks>
    public async Task<bool> CloseAsync(CancellationToken cancellationToken = default)
    {
        if (_isClosed)
        {
            return true;
        }

        if (_app.IsLastWindowWithSession(this))
        {
            return await _app.ExitAsync(cancellationToken).ConfigureAwait(true);
        }

        if (!await CloseGuard.ConfirmAsync([.. _tabs], _app.Dialogs, cancellationToken).ConfigureAwait(true))
        {
            return false;
        }

        _app.RemoveWindow(this);
        return true;
    }

    /// <summary>
    /// Saves every dirty tab in order. Untitled tabs ask for a path. Stops at the first tab that does not
    /// save (error or cancelled dialog) and returns false; tabs before it stay saved.
    /// </summary>
    public async Task<bool> SaveAllAsync(CancellationToken cancellationToken = default)
    {
        foreach (DocumentTabViewModel tab in _tabs.Where(t => t.IsDirty).ToArray())
        {
            if (!await tab.SaveAsync(cancellationToken).ConfigureAwait(true))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Moves a tab to <paramref name="newIndex"/> within this window (tab reorder).</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="newIndex"/> is outside 0..Tabs.Count-1.</exception>
    public void MoveTab(DocumentTabViewModel tab, int newIndex)
    {
        ArgumentNullException.ThrowIfNull(tab);
        int oldIndex = _tabs.IndexOf(tab);
        if (oldIndex < 0)
        {
            throw new ArgumentException("The tab does not belong to this window.", nameof(tab));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(newIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(newIndex, _tabs.Count);
        if (oldIndex != newIndex)
        {
            _tabs.Move(oldIndex, newIndex);
        }
    }

    /// <summary>
    /// Moves a tab into a new window (SPEC 5.1 "Move tab to new window"). Not possible for the only tab of
    /// a window; returns null then.
    /// </summary>
    public WindowViewModel? DetachTab(DocumentTabViewModel tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        return _app.DetachTab(tab);
    }

    /// <summary>Activates the tab after the active one, wrapping around. Does nothing with fewer than two tabs.</summary>
    public void ActivateNextTab() => Cycle(+1);

    /// <summary>Activates the tab before the active one, wrapping around. Does nothing with fewer than two tabs.</summary>
    public void ActivatePreviousTab() => Cycle(-1);

    /// <summary>The tab showing <paramref name="fullPath"/> in this window, or null.</summary>
    internal DocumentTabViewModel? FindTab(string fullPath, DocumentTabViewModel? except = null) =>
        _tabs.FirstOrDefault(t => !ReferenceEquals(t, except) && t.FilePath is not null && PathsEqual(t.FilePath, fullPath));

    /// <summary>
    /// Path identity shared with the recent lists (ADR 0059): <see cref="RecentPath.Normalize"/> after making the
    /// path absolute. Null for a path that cannot be normalized.
    /// </summary>
    internal static string? IdentityOf(string path)
    {
        try
        {
            return RecentPath.TryNormalize(Path.GetFullPath(path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    internal static bool PathsEqual(string a, string b) =>
        IdentityOf(a) is { } na && IdentityOf(b) is { } nb && string.Equals(na, nb, StringComparison.OrdinalIgnoreCase);

    internal void AddTab(DocumentTabViewModel tab, int index)
    {
        ThrowIfClosed();
        tab.OtherTabLocator = _app.ActivateExisting;
        tab.PropertyChanged += OnTabPropertyChanged;
        tab.DocumentChanged += OnTabDocumentChanged;
        _tabs.Insert(Math.Clamp(index, 0, _tabs.Count), tab);
    }

    internal void RemoveTab(DocumentTabViewModel tab)
    {
        int index = _tabs.IndexOf(tab);
        if (index < 0)
        {
            return;
        }

        if (ReferenceEquals(_activeTab, tab))
        {
            // Pick the right-hand neighbour, else the left-hand one, before the tab leaves the list.
            ActiveTab = _tabs.Count == 1 ? null : _tabs[index == _tabs.Count - 1 ? index - 1 : index + 1];
        }

        tab.PropertyChanged -= OnTabPropertyChanged;
        tab.DocumentChanged -= OnTabDocumentChanged;
        _tabs.RemoveAt(index);
    }

    internal void MarkClosed()
    {
        _isClosed = true;
        foreach (DocumentTabViewModel tab in _tabs)
        {
            tab.PropertyChanged -= OnTabPropertyChanged;
            tab.DocumentChanged -= OnTabDocumentChanged;
        }

        _tabs.Clear();
        ActiveTab = null;
        AutosaveStatus.Dispose();
        OnPropertyChanged(nameof(IsClosed));
    }

    private void Cycle(int step)
    {
        if (_tabs.Count < 2 || _activeTab is null)
        {
            return;
        }

        int index = (_tabs.IndexOf(_activeTab) + step + _tabs.Count) % _tabs.Count;
        ActiveTab = _tabs[index];
    }

    private void OnTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DocumentTabViewModel.IsDirty) or nameof(DocumentTabViewModel.Title))
        {
            OnPropertyChanged(nameof(HasDirtyTabs));
            if (ReferenceEquals(sender, _activeTab))
            {
                OnPropertyChanged(nameof(Title));
            }
        }

        if (e.PropertyName is null or nameof(DocumentTabViewModel.IsDirty) or nameof(DocumentTabViewModel.Title)
            or nameof(DocumentTabViewModel.IsReadOnly) or nameof(DocumentTabViewModel.FilePath)
            or nameof(DocumentTabViewModel.ViewMode) or nameof(DocumentTabViewModel.AvailableViewModes)
            or nameof(DocumentTabViewModel.CanSave) or nameof(DocumentTabViewModel.CanSaveAs)
            or nameof(DocumentTabViewModel.CanRevert) or nameof(DocumentTabViewModel.CanChangeLineEndings)
            or nameof(DocumentTabViewModel.CanChangeEncoding) or nameof(DocumentTabViewModel.CanReopenWithEncoding))
        {
            RaiseStateChanged();
        }
    }

    private void OnTabDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        if (e.Cause == DocumentChangeCause.SavedAs && e.Current.Disk is not null)
        {
            _app.RecordRecent(e.Current.Disk.Path);
        }
    }

    private void RaiseStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);

    private void ThrowIfClosed() => ObjectDisposedException.ThrowIf(_isClosed, this);
}
