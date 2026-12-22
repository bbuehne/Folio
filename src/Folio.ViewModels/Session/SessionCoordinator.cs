using System.Collections.Specialized;
using System.ComponentModel;
using Folio.Core.Documents;
using Folio.Core.Logging;
using Folio.Core.Session;
using Folio.Core.TabColors;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.ViewModels.Session;

/// <summary>What <see cref="SessionCoordinator.RestoreAsync"/> recreated.</summary>
/// <param name="WindowsRestored">Windows created from the session.</param>
/// <param name="TabsRestored">Tabs created (clean and dirty, including recovered buffers).</param>
/// <param name="DirtyTabsRestored">Tabs created with unsaved text from a hot-exit buffer.</param>
/// <param name="Notices">One sentence per thing the user should know (a file is gone, a buffer was lost, a file changed).</param>
public sealed record SessionRestoreReport(int WindowsRestored, int TabsRestored, int DirtyTabsRestored, IReadOnlyList<string> Notices)
{
    /// <summary>Nothing was restored.</summary>
    public static SessionRestoreReport Empty { get; } = new(0, 0, 0, []);
}

/// <summary>Whether Folio lets Windows end the session (<see cref="SessionCoordinator.DecideSessionEnd"/>).</summary>
/// <param name="Allow">True: nothing unsaved is at risk, Folio may be closed at once.</param>
/// <param name="BlockReason">Otherwise the short reason Windows shows next to Folio's name.</param>
public sealed record SessionEndDecision(bool Allow, string? BlockReason);

/// <summary>
/// Connects the view models to the session store (SPEC 5.1 session restore and hot exit; ADR 0080 to 0082, 0100 to
/// 0102): recreates windows and tabs from a <see cref="SessionRestoreResult"/>, keeps the store's snapshot current as
/// windows, tabs and documents change, and runs the exit flow (<see cref="AppViewModel.ExitAsync"/>).
/// </summary>
/// <remarks>
/// <para>
/// UI-thread only. Snapshots are built on the UI thread from immutable document snapshots (no text is copied) and
/// handed to <see cref="ISessionPersistence.Update"/>, which never blocks. Changes are coalesced: any number of
/// changes in one dispatcher turn (a burst of edits, scroll updates) produce one snapshot, and the store debounces
/// disk writes on top of that (1 s, at most 5 s).
/// </para>
/// <para>The session tab id is <see cref="DocumentTabViewModel.Id"/> formatted with <c>"N"</c>.</para>
/// </remarks>
public sealed class SessionCoordinator : IDisposable
{
    private readonly AppViewModel _app;
    private readonly ISessionPersistence _persistence;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger _log;
    private readonly HashSet<WindowViewModel> _windows = [];
    private readonly HashSet<DocumentTabViewModel> _tabs = [];
    private bool _started;
    private bool _queued;
    private bool _exiting;
    private bool _exitConfirmed;
    private bool _disposed;

    /// <summary>Creates the coordinator and attaches it to <paramref name="app"/>. Nothing is observed until <see cref="Start"/> or <see cref="RestoreAsync"/>.</summary>
    public SessionCoordinator(AppViewModel app, ISessionPersistence persistence, IUiDispatcher dispatcher, ILogger? log = null)
    {
        _app = app ?? throw new ArgumentNullException(nameof(app));
        _persistence = persistence ?? throw new ArgumentNullException(nameof(persistence));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _log = log ?? NullLogger.Instance;
        app.AttachSession(this);
    }

    /// <summary>Number of snapshots handed to the store (diagnostics and tests).</summary>
    public int UpdatesSent { get; private set; }

    /// <summary>The session tab id of <paramref name="tab"/>.</summary>
    public static string TabIdOf(DocumentTabViewModel tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        return tab.Id.ToString("N");
    }

    /// <summary>The view-mode name stored in the session (<c>raw</c>, <c>rendered</c>, <c>split</c>).</summary>
    public static string ViewModeName(ViewMode mode) => mode switch
    {
        ViewMode.Rendered => "rendered",
        ViewMode.Split => "split",
        _ => "raw",
    };

    /// <summary>Parses a stored view-mode name; unknown or missing names are <see cref="ViewMode.Raw"/>.</summary>
    public static ViewMode ParseViewMode(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "rendered" => ViewMode.Rendered,
        "split" => ViewMode.Split,
        _ => ViewMode.Raw,
    };

