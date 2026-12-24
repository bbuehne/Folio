using System.Threading.Channels;
using Folio.Core.Watching;
using Microsoft.Extensions.Time.Testing;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Watching;

/// <summary>
/// The monitor host (processing loop, timer, event channel, disposal) on a fake clock, file system and watchers.
/// </summary>
public sealed class FileChangeMonitorTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Rig : IAsyncDisposable
    {
        public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));

        public FakeFileSystem Fs { get; } = new();

        public FakeWatcherFactory Watchers { get; } = new();

        public FileChangeMonitor Monitor { get; }

        public Rig()
        {
            Fs.AddDirectory(EngineHarness.Dir);
            Monitor = new FileChangeMonitor(null, Time, Fs, Watchers);
        }

        /// <summary>Advances the fake clock in small steps, letting the loop catch up after each.</summary>
        public async Task AdvanceAsync(TimeSpan span)
        {
            TimeSpan step = TimeSpan.FromMilliseconds(25);
            for (TimeSpan done = TimeSpan.Zero; done < span; done += step)
            {
                await Monitor.FlushAsync().WaitAsync(Wait, Ct);
                Time.Advance(step);
            }

            await Monitor.FlushAsync().WaitAsync(Wait, Ct);
            await Monitor.FlushAsync().WaitAsync(Wait, Ct);
        }

        public List<ChangeEvent> Drain()
        {
            var list = new List<ChangeEvent>();
            while (Monitor.Events.TryRead(out ChangeEvent? e))
            {
                list.Add(e);
            }

            return list;
        }

        public ValueTask DisposeAsync() => Monitor.DisposeAsync();
    }

    [Fact]
    public async Task Change_IsDeliveredOnTheEventsChannel_AfterTheDebounce()
    {
        await using var rig = new Rig();
        string path = EngineHarness.P("a.md");
        rig.Fs.Write(path, "one");
        using IDisposable watch = rig.Monitor.WatchFile(path, EngineHarness.Hash("one"));
        await rig.Monitor.FlushAsync().WaitAsync(Wait, Ct);

        rig.Fs.Write(path, "two");
        rig.Watchers.Changed(path);
        await rig.Monitor.FlushAsync().WaitAsync(Wait, Ct);
        Assert.Empty(rig.Drain());

        await rig.AdvanceAsync(TimeSpan.FromMilliseconds(150));
        FileChange change = Assert.IsType<FileChange>(Assert.Single(rig.Drain()));
        Assert.Equal(EngineHarness.Hash("two"), change.Content!.Sha256);
    }

    [Fact]
    public async Task WatcherCallbacks_FromManyThreads_OnlyEnqueue_AndCoalesce()
    {
        await using var rig = new Rig();
        string path = EngineHarness.P("a.md");
        rig.Fs.Write(path, "one");
        using IDisposable watch = rig.Monitor.WatchFile(path, EngineHarness.Hash("one"));
        await rig.Monitor.FlushAsync().WaitAsync(Wait, Ct);
        rig.Fs.Write(path, "two");

        await Parallel.ForAsync(0, 200, Ct, (_, _) =>
        {
            rig.Watchers.Changed(path);
            return ValueTask.CompletedTask;
        });
        await rig.AdvanceAsync(TimeSpan.FromMilliseconds(500));

        Assert.Single(rig.Drain());
    }

    [Fact]
    public async Task SelfSave_ThroughTheMonitorAsRegistry_IsNotReported()
    {
        await using var rig = new Rig();
        string path = EngineHarness.P("a.md");
        rig.Fs.Write(path, "one");
        using IDisposable watch = rig.Monitor.WatchFile(path, EngineHarness.Hash("one"));
        await rig.Monitor.FlushAsync().WaitAsync(Wait, Ct);

        ISelfSaveRegistry registry = rig.Monitor;
        using (SelfSaveRegistration save = registry.Register(path, EngineHarness.Hash("mine")))
        {
            rig.Fs.Write(path, "mine");
            rig.Watchers.Changed(path);
            save.MarkWritten();
        }

        await rig.AdvanceAsync(TimeSpan.FromMilliseconds(500));
        Assert.Empty(rig.Drain());
    }

    [Fact]
    public async Task Dispose_StopsEverything_AndNothingIsDeliveredAfterwards()
    {
        var rig = new Rig();
        string path = EngineHarness.P("a.md");
        rig.Fs.Write(path, "one");
        IDisposable watch = rig.Monitor.WatchFile(path, EngineHarness.Hash("one"));
        rig.Monitor.WatchFolder(Here(@"C:\work"));
        await rig.Monitor.FlushAsync().WaitAsync(Wait, Ct);
        Assert.Equal(2, await rig.Monitor.CountWatchersAsync().WaitAsync(Wait, Ct));

        rig.Fs.Write(path, "two");
        rig.Watchers.Changed(path); // Queued, not yet probed.
        await rig.Monitor.DisposeAsync();

        Assert.Empty(rig.Watchers.Active);
        Assert.True(rig.Monitor.Events.Completion.IsCompleted);
        Assert.False(rig.Monitor.Events.TryRead(out _));

        // Late callbacks, timers, unwatch and registrations after disposal are harmless no-ops.
        rig.Time.Advance(TimeSpan.FromMinutes(5));
        rig.Watchers.Changed(path);
        watch.Dispose();
        using (SelfSaveRegistration save = rig.Monitor.Register(path, EngineHarness.Hash("x")))
        {
            save.MarkWritten();
        }

        Assert.False(rig.Monitor.Events.TryRead(out _));
        await rig.Monitor.DisposeAsync(); // Twice is fine.
        rig.Monitor.Dispose();
    }

    [Fact]
    public async Task Unwatch_ReleasesTheWatcher_AndStopsEvents()
    {
        await using var rig = new Rig();
        string path = EngineHarness.P("a.md");
        rig.Fs.Write(path, "one");
        IDisposable watch = rig.Monitor.WatchFile(path, EngineHarness.Hash("one"));
        await rig.Monitor.FlushAsync().WaitAsync(Wait, Ct);
        Assert.Equal(1, await rig.Monitor.CountWatchersAsync().WaitAsync(Wait, Ct));

        watch.Dispose();
        watch.Dispose();
        Assert.Equal(0, await rig.Monitor.CountWatchersAsync().WaitAsync(Wait, Ct));
        rig.Fs.Write(path, "two");
        await rig.AdvanceAsync(TimeSpan.FromSeconds(3));
        Assert.Empty(rig.Drain());
    }

    [Fact]
    public async Task PollFallback_RunsOnTheInjectedClock()
    {
        await using var rig = new Rig();
        string path = EngineHarness.P("a.md");
        rig.Fs.Write(path, "one");
        using IDisposable watch = rig.Monitor.WatchFile(path, EngineHarness.Hash("one"));
        await rig.Monitor.FlushAsync().WaitAsync(Wait, Ct);

        rig.Fs.Write(path, "two, no notification");
        await rig.AdvanceAsync(TimeSpan.FromSeconds(1.5));
        Assert.Empty(rig.Drain());
        await rig.AdvanceAsync(TimeSpan.FromSeconds(1));
        Assert.Single(rig.Drain());
    }

    [Fact]
    public void Options_AreValidated()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new FileChangeMonitor(new FileChangeMonitorOptions { QuietPeriod = TimeSpan.Zero }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FileChangeMonitor(new FileChangeMonitorOptions { MaxReadAttempts = 0 }));
    }

    [Fact]
    public async Task EventsReader_EndsWhenTheMonitorIsDisposed()
    {
        var rig = new Rig();
        Task<int> reader = Task.Run(async () =>
        {
            int count = 0;
            await foreach (ChangeEvent _ in rig.Monitor.Events.ReadAllAsync(Ct))
            {
                count++;
            }

            return count;
        }, Ct);

        await rig.Monitor.DisposeAsync();
        Assert.Equal(0, await reader.WaitAsync(Wait, Ct));
        await Assert.ThrowsAsync<ChannelClosedException>(async () => await rig.Monitor.Events.ReadAsync(Ct));
    }

    [Fact]
    public async Task WhenFolderChildrenListed_CompletesAfterTheFirstListing_NotBefore_AndPerFolder()
    {
        await using var rig = new Rig();
        string other = Path.Combine(EngineHarness.Dir, "other");
        rig.Fs.AddDirectory(other);
        Task early = rig.Monitor.WhenFolderChildrenListed(EngineHarness.Dir); // asked before the watch exists
        Assert.False(early.IsCompleted);

        using IDisposable watch = rig.Monitor.WatchFolderChildren(EngineHarness.Dir);
        await rig.Monitor.FlushAsync().WaitAsync(Wait, Ct); // the watch is added; its listing is due at the next processing
        Task otherFolder = rig.Monitor.WhenFolderChildrenListed(other);
        await rig.AdvanceAsync(TimeSpan.FromSeconds(1));

        await early.WaitAsync(Wait, Ct);
        Assert.False(otherFolder.IsCompleted); // that folder is not watched
        await rig.Monitor.WhenFolderChildrenListed(EngineHarness.Dir).WaitAsync(Wait, Ct); // after the fact: already done

        using IDisposable second = rig.Monitor.WatchFolderChildren(other);
        await rig.AdvanceAsync(TimeSpan.FromSeconds(1));
        await otherFolder.WaitAsync(Wait, Ct);
    }

    [Fact]
    public async Task WhenFolderListed_IsAboutTheTreeWatch_NotAboutTheOneOfTheChildren()
    {
        await using var rig = new Rig();
        Task tree = rig.Monitor.WhenFolderListed(EngineHarness.Dir);
        using IDisposable children = rig.Monitor.WatchFolderChildren(EngineHarness.Dir);
        await rig.AdvanceAsync(TimeSpan.FromSeconds(1));
        await rig.Monitor.WhenFolderChildrenListed(EngineHarness.Dir).WaitAsync(Wait, Ct);
        Assert.False(tree.IsCompleted);

        IDisposable watch = rig.Monitor.WatchFolder(EngineHarness.Dir);
        await rig.AdvanceAsync(TimeSpan.FromSeconds(1));
        await tree.WaitAsync(Wait, Ct);

        watch.Dispose();
        await rig.Monitor.FlushAsync().WaitAsync(Wait, Ct);
        Assert.False(rig.Monitor.WhenFolderListed(EngineHarness.Dir).IsCompleted); // a later watch lists again
        Assert.True(rig.Monitor.WhenFolderChildrenListed(EngineHarness.Dir).IsCompletedSuccessfully);
    }

    [Fact]
    public async Task WhenFolderChildrenListed_IsCancelledByDisposeAndByUnwatchingBeforeTheListing()
    {
        Task pendingAtDispose;
        Task unwatched;
        await using (var rig = new Rig())
        {
            string other = Path.Combine(EngineHarness.Dir, "other");
            rig.Fs.AddDirectory(other);

            // The loop runs on its own thread and lists as soon as it sees the watch: hold its first pass until the watch is released.
            using var released = new ManualResetEventSlim();
            rig.Monitor.PassStarting = () => released.Wait(Wait);
            IDisposable watch = rig.Monitor.WatchFolderChildren(other);
            unwatched = rig.Monitor.WhenFolderChildrenListed(other);
            watch.Dispose(); // released before the first pass: never listed
            rig.Monitor.PassStarting = null;
            released.Set();
            await rig.Monitor.FlushAsync().WaitAsync(Wait, Ct);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => unwatched.WaitAsync(Wait, Ct));

            pendingAtDispose = rig.Monitor.WhenFolderChildrenListed(EngineHarness.Dir);
            Assert.False(pendingAtDispose.IsCompleted);
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pendingAtDispose.WaitAsync(Wait, Ct));
    }

    [Fact]
    public async Task WhenFolderChildrenListed_AfterDispose_IsCancelled()
    {
        var rig = new Rig();
        await rig.DisposeAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Monitor.WhenFolderChildrenListed(EngineHarness.Dir).WaitAsync(Wait, Ct));
    }
}
