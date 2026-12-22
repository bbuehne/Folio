using Folio.App.Wpf.Interop;
using Folio.Core.Logging;
using Folio.Core.Paths;
using Folio.Core.Session;
using Folio.Core.Settings;
using Folio.ViewModels;
using Folio.ViewModels.Session;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf;

/// <summary>
/// The shell's part of session restore and hot exit (ADR 0080 to 0082, 0100 to 0102): owns the
/// <see cref="SessionStore"/> (through <see cref="SessionStorePersistence"/>), starts reading the previous session as
/// soon as it is created (before WPF is up), applies the <c>hotExit</c> setting live, logs every write, and hands the
/// restored session to the view models' <see cref="SessionCoordinator"/> with the current monitors' work areas.
/// </summary>
/// <remarks>Kept separate from <see cref="PrimaryShell"/> so startup ordering stays readable there.</remarks>
internal sealed class ShellSession : IDisposable
{
    private readonly SettingsStore _settings;
    private readonly ILogger _log;
    private readonly SessionStorePersistence _persistence;
    private readonly Task<SessionRestoreResult> _restore;
    private SessionCoordinator? _coordinator;

    public ShellSession(AppPaths paths, SettingsStore settings, ILoggerFactory loggers)
    {
        _settings = settings;
        _log = loggers.CreateLogger("Folio.Session");
        bool hotExit = settings.Current.HotExit;
        TimeSpan? testDebounce = TestDebounce(paths);
        TimeSpan? testStepPause = TestStepPause(paths);
        _persistence = new SessionStorePersistence(
            enabled => testDebounce is { } debounce
                ? new SessionStore(paths, new SessionStoreOptions
                {
                    HotExitEnabled = enabled,
                    BackgroundFailure = ex => _log.LogError(ex, "Session background write failed"),
                    Debounce = debounce,
                    MaxDelay = debounce,
                    TestStepPause = testStepPause,
                })
                : new SessionStore(paths, new SessionStoreOptions
                {
                    HotExitEnabled = enabled,
                    BackgroundFailure = ex => _log.LogError(ex, "Session background write failed"),
                    TestStepPause = testStepPause,
                }),
            hotExit);
        if (testDebounce is { } shown)
        {
            _log.LogWarning("Test session debounce {Debounce} ({Variable}, overridden data directory only)", shown, TestDebounceVariable);
        }

        if (testStepPause is { } pause)
        {
            _log.LogWarning("Test pause of {Pause} at every session write step ({Variable}, overridden data directory only)", pause, TestStepPauseVariable);
        }
        _persistence.WriteCompleted += OnWriteCompleted;
        settings.Changed += OnSettingsChanged;
        _log.LogInformation("Session store at {Path}; hot exit {HotExit}", LogPrivacy.OwnPath(_persistence.Store.SessionFilePath), hotExit);

        // Reading starts now, on the thread pool, while the WPF application is being built.
        _restore = _persistence.RestoreAsync();
    }

    /// <summary>
    /// Test hook (ADR 0800): seconds of quiet before a background session write, instead of 1 s (at most 5 s). Honoured only
    /// with an overridden data directory, like every <c>FOLIO_TEST_*</c> hook. A long value proves that only the crash path
    /// wrote the unsaved buffers.
    /// </summary>
    internal const string TestDebounceVariable = "FOLIO_TEST_SESSION_DEBOUNCE_SECONDS";

    private static TimeSpan? TestDebounce(AppPaths paths) =>
        paths.IsOverridden
        && int.TryParse(Environment.GetEnvironmentVariable(TestDebounceVariable), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int seconds)
        && seconds is > 0 and <= 86_400
            ? TimeSpan.FromSeconds(seconds)
            : null;

    /// <summary>
    /// Test hook (folio-8gx.12): milliseconds to pause at every step of every session write, so a process test can kill
    /// Folio between any two steps. Honoured only with an overridden data directory.
    /// </summary>
    internal const string TestStepPauseVariable = "FOLIO_TEST_SESSION_STEP_PAUSE_MS";

    private static TimeSpan? TestStepPause(AppPaths paths) =>
        paths.IsOverridden
        && int.TryParse(Environment.GetEnvironmentVariable(TestStepPauseVariable), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int ms)
        && ms is > 0 and <= 60_000
            ? TimeSpan.FromMilliseconds(ms)
            : null;

    /// <summary>Creates the view-model coordinator for <paramref name="app"/>. Call once, on the UI thread.</summary>
    public SessionCoordinator Attach(AppViewModel app, IUiDispatcher dispatcher)
    {
        _coordinator = new SessionCoordinator(app, _persistence, dispatcher, _log);
        return _coordinator;
    }

