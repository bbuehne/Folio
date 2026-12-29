using Folio.App.Maui.Services;
using Folio.App.Maui.WebHost;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Changes;
using Folio.Core.Comments;
using Folio.Core.Diagnostics;
using Folio.Core.Documents;
using Folio.Core.Help;
using Folio.Core.History;
using Folio.Core.Ipc;
using Folio.Core.Logging;
using Folio.Core.Paths;
using Folio.Core.Preview;
using Folio.Core.Recent;
using Folio.Core.Search;
using Folio.Core.Session;
using Folio.Core.SessionBridge;
using Folio.Core.Settings;
using Folio.Core.TabColors;
using Folio.Core.Watching;
using Folio.ViewModels;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Help;
using Folio.ViewModels.Inbox;
using Folio.ViewModels.Notifications;
using Folio.ViewModels.Session;
using Folio.ViewModels.Shell;
using Foundation;
using Microsoft.Extensions.Logging;
using UIKit;
using ViewMode = Folio.ViewModels.Documents.ViewMode;
using WireThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.App.Maui;

/// <summary>
/// Everything one running Folio for Mac has: the stores, the app view model and its windows, in the start and end order of the
/// Windows shell (PrimaryShell). Main thread unless a member says otherwise.
/// </summary>
internal sealed class MacShell(AppPaths paths, FolioLogging logging, IReadOnlyList<string> startFiles, InboxHostBridge inbox)
{
    private readonly ILogger _log = logging.LoggerFactory.CreateLogger("Folio");
    private readonly MacUiDispatcher _dispatcher = new();
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly RunMarker _runMarker = new(paths);
    private readonly List<string> _openedEarly = [];
    private AppViewModel? _app;
    private MacDialogs? _dialogs;
    private MacPanels? _panels;
    private MacSettings? _settingsWindow;
    private MacNotifications? _notifications;
    private RecentStore? _recent;
    private SettingsStore? _settings;
    private MacThemeService? _theme;
    private SessionStorePersistence? _persistence;
    private SessionCoordinator? _session;
    private HistoryRecorder? _history;
    private FileChangeMonitor? _monitor;
    private FolderEntryWatcher? _servedFiles;
    private UserStyleStore? _userStyle;
    private TabColorStore? _tabColors;
    private ReplaceUndoStore? _replaceUndo;
    private MacTextInputEditing? _textInputs;
    private MacLatex? _latex;
    private bool _ended;

    /// <summary>The shell of this process; null until it is known to be the only copy.</summary>
    public static MacShell? Current { get; set; }

    /// <summary>The single-copy lock and its server.</summary>
    public InstanceLaunch? Launch { get; set; }

    public MacWindowManager Windows { get; private set; } = null!;

    /// <summary>Null until the first window's scene has started it.</summary>
    public AppViewModel? App => _app;

    public ICommandRegistry? Commands => _app?.Commands;

