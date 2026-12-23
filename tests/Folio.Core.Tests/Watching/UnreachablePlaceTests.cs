using Folio.Core.Watching;
using Microsoft.Extensions.Time.Testing;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Watching;

/// <summary>
/// A drive or share whose file system calls do not return (folio-5xd.3, ADR 0858): only the files on it wait, they are reported as
/// not watched, and disposing the monitor does not wait for it. The calls block on a gate the test controls.
/// </summary>
public sealed class UnreachablePlaceTests
{
    private static readonly string Dead = Here(@"\\dead\share");
    private static readonly string Other = Here(@"\\other\share");

    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AShareThatDoesNotAnswer_DoesNotHoldUpLocalFilesOrOtherShares()
    {
        await using var rig = new Rig();
        rig.Watch(Dead + Here(@"\a.md"), "one");
        await rig.Held.Entered.WaitAsync(Wait, Ct);
        string local = rig.Watch(EngineHarness.P("local.md"), "one");
        string other = rig.Watch(Other + Here(@"\b.md"), "one");
        await rig.AdvanceAsync(TimeSpan.FromMilliseconds(100), local, other);

        rig.Fs.Write(local, "two");
        rig.Watchers.Changed(local);
        rig.Fs.Write(other, "two");
        await rig.AdvanceAsync(TimeSpan.FromSeconds(2), local, other);

        Assert.Equal(new[] { local, other }.Order(StringComparer.Ordinal), rig.Drain().OfType<FileChange>().Select(c => c.Path).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task AWatcherThatDoesNotStart_HoldsUpOnlyItsOwnDrive()
    {
        await using var rig = new Rig();
        rig.Watchers.Held = new HeldPlace(Here(@"Z:\").TrimEnd('/'));
        rig.Watch(Here(@"Z:\a.md"), "one");
        try
        {
            await rig.Watchers.Held.Entered.WaitAsync(Wait, Ct);
            string local = rig.Watch(EngineHarness.P("local.md"), "one");
            rig.Fs.Write(local, "two");
            await rig.AdvanceAsync(TimeSpan.FromSeconds(3), local);
            Assert.Equal(local, Assert.Single(rig.Drain().OfType<FileChange>()).Path);
        }
        finally
        {
            rig.Watchers.Held.Release();
        }
    }

    [Fact]
    public async Task ManyFilesAndFoldersOnTheShare_KeepOneCallWaiting()
    {
        await using var rig = new Rig();
        string local = rig.Watch(EngineHarness.P("local.md"), "one");
        for (int i = 0; i < 20; i++)
        {
            rig.Watch(Dead + Here($@"\f{i}.md"), "one");
            rig.Handles.Add(rig.Monitor.WatchFolder(Dead + Here($@"\d{i}")));
        }

        await rig.Held.Entered.WaitAsync(Wait, Ct);
        await rig.AdvanceAsync(TimeSpan.FromSeconds(30), local);
        rig.Monitor.RescanAll();
        await rig.AdvanceAsync(TimeSpan.FromSeconds(1), local);

        Assert.Equal(1, rig.Held.MostWaiting);
    }

    [Fact]
    public async Task Dispose_DoesNotWaitForTheCall_AndNothingComesAfterIt()
    {
        var rig = new Rig();
        int asked = 0;
        string dead = rig.Watch(Dead + Here(@"\a.md"), "one");
        rig.Fs.AddDirectory(Dead + Here(@"\folder"));
        rig.Handles.Add(rig.Monitor.WatchFolder(Dead, _ => Interlocked.Increment(ref asked) < 0));
        string local = rig.Watch(EngineHarness.P("local.md"), "one");
        await rig.Held.Entered.WaitAsync(Wait, Ct);
        rig.Fs.Write(dead, "two");

        Task disposed = rig.Monitor.DisposeAsync().AsTask();
        rig.Time.Advance(new FileChangeMonitorOptions().StopTimeout);
        await disposed.WaitAsync(Wait, Ct);
        Assert.True(rig.Monitor.Events.Completion.IsCompletedSuccessfully);

        rig.Held.Release();
        await rig.Monitor.WhenLeftBehindEnded().WaitAsync(Wait, Ct); // also: it ended without an exception
        Assert.False(rig.Monitor.Events.TryRead(out _));
        Assert.Empty(rig.Watchers.Active);
        Assert.Equal(0, asked); // the owner's filter may use things that are gone
        Assert.NotNull(local);
    }

    [Fact]
    public async Task FilesOnTheShare_AreReportedAsNotWatched_ThenWatchedAgain_NeverAsDeleted()
    {
        await using var rig = new Rig();
        string a = rig.Watch(Dead + Here(@"\a.md"), "one");
        string b = rig.Watch(Dead + Here(@"\b.md"), "one");
        string local = rig.Watch(EngineHarness.P("local.md"), "one");
        await rig.Held.Entered.WaitAsync(Wait, Ct);
        TimeSpan limit = new FileChangeMonitorOptions().PlaceSilentAfter;

        // The local lane must rest first: while it sets its timer, the fake clock leaves due timers to that thread and Advance returns early.
        await rig.CatchUpAsync(local);
        rig.Time.Advance(limit - TimeSpan.FromMilliseconds(1));
        await rig.CatchUpAsync(local);
        Assert.Empty(rig.Drain());
        rig.Time.Advance(TimeSpan.FromMilliseconds(1));
        var silent = Assert.IsType<FilesWatchingChanged>(Assert.Single(rig.Drain()));
        Assert.False(silent.IsWatching);
        Assert.Equal([a, b], silent.Files.Order(StringComparer.Ordinal));

        // A file opened there now is told at once; the others are not told again.
        string c = rig.Watch(Dead + Here(@"\c.md"), "one");
        Assert.Equal([c], Assert.IsType<FilesWatchingChanged>(Assert.Single(rig.Drain())).Files);
        await rig.AdvanceAsync(TimeSpan.FromMinutes(1), local);
        Assert.Empty(rig.Drain());

        rig.Fs.Write(a, "two");
        rig.Held.Release();
        await rig.AdvanceAsync(TimeSpan.FromSeconds(3), Dead);
        List<ChangeEvent> events = rig.Drain();
        var back = Assert.IsType<FilesWatchingChanged>(events[0]);
        Assert.True(back.IsWatching);
        Assert.Equal([a, b, c], back.Files.Order(StringComparer.Ordinal));
        FileChange change = Assert.IsType<FileChange>(Assert.Single(events.Skip(1)));
        Assert.Equal((a, FileChangeKind.Changed), (change.Path, change.Kind));
    }

    [Fact]
    public async Task ACallThatFailsInTheEnd_IsNotAnAnswer()
    {
        await using var rig = new Rig();
        string a = rig.Watch(Dead + Here(@"\a.md"), "one");
        await rig.Held.Entered.WaitAsync(Wait, Ct);
        rig.Time.Advance(new FileChangeMonitorOptions().PlaceSilentAfter);
        Assert.Single(rig.Drain());

        rig.Fs.FailTransiently(a, reads: 3, stats: 3);
        rig.Held.Release();
        await rig.Monitor.FlushAsync(Dead).WaitAsync(Wait, Ct);
        Assert.Empty(rig.Drain()); // the network's own timeout: the share is still gone

        await rig.AdvanceAsync(TimeSpan.FromSeconds(3), Dead);
        Assert.True(Assert.IsType<FilesWatchingChanged>(Assert.Single(rig.Drain())).IsWatching);
    }

    [Fact]
    public async Task ALocalFolderThatLeadsToTheShare_BelongsToTheShare()
    {
        await using var rig = new Rig();
        rig.Fs.Link(EngineHarness.P("link"), Dead);
        rig.Fs.Write(Dead + Here(@"\a.md"), "one");
        string linked = EngineHarness.P(@"link\a.md");
        IDisposable watch = rig.Monitor.WatchFile(linked, EngineHarness.Hash("one"));
        await rig.Held.Entered.WaitAsync(Wait, Ct);

        string local = rig.Watch(EngineHarness.P("local.md"), "one");
        rig.Fs.Write(local, "two");
        await rig.AdvanceAsync(TimeSpan.FromSeconds(3), local);
        Assert.Equal(local, Assert.Single(rig.Drain().OfType<FileChange>()).Path);

        // Everything about the file goes where it is watched: Folio's own save, what the caller knows, the end of the watch.
        using (SelfSaveRegistration save = rig.Monitor.Register(linked, EngineHarness.Hash("mine")))
        {
            rig.Fs.Write(Dead + Here(@"\a.md"), "mine");
            save.MarkWritten();
        }

        rig.Held.Release();
        await rig.AdvanceAsync(TimeSpan.FromSeconds(3), local, Dead);
        Assert.Empty(rig.Drain().OfType<FileChange>());

        rig.Monitor.SetKnownContent(linked, EngineHarness.Hash("else"));
        await rig.AdvanceAsync(TimeSpan.FromSeconds(1), local, Dead);
        Assert.Equal(linked, Assert.Single(rig.Drain().OfType<FileChange>()).Path);

        watch.Dispose();
        rig.Fs.Write(Dead + Here(@"\a.md"), "later");
        await rig.AdvanceAsync(TimeSpan.FromSeconds(5), local, Dead);
        Assert.Empty(rig.Drain());
    }

    [Fact]
    public async Task ASaveNeverFinished_IsGivenUp_WhereItsFileIsWatched()
    {
        await using var rig = new Rig();
        string local = rig.Watch(EngineHarness.P("local.md"), "one");
        string other = rig.Watch(Other + Here(@"\b.md"), "one");
        await rig.Monitor.FlushAsync().WaitAsync(Wait, Ct);
        using SelfSaveRegistration forgotten = rig.Monitor.Register(other, EngineHarness.Hash("mine"));
        rig.Fs.Write(other, "partial");
        await rig.AdvanceAsync(TimeSpan.FromSeconds(5), local, other);
        Assert.Empty(rig.Drain());

        rig.Time.Advance(new FileChangeMonitorOptions().SelfSaveInFlightTimeout);
        await rig.AdvanceAsync(TimeSpan.FromSeconds(1), local, other);
        Assert.Equal(other, Assert.Single(rig.Drain().OfType<FileChange>()).Path);
    }

    private sealed class Rig : IAsyncDisposable
    {
        public Rig()
        {
            Fs.AddDirectory(EngineHarness.Dir);
            Fs.MarkPollOnly(Dead);
            Fs.MarkPollOnly(Other);
            Fs.Held = Held;
            Monitor = new FileChangeMonitor(null, Time, Fs, Watchers);
        }

        public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));

        public FakeFileSystem Fs { get; } = new();

        public FakeWatcherFactory Watchers { get; } = new();

        public HeldPlace Held { get; } = new(Dead);

        public FileChangeMonitor Monitor { get; }

        public List<IDisposable> Handles { get; } = [];

        public string Watch(string path, string text)
        {
            Fs.Write(path, text);
            Handles.Add(Monitor.WatchFile(path, EngineHarness.Hash(text)));
            return path;
        }

        /// <summary>Moves the fake clock on, letting the places of <paramref name="paths"/> catch up after each step.</summary>
        public async Task AdvanceAsync(TimeSpan span, params string[] paths)
        {
            TimeSpan step = TimeSpan.FromMilliseconds(100);
            for (TimeSpan done = TimeSpan.Zero; done < span; done += step)
            {
                await CatchUpAsync(paths);
                Time.Advance(step);
            }

            await CatchUpAsync(paths);
            await CatchUpAsync(paths);
        }

        /// <summary>Waits until the places of <paramref name="paths"/> have handled everything so far and set their timers.</summary>
        public async Task CatchUpAsync(params string[] paths)
        {
            foreach (string path in paths)
            {
                await Monitor.FlushAsync(path).WaitAsync(Wait, Ct);
            }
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

        public ValueTask DisposeAsync()
        {
            Held.Release();
            return Monitor.DisposeAsync();
        }
    }
}
