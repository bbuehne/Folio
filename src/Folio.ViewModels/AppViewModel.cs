using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.Bridge.Protocol;
using Folio.Core.History;
using Folio.Core.Net;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.Core.Session;
using Folio.Core.Settings;
using Folio.Core.TabColors;
using Folio.Core.Watching;
using Folio.Core.Workspace;
using Folio.ViewModels.Autosave;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Help;
using Folio.ViewModels.ExternalChanges;
using Folio.ViewModels.History;
using Folio.ViewModels.QuickOpen;
using Folio.ViewModels.Settings;
using Folio.ViewModels.Session;
using Folio.ViewModels.Shell;
using Folio.ViewModels.TabColors;
using Folio.ViewModels.Updates;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels;

/// <summary>
/// The application-level view model (the "workspace shell"): every window, which one was used last,
/// opening files from the single-instance pipe or command line, merging windows, exiting, and the command
/// registry. There is one per process.
/// </summary>
/// <remarks>
/// Window and tab operations that cross windows live here so a window never reaches into another one.
/// Everything runs on the UI thread; Core events (recent list, theme) are marshalled with
/// <see cref="IUiDispatcher"/>.
/// </remarks>
public sealed partial class AppViewModel : ObservableObject, IDisposable, IDocumentLinkOpener
{
    private readonly IUiDispatcher _dispatcher;
    private readonly IWindowManager _windowManager;
    private readonly IClipboard _clipboard;
    private readonly IThemeService _themeService;
    private readonly RecentStore _recent;
    private readonly ObservableCollection<WindowViewModel> _windows = [];
    private readonly List<WindowViewModel> _mostRecentFirst = [];
    private readonly CommandRegistry _commands;
    private readonly Dictionary<string, Task<OpenDocumentResult>> _opening = new(PathIdentity.Comparer);
    private int _untitledCounter;
    private SessionCoordinator? _session;
    private bool _shutdownRequested;
    private bool _disposed;
    private SettingsStore? _settingsStore;
    private ISettingsPresenter? _settingsPresenter;
    private SettingsWindowInfo _settingsWindowInfo = new(false, null, null);
    private ICommandPalettePresenter? _palettePresenter;
    private IQuickOpenPresenter? _quickOpenPresenter;
    private ITabColorDialogPresenter? _tabColorDialogPresenter;
    private SettingsViewModel? _settingsViewModel;
    private AutosaveService? _autosave;
    private ExternalChangeService? _externalChanges;
    private HistoryCapture? _history;
    private Folio.Core.Documents.KeptVersionStore? _keptVersions;
    private IFolderChangeSource? _folderSource;
    private IWorkspaceShell? _workspaceShell;
    private IRecycleBin? _recycleBin;
    private IDocumentPrinter? _printer;
    private bool _compilesLatex = true;
    private Func<RemoteFetchRequest, CancellationToken, Task<RemoteFetchResponse>>? _htmlDocumentRemoteFetch;
    private UpdateCoordinator? _updates;
    private TabColorService _tabColors = new(TabColorStore.InMemory());

    /// <summary>Creates the app view model and registers all commands. No window exists until <see cref="NewWindow"/>.</summary>
    /// <param name="dialogs">Questions and errors.</param>
    /// <param name="dispatcher">The UI thread.</param>
    /// <param name="clipboard">The clipboard.</param>
    /// <param name="themeService">The theme in effect.</param>
    /// <param name="windowManager">Creates the shell's windows.</param>
    /// <param name="recent">Recent files and folders.</param>
    /// <param name="shortcuts">Whose keyboard the shortcuts follow (ADR 0871). The Mac shell passes <see cref="ShortcutPlatform.Mac"/>.</param>
    public AppViewModel(
        IDialogService dialogs,
        IUiDispatcher dispatcher,
        IClipboard clipboard,
        IThemeService themeService,
        IWindowManager windowManager,
        RecentStore recent,
        ShortcutPlatform shortcuts = ShortcutPlatform.Windows)
    {
        _commands = new CommandRegistry(shortcuts);
        Dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _clipboard = clipboard ?? throw new ArgumentNullException(nameof(clipboard));
        _themeService = themeService ?? throw new ArgumentNullException(nameof(themeService));
        _windowManager = windowManager ?? throw new ArgumentNullException(nameof(windowManager));
        _recent = recent ?? throw new ArgumentNullException(nameof(recent));

        Windows = new ReadOnlyObservableCollection<WindowViewModel>(_windows);
        RecentFiles = recent.Files;
        RecentFolders = recent.Folders;
        Theme = themeService.Current;
        UpdateDownload = new UpdateDownloadViewModel(dispatcher);

        recent.Changed += OnRecentChanged;
        HookTabColors(_tabColors);
        themeService.Changed += OnThemeChanged;
        _windows.CollectionChanged += (_, _) => _commands.NotifyAllEnabledChanged();
        _commands.FailureReporter = (command, ex) =>
            Dialogs.ShowErrorAsync($"\"{command.DisplayName}\" failed", ex.Message);
        WorkspaceCommands.Register(this, _commands);
    }

    /// <summary>Raised once when the application should terminate: the last window closed, or <see cref="ExitAsync"/> finished.</summary>
    public event EventHandler? ShutdownRequested;

    /// <summary>All open windows, in creation order.</summary>
    public ReadOnlyObservableCollection<WindowViewModel> Windows { get; }

    /// <summary>The window used last (activated or created most recently), or null when none is open.</summary>
    public WindowViewModel? MostRecentWindow => _mostRecentFirst.Count == 0 ? null : _mostRecentFirst[0];

    /// <summary>The command table (ADR 0025).</summary>
    public ICommandRegistry Commands => _commands;

    /// <summary>Recent files, newest first, kept current on the UI thread.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<RecentEntry> RecentFiles { get; private set; }

    /// <summary>Recent workspace folders, pinned first then newest first, kept current on the UI thread (File > Open Recent, ADR 0525 addendum).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<RecentEntry> RecentFolders { get; private set; }

    /// <summary>The effective light or dark theme, kept current on the UI thread.</summary>
    [ObservableProperty]
    public partial ThemeVariant Theme { get; private set; }

    internal IDialogService Dialogs { get; }

    internal IClipboard Clipboard => _clipboard;

    /// <summary>
    /// The shell's text boxes for the Edit menu (folio-tdo, ADR 0851): when the keyboard is in one, Undo, Redo, Cut, Copy, Paste and
    /// Select All are its. Set by the shell at start-up; until then (and in tests) the Edit menu always goes to the active document.
    /// </summary>
    public ITextInputEditing TextInputEditing { get; set; } = NoTextInputEditing.Instance;

    /// <summary>
    /// Re-reads the enabled state of the Edit menu's six commands only (ADR 0851): the shell calls it when the Edit menu opens (the
    /// keyboard may have moved into or out of a text box), and a tab when its page reported a new edit state.
    /// </summary>
    public void NotifyEditCommandsChanged()
    {
        foreach (string id in global::Folio.ViewModels.Commands.EditCommands.Ids)
        {
            if (_commands.TryGet(id, out global::Folio.ViewModels.Commands.FolioCommand? command))
            {
                command!.NotifyEnabledChanged();
            }
        }
    }

    internal IUiDispatcher Dispatcher => _dispatcher;

    /// <summary>The session coordinator, once one is attached (session restore and hot exit, ADR 0100).</summary>
    public SessionCoordinator? Session => _session;

    /// <summary>The autosave service once settings are attached (ADR 0160), or null.</summary>
    public AutosaveService? Autosave => _autosave;

    /// <summary>The external change service once a change monitor is attached (SPEC 5.4, ADR 0348), or null.</summary>
    public ExternalChangeService? ExternalChanges => _externalChanges;

    /// <summary>
    /// Connects the app's one change monitor (owned by the composition root, ADR 0348): every tab with a file is watched
    /// from now on, its saves are announced to the monitor, and its notices appear on
    /// <see cref="DocumentTabViewModel.ExternalChange"/>. Call once at startup, after <see cref="AttachSettings"/> (the
    /// default watch mode for new tabs, <c>watchMode.default</c>, is read from there; without settings it is Live) and before a session is restored.
    /// </summary>
    public void AttachChangeMonitor(IFileChangeSource source, ILogger? log = null, TimeProvider? time = null) =>
        AttachChangeMonitor(new ExternalChangeService(source, _dispatcher, Dialogs, CloseTabFromNoticeAsync, _settingsStore, log, time));

