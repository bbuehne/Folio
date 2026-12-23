using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Logging;
using Folio.ViewModels;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;
using ThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.App.Wpf.WebHost;

/// <summary>Settings of <see cref="EditorHostService"/> (ADR 0130).</summary>
internal sealed record EditorHostOptions
{
    /// <summary>Default live-editor cap: the 8 most recently shown tabs keep their WebView (owner decision q5, 2026-12-09).</summary>
    public const int DefaultMaxLiveEditors = 8;

    /// <summary>Environment variable that overrides <see cref="MaxLiveEditors"/> (1 to 64), for measurements.</summary>
    public const string MaxLiveEditorsVariable = "FOLIO_MAX_LIVE_EDITORS";

    /// <summary>
    /// How many editors keep a WebView. Beyond it the least recently shown hidden editors are disposed (Core keeps the
    /// text) and recreated when their tab is shown again. Shown editors are never disposed, so with more windows than
    /// this the count can exceed it.
    /// </summary>
    public int MaxLiveEditors { get; init; } = DefaultMaxLiveEditors;

    /// <summary>How long a hidden editor stays awake before <c>TrySuspendAsync</c> (ADR 0018, 0091).</summary>
    public TimeSpan SuspendDelay { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long an editor whose tab stays open (moved to another window, evicted) may take to hand its last edits to
    /// Core before it is disposed (<see cref="BridgeSession.DrainAsync"/>, ADR 0141).
    /// </summary>
    public TimeSpan DrainTimeout { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Makes the rule of each new view for loading a crashed page again (ADR 0865).</summary>
    public Func<PageRecovery> NewRecovery { get; init; } = static () => new PageRecovery();

    /// <summary>Build id for hello and the page URL.</summary>
    public string BuildId { get; init; } = BuildInfo.Id;

    /// <summary>Options for each tab's <see cref="BridgeSession"/>.</summary>
    public BridgeSessionOptions Session { get; init; } = new();

    /// <summary>Environment variable that turns the pre-warmed spare off with <c>0</c> (for measurements).</summary>
    public const string SpareVariable = "FOLIO_SPARE_EDITOR";

    /// <summary>
    /// Keep one pre-warmed spare editor (ADR 0018, amended by folio-72m.27): created when idle after an editor rendered,
    /// loaded and handshaken but collapsed and without a document; the next tab shown in its window takes it over.
    /// </summary>
    public bool PrewarmSpare { get; init; } = true;

    /// <summary>True when memory is short: no spare is created, and an existing one is disposed.</summary>
    public Func<bool> IsMemoryLow { get; init; } = SystemMemory.IsLow;

    /// <summary>How often <see cref="IsMemoryLow"/> is checked while a spare exists.</summary>
    public TimeSpan SpareMemoryCheckInterval { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>The cap from <see cref="MaxLiveEditorsVariable"/>, or the default when unset or invalid.</summary>
    public static int MaxLiveEditorsFromEnvironment(Func<string, string?> getVariable) =>
        int.TryParse(getVariable(MaxLiveEditorsVariable), out int value) && value is >= 1 and <= 64 ? value : DefaultMaxLiveEditors;

    /// <summary>False when <see cref="SpareVariable"/> is <c>0</c>; true otherwise.</summary>
    public static bool PrewarmSpareFromEnvironment(Func<string, string?> getVariable) => getVariable(SpareVariable) != "0";
}

/// <summary>
/// Owns every tab's editor (ARCHITECTURE 5.4, ADR 0018, 0090, 0130): one shared <see cref="AppWebEnvironment"/>, an
/// <see cref="EditorWebView"/> + <see cref="BridgeSession"/> per tab created when the tab is first shown, the cap on
/// live editors (least recently shown hidden ones are disposed), and disposal when a tab closes or leaves its window.
/// Also at most one pre-warmed spare (ADR 0018 amendment, folio-72m.27): see <see cref="EditorHostOptions.PrewarmSpare"/>.
/// UI thread only.
/// </summary>
internal sealed class EditorHostService : IAsyncDisposable
{
    private readonly Dictionary<DocumentTabViewModel, TabEditor> _live = [];
    private readonly ILogger _log;
    private readonly ILogger _pageLog;
    private readonly ILogger _htmlLog;
    private readonly ILogger _pdfLog;
    private long _clock;
    private bool _disposed;
    private SpareEditor? _spare;
    private bool _spareScheduled;
    private System.Windows.Threading.DispatcherTimer? _spareMemoryTimer;
    private HtmlViewKeys? _htmlKeys;
    private readonly BlockCaptureSurface _captureSurface;

    public EditorHostService(
        AppWebEnvironment environment,
        EditorHostContext context,
        ICommandRegistry commands,
        IDialogService dialogs,
        IUiDispatcher dispatcher,
        ILoggerFactory loggers,
        EditorHostOptions? options = null,
        UserContentWebEnvironment? userContent = null)
    {
        Environment = environment;
        UserContent = userContent;
        Context = context;
        Commands = commands;
        Dialogs = dialogs;
        Dispatcher = dispatcher;
        Options = options ?? new EditorHostOptions();
        _log = loggers.CreateLogger("Folio.Editor");
        _pageLog = loggers.CreateLogger("Folio.Editor.Page");
        _htmlLog = loggers.CreateLogger("Folio.HtmlView");
        _pdfLog = loggers.CreateLogger("Folio.PdfView");
        // Copy as Rich Text pictures of every block, light theme, off screen (folio-5ct): no WebView until a copy needs it.
        ILogger captureLog = loggers.CreateLogger("Folio.CaptureSurface");
        _captureSurface = new BlockCaptureSurface(
            ct => WebViewCaptureView.CreateAsync(environment, captureLog, Options.BuildId, ct), TimeProvider.System, captureLog);
        Context.ThemeChanged += OnAppStateChanged;
        Context.SettingsChanged += OnAppStateChanged;
        Context.ForwardedShortcutsChanged += OnAppStateChanged;
        Commands.ShortcutsChanged += OnShortcutsChanged;
    }

    public AppWebEnvironment Environment { get; }

    /// <summary>The environment of isolated HTML views (SPEC 5.6, ADR 0400); null when HTML documents get no rendered view (some tests).</summary>
    public UserContentWebEnvironment? UserContent { get; }

    /// <summary>Raised for every lockdown report of an HTML view (security tests); on the user-content WebView2 thread.</summary>
    public event EventHandler<HtmlViewActivity>? HtmlActivity;

    /// <summary>Raised for every report of a PDF view (security tests); on the user-content WebView2 thread.</summary>
    public event EventHandler<PdfViewActivity>? PdfActivity;

    public EditorHostContext Context { get; }

    public ICommandRegistry Commands { get; }

    public IDialogService Dialogs { get; }

    public IUiDispatcher Dispatcher { get; }

    public EditorHostOptions Options { get; }

    /// <summary>Editors that currently hold a WebView.</summary>
    public IReadOnlyCollection<TabEditor> LiveEditors => _live.Values;

    /// <summary>Raised when an editor first reports render-complete: the tab and the time from creation.</summary>
    public event EventHandler<(DocumentTabViewModel Tab, TimeSpan Elapsed)>? EditorRendered;

    /// <summary>
    /// Raised when an editor came back after its WebView2 render or browser process failed (ADR 0800): the page was
    /// reloaded or the WebView recreated, and re-seeded with Core's text. On the app's WebView2 thread.
    /// </summary>
    public event EventHandler<string>? EditorRecovered;

    /// <summary>The pre-warmed spare (no document, collapsed), or null.</summary>
    public EditorWebView? Spare => _spare?.View;

    /// <summary>The window that holds <see cref="Spare"/>, or null.</summary>
    public WindowEditorHost? SpareHost => _spare?.Host;

    /// <summary>How many spares were created and how many of them became a tab's editor (for logs and tests).</summary>
    public (int Created, int Adopted) SpareCounts { get; private set; }

    /// <summary>The live editor of <paramref name="tab"/>, or null.</summary>
    public TabEditor? Find(DocumentTabViewModel tab) => _live.GetValueOrDefault(tab);

    /// <summary>
    /// The editor of <paramref name="tab"/> for <paramref name="host"/>: the existing one, or a new one (an editor that is
    /// still placed in another window is released first, ADR 0130: moves recreate). A new one takes over the spare when
    /// the spare is in <paramref name="host"/>. Marks it most recently shown and enforces the cap.
    /// </summary>
    public TabEditor Acquire(DocumentTabViewModel tab, WindowEditorHost host)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_live.TryGetValue(tab, out TabEditor? existing))
        {
            if (existing.Owner == host)
            {
                existing.LastShown = ++_clock;
                return existing;
            }

            _ = ReleaseAsync(existing, drain: true);
        }

        SpareEditor? spare = TakeSpare(host);
        TabEditor editor = Create(tab, spare);
        editor.LastShown = ++_clock;
        _live[tab] = editor;
        host.Place(editor);
        EnforceCap();
        _ = InitializeAsync(editor, spare?.Initialization);
        return editor;
    }

    /// <summary>Called by <see cref="WindowEditorHost.Dispose"/>: a spare in that window goes with it.</summary>
    public void OnHostDisposed(WindowEditorHost host)
    {
        if (_spare is { } spare && spare.Host == host)
        {
            _ = DiscardSpare("its window closed");
        }
    }

    /// <summary>Disposes the editor of <paramref name="tab"/> without draining it. Core keeps the text.</summary>
    public Task ReleaseAsync(DocumentTabViewModel tab) =>
        _live.TryGetValue(tab, out TabEditor? editor) ? ReleaseAsync(editor, drain: false) : Task.CompletedTask;

    /// <summary>
    /// Disposes <paramref name="editor"/> (tab closed, moved, or evicted; Core keeps the text). It stops being the tab's
    /// live editor at once, so the tab can get a new one (in another window) right away. With <paramref name="drain"/>
    /// (the tab stays open) the page first hands Core its last edits (<see cref="BridgeSession.DrainAsync"/>, ADR 0141)
    /// while it stays placed, hidden, in its old window. Releasing an editor again returns the first release.
    /// </summary>
    public Task ReleaseAsync(TabEditor editor, bool drain)
    {
        if (editor.IsReleased)
        {
            return editor.Releasing ?? Task.CompletedTask;
        }

        editor.IsReleased = true;
        return editor.Releasing = ReleaseCoreAsync(editor, drain);
    }

    private async Task ReleaseCoreAsync(TabEditor editor, bool drain)
    {
        if (_live.TryGetValue(editor.Tab, out TabEditor? current) && ReferenceEquals(current, editor))
        {
            _live.Remove(editor.Tab);
        }

        if (drain && !_disposed)
        {
            editor.Hide();
            bool drained = await editor.Session.DrainAsync(Options.DrainTimeout).ConfigureAwait(true);
            _log.LogDebug("Editor of {Title} drained before release: {Drained}", editor.Tab.Title, drained);
        }

        editor.Owner?.Unplace(editor);
        try
        {
            await editor.DisposeAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Disposing the editor of {Title} failed", editor.Tab.Title);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Context.ThemeChanged -= OnAppStateChanged;
        Context.SettingsChanged -= OnAppStateChanged;
        Context.ForwardedShortcutsChanged -= OnAppStateChanged;
        Commands.ShortcutsChanged -= OnShortcutsChanged;
        if (DiscardSpare("the editor service is closing") is { } spareDisposal)
        {
            await spareDisposal.ConfigureAwait(true);
        }

        foreach (TabEditor editor in _live.Values.ToArray())
        {
            await ReleaseAsync(editor, drain: false).ConfigureAwait(true);
        }

        await _captureSurface.DisposeAsync().ConfigureAwait(true);
    }

    /// <summary>The theme the page should show, from the shell's effective theme and Windows' settings.</summary>
    public static ThemeInfo CurrentTheme(ThemeVariant variant) => new()
    {
        Mode = ModeFor(variant, Services.WindowsContrast.IsOn, Services.WindowsContrast.HasLightBackground),
        Accent = AccentColor(),
        ReducedMotion = Services.ThemeService.ReduceMotion,
    };

    /// <summary>A Windows contrast theme wins over Folio's own setting, light or dark as its window background is (ADR 0879).</summary>
    internal static ThemeMode ModeFor(ThemeVariant variant, bool contrastOn, bool contrastIsLight) =>
        contrastOn ? (contrastIsLight ? ThemeMode.HighContrastLight : ThemeMode.HighContrast)
        : variant == ThemeVariant.Dark ? ThemeMode.Dark
        : ThemeMode.Light;

    private static string AccentColor()
    {
        // The Fluent theme publishes the Windows accent as SystemAccentColor; fall back to the Windows default blue.
        Color color = Application.Current?.TryFindResource("SystemAccentColor") is Color accent ? accent : Color.FromRgb(0x00, 0x78, 0xD4);
        return $"#{color.R:x2}{color.G:x2}{color.B:x2}";
    }

    /// <summary>
    /// A tab's editor: a new view, or <paramref name="spare"/>'s, which then gets the tab's session and document
    /// (<see cref="EditorWebView.AssignDocument"/>).
    /// </summary>
    private TabEditor Create(DocumentTabViewModel tab, SpareEditor? spare)
    {
        var session = new BridgeSession(tab, Context, Commands, Dialogs, Dispatcher, _log, Options.Session);
        EditorWebView view;
        if (spare is null)
        {
            view = CreateView(new ViewLabel(session.DocId), session.HelloAsync, session.CreateOpenPayloadAsync);
        }
        else
        {
            view = spare.View;
            spare.Label.Value = session.DocId;
        }

        session.Attach(view.Endpoint, view, view, _captureSurface);
        view.DocumentOpened += (_, info) =>
        {
            session.NotifyDocumentOpened(info.Version);
            _log.LogDebug("doc.open {Generation} of {DocId}: {Length} chars in {Ms:0} ms", info.Generation, session.DocId, info.ContentLength, info.Elapsed.TotalMilliseconds);
        };
        view.DocumentOpenFailed += (_, ex) =>
        {
            _log.LogError(ex, "doc.open of {DocId} failed", session.DocId);
            session.NotifyDocumentOpenFailed(ex); // tries once more, then reports OpenFailure (ADR 0854)
        };
        view.PageStopped += (_, message) => session.NotifyPageStopped(message); // OpenFailureChanged below shows it (ADR 0865)
        if (spare is not null)
        {
            // Last: the session's handlers and DocumentOpened are in place before doc.open can go out.
            view.AssignDocument(session.HelloAsync, session.CreateOpenPayloadAsync);
            SpareCounts = SpareCounts with { Adopted = SpareCounts.Adopted + 1 };
            _log.LogDebug("The spare editor became the editor of {Title}", tab.Title);
        }

        var editor = new TabEditor(
            tab, view, session, Options.SuspendDelay, _log,
            UserContent is null ? null : CreateHtmlView,
            UserContent is null ? null : CreatePdfView);
        session.OpenFailureChanged += (_, _) =>
        {
            if (session.OpenFailure is { } failure)
            {
                if (session.IsPageStopped)
                {
                    _log.LogError("The editor page of {Title} is not loaded again until the user asks: {Message}", tab.Title, failure);
                    editor.Owner?.ShowPageStopped(editor, failure);
                }
                else
                {
                    editor.Owner?.ShowOpenFailure(editor, failure);
                }
            }
            else
            {
                editor.Owner?.ClearFailure(editor);
            }
        };
        return editor;
    }

    /// <summary>
    /// The PDF view of a LaTeX tab (SPEC 5.5, ADR 0203): its own session, the shared user-content environment, Folio's pdf.js page
    /// from <c>web\pdfview</c> next to the app's other pages.
    /// </summary>
    private PdfPreviewView? CreatePdfView(TabEditor editor)
    {
        if (UserContent is not { } userContent || _disposed)
        {
            return null;
        }

        _htmlKeys ??= new HtmlViewKeys(Commands.Commands);
        var session = new Folio.ViewModels.Latex.LatexPreviewSession(editor.Tab, Context, Dispatcher, _pdfLog);
        var view = new PdfPreviewView(userContent, session, _htmlKeys, Folio.Core.Latex.PdfViewHosting.FolderIn(Environment.WebRoot), Options.NewRecovery());
        view.Activity += (_, activity) =>
        {
            _pdfLog.Log(
                activity.Kind switch
                {
                    PdfViewActivityKind.ProcessFailed => LogLevel.Error,
                    PdfViewActivityKind.Sent or PdfViewActivityKind.Received or PdfViewActivityKind.Served or PdfViewActivityKind.Loading
                        or PdfViewActivityKind.PageReady => LogLevel.Debug,
                    _ => LogLevel.Information,
                },
                "PDF view of {Title}: {Kind} {Uri} {Detail}", editor.Tab.Title, activity.Kind, LogPrivacy.SiteOf(activity.Uri), activity.Detail);
            PdfActivity?.Invoke(view, activity);
        };
        return view;
    }

    /// <summary>Starts a new PDF view (after the window placed it); a failure is shown in place of the page and logged.</summary>
    public async Task InitializePdfViewAsync(TabEditor editor, PdfPreviewView view)
    {
        try
        {
            await view.InitializeAsync().ConfigureAwait(true);
        }
        catch (ObjectDisposedException)
        {
            // Closed before it started.
        }
        catch (Exception ex)
        {
            _pdfLog.LogError(ex, "The PDF view of {Title} could not start", editor.Tab.Title);
            view.ShowFailure("The PDF view could not start: " + ex.Message);
        }
    }

    /// <summary>The isolated rendered view of an HTML tab (ADR 0406): its own session, the shared user-content environment.</summary>
    private HtmlPreviewView? CreateHtmlView(TabEditor editor)
    {
        if (UserContent is not { } userContent || _disposed)
        {
            return null;
        }

        _htmlKeys ??= new HtmlViewKeys(Commands.Commands);
        var session = new HtmlPreviewSession(editor.Tab, Context, Dispatcher, _htmlLog);
        var view = new HtmlPreviewView(userContent, session, _htmlKeys, Options.NewRecovery());
        view.Activity += (_, activity) =>
        {
            _htmlLog.Log(
                activity.Kind switch
                {
                    HtmlViewActivityKind.ProcessFailed => LogLevel.Error,
                    HtmlViewActivityKind.Loading or HtmlViewActivityKind.Loaded or HtmlViewActivityKind.Served
                        or HtmlViewActivityKind.RemoteAllowed or HtmlViewActivityKind.LinkFollowed => LogLevel.Debug,
                    // A hostile page can trigger these in a loop: informational, not warnings that flood the log.
                    _ => LogLevel.Information,
                },
                "HTML view of {Title}: {Kind} {Uri} {Detail}", editor.Tab.Title, activity.Kind, LogPrivacy.SiteOf(activity.Uri), activity.Detail);
            HtmlActivity?.Invoke(view, activity);
        };
        return view;
    }

    /// <summary>Starts a new HTML view (after the window placed it); a failure is shown in its notice line and logged.</summary>
    public async Task InitializeHtmlViewAsync(TabEditor editor, HtmlPreviewView view)
    {
        try
        {
            await view.InitializeAsync().ConfigureAwait(true);
        }
        catch (ObjectDisposedException)
        {
            // Closed before it started.
        }
        catch (Exception ex)
        {
            _htmlLog.LogError(ex, "The HTML view of {Title} could not start", editor.Tab.Title);
            view.ShowFailure("The rendered view could not start: " + ex.Message);
        }
    }

    /// <summary>Runs a shell command whose gesture was pressed in an HTML view (ADR 0406) or taken from an editor page (F6, ADR 0821), with <paramref name="argument"/> (region cycling passes where the key was, ADR 0821).</summary>
    public async Task ExecuteCommandAsync(string commandId, object? argument = null)
    {
        try
        {
            CommandExecutionResult result = await Commands.ExecuteAsync(commandId, argument).ConfigureAwait(true);
            _log.LogDebug("Command {Id} from a key taken in a web view: {Result}", commandId, result);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Command {Id} from a key taken in a web view failed", commandId);
        }
    }

    private EditorWebView CreateView(
        ViewLabel label,
        Func<HelloPayload, CancellationToken, ValueTask<HelloResult>> hello,
        Func<CancellationToken, ValueTask<DocOpenPayload>>? openDocument)
    {
        var view = new EditorWebView(Environment, new EditorWebViewOptions
        {
            BuildId = Options.BuildId,
            Recovery = Options.NewRecovery(),
            Hello = hello,
            OpenDocument = openDocument,
            BridgeDiagnostics = d => _pageLog.Log(
                d.Level switch
                {
                    BridgeDiagnosticLevel.Info => LogLevel.Debug,
                    BridgeDiagnosticLevel.Warning => LogLevel.Warning,
                    _ => LogLevel.Error,
                },
                "Bridge ({Type}) of {DocId}: {Message}", d.MessageType, label.Value, d.Message),
        });
        view.Activity += (_, activity) =>
        {
            _log.Log(
                activity.Kind switch
                {
                    WebHostActivityKind.ProcessFailed or WebHostActivityKind.PageLoadFailed => LogLevel.Error,
                    // Normal traffic of a document with images (folio-7aq.5): one line per image request would flood the log.
                    WebHostActivityKind.DocumentFileServed or WebHostActivityKind.RemoteImageAllowed => LogLevel.Debug,
                    _ => LogLevel.Warning,
                },
                "Editor web host of {DocId}: {Kind} {Uri} {Detail}", label.Value, activity.Kind, LogPrivacy.SiteOf(activity.Uri), activity.Detail);
            if (activity.Kind == WebHostActivityKind.Recovered)
            {
                // Only reported after a process failure (EditorWebView.OnProcessFailed): tell the user (ADR 0800).
                EditorRecovered?.Invoke(this, activity.Detail ?? string.Empty);
            }
        };
        return view;
    }

    /// <param name="initialization">The spare's initialization when the editor was built on the spare; null to start it.</param>
    private async Task InitializeAsync(TabEditor editor, Task? initialization)
    {
        try
        {
            await (initialization ?? editor.View.InitializeAsync()).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            // No WebView2 Runtime, or the environment could not start: the tab stays usable (Core has the text; save,
            // revert and close work) and says why it shows no editor.
            _log.LogError(ex, "The editor of {Title} could not start", editor.Tab.Title);
            editor.Owner?.ShowFailure(editor, ex.Message);
            return;
        }

        try
        {
            await editor.Session.WaitForRenderCompleteAsync(CancellationToken.None).ConfigureAwait(true);
            TimeSpan elapsed = Stopwatch.GetElapsedTime(editor.CreatedAt);
            _log.LogInformation(
                "Editor of {Title} rendered {Ms:0} ms after creation ({Live} live, {Kind})",
                editor.Tab.Title, elapsed.TotalMilliseconds, _live.Count, initialization is null ? "new WebView" : "from the spare");
            EditorRendered?.Invoke(this, (editor.Tab, elapsed));
            // After a first paint, and the next new tab in this window should find a spare (ADR 0018 amendment).
            ScheduleSpare(editor.Owner);
        }
        catch (ObjectDisposedException)
        {
            // Closed before it rendered.
        }
    }

    private int Cap => Math.Max(1, Options.MaxLiveEditors);

    private void EnforceCap()
    {
        // The spare counts against the cap: it exists only while live editors leave room for it.
        if (_spare is not null && _live.Count >= Cap)
        {
            _ = DiscardSpare($"the live-editor cap ({Cap}) is reached");
        }

        int excess = _live.Count - Cap;
        if (excess <= 0)
        {
            return;
        }

        foreach (TabEditor victim in _live.Values.Where(e => !e.IsShown).OrderBy(e => e.LastShown).Take(excess).ToArray())
        {
            _log.LogInformation("Disposing the hidden editor of {Title} (live-editor cap {Cap})", victim.Tab.Title, Options.MaxLiveEditors);
            _ = ReleaseAsync(victim, drain: true); // its tab is still open
        }
    }

    // ---- The pre-warmed spare (ADR 0018, amended by folio-72m.27) ------------------------------------------------

    /// <summary>Creates a spare in <paramref name="host"/> once the dispatcher is idle, unless one is already scheduled.</summary>
    private void ScheduleSpare(WindowEditorHost? host)
    {
        if (!Options.PrewarmSpare || _disposed || host is null || _spareScheduled)
        {
            return;
        }

        _spareScheduled = true;
        host.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () =>
        {
            _spareScheduled = false;
            CreateSpare(host);
        });
    }

    private void CreateSpare(WindowEditorHost host)
    {
        if (_disposed || !host.CanHostSpare)
        {
            return;
        }

        if (_spare is { } existing)
        {
            if (existing.Host == host)
            {
                return;
            }

            // At most one: it follows the window where tabs were opened last.
            _ = DiscardSpare("a tab was opened in another window");
        }

        if (_live.Count >= Cap)
        {
            return;
        }

        if (Options.IsMemoryLow())
        {
            _log.LogInformation("No spare editor: memory is low");
            return;
        }

        var label = new ViewLabel("spare");
        long created = Stopwatch.GetTimestamp();
        // The spare answers its handshake with the app-wide state a tab's session would send (theme, settings,
        // shortcuts); a later change of theme or settings replaces the spare (OnAppStateChanged).
        EditorWebView view = CreateView(label, (_, _) => ValueTask.FromResult(Context.CreateHelloResult()), openDocument: null);
        int handshakes = 0;
        view.Endpoint.HandshakeCompleted += (_, _) =>
        {
            if (Interlocked.Increment(ref handshakes) == 1)
            {
                _log.LogDebug("Spare editor ready {Ms:0} ms after creation", Stopwatch.GetElapsedTime(created).TotalMilliseconds);
            }
        };
        view.Endpoint.PageGone += (_, _) => Dispatcher.Post(() =>
        {
            // A spare whose process ended is of no use; the next one is made after the next editor renders (ADR 0865).
            if (_spare is { } current && ReferenceEquals(current.View, view)) _ = DiscardSpare("its page's process ended");
        });
        host.PlaceSpare(view);
        var spare = new SpareEditor(view, host, label, view.InitializeAsync());
        _spare = spare;
        SpareCounts = SpareCounts with { Created = SpareCounts.Created + 1 };
        _ = ObserveSpareAsync(spare);
        StartSpareMemoryTimer(host);
    }

    private async Task ObserveSpareAsync(SpareEditor spare)
    {
        try
        {
            await spare.Initialization.ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            // Once adopted, the tab's InitializeAsync reports it (the editor area shows the failure).
            if (ReferenceEquals(_spare, spare))
            {
                _log.LogWarning(ex, "The spare editor could not start");
                _ = DiscardSpare("it could not start");
            }
        }
    }

    /// <summary>Hands the spare to a new editor in <paramref name="host"/>, or null when there is none usable there.</summary>
    private SpareEditor? TakeSpare(WindowEditorHost host)
    {
        if (_spare is not { } spare || spare.Host != host)
        {
            return null;
        }

        if (spare.Initialization.IsFaulted || spare.Initialization.IsCanceled)
        {
            _ = DiscardSpare("it could not start");
            return null;
        }

        _spare = null;
        StopSpareMemoryTimer();
        return spare;
    }

    /// <summary>Removes and disposes the spare, if any. Returns the disposal, or null when there was no spare.</summary>
    private Task? DiscardSpare(string reason)
    {
        if (_spare is not { } spare)
        {
            return null;
        }

        _spare = null;
        StopSpareMemoryTimer();
        _log.LogInformation("Disposing the spare editor: {Reason}", reason);
        spare.Host.UnplaceSpare(spare.View);
        return DisposeViewAsync(spare.View);
    }

    private async Task DisposeViewAsync(EditorWebView view)
    {
        try
        {
            await view.DisposeAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Disposing the spare editor failed");
        }
    }

    private void StartSpareMemoryTimer(WindowEditorHost host)
    {
        StopSpareMemoryTimer();
        _spareMemoryTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background, host.Dispatcher)
        {
            Interval = Options.SpareMemoryCheckInterval,
        };
        _spareMemoryTimer.Tick += OnSpareMemoryTimer;
        _spareMemoryTimer.Start();
    }