    /// <summary>
    /// Waits for the previous session, recreates its windows and tabs, and starts tracking changes. On any unexpected
    /// failure it logs, starts tracking anyway and returns <see cref="SessionRestoreReport.Empty"/>: startup never fails
    /// because of the session.
    /// </summary>
    public async Task<SessionRestoreReport> RestoreAsync()
    {
        SessionCoordinator coordinator = _coordinator ?? throw new InvalidOperationException("Attach the app view model first.");
        try
        {
            SessionRestoreResult result = await _restore.ConfigureAwait(true);
            return await coordinator.RestoreAsync(result, MonitorInterop.GetWorkAreas()).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Session restore failed; starting without the previous session");
            _persistence.CompleteRestore();
            coordinator.Start();
            return SessionRestoreReport.Empty;
        }
    }

    /// <summary>Shows the restore notices (files gone, buffers lost, files changed), if any.</summary>
    public Task ShowNoticesAsync(SessionRestoreReport report) =>
        _coordinator?.ShowNoticesAsync(report) ?? Task.CompletedTask;

    /// <summary>
    /// The crash path (ADR 0800), any thread: gives the store a snapshot of this moment (directly on the UI thread; from
    /// another thread only if the UI thread takes it within half a second), then writes it within what is left of
    /// <paramref name="timeout"/>. Returns one line for the log and the crash report. Never throws.
    /// </summary>
    public string FlushForCrash(TimeSpan timeout, System.Windows.Threading.Dispatcher? ui)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        bool fresh = false;
        try
        {
            if (_coordinator is { } coordinator && ui is not null && !ui.HasShutdownFinished)
            {
                if (ui.CheckAccess())
                {
                    fresh = coordinator.PushNow();
                }
                else
                {
                    // Invoke's timeout bounds only the wait to start; PushNow itself only builds an immutable snapshot.
                    object? result = ui.Invoke(
                        System.Windows.Threading.DispatcherPriority.Send,
                        TimeSpan.FromMilliseconds(500),
                        new Func<bool>(coordinator.PushNow));
                    fresh = result is true;
                }
            }
        }
        catch (Exception)
        {
            // The UI state may be what failed: the store still has the snapshot of the previous dispatcher turn.
        }

        TimeSpan left = timeout - System.Diagnostics.Stopwatch.GetElapsedTime(started);
        CrashFlushResult result2 = _persistence.Store.FlushForCrash(left < TimeSpan.Zero ? TimeSpan.Zero : left);
        string counts = result2.Write is { } w
            ? $", buffers written {w.BuffersWritten}, reused {w.BuffersReused}, unprotected tabs {w.UnprotectedTabIds.Count}"
            : string.Empty;
        return $"{result2.Outcome} in {result2.Elapsed.TotalMilliseconds:F0} ms{counts}; snapshot of this moment {(fresh ? "yes" : "no (previous turn's)")}; hot exit {(_persistence.HotExitEnabled ? "on" : "off")}"
            + (result2.Error is { } error ? "; " + error : string.Empty);
    }

    /// <summary>
    /// After a non-fatal UI-thread exception (ADR 0800): snapshot now and write it in the background, so the unsaved
    /// buffers are on disk before anything else can fail. UI thread; never throws.
    /// </summary>
    public void FlushAfterUiException()
    {
        try
        {
            _coordinator?.PushNow();
            _ = _persistence.FlushAsync().ContinueWith(
                t => _log.LogError(t.Exception, "Session flush after a UI exception failed"),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Session flush after a UI exception could not start");
        }
    }

    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        _coordinator?.Dispose();
        // After a normal exit the store has already written the final session and this does nothing; otherwise
        // (shutdown without the exit flow) it flushes the latest snapshot.
        _persistence.Dispose();
        _persistence.WriteCompleted -= OnWriteCompleted;
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.OldSettings.HotExit != e.NewSettings.HotExit)
        {
            _persistence.HotExitEnabled = e.NewSettings.HotExit;
            _log.LogInformation("Hot exit turned {State}", e.NewSettings.HotExit ? "on" : "off");
        }
    }

    /// <summary>This process's log file, for the notice that unsaved text is not protected (ADR 0855); set by the shell.</summary>
    public Func<string?>? CurrentLogFile { get; set; }

    private void OnWriteCompleted(object? sender, SessionFlushResult result)
    {
        _coordinator?.NoteWriteResult(result, CurrentLogFile?.Invoke());
        if (!result.Succeeded)
        {
            _log.LogWarning(
                "Session write failed; the previous session stays in place: {Diagnostics}",
                string.Join("; ", result.Diagnostics.Select(d => $"{d.Code}: {d.Message}")));
            return;
        }

        _log.LogDebug(
            "Session written (buffers written {Written}, reused {Reused}, orphans deleted {Deleted}, unprotected tabs {Unprotected})",
            result.BuffersWritten, result.BuffersReused, result.OrphansDeleted, result.UnprotectedTabIds.Count);
        foreach (SessionDiagnostic diagnostic in result.Diagnostics)
        {
            _log.LogWarning("Session: {Code} {Message} (tab {TabId})", diagnostic.Code, diagnostic.Message, diagnostic.TabId);
        }
    }
}
