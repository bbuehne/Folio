using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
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

    /// <summary>Build id for hello and the page URL.</summary>
    public string BuildId { get; init; } = BuildInfo.Id;

    /// <summary>Options for each tab's <see cref="BridgeSession"/>.</summary>
    public BridgeSessionOptions Session { get; init; } = new();

    /// <summary>The cap from <see cref="MaxLiveEditorsVariable"/>, or the default when unset or invalid.</summary>
    public static int MaxLiveEditorsFromEnvironment(Func<string, string?> getVariable) =>
        int.TryParse(getVariable(MaxLiveEditorsVariable), out int value) && value is >= 1 and <= 64 ? value : DefaultMaxLiveEditors;
}

/// <summary>
/// Owns every tab's editor (ARCHITECTURE 5.4, ADR 0018, 0090, 0130): one shared <see cref="AppWebEnvironment"/>, an
/// <see cref="EditorWebView"/> + <see cref="BridgeSession"/> per tab created when the tab is first shown, the cap on
/// live editors (least recently shown hidden ones are disposed), and disposal when a tab closes or leaves its window.
/// UI thread only.
/// </summary>
internal sealed class EditorHostService : IAsyncDisposable
{
    private readonly Dictionary<DocumentTabViewModel, TabEditor> _live = [];
    private readonly ILogger _log;
    private readonly ILogger _pageLog;
    private long _clock;
    private bool _disposed;

    public EditorHostService(
        AppWebEnvironment environment,
        EditorHostContext context,
        ICommandRegistry commands,
        IDialogService dialogs,
        IUiDispatcher dispatcher,
        ILoggerFactory loggers,
        EditorHostOptions? options = null)
    {
        Environment = environment;
        Context = context;
        Commands = commands;
        Dialogs = dialogs;
        Dispatcher = dispatcher;
        Options = options ?? new EditorHostOptions();
        _log = loggers.CreateLogger("Folio.Editor");
        _pageLog = loggers.CreateLogger("Folio.Editor.Page");
    }

    public AppWebEnvironment Environment { get; }

    public EditorHostContext Context { get; }

    public ICommandRegistry Commands { get; }

    public IDialogService Dialogs { get; }

    public IUiDispatcher Dispatcher { get; }

    public EditorHostOptions Options { get; }

    /// <summary>Editors that currently hold a WebView.</summary>
    public IReadOnlyCollection<TabEditor> LiveEditors => _live.Values;

    /// <summary>Raised when an editor first reports render-complete: the tab and the time from creation.</summary>
    public event EventHandler<(DocumentTabViewModel Tab, TimeSpan Elapsed)>? EditorRendered;

    /// <summary>The live editor of <paramref name="tab"/>, or null.</summary>
    public TabEditor? Find(DocumentTabViewModel tab) => _live.GetValueOrDefault(tab);

    /// <summary>
    /// The editor of <paramref name="tab"/> for <paramref name="host"/>: the existing one, or a new one (an editor that is
    /// still placed in another window is released first, ADR 0130: moves recreate). Marks it most recently shown and
    /// enforces the cap.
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

        TabEditor editor = Create(tab);
        editor.LastShown = ++_clock;
        _live[tab] = editor;
        host.Place(editor);
        EnforceCap();
        _ = InitializeAsync(editor);
        return editor;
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
        foreach (TabEditor editor in _live.Values.ToArray())
        {
            await ReleaseAsync(editor, drain: false).ConfigureAwait(true);
        }
    }

    /// <summary>The theme the page should show, from the shell's effective theme and Windows' settings.</summary>
    public static ThemeInfo CurrentTheme(ThemeVariant variant) => new()
    {
        Mode = SystemParameters.HighContrast ? ThemeMode.HighContrast : variant == ThemeVariant.Dark ? ThemeMode.Dark : ThemeMode.Light,
        Accent = AccentColor(),
        ReducedMotion = Services.ThemeService.ReduceMotion,
    };

    private static string AccentColor()
    {
        // The Fluent theme publishes the Windows accent as SystemAccentColor; fall back to the Windows default blue.
        Color color = Application.Current?.TryFindResource("SystemAccentColor") is Color accent ? accent : Color.FromRgb(0x00, 0x78, 0xD4);
        return $"#{color.R:x2}{color.G:x2}{color.B:x2}";
    }

    private TabEditor Create(DocumentTabViewModel tab)
    {
        var session = new BridgeSession(tab, Context, Commands, Dialogs, Dispatcher, _log, Options.Session);
        var view = new EditorWebView(Environment, new EditorWebViewOptions
        {
            BuildId = Options.BuildId,
            Hello = session.HelloAsync,
            OpenDocument = session.CreateOpenPayloadAsync,
            BridgeDiagnostics = d => _pageLog.Log(
                d.Level switch
                {
                    BridgeDiagnosticLevel.Info => LogLevel.Debug,
                    BridgeDiagnosticLevel.Warning => LogLevel.Warning,
                    _ => LogLevel.Error,
                },
                "Bridge ({Type}) of {DocId}: {Message}", d.MessageType, session.DocId, d.Message),
        });
        session.Attach(view.Endpoint);
        view.DocumentOpened += (_, info) =>
        {
            session.NotifyDocumentOpened(info.Version);
            _log.LogDebug("doc.open {Generation} of {DocId}: {Length} chars in {Ms:0} ms", info.Generation, session.DocId, info.ContentLength, info.Elapsed.TotalMilliseconds);
        };
        view.DocumentOpenFailed += (_, ex) => _log.LogError(ex, "doc.open of {DocId} failed", session.DocId);
        view.Activity += (_, activity) => _log.Log(
            activity.Kind is WebHostActivityKind.ProcessFailed or WebHostActivityKind.PageLoadFailed ? LogLevel.Error : LogLevel.Warning,
            "Editor web host of {DocId}: {Kind} {Uri} {Detail}", session.DocId, activity.Kind, activity.Uri, activity.Detail);
        return new TabEditor(tab, view, session, Options.SuspendDelay, _log);
    }

    private async Task InitializeAsync(TabEditor editor)
    {
        try
        {
            await editor.View.InitializeAsync().ConfigureAwait(true);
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
            _log.LogInformation("Editor of {Title} rendered {Ms:0} ms after creation ({Live} live)", editor.Tab.Title, elapsed.TotalMilliseconds, _live.Count);
            EditorRendered?.Invoke(this, (editor.Tab, elapsed));
        }
        catch (ObjectDisposedException)
        {
            // Closed before it rendered.
        }
    }

    private void EnforceCap()
    {
        int excess = _live.Count - Math.Max(1, Options.MaxLiveEditors);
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
}