    private void StopSpareMemoryTimer()
    {
        if (_spareMemoryTimer is { } timer)
        {
            timer.Stop();
            timer.Tick -= OnSpareMemoryTimer;
            _spareMemoryTimer = null;
        }
    }

    private void OnSpareMemoryTimer(object? sender, EventArgs e)
    {
        if (_spare is not null && Options.IsMemoryLow())
        {
            _ = DiscardSpare("memory is low");
        }
    }

    /// <summary>The isolated views have no bridge: their open views share one key table, which follows the shortcuts (ADR 0866).</summary>
    private void OnShortcutsChanged(object? sender, EventArgs e) => _htmlKeys?.Update(Commands.Commands);

    /// <summary>Theme, settings or shortcuts changed (any thread): the spare's handshake carried the old ones, so it is replaced.</summary>
    private void OnAppStateChanged(object? sender, EventArgs e) => Dispatcher.Post(() =>
    {
        if (_spare is { } spare)
        {
            WindowEditorHost host = spare.Host;
            _ = DiscardSpare("the theme, settings or shortcuts changed");
            ScheduleSpare(host);
        }
    });

    /// <summary>The doc id a view's log lines carry: "spare" until a tab takes it over. Read from any thread.</summary>
    private sealed class ViewLabel(string value)
    {
        private volatile string _value = value;

        public string Value
        {
            get => _value;
            set => _value = value;
        }
    }

    private sealed record SpareEditor(EditorWebView View, WindowEditorHost Host, ViewLabel Label, Task Initialization);
}
