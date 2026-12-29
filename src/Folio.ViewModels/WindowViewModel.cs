using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.Documents;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.Core.Session;
using Folio.Core.Settings;
using Folio.Core.Workspace;
using Folio.ViewModels.Activity;
using Folio.ViewModels.Autosave;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Links;
using Folio.ViewModels.Search;
using Folio.ViewModels.Shell;
using Folio.ViewModels.Workspace;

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

    /// <summary>
    /// The path is a folder: it was opened as a window's workspace (the sidebar tree, folio-y2u.1, ADR 0525), not as a tab.
    /// <see cref="OpenDocumentResult.Tab"/> is null.
    /// </summary>
    Folder,
}

/// <summary>The result of opening a path.</summary>
/// <param name="Status">What happened.</param>
/// <param name="Tab">The tab now showing the file, or null when nothing was opened.</param>
public sealed record OpenDocumentResult(OpenStatus Status, DocumentTabViewModel? Tab)
{
    /// <summary>For <see cref="OpenStatus.Folder"/>: the window whose workspace the folder now is; otherwise null.</summary>
    public WindowViewModel? Window { get; init; }
}

/// <summary>
/// One top-level window: an ordered set of tabs and the active one (SPEC 5.1). Created through
/// <see cref="AppViewModel.NewWindow"/>.
/// </summary>
public sealed partial class WindowViewModel : ObservableObject
{
    private readonly AppViewModel _app;
    private readonly ObservableCollection<DocumentTabViewModel> _tabs = [];
    private DocumentTabViewModel? _activeTab;
    private WindowPlacement? _placement;
    private bool _isClosed;
    private WorkspaceViewModel? _workspace;
    private bool _sidebarVisible = true;
    private bool _followSelecting;