    /// <summary>
    /// Builds the snapshot of every open window and tab. Tabs in <paramref name="discarded"/> are the ones the user
    /// chose "Don't save" for at exit: an untitled one is left out, a file one is stored as clean (it reopens from disk).
    /// </summary>
    public SessionSnapshot BuildSnapshot(IReadOnlySet<DocumentTabViewModel>? discarded = null)
    {
        var windows = new List<WindowSnapshot>(_app.Windows.Count);
        int activeWindow = 0;
        for (int w = 0; w < _app.Windows.Count; w++)
        {
            WindowViewModel window = _app.Windows[w];
            if (ReferenceEquals(window, _app.MostRecentWindow))
            {
                activeWindow = w;
            }

            var tabs = new List<TabSnapshot>(window.Tabs.Count);
            int activeTab = 0;
            foreach (DocumentTabViewModel tab in window.Tabs)
            {
                bool isDiscarded = discarded is not null && discarded.Contains(tab);
                if (isDiscarded && tab.IsUntitled)
                {
                    continue;
                }

                if (ReferenceEquals(tab, window.ActiveTab))
                {
                    activeTab = tabs.Count;
                }

                tabs.Add(new TabSnapshot(TabIdOf(tab), tab.Document, tab.IsDirty && !isDiscarded)
                {
                    Path = tab.FilePath,
                    UntitledNumber = tab.UntitledNumber,
                    ViewMode = ViewModeName(tab.ViewMode),
                    ViewState = tab.ViewState,
                    Color = tab.OwnColor is { } color ? TabColorPalette.ToId(color) : null,
                    WatchMode = tab.IsWatchModeSet ? tab.WatchMode : null, // ADR 0838, q50: restored per tab
                    HtmlScriptsOverride = tab.Format.Kind == FormatKind.Html ? tab.HtmlScriptsOverride : null, // ADR 0405 addendum: HTML tabs only
                    UndidOutsideChange = tab.UndidOutsideChange && tab.IsDirty, // ADR 0853
                });
            }

            windows.Add(new WindowSnapshot(window.Placement, tabs, activeTab) { WorkspaceRoot = window.WorkspaceRoot });
        }

        return new SessionSnapshot(windows, activeWindow);
    }