    /// <summary>Connects an external change service built by the caller (tests use a fake clock and deliver events directly).</summary>
    internal void AttachChangeMonitor(ExternalChangeService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_externalChanges is not null)
        {
            service.Dispose();
            throw new InvalidOperationException("A change monitor is already attached.");
        }

        _externalChanges = service;
        _folderSource = service.Source as IFolderChangeSource;
        service.History = _history;
        service.FolderChanged += OnFolderChanged;
        service.WatchedFileChanged += OnWatchedFileChanged;
        service.WatchModeChanged += OnTabWatchModeChanged;
        service.WatchingStoppedChanged += (_, _) => ShowWatchingState();
        foreach (DocumentTabViewModel tab in _windows.SelectMany(w => w.Tabs))
        {
            service.Track(tab);
        }
    }

    /// <summary>Local history capture (ADR 0833) once attached, or null.</summary>
    internal HistoryCapture? History => _history;

    /// <summary>
    /// Connects local history (ADR 0833): from now on every open tab's opening version, every external change the monitor
    /// reports for it, and every save are queued on <paramref name="recorder"/> (owned by the composition root, which shuts it
    /// down at exit). The recorder follows the <c>history.*</c> settings live when settings are attached. Call once at startup,
    /// after <see cref="AttachSettings"/> and before a session is restored.
    /// </summary>
    public void AttachHistory(HistoryRecorder recorder, ILogger? log = null)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_history is not null)
        {
            throw new InvalidOperationException("History is already attached.");
        }

        _history = new HistoryCapture(recorder, _settingsStore, log, _dispatcher);
        if (_externalChanges is { } changes)
        {
            changes.History = _history;
        }

        foreach (DocumentTabViewModel tab in _windows.SelectMany(w => w.Tabs))
        {
            tab.History = _history;
        }

        NotifyActivityFeedsOfTabs(); // Show changes needs history
    }

    /// <summary>
    /// Connects the folder for versions that a save displaced and local history does not hold (ADR 0853). Call once at startup,
    /// before a session is restored.
    /// </summary>
    public void AttachKeptVersions(Folio.Core.Documents.KeptVersionStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _keptVersions = store;
        foreach (DocumentTabViewModel tab in _windows.SelectMany(w => w.Tabs))
        {
            tab.KeptVersions = store;
        }
    }

    /// <summary>
    /// Connects the shell services of the workspace tree (folio-y2u.1): the folder picker, text prompt and Explorer, and the
    /// Recycle Bin used by Delete (ADR 0522). Call once at startup. Without them Open Folder still works from paths (command
    /// line, automation), but the tree cannot ask for names, reveal in Explorer or delete.
    /// </summary>
    public void AttachWorkspaceServices(IWorkspaceShell shell, IRecycleBin recycleBin)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(recycleBin);
        if (_workspaceShell is not null)
        {
            throw new InvalidOperationException("Workspace services are already attached.");
        }

        _workspaceShell = shell;
        _recycleBin = recycleBin;
        _commands.NotifyAllEnabledChanged();
    }

    /// <summary>
    /// Connects the shell's PDF and print service (folio-u6y.1, ADR 0611). Call once at startup. Without it Export to PDF and
    /// Print report that printing is not available. A shell that cannot compile LaTeX passes false for
    /// <paramref name="compilesLatex"/>: a <c>.tex</c> document then says so instead of how to compile it (ADR 0892).
    /// </summary>
    public void AttachPrinting(IDocumentPrinter printer, bool compilesLatex = true)
    {
        ArgumentNullException.ThrowIfNull(printer);
        if (_printer is not null)
        {
            throw new InvalidOperationException("Printing is already attached.");
        }

        _printer = printer;
        _compilesLatex = compilesLatex;
    }

    /// <summary>The tab color rules every window shares (folio-7s4, ADR 0823). In memory until <see cref="AttachTabColors"/>.</summary>
    public TabColorService TabColors => _tabColors;

    /// <summary>
    /// Connects the persisted tab color rules (folio-7s4, ADR 0823); the composition root owns and disposes the store. Call once at
    /// startup, before a session is restored. Rules set before (in memory) are dropped; open tabs are recolored from the new rules.
    /// </summary>
    public void AttachTabColors(TabColorStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_tabColors.Store.FilePath is not null)
        {
            throw new InvalidOperationException("Tab colors are already attached.");
        }

        UnhookTabColors(_tabColors);
        bool automatic = _tabColors.AutomaticEnabled;
        _tabColors = new TabColorService(store, _tabColors.Automatic) { AutomaticEnabled = automatic, MarkerExists = _tabColors.MarkerExists };
        HookTabColors(_tabColors);
        foreach (DocumentTabViewModel tab in _windows.SelectMany(w => w.Tabs))
        {
            tab.ColorService = _tabColors;
        }
    }

    private void HookTabColors(TabColorService service)
    {
        service.Store.Changed += OnTabColorRulesChanged;
        service.RepositoriesFound += OnTabColorRulesChanged;
        service.ExplicitColorsInUse = ExplicitTabColorsInUse;
    }

    private void UnhookTabColors(TabColorService service)
    {
        service.Store.Changed -= OnTabColorRulesChanged;
        service.RepositoriesFound -= OnTabColorRulesChanged;
        service.ExplicitColorsInUse = null;
    }

    // The colors open tabs show from saved rules or their own color: automatic repository colors avoid them where they can.
    private IEnumerable<TabColor> ExplicitTabColorsInUse() =>
        [.. _windows.SelectMany(w => w.Tabs).Select(t => _tabColors.Store.Resolve(t.OwnColor, t.FilePath).Color).OfType<TabColor>()];

    /// <summary>
    /// Turns the automatic repository colors (<c>display.colorTabsByRepository</c>, ADR 0823) on or off and recolors every tab at
    /// once. The colors given stay known for the rest of the run, so turning it on again brings back the same ones.
    /// </summary>
    internal void SetAutomaticTabColors(bool enabled)
    {
        if (_tabColors.AutomaticEnabled == enabled)
        {
            return;
        }

        _tabColors.AutomaticEnabled = enabled;
        RefreshTabColors();
    }

    // A rule changed (in any window, or on a background write's thread), or a repository search finished: every tab in every
    // window re-resolves on the UI thread.
    private void OnTabColorRulesChanged(object? sender, EventArgs e)
    {
        if (_dispatcher.CheckAccess())
        {
            RefreshTabColors();
        }
        else
        {
            _dispatcher.Post(RefreshTabColors);
        }
    }

    private void RefreshTabColors()
    {
        if (_disposed)
        {
            return;
        }

        foreach (DocumentTabViewModel tab in _windows.SelectMany(w => w.Tabs))
        {
            tab.RefreshColor();
        }

        _commands.NotifyAllEnabledChanged();
    }

    /// <summary>
    /// Connects the host's remote fetcher for File &gt; Export &gt; HTML of HTML documents (folio-u6y.5, ADR 0630): the same
    /// public-address-only fetcher the previews use (ADR 0407). Call once at startup. Without it an export embeds nothing remote
    /// and says so.
    /// </summary>
    public void AttachHtmlDocumentRemoteFetcher(Func<RemoteFetchRequest, CancellationToken, Task<RemoteFetchResponse>> fetch)
    {
        ArgumentNullException.ThrowIfNull(fetch);
        if (_htmlDocumentRemoteFetch is not null)
        {
            throw new InvalidOperationException("The HTML document remote fetcher is already attached.");
        }

        _htmlDocumentRemoteFetch = fetch;
    }

    /// <summary>What an HTML document export needs from the app now: the <c>html.*</c> settings as they are, and the fetcher.</summary>
    internal HtmlDocumentExportServices HtmlDocumentExportServices
    {
        get
        {
            HtmlSettings html = _settingsStore?.Current.Html ?? new HtmlSettings();
            return new HtmlDocumentExportServices(html.ScriptsEnabledByDefault, html.AllowRemoteContent, _htmlDocumentRemoteFetch);
        }
    }

    /// <summary>The print service with the page settings as they are now (settings change live), or null when none is attached.</summary>
    internal PrintServices? PrintServices => _printer is null ? null : new PrintServices(_printer, _settingsStore?.Current.Print ?? new PrintSettings(), _compilesLatex);

    /// <summary>The settings as they are now (they change live), or the documented defaults when none are attached.</summary>
    internal FolioSettings CurrentSettings => _settingsStore?.Current ?? FolioSettings.Defaults;

    internal IWorkspaceShell? WorkspaceShell => _workspaceShell;

    internal IRecycleBin? RecycleBin => _recycleBin;

    /// <summary>Starts watching a workspace folder through the app's change monitor; null when none is attached.</summary>
    internal IDisposable? WatchFolder(string root, Func<string, bool> exclude) => _folderSource?.WatchFolder(root, exclude);

    /// <summary>Completes when the watch of a folder tree reports every later change.</summary>
    internal Task WhenFolderListed(string root) => _folderSource?.WhenFolderListed(root) ?? Task.CompletedTask;

    /// <summary>Watches one folder's direct children (an expanded skipped folder, folio-y2u.10); null when no monitor is attached.</summary>
    internal IDisposable? WatchFolderChildren(string folder) => _folderSource?.WatchFolderChildren(folder);

    /// <summary>Completes when the watch of a folder's children reports every later change.</summary>
    internal Task WhenFolderChildrenListed(string folder) => _folderSource?.WhenFolderChildrenListed(folder) ?? Task.CompletedTask;

    internal IDisposable? PauseAutosave() => _autosave?.Pause();

    internal void RecordRecentFolder(string fullPath) => _recent.AddFolder(fullPath);

    /// <summary>Drops a folder from the recent folders (a recent folder that no longer exists, when the user agrees).</summary>
    internal bool RemoveRecentFolder(string path) => _recent.Remove(RecentKind.Folder, path);

    /// <summary>Open tabs, in every window, whose file is <paramref name="path"/> or inside it.</summary>
    internal IReadOnlyList<DocumentTabViewModel> TabsUnder(string path) =>
        [.. _windows.SelectMany(w => w.Tabs).Where(t => t.FilePath is { } file && WorkspaceFileOperations.IsSameOrUnder(file, path))];

    /// <summary>
    /// Folio moved <paramref name="oldPath"/> to <paramref name="newPath"/> (the tree's Rename, ADR 0524): every tab showing it,
    /// or a file inside it, now belongs to the new place. Unsaved text is kept.
    /// </summary>
    internal void FollowMove(string oldPath, string newPath)
    {
        _tabColors.Store.MoveRules(oldPath, newPath); // a renamed file or folder keeps its color (ADR 0823)
        foreach (DocumentTabViewModel tab in TabsUnder(oldPath))
        {
            if (WorkspaceFileOperations.MapMovedPath(tab.FilePath!, oldPath, newPath) is { } moved)
            {
                tab.FollowMove(moved);
            }
        }
    }

    private void OnFolderChanged(object? sender, FolderEntryChange change)
    {
        if (_comments?.OnFolderChange(change) == true)
        {
            return; // the comments folder (ADR 0869), which no tree shows
        }

        _git?.OnFolderChange(change);
        _issues?.OnFolderChange(change);
        foreach (WindowViewModel window in _windows.ToArray())
        {
            if (change.ChildrenOnly)
            {
                // An expanded skipped folder's own watch (folio-y2u.10): only the tree that holds that watch re-lists it. The activity
                // feed never sees these, as it never sees anything under node_modules, .git, bin or obj (ADR 0835).
                if (window.Workspace is { } owner && owner.WatchesChildrenOf(change.Root))
                {
                    owner.OnFolderChange(change);
                }

                continue;
            }

            if (window.Workspace is { } workspace && PathPolicy.Comparer.Equals(PathPolicy.Normalize(workspace.Root), change.Root))
            {
                workspace.OnFolderChange(change);
                window.ActivityFeed.OnFolderChange(change); // after the tree: an ignore file's change has re-read the rules
                window.Problems.OnFolderChange(change); // the link checker re-reads what changed (folio-d64.10)
            }
        }
    }

    // An open tab's file changed outside Folio: every window's activity feed decides whether it is its own (ADR 0835).
    private void OnWatchedFileChanged(object? sender, FileChange change)
    {
        _git?.OnFileChange(change.Path);
        foreach (WindowViewModel window in _windows.ToArray())
        {
            window.ActivityFeed.OnWatchedFileChange(change);
        }
    }

    // A tab's watch mode changed (ADR 0838): the activity feeds' rows show the mode of the file's tab.
    private void OnTabWatchModeChanged(object? sender, DocumentTabViewModel tab) => NotifyActivityFeedsOfTabs();

    /// <summary>The clock of the windows' activity feeds and follow modes (ADR 0835); tests set a fake before creating windows.</summary>
    internal TimeProvider ActivityTime { get; set; } = TimeProvider.System;

    /// <summary>A tab opened, closed, moved or changed its file or history: the activity feeds' open flags follow.</summary>
    internal void NotifyActivityFeedsOfTabs()
    {
        foreach (WindowViewModel window in _windows.ToArray())
        {
            window.ActivityFeed.OnTabsChanged();
            window.Problems.OnActiveDocumentChanged(); // a tab's file changed (Save As, a move): the Backlinks section follows
        }
    }

    /// <summary>The Close action of a deleted file's notice: closes the tab through its window (which asks about unsaved edits).</summary>
    internal Task<bool> CloseTabFromNoticeAsync(DocumentTabViewModel tab) =>
        FindWindowOf(tab) is { } window ? window.CloseTabAsync(tab) : Task.FromResult(false);

    /// <summary>True when the Settings command can run (settings and a window for them are attached).</summary>
    public bool CanShowSettings => _settingsStore is not null && _settingsPresenter is not null && !_disposed;

    /// <summary>
    /// Connects the settings store and the shell's settings window (ADR 0161) and starts autosave (ADR 0160). Call once at
    /// startup, before windows are created from a session. <paramref name="time"/> is the autosave clock (tests pass a fake).
    /// </summary>
    public void AttachSettings(SettingsStore store, ISettingsPresenter presenter, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(presenter);
        if (_settingsStore is not null)
        {
            throw new InvalidOperationException("Settings are already attached.");
        }

        _settingsStore = store;
        _settingsPresenter = presenter;
        _autosave = new AutosaveService(store, _dispatcher, time);
        store.Changed += OnSettingsChangedForZoom;
        _commands.ApplyShortcuts(store.Current.Keyboard.Shortcuts); // before any window or page reads them (ADR 0866)
        ApplyDefaultZoom(store.Current.Editor.Zoom);
        SetAutomaticTabColors(store.Current.Display.ColorTabsByRepository);
        foreach (WindowViewModel window in _windows)
        {
            window.AutosaveStatus.AttachService();
            foreach (DocumentTabViewModel tab in window.Tabs)
            {
                _autosave.Track(tab);
            }
        }

        _commands.NotifyAllEnabledChanged();
    }

    /// <summary><c>search.excludedFolders</c> changed (raised on the thread that changed the settings; folio-y2u.12).</summary>
    internal event EventHandler? ExcludedFoldersChanged;

    /// <summary>The folders Find in Files and Quick Open skip now (<c>search.excludedFolders</c>; the default four without settings).</summary>
    internal IReadOnlyList<string> ExcludedFolders => CurrentSettings.Search.ExcludedFolders;

    /// <summary><c>editor.zoom</c> changed (any thread): every tab gets the new default; tabs without their own zoom follow it (ADR 0734).</summary>
    private void OnSettingsChangedForZoom(object? sender, SettingsChangedEventArgs e)
    {
        if (e.OldSettings.Editor.Zoom != e.NewSettings.Editor.Zoom)
        {
            double zoom = e.NewSettings.Editor.Zoom;
            _dispatcher.Post(() => ApplyDefaultZoom(zoom));
        }

        if (!e.OldSettings.Keyboard.Shortcuts.Equals(e.NewSettings.Keyboard.Shortcuts))
        {
            // The store's current value, not this event's: two changes in a row may be posted in either order.
            _dispatcher.Post(() =>
            {
                if (!_disposed)
                {
                    _commands.ApplyShortcuts(_settingsStore!.Current.Keyboard.Shortcuts);
                }
            });
        }

        if (e.OldSettings.Search.ExcludedFolders != e.NewSettings.Search.ExcludedFolders)
        {
            ExcludedFoldersChanged?.Invoke(this, EventArgs.Empty);
        }

        if (e.OldSettings.Git != e.NewSettings.Git)
        {
            _dispatcher.Post(() =>
            {
                if (!_disposed && _git is { } git)
                {
                    git.IsEnabled = _settingsStore!.Current.Git.Status;
                }
            });
        }

        if (e.OldSettings.Issues != e.NewSettings.Issues)
        {
            _dispatcher.Post(() =>
            {
                if (!_disposed && _issues is { } issues)
                {
                    issues.Source = _settingsStore!.Current.Issues.Source;
                    issues.ReadAgain(); // the list for other documents may be another
                }
            });
        }

        if (e.OldSettings.Display.ColorTabsByRepository != e.NewSettings.Display.ColorTabsByRepository)
        {
            bool automatic = e.NewSettings.Display.ColorTabsByRepository;
            _dispatcher.Post(() =>
            {
                if (!_disposed)
                {
                    SetAutomaticTabColors(automatic);
                }
            });
        }
    }

    private void ApplyDefaultZoom(double zoom)
    {
        if (_disposed)
        {
            return;
        }

        foreach (WindowViewModel window in _windows)
        {
            foreach (DocumentTabViewModel tab in window.Tabs)
            {
                tab.DefaultZoom = zoom;
            }
        }
    }

    /// <summary>The interface scale and Windows text size (ADR 0734), or null until the shell attaches it.</summary>
    public Display.DisplayScale? DisplayScale { get; private set; }

    /// <summary>Connects the interface scale (ADR 0734) so the Settings window can show it. Call once at startup.</summary>
    public void AttachDisplayScale(Display.DisplayScale display)
    {
        ArgumentNullException.ThrowIfNull(display);
        if (DisplayScale is not null)
        {
            throw new InvalidOperationException("The display scale is already attached.");
        }

        DisplayScale = display;
    }

    /// <summary>The update download bar (folio-4x5.7, ADR 0826): hidden until an update is downloaded. Always present.</summary>
    public UpdateDownloadViewModel UpdateDownload { get; }

    /// <summary>The update checker (ADR 0702), or null until the shell attaches one.</summary>
    public UpdateCoordinator? Updates => _updates;

    /// <summary>True when "Check for Updates" can run: an updater is attached and no check is running.</summary>
    public bool CanCheckForUpdates => _updates is { IsBusy: false } && !_disposed;

    /// <summary>
    /// Connects the shell's updater (ADR 0700). Call once at startup. Every process attaches one, also dev and test runs:
    /// the coordinator then explains why updates are unavailable instead of contacting the feed.
    /// </summary>
    public UpdateCoordinator AttachUpdates(IUpdateService service, ILogger? log = null)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (_updates is not null)
        {
            throw new InvalidOperationException("An updater is already attached.");
        }

        _updates = new UpdateCoordinator(this, service, log);
        _updates.BusyChanged += (_, _) => _commands.NotifyAllEnabledChanged();
        _commands.NotifyAllEnabledChanged();
        return _updates;
    }

    /// <summary>Shows release notes in a read-only tab (ADR 0822), or null until the shell attaches it.</summary>
    public ReleaseNotesViewer? ReleaseNotes { get; private set; }

    /// <summary>Opens links of the update flow (the release page) in the system browser, or null.</summary>
    public IExternalLauncher? ExternalLauncher { get; private set; }

    /// <summary>True when "What's new in this version" has notes to show (an installed or packed build).</summary>
    public bool CanShowWhatsNew => ReleaseNotes is { HasInstalledNotes: true } && !_disposed;

    /// <summary>Connects the release notes viewer (ADR 0822). Call once at startup.</summary>
    /// <param name="viewer">Shows the notes of an offered update and of the running version.</param>
    /// <param name="launcher">Opens the release page in the browser; null leaves out the "Release Page" choice.</param>
    public void AttachReleaseNotes(ReleaseNotesViewer viewer, IExternalLauncher? launcher)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        if (ReleaseNotes is not null)
        {
            throw new InvalidOperationException("Release notes are already attached.");
        }

        ReleaseNotes = viewer;
        ExternalLauncher = launcher;
    }

    /// <summary>
    /// Opens the release notes of the running version in a read-only tab ("What's new in this version" in Settings, and the
    /// notice after an update). Explains it when this build has none (a dev or test build). Returns whether a tab was opened.
    /// </summary>
    public async Task<bool> ShowWhatsNewAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (ReleaseNotes is { HasInstalledNotes: true } viewer && await viewer.ShowInstalledAsync().ConfigureAwait(true))
        {
            return true;
        }

        await Dialogs.ShowErrorAsync(
            "Release notes unavailable",
            "This copy of Folio has no release notes of its own. Installed copies do; the GitHub releases page lists every version.").ConfigureAwait(true);
        return false;
    }

    /// <summary>"Make Folio the default" (ADR 0735): the notice and the Settings button; null until attached (installed copies and the test hook only).</summary>
    public Integration.DefaultAppViewModel? DefaultApp { get; private set; }

    /// <summary>Connects "Make Folio the default" (ADR 0735). Call once at startup, before the first window; the app disposes it.</summary>
    public void AttachDefaultApp(Integration.DefaultAppViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (DefaultApp is not null)
        {
            throw new InvalidOperationException("Make Folio the default is already attached.");
        }

        DefaultApp = model;
        OnPropertyChanged(nameof(DefaultApp));
    }

    /// <summary>
    /// Adds a command the shell provides (for example the crash test hooks of ADR 0800, registered only in test runs with
    /// an overridden data directory). Call at startup, before the first window.
    /// </summary>
    public void RegisterShellCommand(Commands.FolioCommand command) => _commands.Register(command);

    /// <summary>The notice after a crash or an editor restart (ADR 0800); null until attached.</summary>
    public Session.RecoveryNoticeViewModel? RecoveryNotice { get; private set; }

    /// <summary>Connects the recovery notice (ADR 0800). Call once at startup, before the first window.</summary>
    public void AttachRecoveryNotice(Session.RecoveryNoticeViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (RecoveryNotice is not null)
        {
            throw new InvalidOperationException("The recovery notice is already attached.");
        }

        RecoveryNotice = model;
        OnPropertyChanged(nameof(RecoveryNotice));
        ShowWatchingState();
    }

    /// <summary>The notice that changes on disk are not seen while the change monitor cannot watch (folio-yzu.4); hidden when it can.</summary>
    private void ShowWatchingState() =>
        RecoveryNotice?.SetWatchingStopped(_externalChanges?.WatchingStopped ?? MonitorState.Watching);

    /// <summary>Shows the help documents that ship with Folio in a read-only tab (folio-tdo), or null until the shell attaches it.</summary>
    public HelpViewer? Help { get; private set; }

    /// <summary>Connects the help viewer (folio-tdo). Call once at startup.</summary>
    public void AttachHelp(HelpViewer viewer)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        if (Help is not null)
        {
            throw new InvalidOperationException("Help is already attached.");
        }

        Help = viewer;
        _commands.NotifyAllEnabledChanged();
    }

    /// <summary>True when this build ships <paramref name="document"/> and the help viewer is attached.</summary>
    public bool CanShowHelp(Folio.Core.Help.HelpDocument document) => Help is { } help && help.IsAvailable(document) && !_disposed;

    /// <summary>
    /// Opens a help document in a read-only tab (Help > User Guide, Help > Getting Started, the first run). Explains it when
    /// the copy could not be made. Returns whether a tab was opened.
    /// </summary>
    public async Task<bool> ShowHelpAsync(Folio.Core.Help.HelpDocument document)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Help is { } help && await help.ShowAsync(document).ConfigureAwait(true))
        {
            return true;
        }

        await Dialogs.ShowErrorAsync(
            "Help unavailable",
            "This copy of Folio could not show its help document."
                + (_commands.Platform == ShortcutPlatform.Mac ? string.Empty : " Installed copies carry it in the docs folder beside Folio.exe.")).ConfigureAwait(true);
        return false;
    }

    /// <summary>
    /// The first run after Setup (ADR 0731 amendment, owner 2026-12-20): the one-time notice under the menu saying what was
    /// installed and that nothing in Windows changed, with a button to Settings > Windows integration. Never takes focus.
    /// Returns whether the notice was shown (false without a notice bar, or when a crash notice is still showing).
    /// </summary>
    public bool ShowFirstRunNotice(Folio.Core.Integration.WelcomeInstallInfo install)
    {
        ArgumentNullException.ThrowIfNull(install);
        ObjectDisposedException.ThrowIf(_disposed, this);
        return RecoveryNotice is { } notice && notice.ShowFirstRun(install, () =>
        {
            if (CanShowSettings)
            {
                ShowSettings(SettingsIntegrationPage);
            }

            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// The whole first-run step after Setup (ADR 0731 amendment): call it after the session's windows, the command line's files
    /// and any automation window exist. Getting Started joins the most recent window as a tab, selected only when that window
    /// shows no other document, and the notice shows under that window's menu; only when no window exists is one opened.
    /// Nothing is brought forward and nothing takes focus (ADR 0114). A Getting Started copy that cannot be written is
    /// reported in the result (the caller logs it), never with a dialog: the first run must not start with an error box.
    /// </summary>
    public async Task<FirstRunShown> ShowFirstRunAsync(Folio.Core.Integration.WelcomeInstallInfo install, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(install);
        ObjectDisposedException.ThrowIf(_disposed, this);
        WindowViewModel window = MostRecentWindow ?? NewWindow();
        DocumentTabViewModel? guide = null;
        if (CanShowHelp(Folio.Core.Help.HelpDocument.GettingStarted) && Help!.Prepare(Folio.Core.Help.HelpDocument.GettingStarted) is { } path)
        {
            guide = await window.OpenBesideAsync(path, cancellationToken).ConfigureAwait(true);
        }

        // After the tab, so a screenshot that waits for the notice also finds Getting Started.
        bool notice = !_disposed && ShowFirstRunNotice(install);
        return new FirstRunShown(window, notice, guide);
    }

    /// <summary>The id of the Settings page the first-run notice opens.</summary>
    public const string SettingsIntegrationPage = "integration";

    /// <summary>
    /// "About Folio" (Help menu): the name, version, license and the project's page, in the shell's own dialog. The page opens
    /// in the browser only when the person chooses it.
    /// </summary>
    public async Task ShowAboutAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        string version = _settingsWindowInfo.Version is { Length: > 0 } v ? v : "(development build)";
        var request = new ChoiceRequest(
            "About Folio",
            AboutText(version),
            ExternalLauncher is null ? [] : [new ChoiceOption("website", "Open the project page")])
        {
            CancelText = "Close",
        };
        if (await Dialogs.PickChoiceAsync(request).ConfigureAwait(true) == "website")
        {
            _ = ExternalLauncher?.TryOpen(new Uri(Folio.Core.Updates.UpdateFeed.DefaultRepositoryUrl));
        }
    }

    /// <summary>The text of "About Folio" for <paramref name="version"/>.</summary>
    public static string AboutText(string version) =>
        $"Folio {version}\n\n"
        + "A viewer and editor for Markdown, HTML and LaTeX files, made to watch files that AI agents rewrite.\n\n"
        + "MIT License. Copyright (c) 2026 bbuehne.\n"
        + Folio.Core.Updates.UpdateFeed.DefaultRepositoryUrl;

    /// <summary>Runs "Check for Updates" as the user asked for it (reports every outcome).</summary>
    public Task CheckForUpdatesAsync(CancellationToken cancellationToken = default) =>
        (_updates ?? throw new InvalidOperationException("No updater is attached.")).CheckAsync(userInitiated: true, cancellationToken);

    /// <summary>True when the palette command can run (the shell attached a palette window).</summary>
    public bool CanShowCommandPalette => _palettePresenter is not null && !_disposed;

    /// <summary>Connects the shell's command palette window (ADR 0165). Call once at startup.</summary>
    public void AttachCommandPalette(ICommandPalettePresenter presenter)
    {
        ArgumentNullException.ThrowIfNull(presenter);
        if (_palettePresenter is not null)
        {
            throw new InvalidOperationException("The command palette is already attached.");
        }

        _palettePresenter = presenter;
        _commands.NotifyAllEnabledChanged();
    }

    /// <summary>
    /// Opens the command palette over the registry, or brings it forward when it is open. Each call hands the presenter a
    /// fresh model, so the list always reflects the commands registered now.
    /// </summary>
    public void ShowCommandPalette() => ShowCommandPalette(shortcutsOnly: false);

    /// <summary>
    /// Opens the command palette; with <paramref name="shortcutsOnly"/> it lists only the commands that have a keyboard shortcut
    /// (Help > Keyboard Shortcuts), still filtered by what is typed.
    /// </summary>
    public void ShowCommandPalette(bool shortcutsOnly)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_palettePresenter is null)
        {
            throw new InvalidOperationException("The command palette is not attached.");
        }

        _palettePresenter.Show(new CommandPaletteViewModel(
            _commands,
            (command, ex) => Dialogs.ShowErrorAsync($"\"{command.DisplayName}\" failed", ex.Message),
            shortcutsOnly,
            OffersCommand));
    }

    /// <summary>True when the Tab Color dialog can be shown (the shell attached it).</summary>
    public bool CanShowTabColorDialog => _tabColorDialogPresenter is not null && !_disposed;

    /// <summary>Connects the shell's Tab Color dialog (ADR 0823). Call once at startup.</summary>
    public void AttachTabColorDialog(ITabColorDialogPresenter presenter)
    {
        ArgumentNullException.ThrowIfNull(presenter);
        if (_tabColorDialogPresenter is not null)
        {
            throw new InvalidOperationException("The Tab Color dialog is already attached.");
        }

        _tabColorDialogPresenter = presenter;
        _commands.NotifyAllEnabledChanged();
    }

    /// <summary>Opens the Tab Color dialog for <paramref name="tab"/> (its context menu, or the palette for the active tab).</summary>
    public void ShowTabColorDialog(DocumentTabViewModel tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_tabColorDialogPresenter is null)
        {
            throw new InvalidOperationException("The Tab Color dialog is not attached.");
        }

        _tabColorDialogPresenter.Show(new TabColorDialogViewModel(tab, _tabColors));
    }

    /// <summary>True when Quick Open can be shown: the shell attached its window and a document window exists.</summary>
    public bool CanShowQuickOpen => _quickOpenPresenter is not null && MostRecentWindow is not null && !_disposed;

    /// <summary>Connects the shell's Quick Open window (ADR 0540). Call once at startup.</summary>
    public void AttachQuickOpen(IQuickOpenPresenter presenter)
    {
        ArgumentNullException.ThrowIfNull(presenter);
        if (_quickOpenPresenter is not null)
        {
            throw new InvalidOperationException("Quick Open is already attached.");
        }

        _quickOpenPresenter = presenter;
        _commands.NotifyAllEnabledChanged();
    }

    /// <summary>
    /// Opens Quick Open over the most recent window: the files of its workspace folder, or the recently opened files when the
    /// window has no folder. A fresh model per call; the workspace's file index is kept between calls (ADR 0541).
    /// </summary>
    public void ShowQuickOpen()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_quickOpenPresenter is null)
        {
            throw new InvalidOperationException("Quick Open is not attached.");
        }

        WindowViewModel window = MostRecentWindow ?? throw new InvalidOperationException("Quick Open needs a window.");
        _quickOpenPresenter.Show(new QuickOpenViewModel(
            window.Workspace?.FileIndex,
            [.. RecentFiles.Select(r => r.Path)],
            async path => await window.OpenDocumentAsync(path).ConfigureAwait(true),
            _dispatcher,
            () => _commands.ExecuteAsync(CommandIds.WorkspaceOpenFolder),
            (path, ex) => Dialogs.ShowErrorAsync(path.Length > 0 ? $"Could not open {Path.GetFileName(path)}" : "Open Folder failed", ex.Message)));
    }

    /// <summary>
    /// What the settings window says about this copy (ADR 0808): whether the Windows integration switches reach Windows (an
    /// installed copy run normally, ADR 0724), the version, and the path of the preview stylesheet. Call once at startup.
    /// </summary>
    public void DescribeSettingsWindow(bool windowsIntegrationApplies, string? version, string? stylesheetPath) =>
        _settingsWindowInfo = new SettingsWindowInfo(windowsIntegrationApplies, version, stylesheetPath);

    private sealed record SettingsWindowInfo(bool WindowsIntegrationApplies, string? Version, string? StylesheetPath);

    /// <summary>The character a gesture types on the current keyboard layout (AltGr), or null: the shell's, for the Keyboard settings page (ADR 0866).</summary>
    public Func<string, string?>? CharacterTypedBy { get; set; }

    /// <summary>Whether the shell offers a command, for the Keyboard settings page (ADR 0891) and the command palette (ADR 0893); null when it offers every one.</summary>
    public Func<string, bool>? OffersCommand { get; set; }

    /// <summary>Opens the settings window, or brings it forward when it is open.</summary>
    public void ShowSettings() => ShowSettings(null);

    /// <summary>Opens the settings window on the page <paramref name="pageId"/> (null: the page it shows), or brings it forward.</summary>
    public void ShowSettings(string? pageId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_settingsStore is null || _settingsPresenter is null)
        {
            throw new InvalidOperationException("Settings are not attached.");
        }

        if (_settingsViewModel is null)
        {
            var model = new SettingsViewModel(
                _settingsStore,
                _dispatcher,
                Dialogs,
                path => OpenPathsAsync([path], newWindow: false),
                DisplayScale,
                DefaultApp,
                new SettingsWindowServices
                {
                    Platform = _commands.Platform,
                    WindowsIntegrationApplies = _settingsWindowInfo.WindowsIntegrationApplies,
                    Version = _settingsWindowInfo.Version,
                    StylesheetPath = _settingsWindowInfo.StylesheetPath,
                    RevealInExplorer = _workspaceShell is { } shell ? path => Task.FromResult(shell.RevealInExplorer(path)) : null,
                    CheckForUpdates = _updates is null ? null : () => _commands.ExecuteAsync(CommandIds.AppCheckForUpdates),
                    CanCheckForUpdates = () => CanCheckForUpdates,
                    ShowWhatsNew = () => ShowWhatsNewAsync(),
                    CanShowWhatsNew = () => CanShowWhatsNew,
                    ShowCommandPalette = _palettePresenter is null ? null : () => _commands.ExecuteAsync(CommandIds.HelpKeyboardShortcuts),
                    Commands = _commands,
                    CharacterTypedBy = CharacterTypedBy,
                    OffersCommand = OffersCommand,
                    HistoryFolder = _history?.Store.RootDirectory,
                    GetHistorySpaceUsed = _history is { } spaceOf ? () => spaceOf.Store.GetSpaceUsedAsync() : null,
                    ClearHistory = _history is { } cleared ? () => cleared.ClearAllAsync() : null,
                    DeleteAllComments = _comments is { } comments ? () => comments.DeleteAllAsync() : null,
                    Connections = _connections,
                    EponineIssues = _eponineIssues,
                    Launcher = ExternalLauncher,
                });
            model.Disposed += (_, _) =>
            {
                if (ReferenceEquals(_settingsViewModel, model))
                {
                    _settingsViewModel = null;
                }
            };
            _settingsViewModel = model;
        }

        if (pageId is not null)
        {
            _settingsViewModel.ClearFilter();
            _settingsViewModel.ShowPage(pageId);
        }

        _settingsPresenter.Show(_settingsViewModel);
    }

    /// <summary>Creates, registers and shows a new empty window; it becomes the most recent window.</summary>
    public WindowViewModel NewWindow() => NewWindow(null);

    /// <summary>
    /// Creates, registers and shows a new empty window at <paramref name="placement"/> (session restore; null for the
    /// shell's default placement). It becomes the most recent window.
    /// </summary>
    public WindowViewModel NewWindow(WindowPlacement? placement)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var window = new WindowViewModel(this) { Placement = placement };
        window.StateChanged += OnWindowStateChanged;
        ((System.Collections.Specialized.INotifyCollectionChanged)window.Tabs).CollectionChanged += OnTabsChanged;
        _windows.Add(window);
        _git?.Follow(window);
        _issues?.Follow(window);
        _mostRecentFirst.Insert(0, window);
        OnPropertyChanged(nameof(MostRecentWindow));
        _windowManager.ShowWindow(window);
        _shutdownRequested = false;
        return window;
    }

    /// <summary>The shell calls this when a window gets focus so "most recent" stays accurate. Unknown windows are ignored.</summary>
    public void NotifyWindowActivated(WindowViewModel window)
    {
        ArgumentNullException.ThrowIfNull(window);
        int index = _mostRecentFirst.IndexOf(window);
        if (index >= 0 && window.ActiveTab is { FilePath: not null } tab)
        {
            // The person may come back from Finder or File Explorer, where the file was locked, unlocked or made writable (ADR 0180).
            tab.NoteFileMayHaveChanged();
        }

        if (index <= 0)
        {
            return;
        }

        _mostRecentFirst.RemoveAt(index);
        _mostRecentFirst.Insert(0, window);
        OnPropertyChanged(nameof(MostRecentWindow));
        _commands.NotifyAllEnabledChanged();
    }

    /// <summary>
    /// Opens paths from a second launch or the command line (single instance, SPEC 5.9). They go into the
    /// most recent window, or into a new window when <paramref name="newWindow"/> is set or no window exists.
    /// Paths that are already open are activated instead. The target window is brought forward. A failing
    /// path shows its own error and does not stop the others.
    /// </summary>
    public async Task<IReadOnlyList<OpenDocumentResult>> OpenPathsAsync(
        IReadOnlyList<string> paths,
        bool newWindow,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ObjectDisposedException.ThrowIf(_disposed, this);

        WindowViewModel target = newWindow || MostRecentWindow is null ? NewWindow() : MostRecentWindow;
        var results = new List<OpenDocumentResult>(paths.Count);
        foreach (string path in paths)
        {
            if (target.IsClosed)
            {
                break;
            }

            results.Add(await target.OpenDocumentAsync(path, cancellationToken).ConfigureAwait(true));
        }

        // The window brought forward is the target, unless nothing opened there and a folder went to another window (a new
        // one, or the one already showing it; ADR 0737): then that window, so Explorer's "Open with Folio" shows the folder.
        // The same for a file that is already open in another window: that window shows it.
        WindowViewModel front = target;
        if (!results.Any(r => r.Tab is { } tab && target.Tabs.Contains(tab)))
        {
            front = results.Select(r => r.Status == OpenStatus.Folder ? r.Window : _windows.FirstOrDefault(w => r.Tab is { } tab && w.Tabs.Contains(tab)))
                .LastOrDefault(w => w is { IsClosed: false }) ?? target;
        }

        if (!front.IsClosed)
        {
            _windowManager.ActivateWindow(front);
            NotifyWindowActivated(front);
        }

        return results;
    }

    /// <summary>
    /// Moves <paramref name="tab"/> into <paramref name="target"/> at <paramref name="index"/> (clamped) and
    /// makes it active there. The shell is told through <see cref="IWindowManager.TabMoved"/>. A source window
    /// left without tabs is closed (nothing is lost: it had no tabs). Within one window this is a reorder.
    /// </summary>
    /// <exception cref="ArgumentException">The tab is in no open window, or <paramref name="target"/> is not an open window of this app.</exception>
    public void MoveTabToWindow(DocumentTabViewModel tab, WindowViewModel target, int index) =>
        MoveTab(tab, target, index, activate: true);

    /// <summary>
    /// Opens a new window and moves <paramref name="tab"/> into it. Returns the new window, or null when
    /// <paramref name="tab"/> is the only tab of its window (moving it would only swap one window for another).
    /// </summary>
    public WindowViewModel? DetachTab(DocumentTabViewModel tab) => DetachTab(tab, null);

    /// <summary>
    /// Opens a new window at <paramref name="placement"/> (tab tear-off: where the tab was dropped; null for the shell's
    /// default placement) and moves <paramref name="tab"/> into it. Returns the new window, or null when
    /// <paramref name="tab"/> is the only tab of its window; then nothing changes (the shell may move that window).
    /// </summary>
    public WindowViewModel? DetachTab(DocumentTabViewModel tab, WindowPlacement? placement)
    {
        ArgumentNullException.ThrowIfNull(tab);
        WindowViewModel source = FindWindowOf(tab)
            ?? throw new ArgumentException("The tab does not belong to any open window.", nameof(tab));
        if (source.Tabs.Count < 2)
        {
            return null;
        }

        WindowViewModel window = NewWindow(placement);
        MoveTabToWindow(tab, window, 0);
        return window;
    }

    /// <summary>
    /// Moves every tab of every other window into the most recent window (after its own tabs, other windows
    /// in creation order) and closes the emptied windows. Returns the number of tabs moved.
    /// </summary>
    public int MergeAllWindows()
    {
        WindowViewModel? target = MostRecentWindow;
        if (target is null)
        {
            return 0;
        }

        DocumentTabViewModel? keepActive = target.ActiveTab;
        int moved = 0;
        foreach (WindowViewModel window in _windows.Where(w => !ReferenceEquals(w, target)).ToArray())
        {
            foreach (DocumentTabViewModel tab in window.Tabs.ToArray())
            {
                // Not activated one by one: each activation would show the tab and so create its editor (ADR 0130),
                // only for the next tab to hide it again.
                MoveTab(tab, target, target.Tabs.Count, activate: target.ActiveTab is null);
                moved++;
            }

            if (!window.IsClosed)
            {
                RemoveWindow(window); // It had no tabs to begin with.
            }
        }

        if (keepActive is not null)
        {
            target.ActiveTab = keepActive; // Merging must not change what the user is looking at.
        }

        _windowManager.ActivateWindow(target);
        return moved;
    }

    /// <summary>
    /// Exits the application. Without a session: if any tab in any window is dirty ONE prompt lists them all;
    /// Save saves them all and the first failure aborts. With a session (ADR 0101): hot exit on writes the final
    /// session with every dirty buffer and prompts only for tabs hot exit could not protect; hot exit off prompts as
    /// above and then writes the final session (windows and file tabs, no buffers). Returns true after all windows were
    /// closed and <see cref="ShutdownRequested"/> was raised; false when the user cancelled or a save failed (nothing
    /// is closed).
    /// </summary>
    /// <param name="cancellationToken">Cancels the prompts and session writes.</param>
    /// <param name="onConfirmed">
    /// Runs once the exit is certain (every prompt answered, the session written) and before the first window closes. Closing
    /// the last window raises <see cref="ShutdownRequested"/>, and the shell may end the process before this method returns,
    /// so anything that must be in place for the end of the process belongs here, not after the await (folio-uls).
    /// </param>
    public async Task<bool> ExitAsync(CancellationToken cancellationToken = default, Action? onConfirmed = null)
    {
        using IDisposable? autosavePause = _autosave?.Pause(); // The prompts decide the fate of dirty tabs; do not race them.
        if (_session is { } session)
        {
            if (!await session.ConfirmExitAsync(cancellationToken).ConfigureAwait(true))
            {
                return false;
            }
        }
        else
        {
            DocumentTabViewModel[] all = [.. _windows.SelectMany(w => w.Tabs)];
            if (!await CloseGuard.ConfirmAsync(all, Dialogs, cancellationToken).ConfigureAwait(true))
            {
                return false;
            }
        }

        onConfirmed?.Invoke();
        foreach (WindowViewModel window in _windows.ToArray())
        {
            RemoveWindow(window);
        }

        RaiseShutdownOnce();
        return true;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_settingsStore is { } settings)
        {
            settings.Changed -= OnSettingsChangedForZoom;
        }

        _recent.Changed -= OnRecentChanged;
        UnhookTabColors(_tabColors);
        _themeService.Changed -= OnThemeChanged;
        _settingsViewModel?.Dispose();
        DisposeInbox();
        DisposeScreenshotConsent();
        DisposeOpenRequests();
        DefaultApp?.Dispose();
        _autosave?.Dispose();
        if (_externalChanges is { } changes)
        {
            changes.FolderChanged -= OnFolderChanged;
            changes.WatchedFileChanged -= OnWatchedFileChanged;
        changes.WatchModeChanged -= OnTabWatchModeChanged;
        }

        _git?.Dispose(); // before the windows' folders and the monitor its watches belong to
        _issues?.Dispose();
        _eponineIssues?.Dispose();
        foreach (WindowViewModel window in _windows)
        {
            window.Workspace?.Dispose(); // stops the folder watches
        }

        _externalChanges?.Dispose(); // the monitor itself belongs to the composition root
        _history?.Dispose(); // stops following settings; the recorder belongs to the composition root
        _comments?.Dispose();
    }

    /// <summary>
    /// Runs <paramref name="open"/> unless the same path is already being opened; then waits for that open and
    /// activates its tab, so two overlapping requests never produce two tabs.
    /// </summary>
    internal async Task<OpenDocumentResult> OpenOnceAsync(string fullPath, Func<Task<OpenDocumentResult>> open, bool bringForward = true)
    {
        TaskCompletionSource<OpenDocumentResult>? mine = null;
        Task<OpenDocumentResult>? running;
        lock (_opening)
        {
            if (!_opening.TryGetValue(fullPath, out running))
            {
                mine = new TaskCompletionSource<OpenDocumentResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                _opening[fullPath] = mine.Task;
            }
        }

        if (mine is null)
        {
            OpenDocumentResult first = await running!.ConfigureAwait(true);
            return ActivateExisting(fullPath, null, bringForward) is { } tab ? new OpenDocumentResult(OpenStatus.Activated, tab) : first;
        }

        OpenDocumentResult result = new(OpenStatus.Failed, null);
        try
        {
            result = await open().ConfigureAwait(true);
            return result;
        }
        finally
        {
            lock (_opening)
            {
                _opening.Remove(fullPath);
            }

            mine.SetResult(result); // followers of a cancelled or faulted open see Failed
        }
    }

    internal int NextUntitledNumber() => ++_untitledCounter;

    /// <summary>Makes sure later untitled tabs get numbers above <paramref name="number"/> (a restored "Untitled-N").</summary>
    internal void ReserveUntitledNumber(int number) => _untitledCounter = Math.Max(_untitledCounter, number);

    internal void AttachSession(SessionCoordinator session)
    {
        if (_session is not null && !ReferenceEquals(_session, session))
        {
            throw new InvalidOperationException("A session coordinator is already attached.");
        }

        _session = session;
    }

    /// <summary>True when <paramref name="window"/> is the only open window and a session is attached: closing it is exiting.</summary>
    internal bool IsLastWindowWithSession(WindowViewModel window) =>
        _session is not null && _windows.Count == 1 && ReferenceEquals(_windows[0], window);

    /// <summary>Where Replace in Files keeps originals for its Undo until Folio closes (ADR 0825); null: no Undo.</summary>
    internal Folio.Core.Search.ReplaceUndoStore? ReplaceUndoStore { get; private set; }

    /// <summary>Attaches the store of Replace in Files' originals (owned and disposed by the shell, after the windows).</summary>
    public void AttachReplaceUndoStore(Folio.Core.Search.ReplaceUndoStore store) =>
        ReplaceUndoStore = store ?? throw new ArgumentNullException(nameof(store));

    /// <summary>The tab showing <paramref name="fullPath"/> in any window, or null. Does not activate anything.</summary>
    internal DocumentTabViewModel? FindOpenTab(string fullPath) =>
        _windows.Select(w => w.FindTab(fullPath)).FirstOrDefault(t => t is not null);

    /// <summary>Puts <paramref name="window"/> first in the most-recent order without asking the shell to activate it.</summary>
    internal void MarkMostRecent(WindowViewModel window)
    {
        int index = _mostRecentFirst.IndexOf(window);
        if (index > 0)
        {
            _mostRecentFirst.RemoveAt(index);
            _mostRecentFirst.Insert(0, window);
            OnPropertyChanged(nameof(MostRecentWindow));
        }
    }

    /// <summary>Activates <paramref name="window"/> through the shell and makes it the most recent window.</summary>
    internal void ActivateWindow(WindowViewModel window)
    {
        _windowManager.ActivateWindow(window);
        NotifyWindowActivated(window);
    }

    internal void RecordRecent(string fullPath) => _recent.AddFile(fullPath);

    /// <summary>
    /// Finds an open tab for <paramref name="fullPath"/> in any window, makes it active, brings its window
    /// forward and returns it; null when the path is not open.
    /// </summary>
    /// <summary>
    /// The open window whose workspace is <paramref name="fullPath"/>, brought forward when <paramref name="bringForward"/>;
    /// null when no window shows that folder (ADR 0737).
    /// </summary>
    internal WindowViewModel? ActivateFolderWindow(string fullPath, bool bringForward)
    {
        WindowViewModel? window = _windows.FirstOrDefault(w => !w.IsClosed && w.WorkspaceRoot is { } root && WindowViewModel.PathsEqual(root, fullPath));
        if (window is not null && bringForward)
        {
            _windowManager.ActivateWindow(window);
            NotifyWindowActivated(window);
        }

        return window;
    }

    internal DocumentTabViewModel? ActivateExisting(string fullPath, DocumentTabViewModel? except = null) =>
        ActivateExisting(fullPath, except, bringForward: true);

    /// <summary>
    /// <see cref="ActivateExisting(string, DocumentTabViewModel?)"/>; with <paramref name="bringForward"/> false the tab is only
    /// selected in its window: the window is not activated and does not become the most recent one (display commands,
    /// ADR 0714: they never take the foreground, folio-cat).
    /// </summary>
    internal DocumentTabViewModel? ActivateExisting(string fullPath, DocumentTabViewModel? except, bool bringForward)
    {
        foreach (WindowViewModel window in _windows)
        {
            if (window.FindTab(fullPath, except) is { } tab)
            {
                window.ActiveTab = tab;
                if (bringForward)
                {
                    _windowManager.ActivateWindow(window);
                    NotifyWindowActivated(window);
                }

                return tab;
            }
        }

        return null;
    }

    internal void RemoveWindow(WindowViewModel window)
    {
        if (window.IsClosed)
        {
            return;
        }

        foreach (DocumentTabViewModel tab in window.Tabs)
        {
            _autosave?.Untrack(tab);
            _externalChanges?.Untrack(tab); // a closed tab's watch is disposed
            tab.History = null;
            tab.CommentHub = null;
            tab.Git = null;
        }

        _git?.Unfollow(window);
        _issues?.Unfollow(window);
        window.MarkClosed();
        window.StateChanged -= OnWindowStateChanged;
        ((System.Collections.Specialized.INotifyCollectionChanged)window.Tabs).CollectionChanged -= OnTabsChanged;
        _windows.Remove(window);
        _mostRecentFirst.Remove(window);
        OnPropertyChanged(nameof(MostRecentWindow));
        _windowManager.CloseWindow(window);
        if (_windows.Count == 0)
        {
            RaiseShutdownOnce();
        }
    }

    private WindowViewModel? FindWindowOf(DocumentTabViewModel tab) =>
        _windows.FirstOrDefault(w => w.Tabs.Contains(tab));

    /// <summary>
    /// A local link clicked in a preview (folio-7aq.5, ADR 0232): opens <paramref name="path"/> in the window of
    /// <paramref name="from"/> (or the most recent window), like File > Open. A missing file shows a message.
    /// </summary>
    public Task<LinkOpenOutcome> OpenLinkedDocumentAsync(DocumentTabViewModel from, string path) =>
        OpenLinkedDocumentAsync(from, path, fragment: null);

    /// <summary>
    /// As above; for a Markdown document that opens or is activated, the heading <paramref name="fragment"/> names is revealed
    /// (folio-dz3, ADR 0284). No match, or another format, leaves the document at the top.
    /// </summary>
    public async Task<LinkOpenOutcome> OpenLinkedDocumentAsync(DocumentTabViewModel from, string path, string? fragment)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (_disposed)
        {
            return LinkOpenOutcome.Refused;
        }

        if (!File.Exists(path) && !Directory.Exists(path))
        {
            await Dialogs.ShowErrorAsync("Link target not found", $"\"{path}\" does not exist.").ConfigureAwait(true);
            return LinkOpenOutcome.NotFound;
        }

        WindowViewModel target = FindWindowOf(from) ?? MostRecentWindow ?? NewWindow();
        OpenDocumentResult result = await target.OpenDocumentAsync(path).ConfigureAwait(true);
        if (result.Status is not (OpenStatus.Opened or OpenStatus.Activated))
        {
            return LinkOpenOutcome.Refused;
        }

        if (!string.IsNullOrEmpty(fragment) && result.Tab is { } tab)
        {
            tab.RequestRevealFragment(fragment);
        }

        return LinkOpenOutcome.Document;
    }

    /// <inheritdoc cref="IDocumentLinkOpener.OpenDocumentTabAsync"/>
    public async Task<DocumentTabViewModel?> OpenDocumentTabAsync(DocumentTabViewModel from, string path)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (_disposed)
        {
            return null;
        }

        if (!File.Exists(path))
        {
            await Dialogs.ShowErrorAsync("File not found", $"\"{path}\" does not exist.").ConfigureAwait(true);
            return null;
        }

        WindowViewModel target = FindWindowOf(from) ?? MostRecentWindow ?? NewWindow();
        OpenDocumentResult result = await target.OpenDocumentAsync(path).ConfigureAwait(true);
        return result.Status is OpenStatus.Opened or OpenStatus.Activated ? result.Tab : null;
    }

    private void MoveTab(DocumentTabViewModel tab, WindowViewModel target, int index, bool activate)
    {
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(target);
        WindowViewModel source = FindWindowOf(tab)
            ?? throw new ArgumentException("The tab does not belong to any open window.", nameof(tab));

        // Checked before the tab leaves its window: a failure after RemoveTab would leave the tab in no window at all.
        if (target.IsClosed || !_windows.Contains(target))
        {
            throw new ArgumentException("The target window is not an open window.", nameof(target));
        }

        if (ReferenceEquals(source, target))
        {
            source.MoveTab(tab, Math.Clamp(index, 0, source.Tabs.Count - 1));
            return;
        }

        source.RemoveTab(tab);
        target.AddTab(tab, index);
        if (activate)
        {
            target.ActiveTab = tab;
        }

        _windowManager.TabMoved(tab, source, target);
        if (source.Tabs.Count == 0)
        {
            RemoveWindow(source); // Nothing is lost: the window had no other tab. No prompt (ADR 0063).
        }
    }

    private void RaiseShutdownOnce()
    {
        if (_shutdownRequested)
        {
            return;
        }

        _shutdownRequested = true;
        ShutdownRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnWindowStateChanged(object? sender, EventArgs e) => _commands.NotifyAllEnabledChanged();

    private void OnTabsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
        {
            foreach (DocumentTabViewModel tab in e.OldItems)
            {
                // A tab moved to another window is tracked again by that window's add (its change state is kept).
                _autosave?.Untrack(tab);
                _externalChanges?.Untrack(tab);
                tab.History = null;
                tab.CommentHub = null;
                tab.Git = null;
            }
        }

        if (e.NewItems is not null)
        {
            foreach (DocumentTabViewModel tab in e.NewItems)
            {
                _autosave?.Track(tab);
                _externalChanges?.Track(tab);
                tab.History = _history;
                tab.CommentHub = _comments;
                tab.Git = _git;
                tab.KeptVersions = _keptVersions;
                if (ReleaseNotes is { } notes && notes.OwnsDocument(tab.FilePath))
                {
                    // Folio's own read-only copy of the release notes (ADR 0822), also when restored with the session.
                    tab.AppOwnedReadOnlyMessage = ReleaseNotesViewer.ReadOnlyNotice;
                }
                else if (Help is { } help && help.OwnsDocument(tab.FilePath))
                {
                    // Folio's own read-only copy of a help document (folio-tdo), also when restored with the session.
                    tab.AppOwnedReadOnlyMessage = HelpViewer.ReadOnlyNotice;
                }
            }
        }

        NotifyActivityFeedsOfTabs();
    }

    private void OnRecentChanged(object? sender, RecentChangedEventArgs e)
    {
        if (e.FilesChanged)
        {
            _dispatcher.Post(() =>
            {
                if (!_disposed)
                {
                    RecentFiles = _recent.Files;
                }
            });
        }

        if (e.FoldersChanged)
        {
            _dispatcher.Post(() =>
            {
                if (!_disposed)
                {
                    RecentFolders = _recent.Folders;
                }
            });
        }
    }

    private void OnThemeChanged(object? sender, ThemeVariant theme) =>
        _dispatcher.Post(() =>
        {
            if (!_disposed)
            {
                Theme = theme;
            }
        });
}
