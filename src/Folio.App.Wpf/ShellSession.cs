using Folio.App.Wpf.Interop;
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
        _persistence = new SessionStorePersistence(
            enabled => new SessionStore(paths, new SessionStoreOptions
            {
                HotExitEnabled = enabled,
                BackgroundFailure = ex => _log.LogError(ex, "Session background write failed"),
            }),
            hotExit);
        _persistence.WriteCompleted += OnWriteCompleted;
        settings.Changed += OnSettingsChanged;
        _log.LogInformation("Session store at {Path}; hot exit {HotExit}", _persistence.Store.SessionFilePath, hotExit);

        // Reading starts now, on the thread pool, while the WPF application is being built.
        _restore = _persistence.RestoreAsync();
    }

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

    private void OnWriteCompleted(object? sender, SessionFlushResult result)
    {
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
