using Folio.Core.Watching;
using Microsoft.Extensions.Time.Testing;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Watching;

/// <summary>
/// What an unexpected exception does to the monitor (folio-yzu.4, ADR 0340 amendment): it stays with the path or folder it
/// belongs to, and everything else keeps being reported.
/// </summary>
public sealed class ChangeMonitorFailureTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void AReadThatThrows_IsReportedAsUnreadable_AndTheOtherFilesGoOn()
    {
        using var h = new EngineHarness();
        string bad = h.OpenWatched("big.md", "one");
        string good = h.OpenWatched("good.md", "one");

        h.Fs.Break(bad, static () => new OutOfMemoryException("too big (fake)"));
        h.Watchers.Changed(bad);
        h.Fs.Write(good, "two");
        h.Watchers.Changed(good);
        h.RunFor(TimeSpan.FromSeconds(10));

        Assert.Equal(FileChangeKind.Changed, Assert.Single(h.FileChanges, c => c.Path == good).Kind);
        FileChange unreadable = Assert.Single(h.FileChanges, c => c.Path == bad); // once per episode, like a locked file
        Assert.Equal(FileChangeKind.Unreadable, unreadable.Kind);
        Assert.Contains("too big", unreadable.Error, StringComparison.Ordinal);

        h.Events.Clear();
        h.Fs.Heal(bad);
        h.Fs.Write(bad, "three");
        h.RunFor(TimeSpan.FromSeconds(5));
        Assert.Equal(EngineHarness.Hash("three"), Assert.Single(h.FileChanges).Content!.Sha256);
    }

    [Fact]
    public void AListingThatThrows_IsRetriedWithBackoff_AndTheOtherFoldersGoOn()
    {
        using var h = new EngineHarness();
        h.Fs.AddDirectory(Here(@"C:\bad"));
        h.Fs.Write(Here(@"C:\bad\old.md"), "x");
        h.Fs.AddDirectory(Here(@"C:\good"));
        h.Engine.AddFolder(Here(@"C:\bad"), null);
        h.Engine.AddFolder(Here(@"C:\good"), null);
        h.Pump();

        h.Fs.Break(Here(@"C:\bad"), static () => new InvalidOperationException("bug (fake)"));
        h.Engine.RescanAll();
        int before = h.Fs.ListingCount;
        h.Fs.Write(Here(@"C:\good\new.md"), "x");
        h.RunFor(TimeSpan.FromSeconds(20));

        FolderEntryChange created = Assert.Single(h.Events.OfType<FolderEntryChange>());
        Assert.Equal(Here(@"C:\good\new.md"), created.Path);
        Assert.InRange(h.Fs.ListingCount - before, 3, h.Options.MaxReadAttempts + 2);

        h.Events.Clear();
        h.Fs.Heal(Here(@"C:\bad"));
        h.Fs.Write(Here(@"C:\bad\new.md"), "x");
        h.RunFor(h.Options.LocalFolderPollInterval);
        Assert.Equal(Here(@"C:\bad\new.md"), Assert.Single(h.Events.OfType<FolderEntryChange>()).Path);
    }

    [Fact]
    public void AStatThatThrowsInsideAFolder_DoesNotHideTheOtherEntries()
    {
        using var h = new EngineHarness();
        h.Engine.AddFolder(EngineHarness.Dir, null);
        h.Pump();
        string bad = EngineHarness.P("a-bad.md");
        string good = EngineHarness.P("b-good.md");
        h.Fs.Write(bad, "x");
        h.Fs.Write(good, "x");
        h.Fs.Break(bad, static () => new InvalidOperationException("bug (fake)"));

        h.Watchers.Created(bad);
        h.Watchers.Created(good);
        h.RunFor(TimeSpan.FromSeconds(3));

        // The listing that follows the failure names the bad one, and neither is reported twice.
        Assert.Equal([bad, good], h.Events.OfType<FolderEntryChange>().Select(e => e.Path).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AnExcludeCallbackThatThrows_SkipsThatFolder_AndTheRestIsReported()
    {
        using var h = new EngineHarness();
        h.Fs.AddDirectory(EngineHarness.P("odd"));
        h.Engine.AddFolder(EngineHarness.Dir, p => p.EndsWith("odd", StringComparison.Ordinal) ? throw new InvalidOperationException("callback bug (fake)") : false);
        h.Pump();

        string inside = EngineHarness.P(@"odd\x.md");
        string beside = EngineHarness.P("y.md");
        h.Fs.Write(inside, "x");
        h.Fs.Write(beside, "y");
        h.Watchers.Created(inside);
        h.Watchers.Created(beside);
        h.RunFor(TimeSpan.FromSeconds(1));

        Assert.Equal(beside, Assert.Single(h.Events.OfType<FolderEntryChange>()).Path);
    }

    [Fact]
    public void AWatcherThatCannotStartForAnUnexpectedReason_FallsBackToPolling()
    {
        using var h = new EngineHarness();
        h.Watchers.Broken.Add(EngineHarness.Dir);
        string path = h.OpenWatched("a.md", "one");

        h.Fs.Write(path, "two");
        h.RunFor(TimeSpan.FromSeconds(2));

        Assert.Equal(EngineHarness.Hash("two"), Assert.Single(h.FileChanges).Content!.Sha256);
    }

    [Fact]
    public void AWatcherThatFailsRightAfterEveryStart_IsRetriedWithBackoff_AndPolledMeanwhile()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "one");
        h.Engine.AddFolder(EngineHarness.Dir, null);
        h.Pump();
        int starts = h.Watchers.StartCount;
        int listings = h.Fs.ListingCount;

        for (int second = 0; second < 600; second++)
        {
            h.Watchers.Error(EngineHarness.Dir, overflow: false); // whatever is running fails at once
            h.RunFor(TimeSpan.FromSeconds(1));
        }

        Assert.InRange(h.Watchers.StartCount - starts, 6, 40); // two watchers, ten minutes
        Assert.InRange(h.Fs.ListingCount - listings, 20, 160); // the folder is polled every 5 s, not listed at every error

        h.Events.Clear();
        string added = EngineHarness.P("new.md");
        h.Fs.Write(path, "two");
        h.Fs.Write(added, "x");
        h.RunFor(h.Options.PollOnlyFolderInterval);
        Assert.Equal(EngineHarness.Hash("two"), Assert.Single(h.FileChanges).Content!.Sha256);
        Assert.Contains(h.Events.OfType<FolderEntryChange>(), e => e.Path == added);

        // It works again: notifications are back, and an error much later is answered at once as before.
        h.RunFor(TimeSpan.FromMinutes(3));
        Assert.Equal(2, h.Watchers.Active.Count);
        h.Watchers.Error(EngineHarness.Dir, overflow: false);
        h.Pump();
        Assert.Equal(2, h.Watchers.Active.Count);
    }

    [Fact]
    public async Task TheMonitor_KeepsReportingFiles_AfterAFolderCallbackThrew()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
        var fs = new FakeFileSystem();
        fs.AddDirectory(EngineHarness.P("odd"));
        await using var monitor = new FileChangeMonitor(null, time, fs, new FakeWatcherFactory());
        string path = EngineHarness.P("a.md");
        fs.Write(path, "one");
        using IDisposable watch = monitor.WatchFile(path, EngineHarness.Hash("one"));
        using IDisposable folder = monitor.WatchFolder(EngineHarness.Dir, static _ => throw new InvalidOperationException("callback bug (fake)"));

        await Task.Delay(50, Ct);
        fs.Write(path, "two");
        var change = (FileChange)await WaitForAsync(monitor, time, static e => e is FileChange);
        Assert.Equal(EngineHarness.Hash("two"), change.Content!.Sha256);
    }

    [Fact]
    public async Task AFailedPass_RestartsTheMonitor_WithItsWatches_AndReportsWhatChangedMeanwhile()
    {
        await using var rig = new Rig();
        string path = EngineHarness.P("a.md");
        rig.Fs.Write(path, "one");
        IDisposable first = rig.Monitor.WatchFile(path, EngineHarness.Hash("one"));
        using IDisposable second = rig.Monitor.WatchFile(path);
        using IDisposable folder = rig.Monitor.WatchFolder(EngineHarness.Dir);
        await rig.Monitor.FlushAsync().WaitAsync(Wait, Ct);

        int fail = 1;
        rig.Monitor.PassStarting = () =>
        {
            if (Interlocked.Exchange(ref fail, 0) == 1)
            {
                throw new InvalidOperationException("loop bug (fake)");
            }
        };
        rig.Monitor.RescanAll(); // wakes the loop, which fails
        await WaitUntilAsync(() => Volatile.Read(ref fail) == 0 && rig.Watchers.Active.Count == 0);
        string added = EngineHarness.P("new.md");
        rig.Fs.Write(path, "two");
        rig.Fs.Write(added, "x");

        List<ChangeEvent> events = await rig.RunAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(EngineHarness.Hash("two"), Assert.Single(events.OfType<FileChange>()).Content!.Sha256);
        Assert.Contains(events.OfType<FolderEntryChange>(), e => e.Path == added && e.Kind == FolderEntryChangeKind.Created);
        Assert.DoesNotContain(events, e => e is WatchingStateChanged); // one failure that a restart fixed is only logged
        Assert.Equal(2, rig.Watchers.Active.Count);

        // The user count came along: one handle fewer still watches, and the watchers report again.
        first.Dispose();
        rig.Fs.Write(path, "three");
        rig.Watchers.Changed(path);
        events = await rig.RunAsync(TimeSpan.FromSeconds(1));
        Assert.Equal(EngineHarness.Hash("three"), Assert.Single(events.OfType<FileChange>()).Content!.Sha256);
    }

    [Fact]
    public async Task AFaultThatStays_IsSaidOnce_DoesNotSpin_AndTheMonitorRecoversWhenItEnds()
    {
        await using var rig = new Rig();
        string path = EngineHarness.P("a.md");
        rig.Fs.Write(path, "one");
        using IDisposable watch = rig.Monitor.WatchFile(path, EngineHarness.Hash("one"));
        await rig.Monitor.FlushAsync().WaitAsync(Wait, Ct);

        int passes = 0;
        bool broken = true;
        rig.Monitor.PassStarting = () =>
        {
            Interlocked.Increment(ref passes);
            if (Volatile.Read(ref broken))
            {
                throw new InvalidOperationException("loop bug (fake)");
            }
        };
        List<ChangeEvent> events = await rig.RunAsync(TimeSpan.FromMinutes(10));

        // 1, 2, 4 ... 60 s: about 15 tries in ten minutes.
        Assert.InRange(Volatile.Read(ref passes), 4, 18);
        var stopped = Assert.IsType<WatchingStateChanged>(Assert.Single(events));
        Assert.False(stopped.IsWatching);
        Assert.Contains("loop bug", stopped.Error, StringComparison.Ordinal);

        rig.Fs.Write(path, "two");
        Volatile.Write(ref broken, false);
        events = await rig.RunAsync(TimeSpan.FromMinutes(2));
        Assert.Equal(EngineHarness.Hash("two"), Assert.Single(events.OfType<FileChange>()).Content!.Sha256);
        Assert.True(Assert.Single(events.OfType<WatchingStateChanged>()).IsWatching);
    }

    [Fact]
    public async Task DisposingWhileARestartWaits_Works()
    {
        var rig = new Rig();
        rig.Monitor.PassStarting = static () => throw new InvalidOperationException("loop bug (fake)");
        using IDisposable watch = rig.Monitor.WatchFile(EngineHarness.P("a.md")); // a place has a lane once something on it is watched
        await Task.Delay(20, Ct);

        await rig.Monitor.DisposeAsync().AsTask().WaitAsync(Wait, Ct);
        Assert.True(rig.Monitor.Events.Completion.IsCompletedSuccessfully);
    }

    private sealed class Rig : IAsyncDisposable
    {
        public Rig()
        {
            Fs.AddDirectory(EngineHarness.Dir);
            Monitor = new FileChangeMonitor(null, Time, Fs, Watchers);
        }

        public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));

        public FakeFileSystem Fs { get; } = new();

        public FakeWatcherFactory Watchers { get; } = new();

        public FileChangeMonitor Monitor { get; }

        /// <summary>
        /// Moves the fake clock on by <paramref name="span"/> in 100 steps, giving the loop a moment of real time after each (it cannot
        /// be flushed while a restart waits), and returns the events delivered.
        /// </summary>
        public async Task<List<ChangeEvent>> RunAsync(TimeSpan span)
        {
            var events = new List<ChangeEvent>();
            for (int step = 0; step < 100; step++)
            {
                Time.Advance(span / 100);
                await Task.Delay(2, Ct);
            }

            await Task.Delay(50, Ct);
            while (Monitor.Events.TryRead(out ChangeEvent? e))
            {
                events.Add(e);
            }

            return events;
        }

        public ValueTask DisposeAsync() => Monitor.DisposeAsync();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(Wait);
        while (!condition())
        {
            await Task.Delay(1, timeout.Token);
        }
    }

    /// <summary>Moves the fake clock on until the monitor delivers an event <paramref name="match"/> accepts (at most 10 s of real time).</summary>
    private static async Task<ChangeEvent> WaitForAsync(FileChangeMonitor monitor, FakeTimeProvider time, Func<ChangeEvent, bool> match)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(Wait);
        while (true)
        {
            while (monitor.Events.TryRead(out ChangeEvent? e))
            {
                if (match(e))
                {
                    return e;
                }
            }

            Assert.False(monitor.Events.Completion.IsCompleted, "The monitor stopped.");
            time.Advance(TimeSpan.FromMilliseconds(50));
            await Task.Delay(1, timeout.Token);
        }
    }
}
