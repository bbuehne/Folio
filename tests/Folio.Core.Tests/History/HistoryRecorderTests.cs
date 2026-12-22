using System.Text;
using Folio.Core.History;
using Folio.Core.Paths;
using Folio.Core.Settings;
using Folio.Core.Tests.Documents;
using Folio.Core.Text;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Folio.Core.Tests.History;

/// <summary>
/// The capture queue in front of the history store (folio-d64.1.2, ADR 0833 capture addendum): order, backpressure, the on/off
/// switch, failure isolation, maintenance cadence and shutdown. A scripted store makes every interleaving deterministic.
/// </summary>
public sealed class HistoryRecorderTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly string Doc = Path.Combine(Path.GetTempPath(), "folio-history-recorder", "a.md");

    private readonly FakeTimeProvider _clock = new(Start);
    private readonly ScriptedStore _store = new();
    private readonly List<HistoryRecorder> _recorders = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _store.ReleaseAll();
        foreach (HistoryRecorder recorder in _recorders)
        {
            recorder.ShutdownAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
        }
    }

    private HistoryRecorder Recorder(HistoryRecorderOptions? options = null, IHistoryStore? store = null)
    {
        var recorder = new HistoryRecorder(store ?? _store, options, _clock);
        _recorders.Add(recorder);
        return recorder;
    }

    private static HistoryRecordRequest Version(string text, HistoryVersionKind kind = HistoryVersionKind.External) =>
        HistoryRecordRequest.WithBytes(Doc, kind, Encoding.UTF8.GetBytes(text));

    private static string TextOf(HistoryRecordRequest request) => Encoding.UTF8.GetString(request.Bytes!.Value.Span);

    // ---- order and time -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Captures_are_recorded_in_the_order_they_were_captured_with_the_capture_time()
    {
        HistoryRecorder recorder = Recorder();
        Assert.True(recorder.Capture(Version("one")));
        _clock.Advance(TimeSpan.FromSeconds(5));
        Assert.True(recorder.Capture(Version("two")));
        Assert.True(recorder.Capture(Version("three") with { Time = Start.AddDays(-1) }));

        await recorder.WhenIdleAsync(Ct);

        Assert.Equal(["one", "two", "three"], _store.Records.Select(TextOf));
        Assert.Equal([Start, Start.AddSeconds(5), Start.AddDays(-1)], _store.Records.Select(r => r.Time!.Value));
        Assert.Equal(3, recorder.Counts.Stored);
    }

    [Fact]
    public async Task Every_record_raises_Recorded_with_the_stores_answer_and_a_throwing_handler_does_not_stop_the_queue()
    {
        HistoryRecorder recorder = Recorder();
        var seen = new List<HistoryRecordedEventArgs>();
        recorder.Recorded += (_, e) =>
        {
            lock (seen) seen.Add(e);
        };
        recorder.Recorded += (_, _) => throw new InvalidOperationException("a broken panel");
        _store.Script.Enqueue(_ => new HistoryRecordResult(HistoryRecordStatus.Stored, null, true, null));
        _store.Script.Enqueue(_ => new HistoryRecordResult(HistoryRecordStatus.TooLarge, null, false, "too large"));

        Assert.True(recorder.Capture(Version("one")));
        Assert.True(recorder.Capture(Version("two")));
        Assert.True(recorder.Capture(Version("three")));
        await recorder.WhenIdleAsync(Ct);

        lock (seen)
        {
            Assert.Equal(["one", "two", "three"], seen.Select(e => TextOf(e.Request)));
            Assert.Equal([HistoryRecordStatus.Stored, HistoryRecordStatus.TooLarge, HistoryRecordStatus.Stored], seen.Select(e => e.Status));
        }

        Assert.Same(_store, recorder.Store);
    }

    // ---- backpressure -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_full_queue_drops_the_oldest_pending_capture_and_counts_it()
    {
        HistoryRecorder recorder = Recorder(new HistoryRecorderOptions { MaxPendingCaptures = 3 });
        _store.Hold = true;
        recorder.Capture(Version("in flight"));
        await _store.Entered.WaitAsync(TimeSpan.FromSeconds(10), Ct); // the worker is inside the store with it

        foreach (string text in new[] { "a", "b", "c", "d", "e" })
        {
            Assert.True(recorder.Capture(Version(text)));
        }

        Assert.Equal(3, recorder.PendingCount);
        Assert.Equal(2, recorder.Counts.Dropped);
        _store.ReleaseAll();
        await recorder.WhenIdleAsync(Ct);

        Assert.Equal(["in flight", "c", "d", "e"], _store.Records.Select(TextOf));
        Assert.Equal(6, recorder.Counts.Accepted);
        Assert.Equal(4, recorder.Counts.Stored);
    }

    [Fact]
    public async Task The_byte_bound_drops_oldest_but_always_keeps_the_newest_even_when_it_alone_is_too_large()
    {
        HistoryRecorder recorder = Recorder(new HistoryRecorderOptions { MaxPendingBytes = 10 });
        _store.Hold = true;
        recorder.Capture(Version("x"));
        await _store.Entered.WaitAsync(TimeSpan.FromSeconds(10), Ct);

        recorder.Capture(Version("123456")); // 6 bytes pending
        recorder.Capture(Version("abcdef")); // 12 > 10: the first is dropped
        Assert.Equal(1, recorder.PendingCount);
        recorder.Capture(Version("a version longer than ten bytes")); // drops "abcdef", keeps itself
        Assert.Equal(1, recorder.PendingCount);
        Assert.Equal(2, recorder.Counts.Dropped);

        _store.ReleaseAll();
        await recorder.WhenIdleAsync(Ct);
        Assert.Equal(["x", "a version longer than ten bytes"], _store.Records.Select(TextOf));
    }

    // ---- on and off ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Turning_history_off_refuses_captures_and_discards_pending_ones_at_once()
    {
        HistoryRecorder recorder = Recorder();
        _store.Hold = true;
        recorder.Capture(Version("in flight"));
        await _store.Entered.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        recorder.Capture(Version("pending 1"));
        recorder.Capture(Version("pending 2"));

        recorder.Options = recorder.Options with { Enabled = false };

        Assert.False(recorder.IsEnabled);
        Assert.False(_store.Options.Enabled);
        Assert.Equal(0, recorder.PendingCount);
        Assert.False(recorder.Capture(Version("after")));
        _store.ReleaseAll();
        await recorder.WhenIdleAsync(Ct);
        Assert.Equal(["in flight"], _store.Records.Select(TextOf)); // only the one already inside the store
        Assert.Equal(2, recorder.Counts.Discarded);

        recorder.Options = recorder.Options with { Enabled = true };
        Assert.True(recorder.Capture(Version("on again")));
        await recorder.WhenIdleAsync(Ct);
        Assert.Equal("on again", TextOf(_store.Records[^1]));
    }

    [Fact]
    public void Options_from_settings_carry_the_switch_and_the_three_caps()
    {
        var settings = new HistorySettings { Enabled = false, MaxAgeDays = 7, MaxVersionsPerFile = 12, MaxTotalBytes = 64L * 1024 * 1024 };
        var basis = new HistoryOptions { LockTimeout = TimeSpan.FromSeconds(3), MaxVersionBytes = 99 };

        HistoryOptions options = HistoryOptions.FromSettings(settings, basis);

        Assert.False(options.Enabled);
        Assert.Equal(TimeSpan.FromDays(7), options.MaxAge);
        Assert.Equal(12, options.MaxVersionsPerFile);
        Assert.Equal(64L * 1024 * 1024, options.MaxTotalBytes);
        Assert.Equal(TimeSpan.FromSeconds(3), options.LockTimeout);
        Assert.Equal(99, options.MaxVersionBytes);
        Assert.Equal(new HistoryOptions(), HistoryOptions.FromSettings(new HistorySettings())); // the defaults agree (ADR 0833, q40)
    }

    // ---- failures -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_store_that_throws_or_fails_is_counted_and_logged_and_the_next_capture_still_runs()
    {
        HistoryRecorder recorder = Recorder();
        _store.Script.Enqueue(_ => throw new IOException("disk on fire"));
        _store.Script.Enqueue(r => new HistoryRecordResult(HistoryRecordStatus.Failed, null, false, "access denied"));

        Assert.True(recorder.Capture(Version("one")));
        Assert.True(recorder.Capture(Version("two")));
        Assert.True(recorder.Capture(Version("three")));
        await recorder.WhenIdleAsync(Ct);

        HistoryRecorderCounts counts = recorder.Counts;
        Assert.Equal(1, counts.Faulted);
        Assert.Equal(1, counts.NotStored);
        Assert.Equal(1, counts.Stored);
        Assert.Equal("three", TextOf(_store.Records[^1]));
    }

    // ---- maintenance --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Maintenance_runs_after_every_N_stored_versions_and_after_the_queued_records()
    {
        HistoryRecorder recorder = Recorder(new HistoryRecorderOptions { MaintenanceEveryRecords = 3 });
        _store.Hold = true;
        recorder.Capture(Version("v0"));
        await _store.Entered.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        for (int i = 1; i < 7; i++)
        {
            recorder.Capture(Version("v" + i));
        }

        _store.ReleaseAll();
        await recorder.WhenIdleAsync(Ct);

        // The third stored version asks for a pass; it runs once the queue is empty, so the queue never waits on maintenance.
        Assert.Equal(1, recorder.Counts.MaintenanceRuns);
        Assert.Equal(["v0", "v1", "v2", "v3", "v4", "v5", "v6", "maintain"], _store.Log);

        recorder.Capture(Version("v7"));
        recorder.Capture(Version("v8"));
        await recorder.WhenIdleAsync(Ct);
        Assert.Equal(1, _store.Maintenances); // two since the pass: not yet

        recorder.Capture(Version("v9"));
        await recorder.WhenIdleAsync(Ct);
        Assert.Equal(2, _store.Maintenances);
        Assert.Equal("maintain", _store.Log[^1]);
    }

    [Fact]
    public async Task Maintenance_runs_when_an_eighth_of_the_size_cap_was_stored_since_the_last_pass()
    {
        _store.Options = new HistoryOptions { MaxTotalBytes = 800 };
        HistoryRecorder recorder = Recorder();

        recorder.Capture(Version(new string('a', 60)));
        await recorder.WhenIdleAsync(Ct);
        Assert.Equal(0, _store.Maintenances);

        _store.Script.Enqueue(_ => new HistoryRecordResult(HistoryRecordStatus.Stored, null, BlobWritten: false, null));
        recorder.Capture(Version(new string('b', 90))); // content the store already had: it takes no space
        await recorder.WhenIdleAsync(Ct);
        Assert.Equal(0, _store.Maintenances);

        recorder.Capture(Version(new string('c', 40))); // 100 bytes since the start
        await recorder.WhenIdleAsync(Ct);
        Assert.Equal(1, _store.Maintenances);

        recorder.Capture(Version(new string('d', 60))); // counted from the pass
        await recorder.WhenIdleAsync(Ct);
        Assert.Equal(1, _store.Maintenances);
    }

    [Fact]
    public async Task Maintenance_does_not_wait_for_an_empty_queue_once_a_quarter_of_the_cap_was_stored()
    {
        _store.Options = new HistoryOptions { MaxTotalBytes = 400 };
        HistoryRecorder recorder = Recorder();
        _store.Hold = true;
        for (int i = 0; i < 6; i++)
        {
            recorder.Capture(Version(new string((char)('0' + i), 60)));
        }

        _store.ReleaseAll();
        await recorder.WhenIdleAsync(Ct);

        // 60, 120 (over a quarter: now), 180, 240 (now), ...: writes that never stop cannot grow history without limit.
        Assert.Equal("01m23m45m", string.Concat(_store.Log.Select(l => l[0])));
    }

    [Fact]
    public async Task Maintenance_runs_on_request_and_once_per_interval_on_the_clock()
    {
        HistoryRecorder recorder = Recorder(new HistoryRecorderOptions { MaintenanceInterval = TimeSpan.FromHours(1) });
        recorder.RequestMaintenance(); // startup idle
        await recorder.WhenIdleAsync(Ct);
        Assert.Equal(1, _store.Maintenances);

        _clock.Advance(TimeSpan.FromMinutes(59));
        await recorder.WhenIdleAsync(Ct);
        Assert.Equal(1, _store.Maintenances);

        _clock.Advance(TimeSpan.FromMinutes(1));
        await recorder.WhenIdleAsync(Ct);
        Assert.Equal(2, _store.Maintenances);

        _clock.Advance(TimeSpan.FromHours(1));
        await recorder.WhenIdleAsync(Ct);
        Assert.Equal(3, _store.Maintenances);
    }

    // ---- shutdown -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Shutdown_cancels_running_maintenance_drains_queued_versions_and_refuses_new_ones()
    {
        HistoryRecorder recorder = Recorder();
        _store.HoldMaintenance = true;
        recorder.RequestMaintenance();
        await _store.MaintenanceEntered.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        recorder.Capture(Version("queued behind maintenance"));

        Task shutdown = recorder.ShutdownAsync(TimeSpan.FromSeconds(10));
        await shutdown.WaitAsync(TimeSpan.FromSeconds(10), Ct);

        Assert.True(_store.MaintenanceCancelled);
        Assert.Equal(["queued behind maintenance"], _store.Records.Select(TextOf));
        Assert.False(recorder.Capture(Version("after exit")));
        recorder.RequestMaintenance(); // ignored, no throw
    }

    [Fact]
    public async Task Shutdown_with_a_stuck_store_returns_within_its_bounds()
    {
        HistoryRecorder recorder = Recorder();
        _store.Hold = true;
        _store.IgnoreCancellation = true;
        recorder.Capture(Version("stuck"));
        await _store.Entered.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        recorder.Capture(Version("never written"));

        var watch = System.Diagnostics.Stopwatch.StartNew();
        await recorder.ShutdownAsync(TimeSpan.FromMilliseconds(100));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(8), $"shutdown took {watch.Elapsed}");
        Assert.Equal(1, recorder.Counts.Discarded);
    }

    // ---- with the real store ------------------------------------------------------------------------------------------

    [Fact]
    public async Task With_the_real_store_versions_land_in_the_index_in_order()
    {
        using var temp = new TempDirectory();
        AppPaths paths = AppPaths.Resolve(temp.Path, _ => null, _ => throw new InvalidOperationException("no real folders in tests"));
        HistoryStore store = HistoryStore.For(paths, clock: _clock);
        HistoryRecorder recorder = Recorder(store: store);
        string doc = Path.Combine(temp.Path, "work", "a.md");
        byte[] one = Encoding.UTF8.GetBytes("one\r\n");
        byte[] two = Encoding.UTF8.GetBytes("two\n");

        recorder.Capture(HistoryRecordRequest.WithBytes(doc, HistoryVersionKind.Opened, one, ContentHash.Compute(one)));
        recorder.Capture(HistoryRecordRequest.WithBytes(doc, HistoryVersionKind.External, two, ContentHash.Compute(two)) with { PreviousHash = ContentHash.Compute(one) });
        recorder.Capture(HistoryRecordRequest.WithBytes(doc, HistoryVersionKind.Opened, two, ContentHash.Compute(two))); // equal to the newest: nothing added
        await recorder.WhenIdleAsync(Ct);

        HistoryListResult list = await store.ListAsync(doc, Ct);
        Assert.Equal([HistoryVersionKind.External, HistoryVersionKind.Opened], list.Entries.Select(e => e.Kind));
        Assert.Equal(ContentHash.Compute(one), list.Entries[0].PreviousHash);
        Assert.Equal(1, recorder.Counts.AlreadyCurrent);
        Assert.Equal(one, (await store.ReadAsync(list.Entries[1].Hash!, Ct)).Bytes);
    }

    /// <summary>A store whose answers, holds and failures the test scripts. Records are kept in arrival order.</summary>
    private sealed class ScriptedStore : IHistoryStore
    {
        private readonly object _gate = new();
        private TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _maintenanceEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public HistoryOptions Options { get; set; } = new();

        public bool Hold { get; set; }

        public bool HoldMaintenance { get; set; }

        public bool IgnoreCancellation { get; set; }

        public bool MaintenanceCancelled { get; private set; }

        public Queue<Func<HistoryRecordRequest, HistoryRecordResult>> Script { get; } = new();

        public List<HistoryRecordRequest> Records { get; } = [];

        public List<string> Log { get; } = [];

        public int Maintenances { get; private set; }

        public Task Entered => _entered.Task;

        public Task MaintenanceEntered => _maintenanceEntered.Task;

        public void ReleaseAll()
        {
            Hold = false;
            _release.TrySetResult();
        }

        public async Task<HistoryRecordResult> RecordAsync(HistoryRecordRequest request, CancellationToken cancellationToken = default)
        {
            _entered.TrySetResult();
            if (Hold)
            {
                await (IgnoreCancellation ? _release.Task : _release.Task.WaitAsync(cancellationToken));
            }

            Func<HistoryRecordRequest, HistoryRecordResult>? step;
            lock (_gate)
            {
                Script.TryDequeue(out step);
                Log.Add(request.Bytes is { } b ? Encoding.UTF8.GetString(b.Span) : "(no bytes)");
            }

            HistoryRecordResult result = step?.Invoke(request) ?? new HistoryRecordResult(HistoryRecordStatus.Stored, null, true, null);
            if (result.IsStored)
            {
                lock (_gate)
                {
                    Records.Add(request);
                }
            }

            return result;
        }

        public async Task<HistoryMaintenanceResult> MaintainAsync(CancellationToken cancellationToken = default)
        {
            _maintenanceEntered.TrySetResult();
            if (HoldMaintenance)
            {
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    MaintenanceCancelled = true;
                    throw;
                }
            }

            lock (_gate)
            {
                Maintenances++;
                Log.Add("maintain");
            }

            return new HistoryMaintenanceResult(HistoryMaintenanceStatus.Done, 0, 0, 0, 0, 0, 0);
        }

        // The recorder only records and maintains; the browsing half of the seam is not scripted.
        public string RootDirectory => string.Empty;

        public Task<HistoryListResult> ListAsync(string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<HistoryReadResult> ReadAsync(string hash, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<HistoryMaintenanceResult> ClearFileAsync(string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<HistoryMaintenanceResult> ClearAllAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<HistorySpaceUsed> GetSpaceUsedAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