    /// <summary>
    /// Starts observing windows, tabs and documents and sends the current snapshot. Idempotent.
    /// <see cref="RestoreAsync"/> calls it when it finishes.
    /// </summary>
    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_started)
        {
            return;
        }

        _started = true;
        ((INotifyCollectionChanged)_app.Windows).CollectionChanged += OnWindowsChanged;
        _app.PropertyChanged += OnAppPropertyChanged;
        SyncWindows();
        Schedule();
    }

    /// <summary>
    /// Recreates the windows and tabs of a restored session (ADR 0100), then calls
    /// <see cref="ISessionPersistence.CompleteRestore"/> and <see cref="Start"/>. Files are read concurrently before
    /// any window is created, so each window appears with all its tabs. Never throws for file problems: they become
    /// <see cref="SessionRestoreReport.Notices"/>. Creates no window when the session had none; the caller then makes one.
    /// </summary>
    /// <param name="result">What <see cref="SessionStore.RestoreAsync"/> returned.</param>
    /// <param name="workAreas">Work areas of the current monitors in DIPs, primary first (<see cref="WindowPlacement.FitTo"/>).</param>
    /// <param name="cancellationToken">Cancels reading files.</param>
    public async Task<SessionRestoreReport> RestoreAsync(
        SessionRestoreResult result,
        IReadOnlyList<PlacementRect> workAreas,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(workAreas);
        ObjectDisposedException.ThrowIf(_disposed, this);

        var notices = new List<string>();
        foreach (SessionDiagnostic diagnostic in result.Diagnostics)
        {
            _log.LogWarning("Session restore: {Code} {Message} (tab {TabId})", diagnostic.Code, diagnostic.Message, diagnostic.TabId);
        }

        if (result.Diagnostics.Any(d => d.Code is SessionDiagnosticCode.CorruptSessionFile or SessionDiagnosticCode.UnreadableSessionFile))
        {
            notices.Add("The saved session could not be read, so the previous windows and tabs were not restored.");
        }

        foreach (string path in result.UnreadableBuffers)
        {
            notices.Add("Some unsaved text from an earlier session could not be read." + KeptCopy(path));
        }

        // A buffer written after the session (crash between the two writes) is newer than what the session says for
        // the same tab: it replaces that tab's content.
        Dictionary<string, RecoveredBuffer> recoveredById = [];
        foreach (RecoveredBuffer buffer in result.RecoveredBuffers)
        {
            if (!recoveredById.TryGetValue(buffer.TabId, out RecoveredBuffer? existing) || buffer.WrittenAtUtc > existing.WrittenAtUtc)
            {
                recoveredById[buffer.TabId] = buffer;
            }
        }

        // Phase 1 (async): read every file the tabs need, all at once.
        var windowPlans = new List<(WindowRestore Window, Task<TabPlan?>[] Tabs)>(result.Windows.Count);
        foreach (WindowRestore window in result.Windows)
        {
            Task<TabPlan?>[] tabs = [.. window.Tabs.Select(t => PlanTabAsync(t, recoveredById, cancellationToken))];
            windowPlans.Add((window, tabs));
        }

        Task<TabPlan?>[] recoveredPlans = [.. recoveredById.Values
            .Where(b => !result.Windows.Any(w => w.Tabs.Any(t => string.Equals(t.Tab.TabId, b.TabId, StringComparison.Ordinal))))
            .OrderBy(b => b.WrittenAtUtc)
            .Select(b => PlanRecoveredAsync(b, cancellationToken))];

        await Task.WhenAll(windowPlans.SelectMany(p => p.Tabs).Concat(recoveredPlans)).ConfigureAwait(true);

        // Phase 2 (UI thread, no awaits): create windows and tabs.
        int tabsRestored = 0;
        int dirtyRestored = 0;
        var usedIds = new HashSet<Guid>();
        var usedUntitled = new HashSet<int>();
        var created = new List<WindowViewModel>();
        var folders = new List<(string Root, Task Open)>();

        // Untitled numbers first, so recovered untitled tabs get numbers above every restored one.
        foreach (TabPlan plan in windowPlans.SelectMany(p => p.Tabs).Select(t => t.Result).OfType<TabPlan>())
        {
            if (plan.Document is { Disk: null } && plan.UntitledNumber is int n && n > 0)
            {
                _app.ReserveUntitledNumber(n);
            }
        }

        foreach ((WindowRestore window, Task<TabPlan?>[] tabTasks) in windowPlans)
        {
            WindowPlacement? placement = window.Placement is { } p ? p.FitTo(workAreas) : null;
            WindowViewModel vm = _app.NewWindow(placement);
            created.Add(vm);
            DocumentTabViewModel? active = null;
            DocumentTabViewModel? fallbackActive = null;
            for (int i = 0; i < tabTasks.Length; i++)
            {
                TabPlan? plan = tabTasks[i].Result;
                if (plan is null)
                {
                    continue;
                }

                notices.AddRange(plan.Notices);
                if (CreateTab(plan, usedIds, usedUntitled) is not { } tab)
                {
                    continue;
                }

                vm.AddTab(tab, vm.Tabs.Count);
                tabsRestored++;
                dirtyRestored += tab.IsDirty ? 1 : 0;
                if (i == window.ActiveTabIndex)
                {
                    active = tab;
                }
                else if (i < window.ActiveTabIndex || fallbackActive is null)
                {
                    fallbackActive = tab; // nearest tab before the lost active one, else the first after it
                }
            }

            vm.ActiveTab = active ?? fallbackActive;

            // The window's folder (ADR 0525 addendum, folio-y2u.8). OpenFolderAsync sets the root before its first await, so the
            // window has its workspace when it is shown; the tree is listed below, after every window exists. A folder that is
            // gone is reported like a missing file and the window opens without one.
            if (window.WorkspaceRoot is { } root)
            {
                if (window.WorkspaceMissing)
                {
                    notices.Add(Notice(root, $"The folder \"{Name(root)}\" no longer exists, so it was not reopened in its window. If the folder was moved, open it from its new place."));
                }
                else
                {
                    folders.Add((root, vm.OpenFolderAsync(root, recordRecent: false)));
                }
            }
        }

        WindowViewModel? activeWindow = created.Count == 0
            ? null
            : created[Math.Clamp(result.ActiveWindowIndex, 0, created.Count - 1)];

        TabPlan[] recovered = [.. recoveredPlans.Select(t => t.Result).OfType<TabPlan>()];
        if (recovered.Length > 0)
        {
            WindowViewModel target = activeWindow ?? _app.NewWindow();
            if (activeWindow is null)
            {
                created.Add(target);
                activeWindow = target;
            }

            foreach (TabPlan plan in recovered)
            {
                notices.AddRange(plan.Notices);
                if (CreateTab(plan, usedIds, usedUntitled) is not { } tab)
                {
                    continue;
                }

                target.AddTab(tab, target.Tabs.Count);
                target.ActiveTab ??= tab;
                tabsRestored++;
                dirtyRestored += tab.IsDirty ? 1 : 0;
            }
        }

        if (activeWindow is not null)
        {
            _app.ActivateWindow(activeWindow);
        }

        _persistence.CompleteRestore();
        Start();

        // Phase 3: let each restored folder finish its first listing. A folder that vanished since Core checked it (or cannot be
        // opened) is reported like one that is gone; the window keeps its tabs and has no workspace.
        foreach ((string root, Task open) in folders)
        {
            try
            {
                await open.ConfigureAwait(true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                _log.LogWarning(ex, "Session restore: the workspace folder could not be reopened");
                notices.Add(Notice(root, $"The folder \"{Name(root)}\" could not be reopened in its window ({ex.Message})."));
            }
        }

        _log.LogInformation(
            "Session restored: {Windows} windows, {Tabs} tabs ({Dirty} with unsaved changes), {Notices} notices",
            created.Count, tabsRestored, dirtyRestored, notices.Count);
        return new SessionRestoreReport(created.Count, tabsRestored, dirtyRestored, notices);
    }

    /// <summary>Shows the restore notices, if any, in one message: a lead sentence, then one paragraph per problem.</summary>
    public Task ShowNoticesAsync(SessionRestoreReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return report.Notices.Count == 0
            ? Task.CompletedTask
            : _app.Dialogs.ShowErrorAsync(
                "Restoring the last session",
                "Folio could not bring back everything from your last session."
                + Environment.NewLine + Environment.NewLine
                + string.Join(Environment.NewLine + Environment.NewLine, report.Notices));
    }

    /// <summary>Failed writes in a row before the user is told (ADR 0855): with the store's pauses about 6 s, so a hiccup shows nothing.</summary>
    internal const int FailuresBeforeNotice = 3;

    /// <summary>
    /// Takes the result of a store write (any thread): after repeated failures the windows show that unsaved text is not
    /// protected, and in which tabs; the notice goes when a write works or nothing is at risk any more (ADR 0855).
    /// </summary>
    /// <param name="result">What the store reported.</param>
    /// <param name="logFile">This process's log file for the notice's button, or null for the log folder.</param>
    public void NoteWriteResult(SessionFlushResult result, string? logFile = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        _dispatcher.Post(() =>
        {
            if (_disposed || _app.RecoveryNotice is not { } notice)
            {
                return;
            }

            var ids = result.AtRiskTabIds.ToHashSet(StringComparer.Ordinal);
            string[] titles = [.. _app.Windows.SelectMany(w => w.Tabs).Where(t => t.IsDirty && ids.Contains(TabIdOf(t))).Select(t => t.Title)];
            if (titles.Length == 0)
            {
                notice.ClearUnsavedTextNotProtected();
            }
            else if (result.ConsecutiveFailures >= FailuresBeforeNotice)
            {
                notice.ShowUnsavedTextNotProtected(titles, logFile);
            }
        });
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_started)
        {
            ((INotifyCollectionChanged)_app.Windows).CollectionChanged -= OnWindowsChanged;
            _app.PropertyChanged -= OnAppPropertyChanged;
            foreach (WindowViewModel window in _windows)
            {
                Unhook(window);
            }

            foreach (DocumentTabViewModel tab in _tabs)
            {
                Unhook(tab);
            }

            _windows.Clear();
            _tabs.Clear();
        }
    }

    /// <summary>
    /// The exit flow (ADR 0101), called by <see cref="AppViewModel.ExitAsync"/> before any window closes. Returns
    /// true when the app may close: the final session is written and every dirty tab is either in it or was resolved
    /// by the user (saved or "Don't save"). Returns false when the user cancelled or a save failed; the session then
    /// keeps updating as before.
    /// </summary>
    internal async Task<bool> ConfirmExitAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_exiting)
        {
            return false; // An exit is already asking the user; this second request is not a second exit.
        }

        _exiting = true;
        bool exited = false;
        try
        {
            exited = _persistence.HotExitEnabled
                ? await ExitWithHotExitAsync(cancellationToken).ConfigureAwait(true)
                : await ExitWithoutHotExitAsync(cancellationToken).ConfigureAwait(true);
            _exitConfirmed = exited;
            return exited;
        }
        finally
        {
            if (!exited)
            {
                _exiting = false;
                Schedule();
            }
        }
    }

    /// <summary>
    /// Exit writes at most. The windows still take typing while the exit writes, so what changed meanwhile is written again (ADR 0854);
    /// each pass takes milliseconds, and nobody types through this many.
    /// </summary>
    private const int MaxExitPasses = 5;

    private async Task<bool> ExitWithHotExitAsync(CancellationToken cancellationToken)
    {
        // Tabs the user answered "Don't save" for: still dirty, and they must not come back.
        var discarded = new HashSet<DocumentTabViewModel>();
        var accepted = new HashSet<DocumentTabViewModel>(); // the user agreed to close although their page does not answer
        for (int pass = 1; ; pass++)
        {
            DocumentTabViewModel[] unanswered = [.. (await CloseGuard.DrainAsync(OpenTabs()).ConfigureAwait(true)).Where(t => !accepted.Contains(t) && !discarded.Contains(t))];
            if (!await CloseGuard.ConfirmUnansweredAsync(unanswered, _app.Dialogs).ConfigureAwait(true))
            {
                return false;
            }

            accepted.UnionWith(unanswered);
            Dictionary<DocumentTabViewModel, (TextDocument, bool)> written = TabStates();
            SessionFlushResult? result = await TryExitWriteAsync(BuildSnapshot(discarded), cancellationToken).ConfigureAwait(true);

            DocumentTabViewModel[] unprotected;
            if (result is { Succeeded: true })
            {
                var ids = result.UnprotectedTabIds.ToHashSet(StringComparer.Ordinal);
                unprotected = [.. written.Keys.Where(t => t.IsDirty && !discarded.Contains(t) && ids.Contains(TabIdOf(t)))];
            }
            else
            {
                // The session file was not written: the previous one may not describe these tabs. Nothing is protected.
                unprotected = [.. written.Keys.Where(t => t.IsDirty && !discarded.Contains(t))];
                if (unprotected.Length > 0)
                {
                    await _app.Dialogs.ShowErrorAsync(
                        "Unsaved changes could not be kept",
                        "Folio could not save its session, so unsaved changes would be lost when it closes. Choose what to do with them next.")
                        .ConfigureAwait(true);
                }
            }

            if (unprotected.Length > 0)
            {
                _log.LogInformation("Exit: {Count} dirty tabs are not protected by hot exit; asking", unprotected.Length);
                bool confirmed;
                try
                {
                    confirmed = await CloseGuard.ConfirmAsync(unprotected, _app.Dialogs, cancellationToken).ConfigureAwait(true);
                }
                finally
                {
                    _persistence.Resume(); // The exit write stopped the store; it must accept updates (or the rewrite) again.
                }

                if (!confirmed)
                {
                    return false;
                }

                // Saved tabs are clean now; tabs still dirty were answered "Don't save".
                discarded.UnionWith(unprotected.Where(t => t.IsDirty));
                continue; // write what the answers left
            }

            await CloseGuard.DrainAsync(OpenTabs()).ConfigureAwait(true);
            if (!ChangedSince(written, discarded))
            {
                return true;
            }

            if (pass >= MaxExitPasses)
            {
                _log.LogWarning("Exit: the documents still changed after {Passes} writes; closing with the last one", pass);
                return true;
            }

            _log.LogInformation("Exit: a document changed while the session was written; writing it again");
            _persistence.Resume();
        }
    }

    private async Task<bool> ExitWithoutHotExitAsync(CancellationToken cancellationToken)
    {
        var discarded = new HashSet<DocumentTabViewModel>();
        for (int pass = 1; ; pass++)
        {
            DocumentTabViewModel[] open = [.. OpenTabs().Where(t => !discarded.Contains(t))];
            if (!await CloseGuard.ConfirmAsync(open, _app.Dialogs, cancellationToken).ConfigureAwait(true))
            {
                return false;
            }

            // Every dirty tab left was answered "Don't save" (ADR 0082): write the layout without their text.
            discarded.UnionWith(open.Where(t => t.IsDirty));
            Dictionary<DocumentTabViewModel, (TextDocument, bool)> written = TabStates();
            await TryExitWriteAsync(BuildSnapshot(discarded), cancellationToken).ConfigureAwait(true);
            await CloseGuard.DrainAsync(OpenTabs()).ConfigureAwait(true);
            if (!ChangedSince(written, discarded) || pass >= MaxExitPasses)
            {
                return true;
            }

            _persistence.Resume(); // Something was typed meanwhile: ask about it, then write again.
        }
    }

    /// <summary>True while the exit flow runs, perhaps with a prompt open.</summary>
    public bool IsExiting => _exiting;

    /// <summary>
    /// Windows ends the session (sign-out, restart, shutdown; ADR 0856): asks every page for its last edits, for at most
    /// <paramref name="bound"/>. Run it before <see cref="DecideSessionEnd"/>. UI thread; never shows UI.
    /// </summary>
    public Task DrainForSessionEndAsync(TimeSpan bound) => CloseGuard.DrainAsync(OpenTabs(), bound);

    /// <summary>
    /// Decides whether the Windows session may end now (ADR 0856). Writes the session with the unsaved text (hot exit) first,
    /// blocking for at most <paramref name="writeBound"/>. The answer is no when a document has unsaved text that is not on disk:
    /// hot exit is off, the document is too large for it, or the write failed. UI thread; never shows UI, never throws.
    /// </summary>
    public SessionEndDecision DecideSessionEnd(TimeSpan writeBound)
    {
        if (!_started || _exitConfirmed || _disposed)
        {
            return new SessionEndDecision(true, null); // not restored yet (the last session is still on disk), or already written by the exit
        }

        DocumentTabViewModel[] dirty = [.. OpenTabs().Where(t => t.IsDirty)];
        SessionFlushResult? result = null;
        try
        {
            result = _persistence.WriteNow(BuildSnapshot(), writeBound);
            UpdatesSent++;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Session end: writing the session failed");
        }

        DocumentTabViewModel[] atRisk = dirty;
        if (_persistence.HotExitEnabled && result is { Succeeded: true })
        {
            var ids = result.UnprotectedTabIds.ToHashSet(StringComparer.Ordinal);
            atRisk = [.. dirty.Where(t => ids.Contains(TabIdOf(t)))];
        }

        _log.LogInformation(
            "Session end: session written {Written}, {Dirty} documents with unsaved changes, {AtRisk} of them not protected",
            result is { Succeeded: true }, dirty.Length, atRisk.Length);
        return atRisk.Length switch
        {
            0 => new SessionEndDecision(true, null),
            1 => new SessionEndDecision(false, $"\"{(atRisk[0].Title.Length > 100 ? atRisk[0].Title[..100] + "..." : atRisk[0].Title)}\" has unsaved changes."),
            int n => new SessionEndDecision(false, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{n} documents have unsaved changes.")),
        };
    }

    private DocumentTabViewModel[] OpenTabs() => [.. _app.Windows.SelectMany(w => w.Tabs)];

    /// <summary>What an exit write is about to cover: every open tab with its text and dirty state.</summary>
    private Dictionary<DocumentTabViewModel, (TextDocument Document, bool IsDirty)> TabStates() =>
        OpenTabs().ToDictionary(t => t, t => (t.Document, t.IsDirty));

    /// <summary>Whether a tab the user did not discard is new, or differs from what the exit write covered.</summary>
    private bool ChangedSince(Dictionary<DocumentTabViewModel, (TextDocument Document, bool IsDirty)> written, HashSet<DocumentTabViewModel> discarded) =>
        OpenTabs().Any(t => !discarded.Contains(t)
            && (!written.TryGetValue(t, out (TextDocument Document, bool IsDirty) state) || !ReferenceEquals(state.Document, t.Document) || state.IsDirty != t.IsDirty));

    /// <summary>Runs the store's exit write; returns null (and logs) when it threw instead of reporting a result.</summary>
    private async Task<SessionFlushResult?> TryExitWriteAsync(SessionSnapshot snapshot, CancellationToken cancellationToken)
    {
        try
        {
            SessionFlushResult result = await _persistence.ExitAsync(snapshot, cancellationToken).ConfigureAwait(true);
            if (!result.Succeeded)
            {
                _log.LogWarning(
                    "Exit: the session could not be written: {Diagnostics}",
                    string.Join("; ", result.Diagnostics.Select(d => $"{d.Code}: {d.Message}")));
            }
            else if (result.UnprotectedTabIds.Count > 0)
            {
                _log.LogInformation("Exit: session written; {Count} tabs unprotected", result.UnprotectedTabIds.Count);
            }

            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogError(ex, "Exit: writing the session failed");
            return null;
        }
    }

    private DocumentTabViewModel? CreateTab(TabPlan plan, HashSet<Guid> usedIds, HashSet<int> usedUntitled)
    {
        if (plan.Document is not { } document)
        {
            return null; // Nothing to show; the plan only carries notices.
        }

        if (document.Disk is { } disk && WindowViewModel.IdentityOf(disk.Path) is { } identity && _app.FindOpenTab(identity) is not null)
        {
            _log.LogWarning("Session restore: {Path} is already open in another restored tab; skipped", LogPrivacy.HashPath(disk.Path));
            return null;
        }

        Guid? id = plan.Id is Guid g && usedIds.Add(g) ? g : null;
        int? untitled = null;
        if (document.Disk is null)
        {
            untitled = plan.UntitledNumber is int n && n > 0 && usedUntitled.Add(n) ? n : NextFreeUntitled(usedUntitled);
        }

        DocumentTabViewModel tab = plan.Clean
            ? DocumentTabViewModel.CreateRestoredClean(document, _app.Dialogs, id, plan.ViewMode)
            : DocumentTabViewModel.CreateRestored(document, plan.Baseline, _app.Dialogs, id, untitled, plan.ViewMode);
        tab.ViewState = plan.ViewState;
        if (tab.FilePath is null)
        {
            tab.OwnColor = plan.Color; // an untitled tab's own color (ADR 0823); a file tab's color is a rule by path
        }
        tab.DefaultZoom = _app.CurrentSettings.Editor.Zoom;
        tab.AdoptPageZoomFromOlderSession(); // ADR 0734
        tab.IsExternallyChanged = plan.ExternallyChanged;
        if (plan.UndidOutsideChange && tab.IsDirty)
        {
            tab.TrackOutsideUndo(static u => u.Restore());
        }

        if (plan.WatchMode is { } watchMode)
        {
            tab.WatchMode = watchMode; // before the tab is tracked; without one (an older session) it starts with the default
        }

        if (tab.Format.Kind == FormatKind.Html)
        {
            // ADR 0405 addendum (folio-7kw.8): set before the tab's HTML view exists, so its first load and Print follow it.
            // Null (no choice, or an older session) follows html.scriptsEnabledByDefault.
            tab.HtmlScriptsOverride = plan.HtmlScriptsOverride;
        }

        return tab;
    }

    private int NextFreeUntitled(HashSet<int> used)
    {
        int number;
        do
        {
            number = _app.NextUntitledNumber();
        }
        while (!used.Add(number));
        return number;
    }

    private async Task<TabPlan?> PlanTabAsync(
        TabRestore restore,
        IReadOnlyDictionary<string, RecoveredBuffer> recovered,
        CancellationToken cancellationToken)
    {
        SessionTab tab = restore.Tab;
        Guid? id = Guid.TryParse(tab.TabId, out Guid parsed) ? parsed : null;
        ViewMode mode = ParseViewMode(tab.ViewMode);
        var basePlan = new TabPlan(null, null, Clean: true, id, tab.UntitledNumber, mode, tab.ViewState, false, [])
        {
            Color = TabColorPalette.ParseOrNull(tab.Color), // ADR 0823; an unknown id restores no color
            WatchMode = tab.WatchMode, // ADR 0838; null (older session, unknown name) means the default
            HtmlScriptsOverride = tab.HtmlScriptsOverride, // ADR 0405 addendum; null follows the setting
            UndidOutsideChange = tab.UndidOutsideChange, // ADR 0853
        };

        if (recovered.TryGetValue(tab.TabId, out RecoveredBuffer? newer))
        {
            return await PlanDirtyAsync(basePlan, newer.Document, cancellationToken).ConfigureAwait(false);
        }

        switch (restore.Outcome)
        {
            case TabRestoreOutcome.Clean clean:
            {
                (TextDocument? doc, string? problem) = await LoadAsync(clean.Path, cancellationToken).ConfigureAwait(false);
                return doc is null
                    ? basePlan with { Notices = [Notice(clean.Path, $"\"{Name(clean.Path)}\" could not be reopened ({problem}), so its tab was not restored.")] }
                    : basePlan with { Document = doc };
            }

            case TabRestoreOutcome.DirtyRestored dirty:
                return dirty.DiskChange switch
                {
                    DiskChange.Unchanged or DiskChange.NotApplicable => await PlanDirtyAsync(basePlan, dirty.Buffer, cancellationToken).ConfigureAwait(false),
                    DiskChange.Changed => basePlan with
                    {
                        Document = dirty.Buffer, Clean = false, ExternallyChanged = true,
                        Notices = [Notice(dirty.Buffer.Disk!.Path, $"\"{Name(dirty.Buffer.Disk.Path)}\" was changed on disk while Folio was closed. Your unsaved version was restored. Saving asks before it overwrites the newer file.")],
                    },
                    DiskChange.Missing => basePlan with
                    {
                        Document = dirty.Buffer, Clean = false,
                        Notices = [Notice(dirty.Buffer.Disk!.Path, $"\"{Name(dirty.Buffer.Disk.Path)}\" no longer exists. Your unsaved text was restored; saving creates the file again.")],
                    },
                    _ => basePlan with
                    {
                        Document = dirty.Buffer, Clean = false,
                        Notices = [Notice(dirty.Buffer.Disk!.Path, $"Folio could not read \"{Name(dirty.Buffer.Disk.Path)}\" to check whether it changed. Your unsaved text was restored.")],
                    },
                };

            case TabRestoreOutcome.Missing missing:
                return basePlan with { Notices = [Notice(missing.Path, $"\"{Name(missing.Path)}\" no longer exists, so its tab was not reopened. If the file was moved, open it from its new place.")] };

            case TabRestoreOutcome.BufferUnavailable lost when lost.Path is not null:
            {
                (TextDocument? doc, string? problem) = await LoadAsync(lost.Path, cancellationToken).ConfigureAwait(false);
                string notice = $"Your unsaved changes to \"{Name(lost.Path)}\" could not be restored: {SavedCopyProblem(lost.Reason)}.";
                return doc is null
                    ? basePlan with { Notices = [Notice(lost.Path, $"{notice} The file could not be reopened either ({problem}).") + KeptCopy(lost)] }
                    : basePlan with { Document = doc, Notices = [Notice(lost.Path, notice + " The file was reopened as it is on disk, without those changes.") + KeptCopy(lost)] };
            }

            case TabRestoreOutcome.BufferUnavailable lostUntitled:
                return basePlan with { Notices = [$"The unsaved text of an untitled document could not be restored: {SavedCopyProblem(lostUntitled.Reason)}." + KeptCopy(lostUntitled)] };

            default:
                return basePlan;
        }
    }

    private Task<TabPlan?> PlanRecoveredAsync(RecoveredBuffer buffer, CancellationToken cancellationToken)
    {
        Guid? id = Guid.TryParse(buffer.TabId, out Guid parsed) ? parsed : null;
        var basePlan = new TabPlan(buffer.Document, null, Clean: false, id, null, ViewMode.Raw, TabViewState.Empty, false, []);
        return PlanDirtyAsync(basePlan, buffer.Document, cancellationToken);
    }

    /// <summary>
    /// A tab with unsaved text: untitled needs no baseline; a file tab gets the file as its baseline when the file
    /// still has exactly the bytes the buffer was based on, otherwise its baseline is unknown (dirty until saved).
    /// </summary>
    private async Task<TabPlan?> PlanDirtyAsync(TabPlan plan, TextDocument buffer, CancellationToken cancellationToken)
    {
        plan = plan with { Document = buffer, Clean = false };
        if (buffer.Disk is not { } original)
        {
            return plan;
        }

        (TextDocument? disk, _) = await LoadAsync(original.Path, cancellationToken).ConfigureAwait(false);
        if (disk?.Disk is { } now
            && string.Equals(now.Sha256, original.Sha256, StringComparison.OrdinalIgnoreCase)
            && now.Length == original.Length)
        {
            return plan with { Baseline = disk };
        }

        return disk is null
            ? plan with { Notices = [Notice(original.Path, $"Folio could not read \"{Name(original.Path)}\" to check whether it changed. Your unsaved text was restored.")] }
            : plan with
            {
                ExternallyChanged = true,
                Notices = [Notice(original.Path, $"\"{Name(original.Path)}\" was changed on disk while Folio was closed. Your unsaved version was restored. Saving asks before it overwrites the newer file.")],
            };
    }

    /// <summary>One restore notice about a file: what happened (naming the file), then its full path on its own line.</summary>
    private static string Notice(string path, string text) => text + Environment.NewLine + path;

    /// <summary>Where the copy is that could not be used (ADR 0855), as the end of a notice; empty when there is none.</summary>
    private static string KeptCopy(TabRestoreOutcome.BufferUnavailable lost) => lost.KeptAt is { } path ? KeptCopy(path) : string.Empty;

    private static string KeptCopy(string path) =>
        Environment.NewLine + "Folio did not delete that copy. It stays there for about 30 days. A text editor shows its text after a short header:" + Environment.NewLine + path;

    private static string Name(string path) => System.IO.Path.GetFileName(path) is { Length: > 0 } name ? name : path;

    /// <summary>Why Folio's saved copy of unsaved text could not be used, in words for the user. Core's reasons are free text
    /// (<see cref="TabRestoreOutcome.BufferUnavailable.Reason"/>); unknown ones are kept in brackets, never hidden.</summary>
    private static string SavedCopyProblem(string reason) => reason switch
    {
        _ when reason.Contains("newer version", StringComparison.OrdinalIgnoreCase) => "Folio's saved copy of them was written by a newer version of Folio, which can read it",
        _ when reason.Contains("missing", StringComparison.OrdinalIgnoreCase) => "Folio's saved copy of them was missing",
        _ when reason.Contains("hash", StringComparison.OrdinalIgnoreCase)
            || reason.Contains("size", StringComparison.OrdinalIgnoreCase)
            || reason.Contains("damaged", StringComparison.OrdinalIgnoreCase)
            || reason.Contains("corrupt", StringComparison.OrdinalIgnoreCase) => "Folio's saved copy of them was damaged",
        _ => $"Folio's saved copy of them could not be read ({reason})",
    };

    private async Task<(TextDocument? Document, string? Problem)> LoadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: cancellationToken).ConfigureAwait(false);
            _app.History?.Opened(load); // the restored tab's opening version, from the bytes just read (ADR 0833)
            return load.Status switch
            {
                DocumentLoadStatus.Loaded when load.Document is not null => (load.Document, null),
                DocumentLoadStatus.Binary => (null, "it is now a binary file."),
                DocumentLoadStatus.TooLarge => (null, "it is now too large to open."),
                _ => (null, "it could not be read."),
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (null, ex is FileNotFoundException or DirectoryNotFoundException ? "the file does not exist." : ex.Message);
        }
    }

    /// <summary>
    /// The crash path (ADR 0800): hands the store a snapshot of the current state now, without waiting for the next
    /// dispatcher turn, so a crash flush right after it writes the very latest edits. UI thread only. Returns false when
    /// the coordinator is not tracking (before restore, during exit, disposed) or the snapshot could not be built; the
    /// store then still has the snapshot of the previous turn.
    /// </summary>
    public bool PushNow()
    {
        if (!_started || _exiting || _disposed)
        {
            return false;
        }

        try
        {
            _persistence.Update(BuildSnapshot());
            UpdatesSent++;
            return true;
        }
        catch (Exception ex)
        {
            // Called while something already failed: never add a second failure.
            _log.LogError(ex, "Session snapshot for the crash flush failed");
            return false;
        }
    }

    // ---- observing ----

    private void Schedule()
    {
        if (!_started || _queued || _exiting || _disposed)
        {
            return;
        }

        _queued = true;
        _dispatcher.Post(Push);
    }

    private void Push()
    {
        _queued = false;
        if (_exiting || _disposed)
        {
            return;
        }

        try
        {
            _persistence.Update(BuildSnapshot());
            UpdatesSent++;
        }
        catch (Exception ex) when (ex is ArgumentException or ObjectDisposedException)
        {
            _log.LogError(ex, "Session update failed");
        }
    }

    private void SyncWindows()
    {
        foreach (WindowViewModel window in _app.Windows)
        {
            if (_windows.Add(window))
            {
                window.PropertyChanged += OnWindowPropertyChanged;
                ((INotifyCollectionChanged)window.Tabs).CollectionChanged += OnTabsChanged;
            }
        }

        foreach (WindowViewModel gone in _windows.Where(w => !_app.Windows.Contains(w)).ToArray())
        {
            Unhook(gone);
            _windows.Remove(gone);
        }

        SyncTabs();
    }

    private void SyncTabs()
    {
        var open = _windows.SelectMany(w => w.Tabs).ToHashSet();
        foreach (DocumentTabViewModel tab in open)
        {
            if (_tabs.Add(tab))
            {
                tab.PropertyChanged += OnTabPropertyChanged;
                tab.DocumentChanged += OnTabDocumentChanged;
            }
        }

        foreach (DocumentTabViewModel gone in _tabs.Where(t => !open.Contains(t)).ToArray())
        {
            Unhook(gone);
            _tabs.Remove(gone);
        }
    }

    private void Unhook(WindowViewModel window)
    {
        window.PropertyChanged -= OnWindowPropertyChanged;
        ((INotifyCollectionChanged)window.Tabs).CollectionChanged -= OnTabsChanged;
    }

    private void Unhook(DocumentTabViewModel tab)
    {
        tab.PropertyChanged -= OnTabPropertyChanged;
        tab.DocumentChanged -= OnTabDocumentChanged;
    }

    private void OnWindowsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        SyncWindows();
        Schedule();
    }

    private void OnTabsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        SyncTabs();
        Schedule();
    }

    private void OnAppPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppViewModel.MostRecentWindow))
        {
            Schedule();
        }
    }

    private void OnWindowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(WindowViewModel.ActiveTab) or nameof(WindowViewModel.Placement) or nameof(WindowViewModel.WorkspaceRoot))
        {
            Schedule();
        }
    }

    private void OnTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DocumentTabViewModel.IsDirty) or nameof(DocumentTabViewModel.ViewMode)
            or nameof(DocumentTabViewModel.ViewState) or nameof(DocumentTabViewModel.FilePath)
            or nameof(DocumentTabViewModel.OwnColor) or nameof(DocumentTabViewModel.WatchMode)
            or nameof(DocumentTabViewModel.HtmlScriptsOverride) or nameof(DocumentTabViewModel.UndidOutsideChange))
        {
            Schedule();
        }
    }

    private void OnTabDocumentChanged(object? sender, DocumentChangedEventArgs e) => Schedule();

    /// <summary>What to create for one tab, decided off the UI thread.</summary>
    /// <remarks>A plan without a <see cref="Document"/> creates no tab and only carries notices.</remarks>
    private sealed record TabPlan(
        TextDocument? Document,
        TextDocument? Baseline,
        bool Clean,
        Guid? Id,
        int? UntitledNumber,
        ViewMode ViewMode,
        TabViewState ViewState,
        bool ExternallyChanged,
        IReadOnlyList<string> Notices)
    {
        /// <summary>The untitled tab's own color from the session (ADR 0823), or null.</summary>
        public TabColor? Color { get; init; }

        /// <summary>The tab's watch mode from the session (ADR 0838), or null for the default.</summary>
        public Folio.Core.Changes.WatchMode? WatchMode { get; init; }

        /// <summary>The HTML tab's "Disable scripts" choice from the session (ADR 0405 addendum), or null to follow the setting.</summary>
        public bool? HtmlScriptsOverride { get; init; }

        /// <summary>The unsaved text is from before another program's change (ADR 0853): the restored tab asks before saving.</summary>
        public bool UndidOutsideChange { get; init; }
    }
}
