using System.IO;
using System.Windows;
using System.Windows.Threading;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.WebHost;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Folio.Core.Logging;
using Folio.Core.Paths;
using Folio.Core.Preview;
using Folio.Core.Recent;
using Folio.Core.Settings;
using Folio.ViewModels;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Session;
using Folio.ViewModels.Updates;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf;

/// <summary>
/// The primary instance's lifetime (ADR 0070): builds the Core services, the shell seams and the
/// <see cref="AppViewModel"/>, opens the command-line targets, serves open requests from later launches on the UI
/// thread, completes <c>--wait</c> requests, and shuts down in order (waits, pipe server, recents, settings).
/// </summary>
internal sealed class PrimaryShell
{
    private readonly AppPaths _paths;
    private readonly FolioLogging _logging;
    private readonly ILogger _log;
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Guards _shuttingDown against _requestsInFlight, so the background primary's idle exit (ADR 0150) never shuts down
    // while an accepted request is on its way to the UI thread.
    private readonly Lock _gate = new();
    private int _requestsInFlight;

    private App? _application;
    private AppViewModel? _appViewModel;
    private WpfUiDispatcher? _dispatcher;
    private DialogService? _dialogs;
    private WaitTracker? _waits;
    private ShellSession? _session;
    private volatile bool _shuttingDown;
    private DispatcherTimer? _idleExit;
    private UpdateCoordinator? _startupUpdateCheck;
    private SettingsStore? _settings;
    private Folio.Core.Integration.WelcomeInstallInfo? _firstRunInstall;
    private Automation.AutomationHost? _automation;
    private readonly CrashHandler _crash;
    private readonly Folio.Core.Diagnostics.RunMarker _runMarker;
    private Folio.Core.Diagnostics.UncleanExit? _previousRun;
    private bool _showingUiError;

    /// <summary>
    /// How long a background primary (<c>--background-primary</c>, ADR 0150) waits for its first window before it
    /// exits. The <c>--wait</c> launch that started it normally forwards within a second; this only ends a primary
    /// whose launcher went away (Ctrl+C, killed) before forwarding, so no invisible Folio is left running.
    /// </summary>
    internal static TimeSpan BackgroundIdleTimeout { get; } = TimeSpan.FromSeconds(60);

    public PrimaryShell(AppPaths paths, FolioLogging logging, ILogger log, CrashHandler crash)
    {
        _paths = paths;
        _logging = logging;
        _log = log;
        _crash = crash;
        _runMarker = new Folio.Core.Diagnostics.RunMarker(paths);
    }

