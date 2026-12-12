using System.IO;
using Folio.Core.Diagnostics;
using Folio.Core.Logging;
using Folio.Core.Paths;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf;

/// <summary>
/// The crash handler (SPEC 5.10, ADR 0800). Installed by <see cref="Program"/> right after logging starts:
/// <list type="bullet">
/// <item><c>AppDomain.UnhandledException</c> (any thread; the process ends after it): <see cref="HandleFatal"/> flushes the
/// unsaved buffers through <see cref="SessionFlush"/>, writes a crash report and flushes the log, each step time-boxed and
/// guarded so a failure in one never stops the next;</item>
/// <item><c>TaskScheduler.UnobservedTaskException</c>: logged and marked observed; never a crash;</item>
/// <item>the UI thread's <c>DispatcherUnhandledException</c> goes through <see cref="RecordUiException"/> (called by
/// <see cref="PrimaryShell"/>): Folio keeps running after one, but a storm of them is fatal.</item>
/// </list>
/// First-chance exceptions are not crashes and are not observed. The handler never writes a user's file: only the
/// hot-exit store, the crash folder and the log.
/// </summary>
internal sealed class CrashHandler
{
    /// <summary>Longest the crash path waits for the unsaved buffers to reach the disk.</summary>
    internal static readonly TimeSpan SessionFlushTimeout = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan LogFlushTimeout = TimeSpan.FromSeconds(2);

    private readonly AppPaths _paths;
    private readonly FolioLogging _logging;
    private readonly ILogger _log;
    private readonly string _version;
    private readonly DateTimeOffset _startedAt;
    private readonly ExceptionStormGuard _storm = new();
    private int _handling;
    private int _installed;

    public CrashHandler(AppPaths paths, FolioLogging logging, ILogger log, string version, DateTimeOffset startedAt)
    {
        _paths = paths;
        _logging = logging;
        _log = log;
        _version = version;
        _startedAt = startedAt;
    }

    /// <summary>
    /// Writes the unsaved buffers now within the given time and describes the outcome in one line; null until the session
    /// exists. Set by the primary shell; must be callable from any thread and never throw.
    /// </summary>
    public Func<TimeSpan, string>? SessionFlush { get; set; }

    /// <summary>The WebView2 Runtime version in use, or null; read at crash time, so it must be cheap and never throw.</summary>
    public Func<string?>? WebView2Version { get; set; }

    /// <summary>The path of the last crash report this process wrote, or null.</summary>
    public string? LastReportPath { get; private set; }

    /// <summary>Hooks the process-wide events. Idempotent.</summary>
    public void InstallProcessHandlers()
    {
        if (Interlocked.Exchange(ref _installed, 1) != 0)
        {
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    /// <summary>Removes the process-wide handlers (end of <see cref="Program.Main"/>).</summary>
    public void UninstallProcessHandlers()
    {
        if (Interlocked.Exchange(ref _installed, 0) == 0)
        {
            return;
        }

        AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
        TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
    }

    /// <summary>
    /// Records one unhandled UI-thread exception (already marked handled by the caller). Logs it and returns false when
    /// Folio can keep running; returns true when it completes a storm (<see cref="ExceptionStormGuard"/>): the caller then
    /// calls <see cref="HandleFatal"/> and ends the process.
    /// </summary>
    public bool RecordUiException(Exception exception)
    {
        bool storm = _storm.Record();
        _log.LogError(exception, storm
            ? "Unhandled exception on the UI thread: {Count} within {Window}; ending Folio after saving the unsaved buffers"
            : "Unhandled exception on the UI thread (Folio keeps running; {Count} within {Window} end it)",
            _storm.Threshold, _storm.Window);
        return storm;
    }

    /// <summary>
    /// The fatal path: flush the unsaved buffers, write the crash report, flush the log. Never re-entrant (a crash inside
    /// it returns at once) and never throws. Returns the crash report's path, or null.
    /// </summary>
    /// <param name="kind">Which handler saw it.</param>
    /// <param name="exception">The exception, or null.</param>
    /// <param name="nonException">What the runtime handed over when it was not an exception.</param>
    public string? HandleFatal(string kind, Exception? exception, object? nonException = null)
    {
        if (Interlocked.Exchange(ref _handling, 1) != 0)
        {
            return null;
        }

        try
        {
            try
            {
                _log.LogCritical(exception, "Fatal: {Kind}; saving unsaved buffers and writing a crash report", kind);
            }
            catch (Exception)
            {
            }

            string flush = "the session did not exist yet; nothing to save";
            try
            {
                if (SessionFlush is { } sessionFlush)
                {
                    flush = sessionFlush(SessionFlushTimeout);
                }
            }
            catch (Exception ex)
            {
                flush = $"failed: {ex.GetType().Name}: {ex.Message}";
            }

            try
            {
                _log.LogCritical("Crash flush of unsaved buffers: {Outcome}", flush);
            }
            catch (Exception)
            {
            }

            string? webView2 = null;
            try
            {
                webView2 = WebView2Version?.Invoke();
            }
            catch (Exception)
            {
            }

            IReadOnlyList<string> recent = [];
            try
            {
                recent = _logging.RecentLines();
            }
            catch (Exception)
            {
            }

            string? report = CrashReport.Write(_paths.CrashDirectory, new CrashReportInfo(
                kind, exception, IsTerminating: true, _version, _startedAt, DateTimeOffset.Now, webView2, flush, recent)
            {
                NonExceptionObject = nonException?.ToString(),
            });
            LastReportPath = report;
            try
            {
                if (report is not null)
                {
                    _log.LogCritical("Crash report written: {File}", Path.GetFileName(report));
                }
                else
                {
                    _log.LogCritical("The crash report could not be written");
                }
            }
            catch (Exception)
            {
            }

            _logging.TryFlush(LogFlushTimeout);
            return report;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e) =>
        HandleFatal(
            e.IsTerminating ? "AppDomain.UnhandledException" : "AppDomain.UnhandledException (not terminating)",
            e.ExceptionObject as Exception,
            e.ExceptionObject is Exception ? null : e.ExceptionObject);

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        // A task nobody awaited failed: a bug worth a log line, never a reason to end Folio (the .NET default since 4.5).
        try
        {
            _log.LogWarning(e.Exception, "Unobserved task exception (Folio keeps running)");
        }
        catch (Exception)
        {
        }

        e.SetObserved();
    }
}