    internal WindowViewModel(AppViewModel app)
    {
        _app = app;
        Tabs = new ReadOnlyObservableCollection<DocumentTabViewModel>(_tabs);
        AutosaveStatus = new AutosaveStatusViewModel(this, app);
        FindInFiles = new FindInFilesViewModel(new FindHost(this), app.Dispatcher);
        FindInFiles.PropertyChanged += OnFindInFilesPropertyChanged;
        ActivityFeed = new ActivityFeedViewModel(new FeedHost(this), app.Dispatcher, app.ActivityTime);
        ActivityFeed.Follow.Switched += OnFollowSwitched;
        Problems = new ProblemsPanelViewModel(new ProblemsHost(this), app.Dispatcher);
        _tabs.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasDirtyTabs));
            OnPropertyChanged(nameof(Title));
            RaiseStateChanged();
        };
    }

    /// <summary>Raised when anything command enablement depends on changes: tabs added, removed or reordered, the active tab, or a tab's state.</summary>
    public event EventHandler? StateChanged;

    /// <summary>
    /// Raised by Focus Next Region / Focus Previous Region (F6, Shift+F6; folio-1nw, ADR 0821). The shell finds where the keyboard
    /// is, asks <see cref="Focus.FocusRegions"/> which region is next and gives it the keyboard.
    /// </summary>
    public event EventHandler<Focus.RegionFocusRequest>? RegionFocusRequested;

    /// <summary>The application this window belongs to.</summary>
    public AppViewModel App => _app;

    /// <summary>Asks the shell to move keyboard focus to the next or previous region of this window (<see cref="RegionFocusRequested"/>).</summary>
    public void RequestRegionFocus(Focus.RegionFocusRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        RegionFocusRequested?.Invoke(this, request);
    }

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
                if (!_followSelecting)
                {
                    ActivityFeed.Follow.NoteUserActivity(FollowUserActivity.TabSwitch); // the user's own navigation wins (ADR 0835)
                }

                OnPropertyChanged(nameof(Title));
                RaiseStateChanged();
                Problems.OnActiveDocumentChanged(); // the Backlinks section follows the tab in front (folio-d64.10)
                value?.NoteCommentsShown(); // reads them again, should a change of the folder have been missed (ADR 0869)
                if (value is { FilePath: not null })
                {
                    // The file's read-only attribute may have changed since the tab was last in front (ADR 0180).
                    value.NoteFileMayHaveChanged();
                }

                if (value?.FilePath is { } shown && _workspace is { } workspace)
                {
                    // The tree follows the tab in front (ADR 0520): its folders open down to the file and the file is selected.
                    _ = workspace.RevealAsync(shown);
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

    /// <summary>The folder open in this window's sidebar (Open Folder, SPEC 5.7), or null.</summary>
    public WorkspaceViewModel? Workspace => _workspace;

    /// <summary>
    /// The window's current workspace root: the open folder as an absolute path without a trailing separator, or null when no
    /// folder is open. Quick Open (folio-y2u.3) and Find in Files (folio-y2u.6) search under it; listen to
    /// <see cref="ObservableObject.PropertyChanged"/> for changes.
    /// </summary>
    public string? WorkspaceRoot => _workspace?.Root;

    /// <summary>The Find in Files panel of this window (SPEC 5.7, folio-y2u.6); it searches <see cref="WorkspaceRoot"/>.</summary>
    public FindInFilesViewModel FindInFiles { get; }

    /// <summary>
    /// The activity feed and follow mode of this window (ADR 0835): files under <see cref="WorkspaceRoot"/> that changed in this
    /// session, and the window's own tabs' files. Cleared when the folder closes or another one opens.
    /// </summary>
    public ActivityFeedViewModel ActivityFeed { get; }

    private bool _isActivityPanelOpen;

    /// <summary>Whether the Activity panel (ADR 0835) is shown beside the document area. Per window; closed at the start.</summary>
    public bool IsActivityPanelOpen
    {
        get => _isActivityPanelOpen;
        set
        {
            if (SetProperty(ref _isActivityPanelOpen, value))
            {
                ActivityFeed.RefreshTimes(); // the panel was not listening while hidden
                RaiseStateChanged();
            }
        }
    }

    /// <summary>Raised when View, Activity opened the panel: the shell gives its list the keyboard once it is laid out.</summary>
    public event EventHandler? ActivityPanelFocusRequested;

    /// <summary>View, Activity: opens the panel and puts the keyboard in it, or closes it.</summary>
    public void ToggleActivityPanel()
    {
        if (IsActivityPanelOpen)
        {
            IsActivityPanelOpen = false;
            return;
        }

        IsActivityPanelOpen = true;
        ActivityPanelFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The Problems panel of this window (folio-d64.10, ADR 0845): broken relative links and anchors across <see cref="WorkspaceRoot"/>,
    /// and the backlinks of the active tab's file.
    /// </summary>
    public ProblemsPanelViewModel Problems { get; }

    private bool _isProblemsPanelOpen;

    /// <summary>Whether the Problems panel (ADR 0845) is shown right of the document area. Per window; closed at the start.</summary>
    public bool IsProblemsPanelOpen
    {
        get => _isProblemsPanelOpen;
        set
        {
            if (SetProperty(ref _isProblemsPanelOpen, value))
            {
                if (value)
                {
                    Problems.Activate(); // the folder is first read when the panel first opens
                }

                RaiseStateChanged();
            }
        }
    }

    /// <summary>Raised when View, Problems or View, Backlinks opened the panel: the shell gives it the keyboard once it is laid out.</summary>
    public event EventHandler? ProblemsPanelFocusRequested;

    /// <summary>
    /// View, Problems (or View, Backlinks with <paramref name="section"/>): opens the panel on that section and puts the keyboard in it.
    /// When the panel already shows that section it closes.
    /// </summary>
    public void ToggleProblemsPanel(LinksSection section = LinksSection.Problems)
    {
        if (IsProblemsPanelOpen && Problems.Section == section)
        {
            IsProblemsPanelOpen = false;
            return;
        }

        Problems.Section = section;
        IsProblemsPanelOpen = true;
        ProblemsPanelFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    private bool _isInboxPanelOpen;

    /// <summary>
    /// Whether the Inbox panel (ADR 0844) is shown at the right of the window. Per window; closed at the start. Every window's panel
    /// shows the same app-level Inbox (<see cref="AppViewModel.Inbox"/>).
    /// </summary>
    public bool IsInboxPanelOpen
    {
        get => _isInboxPanelOpen;
        set
        {
            if (SetProperty(ref _isInboxPanelOpen, value))
            {
                RaiseStateChanged();
            }
        }
    }

    /// <summary>Raised when View, Inbox opened the panel: the shell gives it the keyboard once it is laid out.</summary>
    public event EventHandler? InboxPanelFocusRequested;

    /// <summary>View, Inbox: opens the panel and puts the keyboard in it, or closes it. Does nothing without an Inbox.</summary>
    public void ToggleInboxPanel()
    {
        if (IsInboxPanelOpen)
        {
            IsInboxPanelOpen = false;
            return;
        }

        if (_app.Inbox is null)
        {
            return;
        }

        IsInboxPanelOpen = true;
        InboxPanelFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Raised when a toast click asked for one item (folio-ltg.10): the shell gives that item's answer box the keyboard.</summary>
    public event EventHandler<InboxItemFocusRequestedEventArgs>? InboxItemFocusRequested;

    /// <summary>
    /// Opens the Inbox panel (it stays open if it is) and asks the shell to put the keyboard on <paramref name="item"/>, or on the
    /// panel when <paramref name="item"/> is null. Does nothing without an Inbox. Called after the person clicked a toast.
    /// </summary>
    public void ShowInboxItem(Inbox.InboxItemViewModel? item)
    {
        if (_app.Inbox is null)
        {
            return;
        }

        IsInboxPanelOpen = true;
        if (item is null)
        {
            InboxPanelFocusRequested?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            InboxItemFocusRequested?.Invoke(this, new InboxItemFocusRequestedEventArgs(item));
        }
    }

    /// <summary>
    /// True while follow mode, not the user, selects a tab: in <see cref="INotifyPropertyChanged.PropertyChanged"/> of <see cref="ActiveTab"/>.
    /// A shell that gives a new tab the keyboard leaves it where it is then (ADR 0901). False again as soon as the tab is selected: read it
    /// before the first await.
    /// </summary>
    public bool IsFollowSelecting => _followSelecting;

    /// <summary>Follow mode reached a tab (ADR 0835): a tab that was open has the outside write marked, so the page goes to its first mark.</summary>
    private void OnFollowSwitched(object? sender, FollowSwitchedEventArgs e)
    {
        // A tab follow just opened has no marks (nothing changed under it yet). The page itself looks for the marks of a reload still being
        // applied (editor.action firstChange); it never takes the keyboard from another app, and neither does this.
        if (e.GoToFirstChangeMark)
        {
            e.Tab.RequestEditorAction(EditorActions.FirstChange);
        }
    }

    /// <summary>
    /// Whether the folder tree is shown in the left pane: the sidebar is on and the Find in Files panel, which takes the same
    /// place, is closed (ADR 0507).
    /// </summary>
    public bool ShowsWorkspaceTree => IsSidebarVisible && !FindInFiles.IsOpen;

    /// <summary>Whether the left pane is shown at all: the folder tree or the Find in Files panel.</summary>
    public bool ShowsLeftPane => IsSidebarVisible || FindInFiles.IsOpen;

    /// <summary>Whether the workspace sidebar is shown (it is only shown while a folder is open).</summary>
    public bool IsSidebarVisible
    {
        get => _sidebarVisible && _workspace is not null;
        set
        {
            if (_sidebarVisible != value)
            {
                _sidebarVisible = value;
                OnPropertyChanged();
                RaiseStateChanged();
            }
        }
    }

    /// <summary>
    /// Opens <paramref name="folder"/> as this window's workspace: the sidebar tree lists it and follows changes made by other
    /// programs. A folder already open here is kept (the sidebar is shown again); another folder replaces it. Recorded in the
    /// recent folders.
    /// </summary>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    public Task OpenFolderAsync(string folder) => OpenFolderAsync(folder, recordRecent: true);

    /// <summary>
    /// <see cref="OpenFolderAsync(string)"/>; with <paramref name="recordRecent"/> false the recent folders are not touched (session
    /// restore puts back a folder that was already open, ADR 0525 addendum). The workspace root is set before the first await.
    /// </summary>
    internal async Task OpenFolderAsync(string folder, bool recordRecent)
    {
        ThrowIfClosed();
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        string fullPath = IdentityOf(folder) ?? throw new ArgumentException($"'{folder}' is not a usable folder path.", nameof(folder));
        if (!Directory.Exists(fullPath))
        {
            throw new DirectoryNotFoundException($"The folder does not exist: {fullPath}");
        }

        if (_workspace is { } current && PathsEqual(current.Root, fullPath))
        {
            IsSidebarVisible = true;
            return;
        }

        CloseFolderCore();
        var workspace = new WorkspaceViewModel(fullPath, new Host(this));
        workspace.PropertyChanged += OnWorkspacePropertyChanged;
        workspace.IgnoreRulesChanged += OnWorkspaceIgnoreRulesChanged;
        _workspace = workspace;
        _sidebarVisible = true;
        ActivityFeed.OnRootChanged();
        Problems.OnRootChanged();
        OnPropertyChanged(nameof(Workspace));
        OnPropertyChanged(nameof(WorkspaceRoot));
        OnPropertyChanged(nameof(IsSidebarVisible));
        RaiseStateChanged();
        if (recordRecent)
        {
            _app.RecordRecentFolder(fullPath);
        }

        await workspace.StartAsync().ConfigureAwait(true);
        if (ReferenceEquals(_workspace, workspace) && _activeTab?.FilePath is { } active)
        {
            await workspace.RevealAsync(active).ConfigureAwait(true);
        }
    }

    /// <summary>Closes the window's folder (the sidebar goes away; open tabs stay).</summary>
    public void CloseFolder()
    {
        if (_workspace is null)
        {
            return;
        }

        CloseFolderCore();
        ActivityFeed.OnRootChanged();
        Problems.OnRootChanged();
        OnPropertyChanged(nameof(Workspace));
        OnPropertyChanged(nameof(WorkspaceRoot));
        OnPropertyChanged(nameof(IsSidebarVisible));
        RaiseStateChanged();
    }

    private void CloseFolderCore()
    {
        WorkspaceViewModel? old = _workspace;
        _workspace = null;
        if (old is not null)
        {
            old.PropertyChanged -= OnWorkspacePropertyChanged;
            old.IgnoreRulesChanged -= OnWorkspaceIgnoreRulesChanged;
            old.Dispose();
        }
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(IsSidebarVisible))
        {
            OnPropertyChanged(nameof(ShowsWorkspaceTree));
            OnPropertyChanged(nameof(ShowsLeftPane));
        }
        else if (e.PropertyName == nameof(WorkspaceRoot))
        {
            FindInFiles.OnRootChanged(); // the panel always searches this window's current folder
        }
    }

    private void OnFindInFilesPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FindInFilesViewModel.IsOpen))
        {
            OnPropertyChanged(nameof(ShowsWorkspaceTree));
            OnPropertyChanged(nameof(ShowsLeftPane));
        }
    }

    private void OnWorkspacePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(WorkspaceViewModel.SelectedItem) or nameof(WorkspaceViewModel.ShowHidden)
            or nameof(WorkspaceViewModel.ShowIgnored) or nameof(WorkspaceViewModel.ShowSupportedOnly))
        {
            RaiseStateChanged(); // the tree commands' enabled and checked states
        }

        if (e.PropertyName is nameof(WorkspaceViewModel.ShowHidden) or nameof(WorkspaceViewModel.ShowIgnored)
            or nameof(WorkspaceViewModel.ShowSupportedOnly))
        {
            ActivityFeed.OnTreeRulesChanged(); // the feed lists what the tree shows
        }
    }

    private void OnWorkspaceIgnoreRulesChanged(object? sender, EventArgs e) => ActivityFeed.OnTreeRulesChanged();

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
    public Task<OpenDocumentResult> OpenDocumentAsync(string path, CancellationToken cancellationToken = default) =>
        OpenDocumentAsync(path, bringForward: true, cancellationToken);

    /// <summary>
    /// <see cref="OpenDocumentAsync(string, CancellationToken)"/>; with <paramref name="bringForward"/> false a path that is
    /// already open (or that another request opens while this one loads) only has its tab selected: no window is activated
    /// (display commands, ADR 0714; folio-cat). An overlapping open of the same path started by another request keeps that
    /// request's own choice.
    /// </summary>
    public async Task<OpenDocumentResult> OpenDocumentAsync(string path, bool bringForward, CancellationToken cancellationToken)
    {
        ThrowIfClosed();
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string fullPath = IdentityOf(path)
            ?? throw new ArgumentException($"'{path}' is not a usable file path.", nameof(path));

        if (Directory.Exists(fullPath))
        {
            // A folder becomes the workspace of this window, or of a new window when this one already shows another folder
            // (ADR 0525): opening a folder never replaces the folder a window was opened on. A folder that another window
            // already shows goes to that window, as an already open file goes to its tab (ADR 0737).
            WindowViewModel target = _workspace is { } own && PathsEqual(own.Root, fullPath) ? this
                : _app.ActivateFolderWindow(fullPath, bringForward) ?? (_workspace is null ? this : _app.NewWindow());
            await target.OpenFolderAsync(fullPath).ConfigureAwait(true);
            return new OpenDocumentResult(OpenStatus.Folder, null) { Window = target };
        }

        if (_app.ActivateExisting(fullPath, null, bringForward) is { } existing)
        {
            _app.RecordRecent(fullPath);
            return new OpenDocumentResult(OpenStatus.Activated, existing);
        }

        // Overlapping requests for the same path (command line plus a second launch) share one load.
        return await _app.OpenOnceAsync(fullPath, () => LoadIntoNewTabAsync(fullPath, bringForward, quiet: false, cancellationToken), bringForward).ConfigureAwait(true);
    }

    /// <summary>
    /// Follow mode's open (ADR 0835, owner decision q45): the same open path as <see cref="OpenDocumentAsync(string, bool, CancellationToken)"/>
    /// with nothing brought forward, but quiet: the new tab is added without being selected, a file that cannot be opened (binary, too
    /// large, gone) shows no dialog, and the file is not added to the recent files. A path already open anywhere returns its tab
    /// unchanged. Returns the tab, or null.
    /// </summary>
    internal async Task<DocumentTabViewModel?> OpenQuietlyAsync(string path, CancellationToken cancellationToken = default)
    {
        if (_isClosed || IdentityOf(path) is not { } fullPath || Directory.Exists(fullPath))
        {
            return null;
        }

        if (_app.FindOpenTab(fullPath) is { } open)
        {
            return open;
        }

        OpenDocumentResult result = await _app.OpenOnceAsync(fullPath, () => LoadIntoNewTabAsync(fullPath, bringForward: false, quiet: true, cancellationToken), bringForward: false).ConfigureAwait(true);
        return result.Tab;
    }

    /// <summary>
    /// The first run's open of Getting Started (ADR 0731 amendment, folio-tdo): the same open as
    /// <see cref="OpenDocumentAsync(string, bool, CancellationToken)"/> with nothing brought forward, but the new tab is added at the
    /// end and selected only when the window shows no other tab, so a file the person opened stays in front. A path already open
    /// anywhere returns its tab unchanged (not selected). Returns the tab, or null when nothing opened.
    /// </summary>
    internal async Task<DocumentTabViewModel?> OpenBesideAsync(string path, CancellationToken cancellationToken = default)
    {
        if (_isClosed || IdentityOf(path) is not { } fullPath || Directory.Exists(fullPath))
        {
            return null;
        }

        if (_app.FindOpenTab(fullPath) is { } open)
        {
            return open;
        }

        OpenDocumentResult result = await _app.OpenOnceAsync(
            fullPath, () => LoadIntoNewTabAsync(fullPath, bringForward: false, quiet: false, cancellationToken, keepSelection: true), bringForward: false)
            .ConfigureAwait(true);
        return result.Tab;
    }

    /// <summary>
    /// Opens a file that a connector asked for (ADR 0881). Nothing is brought forward and no dialog appears; an HTML document that is not
    /// open yet opens with its scripts off, and a LaTeX one as source, so that it is not compiled. A file already open anywhere keeps its state. <paramref name="select"/>: whether its tab is
    /// selected. <paramref name="line"/> is shown unless the tab has unsaved changes. Returns the tab, or null when the file does not open.
    /// </summary>
    internal async Task<DocumentTabViewModel?> OpenForConnectorAsync(string path, int? line, bool select)
    {
        if (_isClosed || IdentityOf(path) is not { } fullPath || Directory.Exists(fullPath))
        {
            return null;
        }

        DocumentTabViewModel? tab = _app.FindOpenTab(fullPath);
        if (tab is null)
        {
            await _app.OpenOnceAsync(
                fullPath, () => LoadIntoNewTabAsync(fullPath, bringForward: false, quiet: true, CancellationToken.None, askedByConnector: true), bringForward: false)
                .ConfigureAwait(true);
            tab = _app.FindOpenTab(fullPath);
        }

        if (tab is null)
        {
            return null;
        }

        _app.RecordRecent(fullPath);
        if (select)
        {
            _app.ActivateExisting(fullPath, null, bringForward: false);
        }

        if (line is { } wanted && !tab.IsDirty)
        {
            tab.ShowEditorForReveal();
            tab.RequestReveal(wanted);
        }

        return tab;
    }

    private async Task<OpenDocumentResult> LoadIntoNewTabAsync(
        string fullPath, bool bringForward, bool quiet, CancellationToken cancellationToken, bool keepSelection = false, bool askedByConnector = false)
    {
        DocumentLoadResult load;
        try
        {
            load = await DocumentFile.LoadAsync(fullPath, cancellationToken: cancellationToken).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (quiet)
            {
                return new OpenDocumentResult(OpenStatus.Failed, null);
            }

            string name = Path.GetFileName(fullPath);
            string reason = ex is FileNotFoundException or DirectoryNotFoundException ? "The file does not exist." : ex.Message;
            await _app.Dialogs.ShowErrorAsync($"Cannot open \"{name}\"", reason).ConfigureAwait(true);
            return new OpenDocumentResult(OpenStatus.Failed, null);
        }

        switch (load.Status)
        {
            case DocumentLoadStatus.Binary when quiet:
                return new OpenDocumentResult(OpenStatus.Binary, null);
            case DocumentLoadStatus.TooLarge when quiet:
                return new OpenDocumentResult(OpenStatus.TooLarge, null);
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
        if (RacedTab(fullPath, bringForward, quiet) is { } raced)
        {
            return new OpenDocumentResult(OpenStatus.Activated, raced);
        }

        // The view.defaultMode setting, narrowed to what the format offers (folio-4x5.15, ADR 0733). Every route that opens a file
        // from disk comes through here; restored tabs (SessionCoordinator) and untitled tabs (NewDocument) do not.
        FolioSettings settings = _app.CurrentSettings;
        ViewMode viewMode = OpenViewMode.ForOpenedFile(
            FormatInfo.Of(load.Document!, fullPath), settings.View.DefaultMode, load.Document!.Text, settings.LargeFile.PreviewThresholdBytes);
        if (askedByConnector && FormatInfo.Of(load.Document!, fullPath).Kind == FormatKind.LaTeX)
        {
            viewMode = ViewMode.Raw; // showing the PDF would compile the file, which only the person starts (ADR 0881)
        }

        var tab = new DocumentTabViewModel(load.Document!, _app.Dialogs, viewMode: viewMode);
        if (askedByConnector && tab.Format.Kind == FormatKind.Html)
        {
            tab.HtmlScriptsOverride = false; // before the tab is in a window, so its view never loads with scripts
        }

        // Read before the tab is shown, so a read-only file never appears editable first (ADR 0180).
        if (await Task.Run(() => DocumentTabViewModel.ReadProtection(fullPath)).ConfigureAwait(true) is { } protection)
        {
            tab.SetFileProtection(protection);
        }

        if (_isClosed)
        {
            return new OpenDocumentResult(OpenStatus.Failed, null);
        }

        if (RacedTab(fullPath, bringForward, quiet) is { } racedAfterProbe)
        {
            return new OpenDocumentResult(OpenStatus.Activated, racedAfterProbe);
        }

        AddTab(tab, _tabs.Count);
        tab.History?.Opened(load); // the opening version, from the bytes the load read (ADR 0833); set once the tab is in a window
        if (!quiet)
        {
            if (!keepSelection || ActiveTab is null)
            {
                ActiveTab = tab;
            }

            _app.RecordRecent(fullPath);
        }

        return new OpenDocumentResult(OpenStatus.Opened, tab);
    }

    // A tab another request opened while this one loaded: selected (and brought forward when asked), or only found when quiet.
    private DocumentTabViewModel? RacedTab(string fullPath, bool bringForward, bool quiet) =>
        quiet ? _app.FindOpenTab(fullPath) : _app.ActivateExisting(fullPath, null, bringForward);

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
    /// save (error or cancelled dialog) and returns false; tabs before it stay saved. Tabs whose file is read-only are
    /// reported in one message (Save As / Skip / Cancel, ADR 0809); skipped ones stay dirty and the result is false.
    /// </summary>
    public async Task<bool> SaveAllAsync(CancellationToken cancellationToken = default) =>
        await SaveBatch.SaveAsync([.. _tabs.Where(t => t.IsDirty)], _app.Dialogs, allowSkip: true, cancellationToken).ConfigureAwait(true);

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

    /// <summary>True when <paramref name="a"/> and <paramref name="b"/> are one document for tab de-duplication, by the platform's case rule.</summary>
    internal static bool PathsEqual(string a, string b) => PathsEqual(a, b, PathIdentity.PlatformCase);

    /// <summary><see cref="PathsEqual(string, string)"/> by <paramref name="rule"/> (another platform's case rule, folio-ltg.4).</summary>
    internal static bool PathsEqual(string a, string b, PathCase rule) =>
        IdentityOf(a) is { } na && IdentityOf(b) is { } nb && PathIdentity.Equals(na, nb, rule);

    internal void AddTab(DocumentTabViewModel tab, int index)
    {
        ThrowIfClosed();
        tab.OtherTabLocator = _app.ActivateExisting;
        tab.ShortcutPlatform = _app.Commands.Platform;
        tab.PrintServicesLocator = () => _app.PrintServices;
        tab.HtmlDocumentExportLocator = () => _app.HtmlDocumentExportServices;
        tab.DefaultZoom = _app.CurrentSettings.Editor.Zoom; // ADR 0734; the app keeps it current
        tab.ColorDialogOpener = _app.ShowTabColorDialog; // the tab's context menu (ADR 0823)
        tab.PropertyChanged += OnTabPropertyChanged;
        tab.DocumentChanged += OnTabDocumentChanged;
        tab.UserActive += OnTabUserActive;
        tab.CommentsRequested += OnTabCommentsRequested;
        _tabs.Insert(Math.Clamp(index, 0, _tabs.Count), tab);
        tab.ColorService = _app.TabColors; // after the insert: a background repository search that ends at once refreshes this tab too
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
        tab.UserActive -= OnTabUserActive;
        tab.CommentsRequested -= OnTabCommentsRequested;
        _tabs.RemoveAt(index);
    }

    internal void MarkClosed()
    {
        _isClosed = true;
        foreach (DocumentTabViewModel tab in _tabs)
        {
            tab.PropertyChanged -= OnTabPropertyChanged;
            tab.DocumentChanged -= OnTabDocumentChanged;
            tab.UserActive -= OnTabUserActive;
            tab.CommentsRequested -= OnTabCommentsRequested;
        }

        _tabs.Clear();
        ActiveTab = null;
        AutosaveStatus.Dispose();
        FindInFiles.Dispose();
        CloseFolderCore();
        ActivityFeed.Dispose();
        Problems.Dispose();
        OnPropertyChanged(nameof(IsClosed));
    }

    /// <summary>The Problems panel's view of this window (folio-d64.10).</summary>
    private sealed class ProblemsHost(WindowViewModel window) : IProblemsHost
    {
        public string? Root => window.WorkspaceRoot;

        public string? ActiveFilePath => window._activeTab?.FilePath;

        public async Task<DocumentTabViewModel?> OpenFileAsync(string path) =>
            window._isClosed ? null : (await window.OpenDocumentAsync(path).ConfigureAwait(true)).Tab;
    }

    /// <summary>The Find in Files panel's view of this window.</summary>
    private sealed class FindHost(WindowViewModel window) : IFindInFilesHost
    {
        public string? Root => window.WorkspaceRoot;

        public async Task<DocumentTabViewModel?> OpenFileAsync(string path) =>
            window._isClosed ? null : (await window.OpenDocumentAsync(path).ConfigureAwait(true)).Tab;

        public DocumentTabViewModel? FindOpenTab(string fullPath) => window._app.FindOpenTab(fullPath);

        public Folio.Core.Search.ReplaceUndoStore? UndoStore => window._app.ReplaceUndoStore;

        public IReadOnlyList<string> ExcludedFolders => window._app.ExcludedFolders;

        public Commands.ShortcutPlatform ShortcutPlatform => window._app.Commands.Platform;
    }

    /// <summary>The workspace's view of this window and the app.</summary>
    private sealed class Host(WindowViewModel window) : IWorkspaceHost
    {
        public IDialogService Dialogs => window._app.Dialogs;

        public IWorkspaceShell? Shell => window._app.WorkspaceShell;

        public IRecycleBin? RecycleBin => window._app.RecycleBin;

        public IClipboard Clipboard => window._app.Clipboard;

        public async Task OpenFileAsync(string path)
        {
            if (!window._isClosed)
            {
                await window.OpenDocumentAsync(path).ConfigureAwait(true);
            }
        }

        public IReadOnlyList<DocumentTabViewModel> TabsUnder(string path) => window._app.TabsUnder(path);

        public void FollowMove(string oldPath, string newPath) => window._app.FollowMove(oldPath, newPath);

        public IDisposable? WatchFolder(string root, Func<string, bool> exclude) => window._app.WatchFolder(root, exclude);

        public Task WhenFolderListed(string root) => window._app.WhenFolderListed(root);

        public IDisposable? WatchFolderChildren(string folder) => window._app.WatchFolderChildren(folder);

        public Task WhenFolderChildrenListed(string folder) => window._app.WhenFolderChildrenListed(folder);

        public IDisposable? PauseAutosave() => window._app.PauseAutosave();

        public IReadOnlyList<string> ExcludedFolders => window._app.ExcludedFolders;

        public event EventHandler? ExcludedFoldersChanged
        {
            add => window._app.ExcludedFoldersChanged += value;
            remove => window._app.ExcludedFoldersChanged -= value;
        }
    }

    /// <summary>The activity feed's and follow mode's view of this window (ADR 0835).</summary>
    private sealed class FeedHost(WindowViewModel window) : IActivityFeedHost
    {
        public string? Root => window.WorkspaceRoot;

        public DocumentTabViewModel? ActiveTab => window._activeTab;

        public bool TreeHides(string fullPath, bool isDirectory) => window._workspace?.TreeHides(fullPath, isDirectory) ?? false;

        public DocumentTabViewModel? FindOpenTab(string fullPath) => window._app.FindOpenTab(fullPath);

        public bool IsInThisWindow(DocumentTabViewModel tab) => window._tabs.Contains(tab);

        public void SelectTabForFollow(DocumentTabViewModel tab)
        {
            if (window._isClosed || !window._tabs.Contains(tab))
            {
                return;
            }

            window._followSelecting = true;
            try
            {
                window.ActiveTab = tab; // the window's own selection only: no activation, no focus (ADR 0835)
            }
            finally
            {
                window._followSelecting = false;
            }
        }

        public Task<DocumentTabViewModel?> OpenForFollowAsync(string fullPath) => window.OpenQuietlyAsync(fullPath);

        public async Task OpenAsync(string fullPath)
        {
            if (!window._isClosed)
            {
                await window.OpenDocumentAsync(fullPath).ConfigureAwait(true);
            }
        }

        public void ShowTabForUser(DocumentTabViewModel tab)
        {
            if (window._tabs.Contains(tab))
            {
                window.ActiveTab = tab;
            }
            else if (tab.FilePath is { } path)
            {
                window._app.ActivateExisting(path); // the user's click: its window comes forward
            }
        }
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
            or nameof(DocumentTabViewModel.CanChangeEncoding) or nameof(DocumentTabViewModel.CanReopenWithEncoding)
            or nameof(DocumentTabViewModel.WatchMode)) // Hold updates is for Live tabs only (ADR 0872)
        {
            RaiseStateChanged();
        }

        if (e.PropertyName is nameof(DocumentTabViewModel.FilePath))
        {
            _app.NotifyActivityFeedsOfTabs(); // the feeds' "open in a tab" flags (ADR 0835)
        }

        if (e.PropertyName is nameof(DocumentTabViewModel.PageEditState) && ReferenceEquals(sender, _activeTab))
        {
            _app.NotifyEditCommandsChanged(); // Undo, Redo, Cut, Copy, Paste and Select All follow the page (ADR 0851)
        }
    }

    /// <summary>The editor page of a tab reported the user's wheel, keys or pointer: scrolling holds follow mode (ADR 0835).</summary>
    private void OnTabUserActive(object? sender, EventArgs e) => ActivityFeed.Follow.NoteUserActivity(FollowUserActivity.Scrolling);

    private void OnTabDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        if (e.Cause == DocumentChangeCause.Edited)
        {
            ActivityFeed.Follow.NoteUserActivity(FollowUserActivity.Typing); // the user's typing holds follow mode (ADR 0835)
        }

        if (e.Cause is DocumentChangeCause.SavedAs or DocumentChangeCause.Moved && e.Current.Disk is not null)
        {
            _app.RecordRecent(e.Current.Disk.Path);
        }
    }

    private void RaiseStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);

    private void ThrowIfClosed() => ObjectDisposedException.ThrowIf(_isClosed, this);
}
