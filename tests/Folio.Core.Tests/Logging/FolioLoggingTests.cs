using System.Text;
using Folio.Core.Logging;
using Folio.Core.Paths;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Folio.Core.Tests.Logging;

public sealed class FolioLoggingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-log-tests-" + Guid.NewGuid().ToString("N"));

    public FolioLoggingTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string LogsDir => Path.Combine(_root, "logs");

    private static string[] ReadAllLines(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs, new UTF8Encoding(false));
        return sr.ReadToEnd().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
    }

    private string[] AllLines() =>
        Directory.GetFiles(LogsDir, "*.log").SelectMany(ReadAllLines).ToArray();

    [Fact]
    public async Task Recent_lines_hold_the_latest_accepted_lines_oldest_first_and_match_the_file()
    {
        using var logging = FolioLogging.Create(LogsDir, new FolioLogOptions { MinimumLevel = LogLevel.Information });
        ILogger log = logging.LoggerFactory.CreateLogger("Crash.Test");
        Assert.Empty(logging.RecentLines());

        log.LogDebug("below the level: not kept");
        for (int i = 0; i < 250; i++)
        {
            log.LogInformation("line {Number}", i);
        }

        Assert.True(logging.TryFlush(TimeSpan.FromSeconds(10)));
        IReadOnlyList<string> recent = logging.RecentLines();

        Assert.Equal(200, recent.Count);
        Assert.EndsWith("line 50", recent[0], StringComparison.Ordinal);
        Assert.EndsWith("line 249", recent[^1], StringComparison.Ordinal);
        Assert.DoesNotContain(recent, l => l.Contains("below the level", StringComparison.Ordinal));
        Assert.Equal(AllLines()[^200..], recent); // exactly the text the file got
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Writes_to_the_overridden_logs_directory_of_AppPaths()
    {
        string dataDir = Path.Combine(_root, "data");
        AppPaths paths = AppPaths.Resolve(dataDir, _ => null, _ => throw new InvalidOperationException());

        using var logging = FolioLogging.Create(paths);
        logging.LoggerFactory.CreateLogger("Test.Category").LogInformation("hello {Name}", "world");
        await logging.FlushAsync();

        Assert.StartsWith(paths.LogsDirectory, logging.CurrentLogFile, StringComparison.OrdinalIgnoreCase);
        string line = Assert.Single(ReadAllLines(logging.CurrentLogFile!));
        Assert.Matches(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{3}[+-]\d\d:\d\d \[INF\] Test\.Category hello world$", line);
    }

    [Fact]
    public async Task Minimum_level_filters_and_can_change_at_runtime()
    {
        using var logging = FolioLogging.Create(LogsDir, new FolioLogOptions { MinimumLevel = LogLevel.Warning });
        ILogger log = logging.LoggerFactory.CreateLogger("C");
        log.LogInformation("hidden-info");
        log.LogWarning("shown-warning");
        logging.MinimumLevel = LogLevel.Debug;
        log.LogDebug("shown-debug");
        await logging.FlushAsync();

        string[] lines = ReadAllLines(logging.CurrentLogFile!);
        Assert.Equal(2, lines.Length);
        Assert.Contains("[WRN] C shown-warning", lines[0]);
        Assert.Contains("[DBG] C shown-debug", lines[1]);
    }

    [Fact]
    public async Task Exception_and_multiline_message_stay_on_one_line()
    {
        using var logging = FolioLogging.Create(LogsDir);
        ILogger log = logging.LoggerFactory.CreateLogger("C");
        Exception ex;
        try
        {
            throw new InvalidOperationException("outer", new IOException("inner problem"));
        }
        catch (Exception caught)
        {
            ex = caught;
        }

        log.LogError(ex, "failed\nsecond line");
        log.LogInformation("next");
        await logging.FlushAsync();

        string[] lines = ReadAllLines(logging.CurrentLogFile!);
        Assert.Equal(2, lines.Length);
        Assert.Contains("[ERR] C failed\\nsecond line | System.InvalidOperationException: outer", lines[0]);
        Assert.Contains("System.IO.IOException: inner problem", lines[0]);
        Assert.Contains("\\n", lines[0]);
        Assert.Contains("[INF] C next", lines[1]);
    }

    [Fact]
    public async Task A_throwing_message_formatter_does_not_reach_the_caller()
    {
        using var logging = FolioLogging.Create(LogsDir);
        ILogger log = logging.LoggerFactory.CreateLogger("C");

        log.Log<object>(LogLevel.Error, 0, new object(), null, (_, _) => throw new InvalidOperationException("boom"));
        log.LogInformation("still works");
        await logging.FlushAsync();

        Assert.Contains("still works", Assert.Single(ReadAllLines(logging.CurrentLogFile!)));
    }

    [Fact]
    public void Dispose_flushes_events_still_queued()
    {
        using (var logging = FolioLogging.Create(LogsDir))
        {
            ILogger log = logging.LoggerFactory.CreateLogger("C");
            for (int i = 0; i < 500; i++)
            {
                log.LogInformation("event {Index}", i);
            }

            // Deliberately not flushed: Dispose must drain the queue.
        }

        string[] lines = AllLines();
        Assert.Equal(500, lines.Length);
        Assert.Contains("event 499", lines[^1]);
    }

    [Fact]
    public async Task Rolls_by_size_and_every_event_lands_in_exactly_one_file()
    {
        using var logging = FolioLogging.Create(LogsDir, new FolioLogOptions { MaxFileBytes = 400, MaxFileCount = 1000, MaxTotalBytes = long.MaxValue });
        ILogger log = logging.LoggerFactory.CreateLogger("C");
        for (int i = 0; i < 100; i++)
        {
            log.LogInformation("event {Index}", i);
        }

        await logging.FlushAsync();

        string[] files = Directory.GetFiles(LogsDir, "*.log");
        Assert.True(files.Length > 3, $"expected several files, got {files.Length}");
        string[] lines = AllLines();
        Assert.Equal(100, lines.Length);
        Assert.Equal(100, lines.Select(l => l[(l.IndexOf("event ", StringComparison.Ordinal))..]).Distinct().Count());
        Assert.All(files, f => Assert.True(new FileInfo(f).Length < 400 + 200)); // one line may overshoot
    }

    [Fact]
    public async Task Rolls_when_the_day_changes()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 9, 23, 59, 0, TimeSpan.Zero));
        using var logging = FolioLogging.Create(LogsDir, new FolioLogOptions { TimeProvider = clock });
        ILogger log = logging.LoggerFactory.CreateLogger("C");

        log.LogInformation("before midnight");
        await logging.FlushAsync();
        string first = logging.CurrentLogFile!;

        clock.Set(new DateTimeOffset(2026, 12, 10, 0, 1, 0, TimeSpan.Zero));
        log.LogInformation("after midnight");
        await logging.FlushAsync();
        string second = logging.CurrentLogFile!;

        Assert.NotEqual(first, second);
        Assert.Contains("-20261209-", Path.GetFileName(first));
        Assert.Contains("-20261210-", Path.GetFileName(second));
        Assert.Contains("before midnight", Assert.Single(ReadAllLines(first)));
        Assert.Contains("after midnight", Assert.Single(ReadAllLines(second)));
    }

    [Fact]
    public async Task Retention_keeps_at_most_MaxFileCount_files_and_deletes_oldest_first()
    {
        Directory.CreateDirectory(LogsDir);
        var oldFiles = new List<string>();
        for (int i = 0; i < 6; i++)
        {
            string p = Path.Combine(LogsDir, $"folio-20200101-00000{i}-p1-0.log");
            File.WriteAllText(p, "old");
            File.SetLastWriteTimeUtc(p, new DateTime(2020, 1, 1, 0, 0, i, DateTimeKind.Utc));
            oldFiles.Add(p);
        }

        string unrelated = Path.Combine(LogsDir, "notes.txt");
        File.WriteAllText(unrelated, "keep me");

        using var logging = FolioLogging.Create(LogsDir, new FolioLogOptions { MaxFileCount = 4 });
        logging.LoggerFactory.CreateLogger("C").LogInformation("x");
        await logging.FlushAsync();

        string[] remaining = Directory.GetFiles(LogsDir, "folio-*.log");
        Assert.Equal(4, remaining.Length);
        Assert.Contains(logging.CurrentLogFile!, remaining);
        // newest three old files survive, the three oldest are gone
        Assert.All(oldFiles.Skip(3), f => Assert.True(File.Exists(f)));
        Assert.All(oldFiles.Take(3), f => Assert.False(File.Exists(f)));
        Assert.True(File.Exists(unrelated));
    }

    [Fact]
    public async Task Retention_enforces_the_total_size_budget()
    {
        Directory.CreateDirectory(LogsDir);
        for (int i = 0; i < 5; i++)
        {
            string p = Path.Combine(LogsDir, $"folio-20200101-00000{i}-p1-0.log");
            File.WriteAllBytes(p, new byte[1000]);
            File.SetLastWriteTimeUtc(p, new DateTime(2020, 1, 1, 0, 0, i, DateTimeKind.Utc));
        }

        // Budget 2500 minus 500 reserved for the new file leaves room for two 1000-byte old files.
        using var logging = FolioLogging.Create(LogsDir, new FolioLogOptions { MaxFileBytes = 500, MaxTotalBytes = 2500, MaxFileCount = 100 });
        logging.LoggerFactory.CreateLogger("C").LogInformation("x");
        await logging.FlushAsync();

        string[] old = Directory.GetFiles(LogsDir, "folio-2020*.log");
        Assert.Equal(2, old.Length);
        Assert.Contains(old, f => f.EndsWith("000004-p1-0.log", StringComparison.Ordinal));
        Assert.Contains(old, f => f.EndsWith("000003-p1-0.log", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_file_held_open_by_another_writer_is_not_deleted_and_does_not_break_logging()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), HeldFile.OnlyOnWindows);

        Directory.CreateDirectory(LogsDir);
        string busy = Path.Combine(LogsDir, "folio-20200101-000000-p1-0.log");
        using var held = new FileStream(busy, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        File.SetLastWriteTimeUtc(busy, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        using var logging = FolioLogging.Create(LogsDir, new FolioLogOptions { MaxFileCount = 1 });
        logging.LoggerFactory.CreateLogger("C").LogInformation("still logging");
        await logging.FlushAsync();

        Assert.False(logging.IsDegraded);
        Assert.True(File.Exists(busy));
        Assert.Contains("still logging", Assert.Single(ReadAllLines(logging.CurrentLogFile!)));
    }

    [Fact]
    public async Task Two_writers_to_the_same_directory_concurrently_neither_crash_nor_corrupt()
    {
        const int perWriter = 2000;
        using var a = FolioLogging.Create(LogsDir, new FolioLogOptions { MaxFileBytes = 20_000, MaxFileCount = 1000, MaxTotalBytes = long.MaxValue });
        using var b = FolioLogging.Create(LogsDir, new FolioLogOptions { MaxFileBytes = 20_000, MaxFileCount = 1000, MaxTotalBytes = long.MaxValue });

        Task Write(FolioLogging l, string tag) => Task.Run(() =>
        {
            ILogger log = l.LoggerFactory.CreateLogger(tag);
            for (int i = 0; i < perWriter; i++)
            {
                log.LogInformation("{Tag} number {Index}", tag, i);
            }
        });

        await Task.WhenAll(Write(a, "A"), Write(b, "B"));
        await Task.WhenAll(a.FlushAsync(), b.FlushAsync());

        Assert.False(a.IsDegraded);
        Assert.False(b.IsDegraded);
        string[] lines = AllLines();
        Assert.Equal(2 * perWriter, lines.Length);
        Assert.All(lines, l => Assert.Matches(@"^\S+ \[INF\] [AB] [AB] number \d+$", l)); // no torn or interleaved lines
        Assert.Equal(perWriter, lines.Count(l => l.Contains("] A A number ", StringComparison.Ordinal)));
        Assert.Equal(perWriter, lines.Count(l => l.Contains("] B B number ", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Unwritable_directory_does_not_throw_degrades_and_reports_once()
    {
        // A regular file where the logs directory should be makes CreateDirectory fail deterministically.
        string blocker = Path.Combine(_root, "blocker");
        File.WriteAllText(blocker, "not a directory");
        var reports = new List<string>();

        using var logging = FolioLogging.Create(
            Path.Combine(blocker, "logs"),
            new FolioLogOptions { FallbackReporter = m => { lock (reports) { reports.Add(m); } } });
        ILogger log = logging.LoggerFactory.CreateLogger("C");

        log.LogError(new InvalidOperationException("x"), "first");
        await logging.FlushAsync();
        for (int i = 0; i < 100; i++)
        {
            log.LogError("more {I}", i);
        }

        await logging.FlushAsync();

        Assert.True(logging.IsDegraded);
        Assert.Null(logging.CurrentLogFile);
        lock (reports)
        {
            string report = Assert.Single(reports);
            Assert.Contains("failed and is disabled", report);
        }
    }

    [Fact]
    public async Task A_throwing_fallback_reporter_is_swallowed()
    {
        string blocker = Path.Combine(_root, "blocker2");
        File.WriteAllText(blocker, "x");
        using var logging = FolioLogging.Create(
            Path.Combine(blocker, "logs"),
            new FolioLogOptions { FallbackReporter = _ => throw new InvalidOperationException("reporter broke") });

        logging.LoggerFactory.CreateLogger("C").LogError("x");
        await logging.FlushAsync();

        Assert.True(logging.IsDegraded);
    }

    [Fact]
    public async Task Logging_after_dispose_is_a_harmless_no_op()
    {
        var logging = FolioLogging.Create(LogsDir);
        ILogger log = logging.LoggerFactory.CreateLogger("C");
        log.LogInformation("before");
        logging.Dispose();

        log.LogInformation("after");
        logging.Dispose();
        await logging.FlushAsync(); // completes instead of hanging

        Assert.Contains("before", Assert.Single(AllLines()));
    }

    [Fact]
    public void HashPath_is_stable_case_and_separator_insensitive_and_hides_the_path()
    {
        string a = LogPrivacy.HashPath(@"C:\Users\Alice\secret plan.md");
        string b = LogPrivacy.HashPath("c:/users/alice/SECRET PLAN.md");
        string c = LogPrivacy.HashPath(@"C:\Users\Alice\other.md");

        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
        Assert.Matches("^path:[0-9a-f]{12}$", a);
        Assert.DoesNotContain("Alice", a, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("path:none", LogPrivacy.HashPath(null));
    }

    private sealed class FakeClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public void Set(DateTimeOffset now) => _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
