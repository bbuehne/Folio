using Folio.Core.Paths;
using Microsoft.Extensions.Logging;

namespace Folio.Core.Logging;

/// <summary>
/// Owns Folio's logging pipeline (ADR 0055): an <see cref="ILoggerFactory"/> whose only provider writes
/// rolling UTF-8 text files to <see cref="AppPaths.LogsDirectory"/> from a background thread.
/// Callers never block and never see an exception from logging. Create one per process, early,
/// and dispose it at shutdown so queued events are flushed.
/// </summary>
public sealed class FolioLogging : IDisposable
{
    private readonly RollingFileLoggerProvider _provider;
    private readonly LoggerFactory _factory;

    private FolioLogging(RollingFileLoggerProvider provider)
    {
        _provider = provider;
        _factory = new LoggerFactory();
        _factory.AddProvider(provider);
    }

    /// <summary>The factory that Core, ViewModels and the shell create their loggers from.</summary>
    public ILoggerFactory LoggerFactory => _factory;

    /// <summary>Current minimum level; may be changed at any time from any thread (for example when settings reload).</summary>
    public LogLevel MinimumLevel
    {
        get => _provider.MinimumLevel;
        set => _provider.MinimumLevel = value;
    }

    /// <summary>The directory log files are written to.</summary>
    public string LogsDirectory => _provider.LogsDirectory;

    /// <summary>Full path of the file currently open for writing, or null before the first event or after a failure.</summary>
    public string? CurrentLogFile => _provider.CurrentFile;

    /// <summary>True once writing to disk failed and logging degraded to a no-op.</summary>
    public bool IsDegraded => _provider.IsDegraded;

    /// <summary>Creates logging that writes to <paramref name="paths"/>' <see cref="AppPaths.LogsDirectory"/>. Returns immediately; the folder is created on the writer thread.</summary>
    public static FolioLogging Create(AppPaths paths, FolioLogOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return Create(paths.LogsDirectory, options);
    }

    /// <summary>Creates logging that writes to an explicit directory.</summary>
    public static FolioLogging Create(string logsDirectory, FolioLogOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logsDirectory);
        return new FolioLogging(new RollingFileLoggerProvider(logsDirectory, options ?? new FolioLogOptions()));
    }

    /// <summary>Completes when every event queued before this call has been written and flushed to the file.</summary>
    public Task FlushAsync() => _provider.FlushAsync();

    /// <summary>
    /// The crash path (ADR 0800): waits at most <paramref name="timeout"/> for queued events to reach the file. True when
    /// they did. Never throws.
    /// </summary>
    public bool TryFlush(TimeSpan timeout)
    {
        try
        {
            return _provider.FlushAsync().Wait(timeout);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>The latest log lines of this process (the same text the log file gets), oldest first; for crash reports (ADR 0800).</summary>
    public IReadOnlyList<string> RecentLines() => _provider.RecentLines();

    /// <summary>Flushes queued events (waiting up to <see cref="FolioLogOptions.DisposeTimeout"/>) and closes the file.</summary>
    public void Dispose() => _factory.Dispose();
}
