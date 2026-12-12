using Folio.Core.Clipboard;
using Xunit;

namespace Folio.Core.Tests.Clipboard;

/// <summary>
/// <see cref="ClipboardRetry"/> (folio-9om, ADR 0812) with a scripted attempt and a fake clock whose waits only move time:
/// success after a few busy attempts, the budget, the growing and capped waits, no retry for other failures, cancellation.
/// </summary>
public sealed class ClipboardRetryTests
{
    private static readonly ClipboardRetryOptions Options = new(TimeSpan.FromMilliseconds(400), TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(100));

    /// <summary>A clock in ticks of 1 ms resolution that only moves when a wait is "taken".</summary>
    private sealed class FakeTime : TimeProvider
    {
        public long Ticks { get; private set; }

        public List<TimeSpan> Waits { get; } = [];

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Ticks;

        public void Advance(TimeSpan by) => Ticks += by.Ticks;

        public Task Delay(TimeSpan wait, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Waits.Add(wait);
            Advance(wait);
            return Task.CompletedTask;
        }
    }

    /// <summary>Returns the scripted HRESULTs in turn, then succeeds with "text".</summary>
    private sealed class Script(params int[] failures)
    {
        public int Calls { get; private set; }

        public ClipboardAttempt<string> Next()
        {
            int index = Calls++;
            return index < failures.Length ? ClipboardAttempt<string>.Failure(failures[index]) : ClipboardAttempt<string>.Success("text");
        }
    }

    private static Task<ClipboardReadResult<string>> Run(Func<ClipboardAttempt<string>> attempt, FakeTime time) =>
        ClipboardRetry.RunAsync(attempt, Options, time, time.Delay, TestContext.Current.CancellationToken);

    [Fact]
    public async Task A_free_clipboard_is_read_once_without_waiting()
    {
        var time = new FakeTime();
        var script = new Script();

        ClipboardReadResult<string> result = await Run(script.Next, time);

        Assert.Equal(ClipboardReadStatus.Read, result.Status);
        Assert.Equal("text", result.Value);
        Assert.Equal(0, result.HResult);
        Assert.Equal(1, result.Attempts);
        Assert.Empty(time.Waits);
    }

    [Fact]
    public async Task An_empty_clipboard_is_a_read_with_no_value_not_a_failure()
    {
        var time = new FakeTime();

        ClipboardReadResult<string> result = await Run(() => ClipboardAttempt<string>.Success(null), time);

        Assert.Equal(ClipboardReadStatus.Read, result.Status);
        Assert.Null(result.Value);
        Assert.Equal(1, result.Attempts);
    }

    [Theory]
    [InlineData(ClipboardRetry.AccessDenied)]
    [InlineData(ClipboardRetry.ClipboardCantOpen)]
    public async Task Succeeds_after_some_busy_attempts_with_doubling_waits(int busy)
    {
        var time = new FakeTime();
        var script = new Script(busy, busy, busy);

        ClipboardReadResult<string> result = await Run(script.Next, time);

        Assert.Equal(ClipboardReadStatus.Read, result.Status);
        Assert.Equal("text", result.Value);
        Assert.Equal(4, result.Attempts);
        Assert.Equal([10, 20, 40], time.Waits.Select(w => (int)w.TotalMilliseconds));
        Assert.Equal(TimeSpan.FromMilliseconds(70), result.Elapsed);
    }

    [Fact]
    public async Task Gives_up_busy_at_the_budget_with_the_last_wait_cut_and_a_final_attempt_at_the_budget()
    {
        var time = new FakeTime();
        int calls = 0;

        ClipboardReadResult<string> result = await Run(() =>
        {
            calls++;
            return ClipboardAttempt<string>.Failure(ClipboardRetry.AccessDenied);
        }, time);

        Assert.Equal(ClipboardReadStatus.Busy, result.Status);
        Assert.Null(result.Value);
        Assert.Equal(ClipboardRetry.AccessDenied, result.HResult);
        // 10 + 20 + 40 + 80 + 100 + 100 = 350, then 50 left of the 400 ms budget: one more wait, one more attempt.
        Assert.Equal([10, 20, 40, 80, 100, 100, 50], time.Waits.Select(w => (int)w.TotalMilliseconds));
        Assert.Equal(8, calls);
        Assert.Equal(8, result.Attempts);
        Assert.Equal(TimeSpan.FromMilliseconds(400), result.Elapsed);
    }

    [Fact]
    public async Task Time_spent_inside_slow_attempts_counts_against_the_budget()
    {
        var time = new FakeTime();
        int calls = 0;

        ClipboardReadResult<string> result = await Run(() =>
        {
            calls++;
            time.Advance(TimeSpan.FromMilliseconds(150)); // each attempt itself takes 150 ms
            return ClipboardAttempt<string>.Failure(ClipboardRetry.ClipboardCantOpen);
        }, time);

        Assert.Equal(ClipboardReadStatus.Busy, result.Status);
        // 150, wait 10 (160), 310, wait 20 (330), 480: over budget.
        Assert.Equal(3, calls);
        Assert.Equal([10, 20], time.Waits.Select(w => (int)w.TotalMilliseconds));
        Assert.True(result.Elapsed >= Options.Budget);
    }

