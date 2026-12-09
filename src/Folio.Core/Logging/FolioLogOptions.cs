using Microsoft.Extensions.Logging;

namespace Folio.Core.Logging;

/// <summary>Settings for <see cref="FolioLogging"/> (ADR 0055).</summary>
public sealed class FolioLogOptions
{
    /// <summary>Lowest level written. Default <see cref="LogLevel.Information"/>. Can be changed at runtime through <see cref="FolioLogging.MinimumLevel"/>.</summary>
    public LogLevel MinimumLevel { get; init; } = LogLevel.Information;

    /// <summary>Prefix of every log file name; retention only ever touches <c>&lt;prefix&gt;-*.log</c>. Default <c>folio</c>.</summary>
    public string FileNamePrefix { get; init; } = "folio";

    /// <summary>A file is closed and a new one started once it holds this many bytes. Default 5 MiB.</summary>
    public long MaxFileBytes { get; init; } = 5L * 1024 * 1024;

    /// <summary>Retention: at most this many log files are kept (the file being written always survives). Default 10.</summary>
    public int MaxFileCount { get; init; } = 10;

    /// <summary>Retention: at most this many bytes across all log files. Default 50 MiB.</summary>
    public long MaxTotalBytes { get; init; } = 50L * 1024 * 1024;

    /// <summary>Capacity of the in-memory queue between callers and the writer. When full, new events are dropped (and counted), never blocking the caller.</summary>
    public int QueueCapacity { get; init; } = 8192;

    /// <summary>How long <see cref="FolioLogging.Dispose"/> waits for the queue to drain before giving up. Default 5 s.</summary>
    public TimeSpan DisposeTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Clock used for timestamps and day rolling. Tests inject a fake one.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// Receives a single message the first time logging to disk fails (unwritable folder, disk full).
    /// Default writes to <c>Debug</c> and standard error. Exceptions it throws are swallowed.
    /// </summary>
    public Action<string>? FallbackReporter { get; init; }
}