    /// <summary>
    /// <see cref="OpenRequestHandler"/> for the pipe server (thread pool). Waits until the shell is up, then hands
    /// the request to the UI thread and returns: the request is accepted once it is queued there. Opening runs on
    /// afterwards, so an error dialog for one path never delays the acknowledgement.
    /// </summary>
    public async Task HandleOpenRequestAsync(OpenRequest request, CancellationToken cancellationToken)
    {
        await _ready.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        bool refuse;
        lock (_gate)
        {
            refuse = _shuttingDown;
            if (!refuse)
            {
                _requestsInFlight++;
            }
        }

        if (refuse)
        {
            // Accepting now would open nothing. Hold the request until the server's shutdown cancels it; the client
            // then gets "shutting down" (exit 3: nothing opened, launching again starts a new primary).
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
        }

        _log.LogInformation(
            "Open request {RequestId} from pid {Pid}: {Count} targets, newWindow {NewWindow}, wait {Wait}",
            request.RequestId, request.ClientProcessId, request.Targets.Count, request.NewWindow, request.Wait);
        await _dispatcher!.InvokeAsync(() =>
        {
            // A launch of Folio is the person's own action: a quiet start (folio-cat) ends here, so the request's window
            // comes forward as on any launch (the launching process allowed it with AllowSetForegroundWindow).
            Services.ShellActivation.EndQuietStart("Folio was launched");

            // ProcessRequestAsync creates or picks its window before its first await, so once it returns here the
            // request has a window and the idle exit will not fire.
            _ = ProcessRequestAsync(request);
            lock (_gate)
            {
                _requestsInFlight--;
            }
        }).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private void LogUserStyle(UserStyleSnapshot style)
    {
        if (style.Message is not null)
        {
            _log.LogWarning("Preview stylesheet: {Message}", style.Message);
        }
    }

    /// <summary>Runs the WPF application on this (STA) thread until the last window closes. Returns the exit code.</summary>
    /// <param name="updates">The updater (ADR 0700); "Check for Updates" explains why it is unavailable in dev and test runs.</param>
    /// <param name="automation">The <c>--automation</c> host (ADR 0110), or null.</param>
    /// <param name="display">The display commands of <c>folio mcp</c> (ADR 0711), or null.</param>
    /// <param name="install">What was installed (ADR 0731): the install, or null when there is none (dev and test builds).</param>
    /// <param name="firstRun">The first run after Setup: once the windows are up, show the first-run notice and open Getting Started (ADR 0731 amendment).</param>
    public int Run(
        InstanceLaunch launch,
        LaunchOptions options,
        IUpdateService updates,
        Automation.AutomationHost? automation = null,
        Display.DisplayHost? display = null,
        Folio.Core.Integration.WelcomeInstallInfo? install = null,
        bool firstRun = false,
        Folio.Core.SessionBridge.InboxHostBridge? inbox = null,
        OpenRequests.OpenRequestHostBridge? openRequests = null)
    {
        _firstRunInstall = firstRun ? install : null;
        _automation = automation;
        using var settings = new SettingsStore(_paths, new SettingsStoreOptions
        {
            SubscriberFailed = ex => _log.LogError(ex, "A settings subscriber failed"),
        });
        _settings = settings;
        foreach (SettingsDiagnostic diagnostic in settings.Diagnostics)
        {
            _log.LogWarning("Settings: {Diagnostic}", diagnostic);
        }

        // ADR 0838 addendum (folio-q81.4): once per start, in the primary only, turn the old autoReloadWhenClean into watchMode.default.
        // A file that cannot be read or written stays as it is; one line is logged and nothing retries.
        SettingsUpdateResult watchModeMigration = settings.MigrateLegacyWatchMode();
        if (!watchModeMigration.Success)
        {
            _log.LogWarning("Settings: watchMode.default was not written from autoReloadWhenClean: {Reason}", watchModeMigration.Error);
        }

        // The association toggles and the PATH choice reach the registry only in an installed copy run normally (ADR 0724, 0731).
        using Folio.Core.Integration.ShellIntegrationFollower? associations = Integration.ShellIntegrationStartup.StartFollower(
            settings, _paths, options.Automation, _logging.LoggerFactory.CreateLogger("Folio.Integration"));

        using var recent = new RecentStore(_paths, new RecentStoreOptions
        {
            BackgroundFailure = ex => _log.LogWarning(ex, "Recent list background write failed"),
        });

        // Folder and project tab color rules (folio-7s4, ADR 0823); disposed after the app view model, which listens to it.
        using var tabColors = new Folio.Core.TabColors.TabColorStore(_paths, new Folio.Core.TabColors.TabColorStoreOptions
        {
            BackgroundFailure = ex => _log.LogWarning(ex, "Tab color rules background write failed"),
        });
        foreach (Folio.Core.TabColors.TabColorDiagnostic diagnostic in tabColors.Diagnostics)
        {
            _log.LogWarning("Tab colors: {Diagnostic}", diagnostic);
        }

        // Starts reading the previous session now; windows are created from it in StartAsync (ADR 0100).
        using var session = new ShellSession(_paths, settings, _logging.LoggerFactory);
        _session = session;

        // Crash handling (ADR 0800): did the previous primary of this data directory end without exiting? Then mark this run.
        _previousRun = _runMarker.Begin(Environment.ProcessId, Program.Version, DateTimeOffset.Now);
        if (_runMarker.WriteProblem is { } markerProblem)
        {
            _log.LogWarning("The run marker could not be written; a crash of this run will not be noticed at the next start: {Problem}", markerProblem);
        }

        if (_previousRun is { } previous)
        {
            _log.LogWarning(
                "The previous Folio (pid {Pid}, {Version}, started {Started}) did not exit cleanly; crash report {HasReport}",
                previous.ProcessId, previous.Version, previous.StartedAt, previous.CrashReportPath is not null);
        }

        _crash.SessionFlush = timeout => session.FlushForCrash(timeout, _application?.Dispatcher);

        // A primary folio mcp started for a display command (folio-cat, ADR 0714 amendment): nothing it shows takes the
        // foreground until the person activates Folio. Begun before any window exists. No-activate mode is stricter already.
        if (options.QuietStart && !Services.ShellActivation.NoActivate)
        {
            var quietStart = new Services.QuietStart();
            Services.ShellActivation.BeginQuietStart(
                quietStart,
                _paths.IsOverridden ? Environment.GetEnvironmentVariable(TestMonitor.EnvironmentVariable) : null);
            _log.LogInformation("Quiet start: started for a display command; no window is activated until the person activates Folio");
            _ = quietStart.Ended.ContinueWith(
                ended => _log.LogInformation("Quiet start ended: {Reason}", ended.Result),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        UiThreadPriority.ApplyToCurrentThread(); // ahead of WebView2's renderer threads on few cores (ADR 0135)
        var application = new App();
        application.InitializeComponent();
        application.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        application.DispatcherUnhandledException += OnDispatcherUnhandledException;
        _application = application;

        _dispatcher = new WpfUiDispatcher(application.Dispatcher);
        using var theme = new ThemeService(settings, _dispatcher, _logging.LoggerFactory.CreateLogger("Folio.Theme"));
        theme.ApplyToApplication();
        application.ReportMissingThemeResources(_log);

        var windowManager = new WindowManager(_logging.LoggerFactory.CreateLogger("Folio.Window"));
        _dialogs = new DialogService(() => windowManager.MostRecentWindow);
        var clipboard = new WpfClipboard();

        // The app's one change monitor (SPEC 5.4, ADR 0348). Declared before the app view model so it is disposed after it:
        // tabs drop their watches first.
        using var changeMonitor = new Folio.Core.Watching.FileChangeMonitor(log: _logging.LoggerFactory.CreateLogger("Folio.Watching"));
        // Originals kept for Undo Replace in Files (ADR 0825): deleted when Folio closes (declared first, so disposed last).
        using var replaceUndo = new Folio.Core.Search.ReplaceUndoStore(_paths.ReplaceInFilesUndoDirectory);
        using var appViewModel = new AppViewModel(_dialogs, _dispatcher, clipboard, theme, windowManager, recent);
        // Versions another program wrote while Folio saved the same file, when local history does not hold them (ADR 0853).
        var keptVersions = new Folio.Core.Documents.KeptVersionStore(_paths.KeptVersionsDirectory);
        replaceUndo.KeptVersions = keptVersions;
        appViewModel.AttachReplaceUndoStore(replaceUndo);
        appViewModel.AttachKeptVersions(keptVersions);
        appViewModel.TextInputEditing = new Shell.WpfTextInputEditing(); // Edit menu on the shell's text boxes (ADR 0851)
        appViewModel.CharacterTypedBy = Input.KeyboardLayoutText.CharacterTypedBy; // AltGr warning of the Keyboard page (ADR 0866)
        appViewModel.Commands.ShortcutsChanged += (_, _) =>
        {
            foreach (Folio.ViewModels.Commands.ShortcutProblem problem in appViewModel.Commands.Shortcuts.Problems)
            {
                // Not the message: it quotes the file.
                _log.LogWarning("keyboard.shortcuts: the entry for {CommandId} does not apply as written; the Keyboard settings page says why", problem.CommandId);
            }
        };
        windowManager.Attach(appViewModel);
        appViewModel.AttachTabColors(tabColors);
        appViewModel.AttachSettings(settings, new Settings.SettingsWindowPresenter(() => windowManager.MostRecentWindow, new Folio.Core.Session.WindowPlacementStore(_paths)));
        appViewModel.DescribeSettingsWindow( // ADR 0808: Windows integration applies only where the follower runs (installed copies)
            windowsIntegrationApplies: associations is not null,
            version: Program.Version,
            stylesheetPath: Path.Combine(_paths.StylesDirectory, UserStyleStore.FileName));

        // Interface size (folio-4x5.16, ADR 0734): display.interfaceScale times the Windows text size, applied to every Folio
        // window before the first one opens and followed live.
        using var textScale = new WindowsTextScale(_dispatcher, _logging.LoggerFactory.CreateLogger("Folio.Display"));
        using var displayScale = new Folio.ViewModels.Display.DisplayScale(settings, textScale);
        appViewModel.AttachDisplayScale(displayScale);
        Display.InterfaceScaling.SetScale(displayScale.InterfaceScale);
        _log.LogInformation("Interface scale {Scale} (Windows text size {TextScale})", displayScale.InterfaceScale, displayScale.WindowsTextScale);
        displayScale.Changed += (_, _) => _dispatcher.Post(() => Display.InterfaceScaling.SetScale(displayScale.InterfaceScale));
        // "Make Folio the default" (ADR 0735): installed copies (and the test hook) only. The offer itself comes after the session's
        // windows (StartAsync).
        if (Integration.DefaultAppStartup.Create(settings, _paths, options.Automation, _dispatcher, _logging.LoggerFactory.CreateLogger("Folio.Integration")) is { } defaultApp)
        {
            appViewModel.AttachDefaultApp(defaultApp);
            application.Activated += (_, _) => defaultApp.OnAppActivated(); // the user coming back from Windows Settings
        }

        appViewModel.AttachChangeMonitor(changeMonitor, _logging.LoggerFactory.CreateLogger("Folio.ExternalChanges"));
        // Local history (ADR 0833): open tabs' versions (at open, external writes, saves) queued off the UI thread into
        // <LocalRoot>\History, following the history.* settings live. Shut down (bounded) after the last window closes.
        var historyStore = Folio.Core.History.HistoryStore.For(
            _paths, Folio.Core.History.HistoryOptions.FromSettings(settings.Current.History), loggerFactory: _logging.LoggerFactory);
        var historyRecorder = new Folio.Core.History.HistoryRecorder(historyStore, log: _logging.LoggerFactory.CreateLogger("Folio.History"));
        appViewModel.AttachHistory(historyRecorder, _logging.LoggerFactory.CreateLogger("Folio.History"));
        // Review comments (ADR 0869): in <data>\comments, shared with "folio mcp" processes; the change monitor above follows that folder.
        appViewModel.AttachComments(
            Folio.Core.Comments.CommentStore.For(_paths, loggerFactory: _logging.LoggerFactory), _logging.LoggerFactory.CreateLogger("Folio.Comments"));
        // Git status and changes since the last commit (ADR 0873): reads the repositories of open files and folders; starts no program.
        appViewModel.AttachGit(log: _logging.LoggerFactory.CreateLogger("Folio.Git"));
        // Issue ids (ADR 0880); an Eponine server's lists (ADR 0882) are asked for only when that source is chosen and connected.
        appViewModel.AttachIssues(Services.ProtectedSecrets.In(_paths.SecretsDirectory), _paths.IssueListsDirectory, _logging.LoggerFactory.CreateLogger("Folio.Issues"));
        var workspaceShell = new Services.WorkspaceShellService(() => windowManager.MostRecentWindow);
        appViewModel.AttachWorkspaceServices(workspaceShell, Folio.Core.Workspace.ShellRecycleBin.Instance);
        // The notice after a crash or an editor restart (ADR 0800); shows the crash report or the log in File Explorer.
        appViewModel.AttachRecoveryNotice(new RecoveryNoticeViewModel(workspaceShell.RevealInExplorer, _paths.LogsDirectory));
        if (_paths.IsOverridden && Environment.GetEnvironmentVariable(Services.TestCrashCommands.EnvironmentVariable) == "1")
        {
            // Test-only crash triggers (ADR 0800): never with the real data directory.
            Services.TestCrashCommands.Register(appViewModel, application.Dispatcher, _log);
        }
        appViewModel.AttachCommandPalette(new CommandPalette.CommandPaletteWindowPresenter(
            () => windowManager.MostRecentWindow, _logging.LoggerFactory.CreateLogger("Folio.CommandPalette")));
        appViewModel.AttachTabColorDialog(new TabColors.TabColorDialogPresenter(() => windowManager.MostRecentWindow));
        appViewModel.AttachQuickOpen(new QuickOpen.QuickOpenWindowPresenter(
            () => windowManager.MostRecentWindow, _logging.LoggerFactory.CreateLogger("Folio.QuickOpen")));

        // Remote chart and map data (ADR 0310): used only for documents whose remote content is allowed, public addresses only.
        using var remoteData = new Folio.Core.Preview.RemoteDataFetcher(Folio.Core.Net.RemoteAddressGuard.ForSystem());

        // LaTeX (SPEC 5.5; folio-7kw.2, folio-7kw.4, ADR 0202, 0203): Tectonic in Folio's cache, downloaded only after the user's
        // yes in a PDF view (LatexEngineViewModel); compiles into Folio-owned build folders. Nothing runs until a .tex tab shows
        // its rendered view.
        using var latexHttp = new System.Net.Http.HttpClient { Timeout = Timeout.InfiniteTimeSpan }; // the installer's stall timeout guards the transfer
        var tectonicLayout = Folio.Core.Latex.TectonicLayout.From(_paths);
        var tectonic = new Folio.Core.Latex.TectonicInstaller(tectonicLayout, latexHttp, loggerFactory: _logging.LoggerFactory);
        var latexCompiler = new Folio.Core.Latex.TectonicCompiler(tectonic, tectonicLayout, loggerFactory: _logging.LoggerFactory);
        var latexBuilds = new Folio.Core.Latex.LatexBuildService(latexCompiler, loggerFactory: _logging.LoggerFactory);
        // Old build folders go at startup, after the first paint (ADR 0829): never one an open tab or a running compile uses.
        var latexPruner = new Folio.Core.Latex.LatexBuildFolderPruner(
            tectonicLayout, () => latexBuilds.OpenRootPaths().Select(latexCompiler.BuildDirectoryFor), loggerFactory: _logging.LoggerFactory);
        using var latexBuildsLifetime = new DisposeAtExit(latexBuilds); // cancels running compiles and kills their processes
        using var latexEngine = new Folio.ViewModels.Latex.LatexEngineViewModel(tectonic, _dispatcher, _logging.LoggerFactory.CreateLogger("Folio.Latex"));

        // Editors (ADR 0130): one shared WebView2 environment, created when idle after the first window rendered;
        // each tab's editor is created when the tab is first shown.
        // Files a rendered HTML page loaded (folio-7kw.9, ADR 0402 addendum) or a chart read (folio-dw5, ADR 0310 addendum): their folders watched by stamps, apart from the documents' monitor.
        var servedFiles = new Folio.Core.Preview.FolderEntryWatcher(log: _logging.LoggerFactory.CreateLogger("Folio.ServedFiles"));
        using var servedFilesLifetime = new DisposeAtExit(servedFiles);
        // The one launcher of web links: the editor's preview links and the Inbox's address buttons (ADR 0232, 0844).
        var externalLauncher = new Services.ShellExternalLauncher(_logging.LoggerFactory.CreateLogger("Folio.Links"));
        var editorContext = new EditorHostContext(EditorHostService.CurrentTheme(theme.Current), settings.Current, appViewModel.Commands, clipboard: clipboard, holdTyping: true)
        {
            ServedFiles = servedFiles,
            Latex = new Folio.ViewModels.Latex.LatexServices(latexEngine, latexBuilds),
            // Preview links (ADR 0232): web links to the system browser or mail client, local links into Folio.
            ExternalLauncher = externalLauncher,
            // A link of an HTML document or LaTeX PDF leaves Folio only after the user agreed (ADR 0857).
            LinkConsent = new ExternalLinkConsent(
                new Services.ExternalLinkPrompt(() => windowManager.MostRecentWindow),
                site => ExternalLinkSites.Remember(settings, site)),
            LinkOpener = appViewModel,
            RemoteData = remoteData,
            RemoteImages = WebHost.RemoteContentProxies.Images, // the HTML export embeds allowed remote images (ADR 0601)
        };
        theme.Changed += (_, variant) => editorContext.UpdateTheme(EditorHostService.CurrentTheme(variant));
        theme.SystemAppearanceChanged += (_, _) => editorContext.UpdateTheme(EditorHostService.CurrentTheme(theme.Current)); // a contrast theme or accent colour (ADR 0879)
        settings.Changed += (_, e) => editorContext.UpdateSettings(e.NewSettings);
        editorContext.UpdateInterfaceScale(displayScale.InterfaceScale); // the pages draw their own bars at it (ADR 0734)
        displayScale.Changed += (_, _) => editorContext.UpdateInterfaceScale(displayScale.InterfaceScale);

        // The user's preview stylesheet (ADR 0271): read now so the first page's hello carries it, then followed live.
        using var userStyle = new UserStyleStore(_paths, new UserStyleStoreOptions
        {
            SubscriberFailed = ex => _log.LogError(ex, "A preview stylesheet subscriber failed"),
        });
        LogUserStyle(userStyle.Current);
        editorContext.UpdateUserStyle(userStyle.Current);
        userStyle.Changed += (_, style) =>
        {
            LogUserStyle(style);
            editorContext.UpdateUserStyle(style);
        };
        var webEnvironment = new AppWebEnvironment(_paths);
        // Rendered HTML documents (SPEC 5.6, ADR 0400): a separate environment, user data folder and WebView2 thread, created
        // when the first HTML view needs it. Like the app's environment it lives as long as the process (background thread).
        var userContentEnvironment = new UserContentWebEnvironment(_paths);
        // Export to PDF and Print (ADR 0611): the export document is laid out in a hidden view of that same environment.
        appViewModel.AttachPrinting(new WebHost.WebViewDocumentPrinter(userContentEnvironment, _logging.LoggerFactory.CreateLogger("Folio.Print")));
        // Export of HTML documents (ADR 0630): remote files only through the host's public-address fetcher (ADR 0407), GET only.
        appViewModel.AttachHtmlDocumentRemoteFetcher((request, ct) => WebHost.RemoteContentProxies.Images.FetchAsync(request, ct));
        windowManager.Editors = new EditorHostService(
            webEnvironment, editorContext, appViewModel.Commands, _dialogs, _dispatcher, _logging.LoggerFactory,
            new EditorHostOptions
            {
                MaxLiveEditors = EditorHostOptions.MaxLiveEditorsFromEnvironment(Environment.GetEnvironmentVariable),
                PrewarmSpare = EditorHostOptions.PrewarmSpareFromEnvironment(Environment.GetEnvironmentVariable),
            },
            userContentEnvironment);
        // Crash handling (ADR 0800): the WebView2 version for crash reports, and a notice when an editor came back after its
        // WebView2 process failed (EditorWebView rebuilds it from Core's text).
        _crash.WebView2Version = () => webEnvironment.LastCreation?.BrowserVersion;
        windowManager.Editors!.EditorRecovered += (_, _) => _dispatcher.Post(
            () => appViewModel.RecoveryNotice?.ShowEditorRestarted(_logging.CurrentLogFile));
        session.CurrentLogFile = () => _logging.CurrentLogFile;
        SessionCoordinator sessionCoordinator = session.Attach(appViewModel, _dispatcher);
        // Windows sign-out, restart and shutdown (ADR 0856): the session with the unsaved text is written before WPF shuts Folio down,
        // or the end is held with a reason when some text is not protected.
        application.SessionEnding += new Services.SessionEndHandler(
            new Services.SessionEndActions(
                sessionCoordinator.DrainForSessionEndAsync,
                sessionCoordinator.DecideSessionEnd,
                () => sessionCoordinator.IsExiting,
                () => appViewModel.ExitAsync(),
                () => windowManager.MostRecentWindow,
                () =>
                {
                    _shuttingDown = true; // no new open requests
                    _runMarker.EndClean(); // Windows may end the process before it gets there; this is not a crash
                }),
            _logging.LoggerFactory.CreateLogger("Folio.Session")).OnSessionEnding;
        UpdateCoordinator updateCoordinator = appViewModel.AttachUpdates(updates, _logging.LoggerFactory.CreateLogger("Folio.Updates"));
        // Release notes (ADR 0822): shown with the Markdown view in a read-only tab, before an update (from the feed) and after it
        // (the copy that ships with this build). The release page opens in the system browser.
        appViewModel.AttachReleaseNotes(
            new ReleaseNotesViewer(
                new Folio.Core.Updates.ReleaseNotesFiles(_paths, AppContext.BaseDirectory),
                async path => await appViewModel.OpenPathsAsync([path], newWindow: false).ConfigureAwait(true),
                new Uri(Folio.Core.Updates.UpdateFeed.DefaultRepositoryUrl),
                Program.Version),
            editorContext.ExternalLauncher);
        // The help that ships beside Folio.exe in docs\ (folio-tdo): User Guide (F1) and Getting Started, shown from a read-only
        // copy in the cache so a save can never reach the install folder.
        appViewModel.AttachHelp(new Folio.ViewModels.Help.HelpViewer(
            new Folio.Core.Help.HelpDocuments(_paths, AppContext.BaseDirectory),
            async path => await appViewModel.OpenPathsAsync([path], newWindow: false).ConfigureAwait(true)));
        // The opt-in check after startup (ADR 0702): off by default, never for a --wait background primary.
        _startupUpdateCheck = options.BackgroundPrimary || !Folio.Core.Updates.UpdatePolicy.ShouldCheckAtStartup(updates.Availability, settings.Current.Updates.CheckOnStartup)
            ? null
            : updateCoordinator;
        _appViewModel = appViewModel;
        _waits = new WaitTracker(appViewModel, _dispatcher, _log);
        appViewModel.ShutdownRequested += (_, _) => BeginShutdown();
        automation?.Attach(appViewModel, windowManager, theme, application.Dispatcher);
        display?.Attach(appViewModel, windowManager, application.Dispatcher, _ready.Task); // commands run once the session is restored
        Notifications.LazyToastPresenter? toasts = null;
        Notifications.InboxToastActivation? toastActivation = null;
        // A session that asks to connect while the connector is off (ADR 0844 amendment), or an MCP session that asks to see
        // screenshots (ADR 0715 amendment), flashes the most recently active window's taskbar button, never activating it.
        var attention = new TaskbarAttention(() => appViewModel.MostRecentWindow is { } recent ? windowManager.FindView(recent) : null);
        // Both prompts share the one flash: it runs while either waits (folio-ddc).
        var sharedAttention = new Folio.ViewModels.Shell.TaskbarAttentionCoordinator(attention);
        if (display is not null)
        {
            // Before AttachInbox, so the Inbox badge counts screenshot questions too.
            appViewModel.AttachScreenshotConsent(display.Consent, sharedAttention.CreateOwner());
        }

        if (inbox is not null)
        {
            // Toasts for high-priority items (folio-ltg.10, ADR 0844 q53): installed copies only, with the app id Velopack's installer
            // put on the Start menu shortcut and set for this process. A click comes in like a launch of Folio.
            (toasts, toastActivation) = CreateToasts(appViewModel);
            // The Inbox of Claude sessions (ADR 0840 decision 7, ADR 0844): one model for every window's panel, answers kept 30 days
            // in the data folder. AttachInbox decides the pipe's gate from connections.claudeSessions (off by default) and follows it;
            // hellos that arrived meanwhile were waiting for both.
            var inboxModel = new Folio.ViewModels.Inbox.InboxViewModel(_dispatcher, Folio.Core.SessionBridge.InboxHistoryStore.For(_paths));
            // The Open and Copy buttons of the addresses and snippets in an item (ADR 0844 decision 2): only a click of the person's runs them.
            inboxModel.AttachShell(externalLauncher, clipboard);
            // No toast while a Folio window is the foreground window: the person is in Folio, where the badge shows the item.
            appViewModel.AttachInbox(inboxModel, inbox.Gate, toasts, sharedAttention.CreateOwner(), isFolioForeground: IsFolioForeground);
            inbox.Attach(inboxModel);
        }

        openRequests?.Attach(appViewModel.AttachOpenRequests(
            new Folio.Core.OpenRequests.WindowsProjectDisk(), sharedAttention.CreateOwner(), IsFolioForeground));

        try
        {
            userStyle.StartWatching();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "Preview stylesheet watching could not start; edits apply after restart");
        }

        try
        {
            settings.StartWatching();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "Settings file watching could not start; external edits apply after restart");
        }

        using var pruneCancel = new CancellationTokenSource();
        Task<int> prune = Task.FromResult(0);
        Task latexPrune = Task.CompletedTask;
        JumpListService? jumpList = null;
        application.Startup += (_, _) =>
        {
            webEnvironment.PrewarmWhenIdle(application.Dispatcher);
            _ = StartAsync(options);
            // ADR 0182: after the window had its first chance to paint, off the UI thread.
            _ = application.Dispatcher.InvokeAsync(
                () =>
                {
                    prune = RecentPruner.StartAsync(recent, _logging.LoggerFactory.CreateLogger("Folio.Recent"), pruneCancel.Token);
                    latexPrune = latexPruner.StartAsync(pruneCancel.Token); // thread pool; never faults
                    historyRecorder.RequestMaintenance(); // ADR 0833: trim and collect on the recorder's worker, never on this thread
                    // ADR 0816: page the framework images in on a background thread, so a cold machine's first use of a
                    // panel or dialog does not wait on disk reads of WPF code on the UI thread.
                    _ = FrameworkImageWarmup.StartAsync().ContinueWith(
                        t =>
                        {
                            if (t.IsFaulted)
                            {
                                _log.LogWarning(t.Exception, "Framework image warm-up failed");
                            }
                            else
                            {
                                _log.LogInformation(
                                    "Framework images warmed: {Count} images, {Megabytes} MB in {Elapsed} ms",
                                    t.Result.Modules.Count, t.Result.Bytes / (1024 * 1024), (long)t.Result.Elapsed.TotalMilliseconds);
                            }
                        },
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default);
                    // ADR 0184: never with an overridden data directory (tests, Folio.Snap, --data-dir): the jump list belongs
                    // to the user's Folio taskbar button, and a run on temporary data must not write into it.
                    if (!_paths.IsOverridden && Environment.ProcessPath is { } exePath)
                    {
                        jumpList = new JumpListService(
                            recent,
                            new WpfJumpListSink(application, exePath),
                            action => application.Dispatcher.BeginInvoke(action, DispatcherPriority.Background),
                            _logging.LoggerFactory.CreateLogger("Folio.JumpList"));
                        jumpList.Start();
                    }
                },
                DispatcherPriority.ApplicationIdle);
        };
        int exitCode = application.Run();
        jumpList?.Dispose();
        toastActivation?.Dispose();
        toasts?.Dispose(); // takes Folio's toasts back: a click after exit could not reach Folio
        pruneCancel.Cancel();
        prune.Wait(TimeSpan.FromSeconds(5)); // never faults; bounded so a stuck check cannot hold up exit
        latexPrune.Wait(TimeSpan.FromSeconds(5)); // never faults; stops between folders once cancelled
        // History (ADR 0833): maintenance is cancelled at once; queued versions get up to 3 s, then at most 2 s more. Never throws.
        historyRecorder.ShutdownAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();

        _shuttingDown = true;
        _log.LogInformation("Shutting down (exit code {Code})", exitCode);
        // Order matters: the server first (pending --wait clients get "completed" or "shutting down"), then state.
        launch.DisposeAsync().AsTask().GetAwaiter().GetResult();
        if (!recent.Flush())
        {
            _log.LogWarning("The recent list could not be written at shutdown");
        }

        _logging.FlushAsync().GetAwaiter().GetResult();
        return exitCode;
    }

    private async Task StartAsync(LaunchOptions options)
    {
        await StartWindowsAsync(options).ConfigureAwait(true);
        if (_firstRunInstall is { } install)
        {
            // First run after Setup (ADR 0731 amendment): a notice that takes no focus and Getting Started in a tab of the most
            // recent window, so it runs after the session's and the command line's windows exist (and, in an automation run,
            // after Folio.Snap's window: it is opened over the pipe after start-up). Before the What's new check, so a reinstall
            // over an older data folder shows this notice rather than that one. Nothing waits for the person: the startup
            // update check below follows the saved setting.
            try
            {
                if (_automation is { } automation)
                {
                    _log.LogInformation("First run in an automation run: waiting for the first automation window");
                    await automation.FirstWindowOpened.ConfigureAwait(true);
                }

                await ShowFirstRunAsync(install).ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "The first-run notice failed");
            }
        }

        ShowWhatsNewIfUpdated(options);
        if (!options.BackgroundPrimary && _appViewModel!.DefaultApp is { } defaultApp)
        {
            // At most once per run, after the session's windows.
            defaultApp.OfferAtStart();
        }

        if (_startupUpdateCheck is { } updates && _settings!.Current.Updates.CheckOnStartup)
        {
            // After the session, the command-line files and the restore notices: the user sees Folio first. Silent unless an
            // update is found; then the user chooses (nothing is downloaded or applied without that choice).
            try
            {
                await updates.CheckAsync(userInitiated: false).ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "The startup update check failed");
            }
        }
    }

    /// <summary>
    /// The one-time "What's new in Folio {version}" notice on the first start after an update (ADR 0822): a banner under the
    /// menu that takes no focus and blocks nothing, with a button that opens the notes in a tab. The version is recorded at
    /// every start, so the notice never repeats; a fresh install, a dev or test build (no bundled notes) and a downgrade show nothing.
    /// </summary>
    private void ShowWhatsNewIfUpdated(LaunchOptions options)
    {
        try
        {
            AppViewModel app = _appViewModel!;
            var store = new Folio.Core.Updates.LastRunVersionStore(_paths);
            string running = Program.Version;
            string? last = store.Read();
            bool notes = app.CanShowWhatsNew;
            if (!options.BackgroundPrimary
                && Folio.Core.Updates.WhatsNewPolicy.ShouldShow(last, running, notes)
                && app.RecoveryNotice is { } notice
                && notice.ShowWhatsNew(ReleaseNotesViewer.Display(running), () => app.ShowWhatsNewAsync()))
            {
                _log.LogInformation("What's new notice shown: {Last} -> {Running}", last, running);
            }
            else
            {
                _log.LogInformation("What's new notice not shown (last run {Last}, running {Running}, notes bundled {Notes})", last ?? "none", running, notes);
            }

            if (!store.Write(running))
            {
                _log.LogWarning("The running version could not be recorded; the What's new notice may show again");
            }
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "The What's new check failed");
        }
    }

    /// <summary>
    /// The first run after Setup (ADR 0731 amendment, owner 2026-12-20): the one-time notice under the menu (what was installed
    /// for this account, and that nothing in Windows changed; a button to Settings > Windows integration) and Getting Started in
    /// a read-only tab of the most recent window, behind a document that window already shows. Nothing is written to settings
    /// and nothing takes focus.
    /// </summary>
    private async Task ShowFirstRunAsync(Folio.Core.Integration.WelcomeInstallInfo install)
    {
        Folio.ViewModels.Help.FirstRunShown shown = await _appViewModel!.ShowFirstRunAsync(install).ConfigureAwait(true);
        _log.LogInformation(
            "First run: notice shown {Notice}, Getting Started opened {Guide} (selected {Selected}) in window {WindowId} with {Tabs} tabs (simulated install {Simulated})",
            shown.NoticeShown,
            shown.GettingStarted is not null,
            shown.GettingStarted is { } tab && ReferenceEquals(shown.Window.ActiveTab, tab),
            shown.Window.Id.ToString("N"),
            shown.Window.Tabs.Count,
            install.Simulated);
    }

    private async Task StartWindowsAsync(LaunchOptions options)
    {
        AppViewModel app = _appViewModel!;
        try
        {
            // The previous session first: its windows exist before any command-line file opens, so those files go
            // into the restored most recent window (ADR 0100). Open requests from other launches wait on _ready.
            SessionRestoreReport restored = await _session!.RestoreAsync().ConfigureAwait(true);
            if (_previousRun is { } previous)
            {
                // ADR 0800: a calm notice in the windows, not a dialog; the restored text stays unsaved (never written to files).
                app.RecoveryNotice?.ShowUncleanExit(previous, restored.DirtyTabsRestored);
                _log.LogInformation("Recovery after an unclean exit: {Dirty} tabs restored with unsaved changes ({Tabs} tabs in all)", restored.DirtyTabsRestored, restored.TabsRestored);
            }

            if (options.Targets.Count == 0)
            {
                if (options.BackgroundPrimary)
                {
                    // Started for a --wait launch or by folio mcp (ADR 0150): no window of its own; the launch forwards its
                    // files next. Restored windows (if any) are shown as on any start; quietly when folio mcp started it.
                    _ready.TrySetResult();
                    StartIdleExitIfWindowless();
                    if (Services.ShellActivation.CurrentQuietStart is { IsActive: true } quietStart && restored.Notices.Count > 0)
                    {
                        // The notices are for the person: shown when they come to Folio, not behind their back (folio-cat).
                        _log.LogInformation("Quiet start: {Count} restore notices wait until the person activates Folio", restored.Notices.Count);
                        await quietStart.Ended.ConfigureAwait(true);
                    }

                    await _session.ShowNoticesAsync(restored).ConfigureAwait(true);
                    return;
                }

                if (app.Windows.Count == 0 || options.NewWindow)
                {
                    app.NewWindow();
                }

                _ready.TrySetResult();
                await _session.ShowNoticesAsync(restored).ConfigureAwait(true);
                return;
            }

            // OpenTargetsAsync creates the window before its first await, so requests from other launches that
            // arrive while these files load already find a window.
            Task<IReadOnlyCollection<DocumentTabViewModel>> initial = OpenTargetsAsync(options.Targets, options.NewWindow);
            _ready.TrySetResult();
            await initial.ConfigureAwait(true);
            await _session.ShowNoticesAsync(restored).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Opening the command-line targets failed");
            _ready.TrySetResult();
            if (app.Windows.Count == 0 && !options.BackgroundPrimary)
            {
                app.NewWindow();
            }
        }
    }

    /// <summary>
    /// Background primary only (ADR 0150): if no window exists, exit after <see cref="BackgroundIdleTimeout"/> unless a
    /// window has appeared or a request is being delivered by then. Once a window exists, the normal rule applies
    /// (closing the last window exits).
    /// </summary>
    private void StartIdleExitIfWindowless()
    {
        if (_appViewModel!.Windows.Count > 0)
        {
            return;
        }

        _idleExit = new DispatcherTimer(DispatcherPriority.Background, _application!.Dispatcher) { Interval = BackgroundIdleTimeout };
        _idleExit.Tick += (_, _) =>
        {
            if (_appViewModel.Windows.Count > 0)
            {
                _idleExit.Stop();
                return;
            }

            lock (_gate)
            {
                if (_requestsInFlight > 0)
                {
                    return; // tick again later
                }

                _shuttingDown = true;
            }

            _idleExit.Stop();
            _log.LogInformation("Background primary had no window after {Timeout}; exiting", BackgroundIdleTimeout);
            BeginShutdown();
        };
        _idleExit.Start();
    }

    private async Task ProcessRequestAsync(OpenRequest request)
    {
        IReadOnlyCollection<DocumentTabViewModel> tabs = [];
        try
        {
            if (request.Targets.Count == 0)
            {
                // A bare "folio" launch: come to the front (or open a new window with --new-window).
                await ComeForwardAsync(request.NewWindow).ConfigureAwait(true);
            }
            else
            {
                tabs = await OpenTargetsAsync(request.Targets, request.NewWindow).ConfigureAwait(true);
            }
        }
        catch (Exception ex)
        {
            // Never leave a --wait client hanging on a request that failed in the shell; it gets "completed" with
            // whatever did open (possibly nothing). Logged so the failure is visible.
            _log.LogError(ex, "Open request {RequestId} failed", request.RequestId);
        }

        if (request.Wait)
        {
            _waits!.Track(request, tabs);
        }
    }

    /// <summary>A bare launch of Folio, and a toast click: the most recently active window comes forward, or a new one opens
    /// (always with <paramref name="newWindow"/>). UI thread.</summary>
    private async Task ComeForwardAsync(bool newWindow)
    {
        AppViewModel app = _appViewModel!;
        if (newWindow || app.MostRecentWindow is null)
        {
            app.NewWindow();
        }
        else
        {
            await app.OpenPathsAsync([], newWindow: false).ConfigureAwait(true); // activates the most recent window
        }
    }

    /// <summary>
    /// The toast presenter and its click routing (folio-ltg.10), or nulls when this copy shows no toasts (<see
    /// cref="Notifications.ToastAvailability"/>): not installed, portable, or a separate data folder. Logs which.
    /// </summary>
    private (Notifications.LazyToastPresenter?, Notifications.InboxToastActivation?) CreateToasts(AppViewModel app)
    {
        ILogger log = _logging.LoggerFactory.CreateLogger("Folio.Toasts");
        (bool installed, bool portable, string? appId) = Updates.VelopackStartup.ToastIdentity();
        var availability = Notifications.ToastAvailability.Decide(installed, portable, appId, _paths.IsOverridden);
        if (!availability.IsAvailable)
        {
            log.LogInformation("Inbox toasts are off: {Reason}; the Inbox badge and the taskbar overlay remain", availability.Reason);
            return (null, null);
        }

        log.LogInformation("Inbox toasts use the app id {AppId}", appId);
        // Made at the first toast only: while connections.inboxToasts is off (the default, owner answer q54) no WinRT toast call runs.
        var toasts = new Notifications.LazyToastPresenter(() => new Notifications.WindowsToastPresenter(new Notifications.WinRtToastPlatform(appId!), log));
        var activation = new Notifications.InboxToastActivation(toasts, _dispatcher!, async e =>
        {
            if (_shuttingDown)
            {
                return;
            }

            // The click is the person's own action, like launching Folio: the same way forward as a bare launch on the pipe.
            Services.ShellActivation.EndQuietStart("A Folio notification was clicked");
            await ComeForwardAsync(newWindow: false).ConfigureAwait(true);
            app.ShowInboxItem(e.SessionId, e.ItemId);
        }, log);
        return (toasts, activation);
    }

    /// <summary>True while one of Folio's windows (or dialogs) is the active window. UI thread.</summary>
    private static bool IsFolioForeground() =>
        System.Windows.Application.Current?.Windows.OfType<System.Windows.Window>().Any(w => w.IsActive) == true;

    /// <summary>
    /// Opens the targets, stores <c>--line</c> on the tabs for the editor, and returns the tabs that now show them.
    /// A folder target gets the "folders open in a later version" notice from the view models (ADR 0181).
    /// </summary>
    private async Task<IReadOnlyCollection<DocumentTabViewModel>> OpenTargetsAsync(IReadOnlyList<OpenTarget> targets, bool newWindow)
    {
        AppViewModel app = _appViewModel!;
        IReadOnlyList<OpenDocumentResult> results = await app.OpenPathsAsync([.. targets.Select(t => t.Path)], newWindow).ConfigureAwait(true);
        var tabs = new HashSet<DocumentTabViewModel>();
        for (int i = 0; i < results.Count; i++)
        {
            if (results[i].Tab is not { } tab)
            {
                continue;
            }

            tabs.Add(tab);
            if (targets[i].Line is int line)
            {
                // --line needs the editor: a tab that opened (or was) in the rendered view switches to Split (ADR 0733).
                tab.ShowEditorForReveal();
                tab.PendingRevealLine = line;
            }
        }

        return tabs;
    }

    private void BeginShutdown()
    {
        lock (_gate)
        {
            _shuttingDown = true;
        }

        _idleExit?.Stop();
        // Every window is closed at this point, so every --wait request's documents are closed: report them now,
        // before the pipe server stops, so the waiting clients exit 0 rather than 5.
        _waits?.CheckNow();
        _application?.Shutdown(0);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // ADR 0800: one failed action keeps Folio (and the user's unsaved buffers) alive; a storm of them is fatal.
        e.Handled = true;
        if (_crash.RecordUiException(e.Exception))
        {
            _crash.HandleFatal("Dispatcher.UnhandledException (repeated)", e.Exception);
            _crash.UninstallProcessHandlers();
            // The run marker stays, so the next start restores the buffers just written and says Folio closed unexpectedly.
            Environment.Exit(Folio.Core.CommandLine.ExitCodes.InternalError);
            return;
        }

        // The buffers go to disk now, before anything else can fail.
        _session?.FlushAfterUiException();
        if (_showingUiError)
        {
            return; // one message at a time: an exception while the message is open is only logged
        }

        _showingUiError = true;
        try
        {
            string message = "Something went wrong: " + e.Exception.Message + Environment.NewLine + Environment.NewLine +
                "Folio is still running and your unsaved changes are kept. Details were written to the log in " + _paths.LogsDirectory + ".";
            // No MessageBox in no-activate mode or a quiet start: it always activates (ADR 0114, folio-cat, folio-8gx.7).
            Services.ShellActivation.ShowError(null, "Folio", message);
        }
        finally
        {
            _showingUiError = false;
        }
    }

    /// <summary>
    /// Called by <see cref="Program"/> after <see cref="Run"/> returned normally and every store was written: removes the run
    /// marker, so the next start does not report a crash (ADR 0800).
    /// </summary>
    public void CompleteCleanExit()
    {
        if (!_runMarker.EndClean())
        {
            _log.LogWarning("The run marker could not be removed; the next start will report an unexpected close");
        }
    }

    /// <summary>
    /// Disposes an async-disposable service when the shell's run ends (the run is synchronous, like the other services' lifetimes).
    /// On the thread pool, so nothing waits for the UI thread that is blocked here, and bounded so a stuck process cannot hold up
    /// exit (the LaTeX service kills the compiles it started; ADR 0202).
    /// </summary>
    private sealed class DisposeAtExit(IAsyncDisposable service) : IDisposable
    {
        public void Dispose() => Task.Run(async () => await service.DisposeAsync().ConfigureAwait(false)).Wait(TimeSpan.FromSeconds(10));
    }
}
