using Folio.Core.Diagnostics;
using Folio.Core.Paths;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Folio.Core.Tests.Diagnostics;

/// <summary>The run marker, crash reports and the UI exception storm rule (ADR 0800).</summary>
public sealed class CrashDiagnosticsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-crash-tests-" + Guid.NewGuid().ToString("N"));
    private readonly AppPaths _paths;

    public CrashDiagnosticsTests()
    {
        Directory.CreateDirectory(_root);
        _paths = AppPaths.Resolve(_root, _ => null, _ => throw new InvalidOperationException("Real folders must not be used."));
    }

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

    // ---- run marker ----

    [Fact]
    public void A_clean_exit_leaves_no_marker_and_the_next_start_reports_nothing()
    {
        var marker = new RunMarker(_paths);
        Assert.Null(marker.Begin(100, "1.0.0", DateTimeOffset.Now));
        Assert.True(File.Exists(marker.MarkerPath));
        Assert.StartsWith(_paths.StateDirectory, marker.MarkerPath, StringComparison.OrdinalIgnoreCase);
        Assert.Null(marker.WriteProblem);

        Assert.True(marker.EndClean());
        Assert.False(File.Exists(marker.MarkerPath));
        Assert.Null(new RunMarker(_paths).Begin(101, "1.0.0", DateTimeOffset.Now));
    }

    [Fact]
    public void A_run_that_never_ended_is_reported_with_its_pid_version_start_crash_report_and_log()
    {
        DateTimeOffset started = DateTimeOffset.Now.AddMinutes(-1);
        Assert.Null(new RunMarker(_paths).Begin(4242, "0.9.1", started));

        Directory.CreateDirectory(_paths.LogsDirectory);
        string otherLog = Path.Combine(_paths.LogsDirectory, "folio-20261211-100000-p42420-0.log");
        string log = Path.Combine(_paths.LogsDirectory, "folio-20261211-100000-p4242-0.log");
        File.WriteAllText(otherLog, "x");
        File.WriteAllText(log, "x");
        string? report = CrashReport.Write(_paths.CrashDirectory, Info(new InvalidOperationException("boom")));
        Assert.NotNull(report);

        // The process died (no EndClean); the next start finds the marker.
        UncleanExit? previous = new RunMarker(_paths).Begin(5000, "0.9.2", DateTimeOffset.Now);

        Assert.NotNull(previous);
        Assert.Equal(4242, previous!.ProcessId);
        Assert.Equal("0.9.1", previous.Version);
        Assert.Equal(started.ToUnixTimeMilliseconds(), previous.StartedAt!.Value.ToUnixTimeMilliseconds());
        Assert.Equal(report, previous.CrashReportPath);
        Assert.Equal(log, previous.LogFilePath);

        // This run's marker replaced it.
        Assert.Contains("\"pid\": 5000", File.ReadAllText(new RunMarker(_paths).MarkerPath), StringComparison.Ordinal);
    }

    [Fact]
    public void A_hard_kill_without_a_crash_report_is_still_an_unclean_exit()
    {
        new RunMarker(_paths).Begin(7, "1.0.0", DateTimeOffset.Now);
        UncleanExit? previous = new RunMarker(_paths).Begin(8, "1.0.0", DateTimeOffset.Now);
        Assert.NotNull(previous);
        Assert.Null(previous!.CrashReportPath);
    }

    [Fact]
    public void An_old_crash_report_from_before_the_run_is_not_attributed_to_it()
    {
        string? old = CrashReport.Write(_paths.CrashDirectory, Info(new InvalidOperationException("old")));
        File.SetLastWriteTimeUtc(old!, DateTime.UtcNow.AddHours(-2));
        new RunMarker(_paths).Begin(7, "1.0.0", DateTimeOffset.Now);

        Assert.Null(new RunMarker(_paths).Begin(8, "1.0.0", DateTimeOffset.Now)!.CrashReportPath);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ torn")]
    [InlineData("[1,2]")]
    [InlineData("{\"pid\": \"x\", \"startedAt\": 3}")]
    public void A_torn_or_foreign_marker_is_an_unclean_exit_with_unknown_details(string content)
    {
        Directory.CreateDirectory(_paths.StateDirectory);
        File.WriteAllText(Path.Combine(_paths.StateDirectory, RunMarker.FileName), content);

        UncleanExit? previous = new RunMarker(_paths).Begin(9, "1.0.0", DateTimeOffset.Now);

        Assert.NotNull(previous);
        Assert.Null(previous!.ProcessId);
        Assert.Null(previous.StartedAt);
        Assert.Null(previous.CrashReportPath);
    }

    // ---- crash reports ----

    [Fact]
    public void A_report_has_the_exception_chain_versions_flush_outcome_and_recent_log_lines()
    {
        var inner = new IOException("disk said no");
        Exception ex;
        try
        {
            throw new InvalidOperationException("outer failure", inner);
        }
        catch (InvalidOperationException caught)
        {
            ex = caught;
        }

        string text = CrashReport.Format(Info(ex) with
        {
            WebView2Version = "131.0.2903.70",
            SessionFlush = "Written in 12 ms",
            RecentLogLines = ["line A", "line B"],
        });

        Assert.Contains("Folio crash report", text, StringComparison.Ordinal);
        Assert.Contains("System.InvalidOperationException: outer failure", text, StringComparison.Ordinal);
        Assert.Contains("System.IO.IOException: disk said no", text, StringComparison.Ordinal);
        Assert.Contains(nameof(A_report_has_the_exception_chain_versions_flush_outcome_and_recent_log_lines), text, StringComparison.Ordinal); // the stack
        Assert.Contains("1.2.3-test", text, StringComparison.Ordinal);
        Assert.Contains("131.0.2903.70", text, StringComparison.Ordinal);
        Assert.Contains("Written in 12 ms", text, StringComparison.Ordinal);
        Assert.Contains(System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription, text, StringComparison.Ordinal);
        Assert.Contains(Environment.OSVersion.Version.ToString(), text, StringComparison.Ordinal);
        Assert.True(text.IndexOf("line A", StringComparison.Ordinal) < text.IndexOf("line B", StringComparison.Ordinal));
        Assert.DoesNotContain("\n", text.Replace("\r\n", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public void A_non_exception_object_is_reported_as_such()
    {
        string text = CrashReport.Format(Info(null) with { NonExceptionObject = "a string was thrown" });
        Assert.Contains("(not an exception) a string was thrown", text, StringComparison.Ordinal);
        Assert.Contains("WebView2        : not started", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_newest_reports_are_kept()
    {
        Directory.CreateDirectory(_paths.CrashDirectory);
        for (int i = 0; i < CrashReport.MaxReports + 5; i++)
        {
            string old = Path.Combine(_paths.CrashDirectory, $"crash-20260101-0000{i:D2}-p{i}.txt");
            File.WriteAllText(old, "old");
            File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-30 + i));
        }

        File.WriteAllText(Path.Combine(_paths.CrashDirectory, "notes.txt"), "not ours");
        string? report = CrashReport.Write(_paths.CrashDirectory, Info(new InvalidOperationException("now")));

        string[] left = Directory.GetFiles(_paths.CrashDirectory, CrashReport.FilePattern);
        Assert.Equal(CrashReport.MaxReports, left.Length);
        Assert.Contains(report, left);
        Assert.True(File.Exists(Path.Combine(_paths.CrashDirectory, "notes.txt")));
    }

    [Fact]
    public void Two_reports_in_the_same_second_do_not_overwrite_each_other()
    {
        CrashReportInfo info = Info(new InvalidOperationException("same second"));
        string? first = CrashReport.Write(_paths.CrashDirectory, info);
        string? second = CrashReport.Write(_paths.CrashDirectory, info);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Writing_into_an_unusable_folder_returns_null_and_never_throws()
    {
        string file = Path.Combine(_root, "a-file");
        File.WriteAllText(file, "x");
        Assert.Null(CrashReport.Write(file, Info(new InvalidOperationException("x"))));
    }

    // ---- storm rule ----

    [Fact]
    public void Exceptions_are_a_storm_only_when_enough_of_them_fall_inside_the_window()
    {
        var time = new FakeTimeProvider();
        var guard = new ExceptionStormGuard(threshold: 3, window: TimeSpan.FromSeconds(10), time);

        Assert.False(guard.Record());
        time.Advance(TimeSpan.FromSeconds(6));
        Assert.False(guard.Record());
        time.Advance(TimeSpan.FromSeconds(6)); // the first fell out of the window
        Assert.False(guard.Record());
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(guard.Record());
    }

    [Fact]
    public void The_storm_rule_rejects_thresholds_that_make_every_exception_fatal()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ExceptionStormGuard(threshold: 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ExceptionStormGuard(window: TimeSpan.Zero));
    }

    private static CrashReportInfo Info(Exception? ex) => new(
        "Test", ex, IsTerminating: true, "1.2.3-test", DateTimeOffset.Now.AddMinutes(-5), DateTimeOffset.Now, null, "NothingToWrite", []);
}