    /// <summary>Builds the app for the first scene. Later scenes find it built.</summary>
    public void Start(Application application)
    {
        if (_app is not null) return;
        _settings = new SettingsStore(paths, new SettingsStoreOptions { SubscriberFailed = ex => _log.LogError(ex, "A settings subscriber failed") });
        foreach (SettingsDiagnostic diagnostic in _settings.Diagnostics) _log.LogWarning("Settings: {Diagnostic}", diagnostic);
        SettingsUpdateResult migration = _settings.MigrateLegacyWatchMode();
        if (!migration.Success) _log.LogWarning("Settings: watchMode.default was not written: {Reason}", migration.Error);

        _recent = new RecentStore(paths, new RecentStoreOptions { BackgroundFailure = ex => _log.LogWarning(ex, "Recent list background write failed") });
        ILogger sessionLog = logging.LoggerFactory.CreateLogger("Folio.Session");
        _persistence = new SessionStorePersistence(
            enabled => new SessionStore(paths, new SessionStoreOptions
            {
                HotExitEnabled = enabled,
                BackgroundFailure = ex => sessionLog.LogError(ex, "Session background write failed"),
            }),
            _settings.Current.HotExit);
        Task<SessionRestoreResult> previousSession = _persistence.RestoreAsync();
        if (_runMarker.Begin(Environment.ProcessId, AppInfo.VersionString, DateTimeOffset.Now) is { } previous)
        {
            _log.LogWarning("The previous Folio (pid {Pid}) did not exit cleanly", previous.ProcessId);
        }

        MacAppKit.TurnOffWindowTabs();
        _theme = new MacThemeService(application, _settings, _dispatcher);
        ILogger windowLog = logging.LoggerFactory.CreateLogger("Folio.Window");
        Windows = new MacWindowManager(application, _dispatcher, windowLog);
        _notifications = new MacNotifications(_dispatcher, logging.LoggerFactory.CreateLogger("Folio.Notifications"));
        _notifications.Start();
        // Of a Folio that did not end by itself. A copy with a data folder of its own leaves those of the user's Folio alone.
        if (!paths.IsOverridden) _notifications.WithdrawAll();
        _notifications.Activated += OnNotificationClicked;
        _settingsWindow = new MacSettings(application, _notifications, logging.LoggerFactory.CreateLogger("Folio.SettingsWindow"));
        Windows.DocumentUsed += (_, _) => _settingsWindow.NoteDocumentUsed();
        var dialogs = new MacDialogs(() => _settingsWindow.FrontWindow ?? Windows.FrontWindow);
        _dialogs = dialogs;
        var clipboard = new MacClipboard();
        _monitor = new FileChangeMonitor(log: logging.LoggerFactory.CreateLogger("Folio.Watching"));
        var app = new AppViewModel(dialogs, _dispatcher, clipboard, _theme, Windows, _recent, ShortcutPlatform.Mac);
        var keptVersions = new KeptVersionStore(paths.KeptVersionsDirectory);
        app.AttachKeptVersions(keptVersions);
        _replaceUndo = new ReplaceUndoStore(paths.ReplaceInFilesUndoDirectory) { KeptVersions = keptVersions };
        app.AttachReplaceUndoStore(_replaceUndo);
        app.TextInputEditing = _textInputs = new MacTextInputEditing();
        _tabColors = new TabColorStore(paths, new TabColorStoreOptions { BackgroundFailure = ex => _log.LogWarning(ex, "Tab color rules background write failed") });
        foreach (TabColorDiagnostic diagnostic in _tabColors.Diagnostics) _log.LogWarning("Tab colors: {Diagnostic}", diagnostic.Code);
        app.AttachTabColors(_tabColors);
        app.AttachSettings(_settings, _settingsWindow);
        app.OffersCommand = MacMenus.Offered.Contains;
        app.DescribeSettingsWindow(windowsIntegrationApplies: false, AppInfo.VersionString, Path.Combine(paths.StylesDirectory, UserStyleStore.FileName));
        app.AttachChangeMonitor(_monitor, logging.LoggerFactory.CreateLogger("Folio.ExternalChanges"));
        // How files stand against Git (ADR 0873, 0906). Reads the repository's files and starts no program.
        app.AttachGit(log: logging.LoggerFactory.CreateLogger("Folio.Git"));
        ILogger historyLog = logging.LoggerFactory.CreateLogger("Folio.History");
        _history = new HistoryRecorder(
            HistoryStore.For(paths, HistoryOptions.FromSettings(_settings.Current.History), loggerFactory: logging.LoggerFactory), log: historyLog);
        app.AttachHistory(_history, historyLog);
        // Follows the comments folder with the monitor above (ADR 0869).
        app.AttachComments(CommentStore.For(paths, loggerFactory: logging.LoggerFactory), logging.LoggerFactory.CreateLogger("Folio.Comments"));

        app.AttachWorkspaceServices(new MacWorkspaceShell(dialogs), new MacTrash());
        _panels = new MacPanels(() => Windows.Front, Windows.WindowOf, logging.LoggerFactory.CreateLogger("Folio.Panels"));
        app.AttachQuickOpen(_panels);
        app.AttachCommandPalette(_panels);
        app.AttachTabColorDialog(_panels);
        app.AttachHelp(new HelpViewer(new HelpDocuments(paths, NSBundle.MainBundle.ResourcePath!), async path => await app.OpenPathsAsync([path], newWindow: false).ConfigureAwait(true)));

        _latex = new MacLatex(paths, _dispatcher, logging.LoggerFactory);
        _servedFiles = new FolderEntryWatcher(log: logging.LoggerFactory.CreateLogger("Folio.ServedFiles"));
        var links = new MacExternalLauncher(logging.LoggerFactory.CreateLogger("Folio.Links"));
        var context = new EditorHostContext(ThemeOf(_theme.Current), _settings.Current, app.Commands, clipboard: clipboard)
        {
            ServedFiles = _servedFiles,
            Latex = _latex.Services,
            ExternalLauncher = links,
            // A link of an HTML document leaves Folio only after the user agreed (ADR 0857).
            LinkConsent = new ExternalLinkConsent(dialogs, site => ExternalLinkSites.Remember(_settings, site)),
            LinkOpener = app,
        };
        _theme.Changed += (_, variant) => context.UpdateTheme(ThemeOf(variant));
        _settings.Changed += (_, e) =>
        {
            context.UpdateSettings(e.NewSettings);
            _persistence.HotExitEnabled = e.NewSettings.HotExit;
        };
        _userStyle = new UserStyleStore(paths, new UserStyleStoreOptions { SubscriberFailed = ex => _log.LogError(ex, "A preview stylesheet subscriber failed") });
        context.UpdateUserStyle(_userStyle.Current);
        _userStyle.Changed += (_, style) => context.UpdateUserStyle(style);

        // One Inbox for every window (ADR 0844, 0902). It decides from connections.claudeSessions whether a Claude session may connect.
        var sessions = new InboxViewModel(_dispatcher, InboxHistoryStore.For(paths));
        sessions.AttachShell(links, clipboard);
        app.AttachInbox(sessions, inbox.Gate, _notifications, new MacDockAttention(), () => MacAppKit.IsActive);
        app.InboxNotifications!.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(InboxNotifications.BadgeText)) MacAppKit.SetDockBadge(app.InboxNotifications.BadgeText);
        };
        inbox.Attach(sessions);

        _session = new SessionCoordinator(app, _persistence, _dispatcher, sessionLog);
        app.ShutdownRequested += (_, _) => MacAppKit.Terminate();
        app.Commands.ShortcutsChanged += (_, _) => _dispatcher.Post(UIMenuSystem.MainSystem.SetNeedsRebuild);
        app.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(AppViewModel.RecentFiles) or nameof(AppViewModel.RecentFolders)) UIMenuSystem.MainSystem.SetNeedsRebuild();
        };
        _app = app;
        Windows.Attach(app);
        UIMenuSystem.MainSystem.SetNeedsRebuild();
        _ = StartWindowsAsync(context, dialogs, previousSession);
    }

    /// <summary>A second copy was started and passes on its files. Any thread.</summary>
    public async Task HandleOpenRequestAsync(OpenRequest request, CancellationToken cancellationToken)
    {
        await _ready.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        string[] files = [.. request.Targets.Select(t => t.Path)];
        _log.LogInformation("Another copy of Folio passed on {Count} files", files.Length);
        await _dispatcher.InvokeAsync(() => _ = OpenAsync(files)).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Files from Finder, the Dock or another app.</summary>
    public void OpenUrls(NSSet<UIOpenUrlContext>? contexts)
    {
        string[] files = [.. (contexts?.ToArray() ?? []).Select(c => c.Url).Where(u => u.IsFileUrl).Select(u => u.Path).OfType<string>()];
        if (files.Length == 0) return;
        if (_ready.Task.IsCompleted) _ = OpenAsync(files);
        else _openedEarly.AddRange(files);
    }

    /// <summary>Whether what a menu item chooses or switches is on; null for every other command.</summary>
    public bool? IsOn(string id) => _app?.MostRecentWindow is not { } window ? null : id switch
    {
        CommandIds.WorkspaceToggleSidebar => window.IsSidebarVisible,
        CommandIds.WorkspaceToggleHidden => window.Workspace?.ShowHidden,
        CommandIds.WorkspaceToggleSupportedOnly => window.Workspace?.ShowSupportedOnly,
        CommandIds.WorkspaceToggleIgnored => window.Workspace?.ShowIgnored,
        CommandIds.ViewHistory => window.ActiveTab?.IsHistoryPanelOpen,
        CommandIds.ViewComments => window.IsCommentsPanelOpen,
        CommandIds.ViewActivity => window.IsActivityPanelOpen,
        CommandIds.ViewInbox => window.IsInboxPanelOpen,
        CommandIds.ViewFollowChanges => window.ActivityFeed.Follow.IsOn,
        CommandIds.ViewRaw => window.ActiveTab?.ViewMode == ViewMode.Raw,
        CommandIds.ViewSplit => window.ActiveTab?.ViewMode == ViewMode.Split,
        CommandIds.ViewRendered => window.ActiveTab?.ViewMode == ViewMode.Rendered,
        CommandIds.ViewWatchLive => window.ActiveTab?.WatchMode == WatchMode.Live,
        CommandIds.ViewWatchMonitored => window.ActiveTab?.WatchMode == WatchMode.Monitored,
        CommandIds.ViewWatchStatic => window.ActiveTab?.WatchMode == WatchMode.Static,
        CommandIds.ViewHoldUpdates => window.ActiveTab?.IsOnHold,
        CommandIds.ViewFollowEnd => window.ActiveTab?.FollowEnd,
        _ => null,
    };

    /// <summary>The menu item of the Inbox, with how many items wait.</summary>
    public string InboxTitle => _app?.InboxNotifications is { HasBadge: true } waiting ? $"Inbox ({waiting.BadgeText})" : "Inbox";

    /// <summary>Whether a menu item can be used now. While the Settings window is in front, only what fits there.</summary>
    public bool CanRun(string id) =>
        _settingsWindow is { IsInFront: true } ? MacSettings.Takes(id) : Commands is { } commands && commands.TryGet(id, out FolioCommand? found) && found!.IsEnabled;

    /// <summary>Open Recent, Clear Menu. The files and folders themselves stay as they are.</summary>
    public void ClearRecent()
    {
        _recent?.Clear(RecentKind.File);
        _recent?.Clear(RecentKind.Folder);
    }

    /// <param name="id">The command.</param>
    /// <param name="path">What it opens, for the items of Open Recent.</param>
    public async void RunCommand(string? id, string? path = null)
    {
        if (id is null || Commands is not { } commands) return;
        if (_dialogs?.IsAsking == true)
        {
            _log.LogDebug("Menu command {Id} dropped: a question is open", id);
            return;
        }

        if (_settingsWindow is { IsInFront: true } settings)
        {
            if (settings.Run(id) || !MacSettings.Takes(id)) return;
            // New, Open and the like: what they open belongs in a document window.
            if (_app?.MostRecentWindow is { } window) Windows.ActivateWindow(window);
        }

        _panels?.Close(); // the command is for the text
        try
        {
            CommandExecutionResult result = await commands.ExecuteAsync(id, path).ConfigureAwait(true);
            _log.LogDebug("Menu command {Id}: {Result}", id, result);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Menu command {Id} failed", id);
        }
    }

    public async void Quit()
    {
        _log.LogInformation("Quit was asked for");
        if (MacDialogs.ShowOpenQuestion())
        {
            _log.LogInformation("Folio stays: a question is open");
            return;
        }

        try
        {
            if (_app is null) MacAppKit.Terminate();
            else await _app.ExitAsync().ConfigureAwait(true); // ShutdownRequested ends the process
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Quitting failed; Folio stays open");
        }
    }

    /// <summary>
    /// The process ends: after Quit or the last window, or because the Dock, a logout or a restart asked for it. The session with the
    /// unsaved text is written either way (hot exit), so nothing here may be left to a later turn of the main thread.
    /// </summary>
    public void OnTerminating()
    {
        if (_ended) return;
        _ended = true;
        _log.LogInformation("Folio is ending");
        Windows?.BeginEnd();
        _settingsWindow?.End(); // writes a number that is still being typed
        _session?.PushNow();
        _notifications?.WithdrawAll();
        Bounded(() => _history?.ShutdownAsync(TimeSpan.FromSeconds(2)) ?? Task.CompletedTask, 4, "local history");
        Bounded(async () =>
        {
            if (Launch is not null) await Launch.DisposeAsync().ConfigureAwait(false);
        }, 2, "the single-copy lock");
        _session?.Dispose();
        _persistence?.Dispose(); // writes what PushNow handed over
        if (_recent?.Flush() == false) _log.LogWarning("The recent list could not be written at the end");
        _app?.Dispose();
        _tabColors?.Dispose(); // writes the last change; the app listens to it until it is gone
        _textInputs?.Dispose();
        _replaceUndo?.Dispose(); // the originals of the last Replace in Files, for Undo until now
        Bounded(() => _latex?.EndAsync() ?? Task.CompletedTask, 5, "LaTeX"); // ends a running compile and a download
        Bounded(() => _servedFiles?.DisposeAsync().AsTask() ?? Task.CompletedTask, 2, "the watch on pictures");
        _monitor?.Dispose();
        _userStyle?.Dispose();
        _theme?.Dispose();
        _recent?.Dispose();
        _settings?.Dispose();
        _runMarker.EndClean();
        _log.LogInformation("Folio ended");
        logging.TryFlush(TimeSpan.FromSeconds(2));
    }

    /// <summary>An exception nothing caught: the unsaved text is written, then the process dies. Any thread.</summary>
    public void OnFatal(Exception? exception)
    {
        _log.LogCritical(exception, "Folio stops because of an unexpected error");
        if (NSThread.IsMain) _session?.PushNow();
        CrashFlushResult? result = _persistence?.Store.FlushForCrash(TimeSpan.FromSeconds(3));
        _log.LogCritical("Unsaved text at the crash: {Outcome}", result?.Outcome);
        logging.TryFlush(TimeSpan.FromSeconds(2));
    }

    /// <summary>The user clicked a notification: the only thing in the Inbox that brings Folio forward.</summary>
    private async void OnNotificationClicked(object? sender, InboxToastActivatedEventArgs e)
    {
        try
        {
            await _ready.Task.ConfigureAwait(true);
            if (_app?.ShowInboxItem(e.SessionId, e.ItemId) is { } window) Windows.ActivateWindow(window);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Opening the Inbox for a notification failed");
        }
    }

    private static string ReadBuildId(string webRoot)
    {
        string path = Path.Combine(webRoot, "folio-build-id.txt");
        NSData file = NSData.FromFile(path) ?? throw new FileNotFoundException("The app has no build id.", path);
        return System.Text.Encoding.UTF8.GetString(file.ToArray()).Trim();
    }

    private async Task StartWindowsAsync(EditorHostContext context, MacDialogs dialogs, Task<SessionRestoreResult> previousSession)
    {
        AppViewModel app = _app!;
        SessionRestoreReport restored = SessionRestoreReport.Empty;
        try
        {
            string webRoot = Path.Combine(NSBundle.MainBundle.ResourcePath!, "web");
            WebKit.WKContentRuleList networkBlock = await EditorPages.CompileNetworkBlockAsync().ConfigureAwait(true);
            Windows.Editors = new EditorPages
            {
                WebRoot = webRoot,
                BuildId = ReadBuildId(webRoot),
                Private = paths.IsOverridden,
                NetworkBlock = networkBlock,
                UserWeb = new UserContentWeb(networkBlock, logging.LoggerFactory.CreateLogger("Folio.HtmlView")),
                Context = context,
                Commands = app.Commands,
                Dialogs = dialogs,
                Dispatcher = _dispatcher,
                Log = logging.LoggerFactory.CreateLogger("Folio.Editor"),
            };
            app.AttachPrinting(new MacDocumentPrinter(Windows.Editors.UserWeb, () => Windows.FrontWindow, logging.LoggerFactory.CreateLogger("Folio.Print")));
        }
        catch (Exception ex)
        {
            _log.LogCritical(ex, "The editor pages cannot be used");
            await dialogs.ShowErrorAsync("Folio cannot start", "The editor could not be set up: " + ex.Message).ConfigureAwait(true);
            MacAppKit.Terminate();
            return;
        }

        try
        {
            restored = await _session!.RestoreAsync(await previousSession.ConfigureAwait(true), []).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Session restore failed; starting without the previous session");
            _persistence!.CompleteRestore();
            _session!.Start();
        }

        string[] files = [.. startFiles, .. _openedEarly];
        if (app.Windows.Count == 0) app.NewWindow();
        Windows.EndStart();
        _ready.TrySetResult();
        if (files.Length > 0) await OpenAsync(files).ConfigureAwait(true);
        Watch(_settings!.StartWatching, "the settings file");
        Watch(_userStyle!.StartWatching, "the preview stylesheet");
        await _session!.ShowNoticesAsync(restored).ConfigureAwait(true);
        _history!.RequestMaintenance();
        _latex!.StartPruning();
    }

    private void Watch(Action start, string what)
    {
        try
        {
            start();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "Watching {What} could not start; edits by other programs apply after a restart", what);
        }
    }

    private async Task OpenAsync(IReadOnlyList<string> files)
    {
        try
        {
            await _app!.OpenPathsAsync(files, newWindow: false).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Opening files failed");
        }
    }

    private void Bounded(Func<Task> work, int seconds, string what)
    {
        try
        {
            if (!Task.Run(work).Wait(TimeSpan.FromSeconds(seconds))) _log.LogWarning("At the end, {What} took too long", what);
        }
        catch (AggregateException ex)
        {
            _log.LogWarning(ex, "At the end, {What} failed", what);
        }
    }

    private static ThemeInfo ThemeOf(ThemeVariant variant) => new()
    {
        Mode = variant == ThemeVariant.Dark ? WireThemeMode.Dark : WireThemeMode.Light,
        Accent = "#0078d4",
        ReducedMotion = MacThemeService.ReduceMotion,
    };
}