    [Theory]
    [InlineData(unchecked((int)0x80004005))] // E_FAIL
    [InlineData(unchecked((int)0x8007000E))] // E_OUTOFMEMORY
    [InlineData(unchecked((int)0x80040064))] // DV_E_FORMATETC
    public async Task Never_retries_a_failure_that_is_not_a_busy_clipboard(int hresult)
    {
        var time = new FakeTime();
        var script = new Script(hresult);

        ClipboardReadResult<string> result = await Run(script.Next, time);

        Assert.Equal(ClipboardReadStatus.Failed, result.Status);
        Assert.Equal(hresult, result.HResult);
        Assert.Equal(1, script.Calls);
        Assert.Empty(time.Waits);
    }

    [Fact]
    public async Task A_busy_clipboard_followed_by_another_failure_stops_at_that_failure()
    {
        var time = new FakeTime();
        var script = new Script(ClipboardRetry.AccessDenied, unchecked((int)0x80004005));

        ClipboardReadResult<string> result = await Run(script.Next, time);

        Assert.Equal(ClipboardReadStatus.Failed, result.Status);
        Assert.Equal(unchecked((int)0x80004005), result.HResult);
        Assert.Equal(2, script.Calls);
    }

    [Fact]
    public async Task A_zero_budget_tries_exactly_once()
    {
        var time = new FakeTime();
        var script = new Script(ClipboardRetry.AccessDenied);

        ClipboardReadResult<string> result = await ClipboardRetry.RunAsync(
            script.Next, new ClipboardRetryOptions(TimeSpan.Zero, TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(10)), time, time.Delay, TestContext.Current.CancellationToken);

        Assert.Equal(ClipboardReadStatus.Busy, result.Status);
        Assert.Equal(1, script.Calls);
        Assert.Empty(time.Waits);
    }

    [Fact]
    public async Task Cancellation_stops_the_retries()
    {
        var time = new FakeTime();
        using var cancel = new CancellationTokenSource();
        int calls = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ClipboardRetry.RunAsync(() =>
        {
            if (++calls == 2)
            {
                cancel.Cancel();
            }

            return ClipboardAttempt<string>.Failure(ClipboardRetry.AccessDenied);
        }, Options, time, time.Delay, cancel.Token));

        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task An_exception_from_the_attempt_is_not_swallowed()
    {
        var time = new FakeTime();

        await Assert.ThrowsAsync<InvalidOperationException>(() => Run(() => throw new InvalidOperationException("boom"), time));
    }

    [Fact]
    public async Task The_default_clock_and_wait_really_wait_between_attempts()
    {
        var script = new Script(ClipboardRetry.AccessDenied);
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        ClipboardReadResult<string> result = await ClipboardRetry.RunAsync(script.Next, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(ClipboardReadStatus.Read, result.Status);
        Assert.Equal(2, result.Attempts);
        Assert.True(stopwatch.Elapsed >= TimeSpan.FromMilliseconds(5), $"waited {stopwatch.Elapsed.TotalMilliseconds} ms");
    }

    [Fact]
    public void Only_the_two_busy_codes_are_transient()
    {
        Assert.True(ClipboardRetry.IsTransient(unchecked((int)0x800401D0)));
        Assert.True(ClipboardRetry.IsTransient(unchecked((int)0x80070005)));
        Assert.False(ClipboardRetry.IsTransient(0));
        Assert.False(ClipboardRetry.IsTransient(unchecked((int)0x80004005)));
        Assert.False(ClipboardRetry.IsTransient(unchecked((int)0x800401D1))); // CLIPBRD_E_CANT_EMPTY
    }

    [Fact]
    public void A_failure_attempt_needs_a_failure_code()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ClipboardAttempt<string>.Failure(0));
        Assert.False(ClipboardAttempt<string>.Failure(ClipboardRetry.AccessDenied).Succeeded);
        Assert.True(ClipboardAttempt<string>.Success(null).Succeeded);
    }

    [Fact]
    public async Task Bad_options_are_refused()
    {
        var time = new FakeTime();
        await Assert.ThrowsAsync<ArgumentException>(() => ClipboardRetry.RunAsync(
            () => ClipboardAttempt<string>.Success("x"), new ClipboardRetryOptions(TimeSpan.FromMilliseconds(100), TimeSpan.Zero, TimeSpan.FromMilliseconds(10)), time, time.Delay, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentException>(() => ClipboardRetry.RunAsync(
            () => ClipboardAttempt<string>.Success("x"), new ClipboardRetryOptions(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(10)), time, time.Delay, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void The_default_budget_stays_within_half_a_second()
    {
        Assert.InRange(ClipboardRetryOptions.Default.Budget, TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(500));
        Assert.True(ClipboardRetryOptions.Default.MaxDelay <= TimeSpan.FromMilliseconds(250));
    }
}
