using System.Diagnostics;
using System.Text;
using System.Threading.Channels;
using Folio.Core.Paths;
using Microsoft.Extensions.Logging;

namespace Folio.Core.Logging;

/// <summary>
/// File sink for <see cref="ILogger"/>. Producers format a line and enqueue it (never blocking); a single
/// consumer task owns the file, rolls it by size and by day, applies retention, and flushes whenever the
/// queue runs dry so a crash loses at most the events still in flight. Every process writes its own files
/// (name includes the process id), so concurrent Folio instances and the CLI client never share a handle.
/// </summary>
internal sealed class RollingFileLoggerProvider : ILoggerProvider
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly string _directory;
    private readonly FolioLogOptions _options;
    private readonly Channel<Item> _channel;
    private readonly Task _consumer;
    private readonly int _processId = Environment.ProcessId;
    private int _minimumLevel;
    private long _dropped;
    private int _disposed;
    private volatile string? _currentFile;
    private volatile bool _degraded;
    private int _reported;

    // Consumer-thread state.
    private FileStream? _stream;
    private DateOnly _fileDay;
    private long _fileBytes;

    public RollingFileLoggerProvider(string directory, FolioLogOptions options)
    {
        _directory = directory;
        _options = options;
        _minimumLevel = (int)options.MinimumLevel;
        _channel = Channel.CreateBounded<Item>(new BoundedChannelOptions(Math.Max(16, options.QueueCapacity))
        {
            SingleReader = true,
            FullMode = BoundedChannelFullMode.Wait, // TryWrite fails when full; the drop is counted.
        });
        _consumer = Task.Factory.StartNew(
            ConsumeAsync, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
    }

    public LogLevel MinimumLevel
    {
        get => (LogLevel)Volatile.Read(ref _minimumLevel);
        set => Volatile.Write(ref _minimumLevel, (int)value);
    }

    public string LogsDirectory => _directory;
    public string? CurrentFile => _currentFile;
    public bool IsDegraded => _degraded;

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    public Task FlushAsync()
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_channel.Writer.TryWrite(new Item(default, null, tcs)))
        {
            tcs.TrySetResult(); // full or completed: nothing sensible to wait for
        }

        return tcs.Task;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _channel.Writer.TryComplete();
        try
        {
            _consumer.Wait(_options.DisposeTimeout);
        }
        catch (Exception)
        {
            // The consumer never throws; a wait failure must not reach callers either.
        }
    }

    /// <summary>How many of the latest lines <see cref="RecentLines"/> keeps in memory (for crash reports, ADR 0800).</summary>
    internal const int RecentCapacity = 200;

    private readonly string[] _recent = new string[RecentCapacity];
    private readonly Lock _recentGate = new();
    private int _recentNext;
    private int _recentCount;

    /// <summary>The latest lines this provider accepted, oldest first (at most <see cref="RecentCapacity"/>). Any thread.</summary>
    public IReadOnlyList<string> RecentLines()
    {
        lock (_recentGate)
        {
            var lines = new string[_recentCount];
            int start = (_recentNext - _recentCount + RecentCapacity) % RecentCapacity;
            for (int i = 0; i < _recentCount; i++)
            {
                lines[i] = _recent[(start + i) % RecentCapacity];
            }

            return lines;
        }
    }

    private void Enqueue(DateTimeOffset timestamp, string line)
    {
        lock (_recentGate)
        {
            _recent[_recentNext] = line;
            _recentNext = (_recentNext + 1) % RecentCapacity;
            _recentCount = Math.Min(_recentCount + 1, RecentCapacity);
        }

        if (!_channel.Writer.TryWrite(new Item(timestamp, line, null)))
        {
            Interlocked.Increment(ref _dropped);
        }
    }

    private async Task ConsumeAsync()
    {
        ChannelReader<Item> reader = _channel.Reader;
        try
        {
            while (await reader.WaitToReadAsync().ConfigureAwait(false))
            {
                var waiters = new List<TaskCompletionSource>();
                while (reader.TryRead(out Item item))
                {
                    if (item.Flush is not null)
                    {
                        waiters.Add(item.Flush);
                    }
                    else
                    {
                        WriteLine(item.Timestamp, item.Line!);
                    }
                }

                ReportDropped();
                FlushStream();
                foreach (TaskCompletionSource w in waiters)
                {
                    w.TrySetResult();
                }
            }
        }
        catch (Exception ex)
        {
            Degrade(ex); // defensive: nothing here is expected to throw
        }
        finally
        {
            ReportDropped();
            CloseStream();
        }
    }

    private void ReportDropped()
    {
        long dropped = Interlocked.Exchange(ref _dropped, 0);
        if (dropped > 0)
        {
            DateTimeOffset now = _options.TimeProvider.GetLocalNow();
            WriteLine(now, LogLineFormatter.Format(
                now, LogLevel.Warning, "Folio.Logging", $"{dropped} log events were dropped because the queue was full.", null));
        }
    }

    private void WriteLine(DateTimeOffset timestamp, string line)
    {
        if (_degraded)
        {
            return;
        }

        try
        {
            DateOnly day = DateOnly.FromDateTime(timestamp.DateTime);
            if (_stream is null || _fileBytes >= _options.MaxFileBytes || day != _fileDay)
            {
                OpenNewFile(day);
            }

            byte[] bytes = Utf8NoBom.GetBytes(line + "\r\n");
            _stream!.Write(bytes, 0, bytes.Length);
            _fileBytes += bytes.Length;
        }
        catch (Exception ex)
        {
            Degrade(ex);
        }
    }

    private void FlushStream()
    {
        try
        {
            _stream?.Flush();
        }
        catch (Exception ex)
        {
            Degrade(ex);
        }
    }

    private void OpenNewFile(DateOnly day)
    {
        CloseStream();
        Directory.CreateDirectory(_directory);

        DateTimeOffset now = _options.TimeProvider.GetLocalNow();
        string stem = $"{_options.FileNamePrefix}-{day:yyyyMMdd}-{now:HHmmss}-p{_processId}";
        for (int seq = 0; ; seq++)
        {
            string path = Path.Combine(_directory, $"{stem}-{seq}.log");
            try
            {
                // CreateNew: never reuse (and so never interleave with) another writer's file.
                _stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4096, FileOptions.None);
                _currentFile = path;
                break;
            }
            catch (IOException) when (File.Exists(path) && seq < 1000)
            {
                // Name taken (same second, same pid, e.g. a second FolioLogging in-process): try the next suffix.
            }
        }

        _fileDay = day;
        _fileBytes = 0;
        ApplyRetention(_currentFile!);
    }

    private void ApplyRetention(string keepPath)
    {
        try
        {
            var files = new DirectoryInfo(_directory)
                .EnumerateFiles($"{_options.FileNamePrefix}-*.log")
                .Where(f => !string.Equals(f.FullName, keepPath, PathIdentity.Comparison))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .ThenByDescending(f => f.Name, StringComparer.Ordinal)
                .ToList();

            int keepOthers = Math.Max(0, _options.MaxFileCount - 1); // the current file counts
            long budget = Math.Max(0, _options.MaxTotalBytes - _options.MaxFileBytes); // reserve room for the new file
            long used = 0;
            int kept = 0;
            foreach (FileInfo f in files)
            {
                long len = SafeLength(f);
                if (kept < keepOthers && used + len <= budget)
                {
                    kept++;
                    used += len;
                    continue;
                }

                try
                {
                    f.Delete(); // fails (ignored) while another Folio process still has it open
                }
                catch (Exception)
                {
                }
            }
        }
        catch (Exception)
        {
            // Retention is best effort; logging itself continues.
        }
    }

    private static long SafeLength(FileInfo f)
    {
        try
        {
            return f.Length;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    private void CloseStream()
    {
        FileStream? s = _stream;
        _stream = null;
        _currentFile = null;
        if (s is null)
        {
            return;
        }

        try
        {
            s.Flush();
            s.Dispose();
        }
        catch (Exception)
        {
        }
    }

    private void Degrade(Exception ex)
    {
        _degraded = true;
        CloseStream();
        if (Interlocked.Exchange(ref _reported, 1) != 0)
        {
            return;
        }

        string message = $"Folio logging to '{_directory}' failed and is disabled for this session: {ex.GetType().Name}: {ex.Message}";
        try
        {
            if (_options.FallbackReporter is { } reporter)
            {
                reporter(message);
            }
            else
            {
                Debug.WriteLine(message);
                Console.Error.WriteLine(message);
            }
        }
        catch (Exception)
        {
        }
    }

    private readonly record struct Item(DateTimeOffset Timestamp, string? Line, TaskCompletionSource? Flush);

    private sealed class FileLogger(RollingFileLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) =>
            logLevel != LogLevel.None && !owner._degraded && logLevel >= owner.MinimumLevel;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            try
            {
                DateTimeOffset now = owner._options.TimeProvider.GetLocalNow();
                string message = formatter(state, exception);
                owner.Enqueue(now, LogLineFormatter.Format(now, logLevel, category, message, exception));
            }
            catch (Exception)
            {
                // A throwing ToString/formatter in caller code must never break the caller through logging.
            }
        }
    }
}
