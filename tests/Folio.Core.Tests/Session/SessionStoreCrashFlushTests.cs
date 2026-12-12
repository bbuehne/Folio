using Folio.Core.Documents;
using Folio.Core.Session;
using Xunit;
using static Folio.Core.Tests.Session.SessionAssert;

namespace Folio.Core.Tests.Session;

/// <summary><see cref="SessionStore.FlushForCrash"/>: the crash path of ADR 0800.</summary>
public sealed class SessionStoreCrashFlushTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Writes_the_latest_snapshot_and_the_next_start_restores_the_exact_unsaved_text()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "line one\r\nline two\n");
        TextDocument edited = Edit(a, "unsaved ");
        using SessionStore store = dir.CreateStore();

        store.Update(OneWindow(Tab("t", edited, true)));
        CrashFlushResult result = store.FlushForCrash(Generous);

        Assert.Equal(CrashFlushOutcome.Written, result.Outcome);
        Assert.True(result.IsCurrent);
        Assert.Equal(1, result.Write!.BuffersWritten);
        using SessionStore next = dir.CreateStore();
        SameDocument(edited, Assert.IsType<TabRestoreOutcome.DirtyRestored>(SingleTab(await next.RestoreAsync(Ct)).Outcome).Buffer);
        Assert.Equal("line one\r\nline two\n", await File.ReadAllTextAsync(a.Disk!.Path, Ct)); // the user's file is untouched
    }

    [Fact]
    public async Task Nothing_to_write_when_the_latest_snapshot_is_already_on_disk_or_there_is_none()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a");
        using SessionStore store = dir.CreateStore();

        Assert.Equal(CrashFlushOutcome.NothingToWrite, store.FlushForCrash(Generous).Outcome);
        store.Update(OneWindow(Tab("t", Edit(a, "x"), true)));
        Assert.True((await store.FlushAsync(Ct)).Written);

        CrashFlushResult result = store.FlushForCrash(Generous);
        Assert.Equal(CrashFlushOutcome.NothingToWrite, result.Outcome);
        Assert.True(result.IsCurrent);
    }

    [Fact]
    public async Task An_empty_snapshot_never_replaces_a_session_that_holds_unsaved_text()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a");
        TextDocument edited = Edit(a, "keep me ");
        using SessionStore store = dir.CreateStore();
        store.Update(OneWindow(Tab("t", edited, true)));
        Assert.True((await store.FlushAsync(Ct)).Written);
        byte[] sessionBefore = await File.ReadAllBytesAsync(dir.SessionFile, Ct);

        // The crash happened while every window was gone (shutdown, a background primary): nothing worth writing.
        store.Update(new SessionSnapshot([], 0));
        Assert.Equal(CrashFlushOutcome.SkippedEmpty, store.FlushForCrash(Generous).Outcome);
        store.Update(new SessionSnapshot([new WindowSnapshot(Placement, [], 0)], 0));
        Assert.Equal(CrashFlushOutcome.SkippedEmpty, store.FlushForCrash(Generous).Outcome);

        Assert.Equal(sessionBefore, await File.ReadAllBytesAsync(dir.SessionFile, Ct));
        using SessionStore next = dir.CreateStore();
        SameDocument(edited, Assert.IsType<TabRestoreOutcome.DirtyRestored>(SingleTab(await next.RestoreAsync(Ct)).Outcome).Buffer);
    }

    [Fact]
    public async Task The_crash_path_deletes_no_buffer_and_the_next_normal_write_cleans_up()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(Tab("t", Edit(a, "old "), true)));
            Assert.True((await store.FlushAsync(Ct)).Written);
            string oldBuffer = Assert.Single(dir.BufferFiles());

            // Saved meanwhile: a normal write would delete the buffer; the crash write must not.
            store.Update(OneWindow(Tab("t", a, false)));
            CrashFlushResult crash = store.FlushForCrash(Generous);
            Assert.Equal(CrashFlushOutcome.Written, crash.Outcome);
            Assert.Equal(0, crash.Write!.OrphansDeleted);
            Assert.Equal([oldBuffer], dir.BufferFiles());
        }

        // Next start: the newer session (clean tab) wins; the older orphan is not offered back, and the first normal write after
        // CompleteRestore removes it.
        using SessionStore next = dir.CreateStore();
        SessionRestoreResult restored = await next.RestoreAsync(Ct);
        Assert.IsType<TabRestoreOutcome.Clean>(SingleTab(restored).Outcome);
        Assert.Empty(restored.RecoveredBuffers);
        next.CompleteRestore();
        next.Update(OneWindow(Tab("t", a, false)));
        Assert.True((await next.FlushAsync(Ct)).Written);
        Assert.Empty(dir.BufferFiles());
    }

    [Fact]
    public async Task An_older_snapshot_is_never_written_over_a_newer_one()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a");
        TextDocument newer = Edit(a, "newer ");
        using SessionStore store = dir.CreateStore();
        store.Update(OneWindow(Tab("t", Edit(a, "older "), true)));
        store.Update(OneWindow(Tab("t", newer, true)));
        Assert.True((await store.FlushAsync(Ct)).Written); // the newest snapshot is what the store holds and writes

        Assert.Equal(CrashFlushOutcome.NothingToWrite, store.FlushForCrash(Generous).Outcome);
        using SessionStore next = dir.CreateStore();
        SameDocument(newer, Assert.IsType<TabRestoreOutcome.DirtyRestored>(SingleTab(await next.RestoreAsync(Ct)).Outcome).Buffer);
    }

    [Fact]
    public async Task Concurrent_crash_flushes_never_reenter_and_wait_for_a_running_write_only_until_the_deadline()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a");
        using var inWrite = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        int blocked = 0;
        using SessionStore store = dir.CreateStore(TempSessionDir.Options(hook: step =>
        {
            if (step == SessionWriteStep.BeforeSessionCommit && Interlocked.Exchange(ref blocked, 1) == 0)
            {
                inWrite.Set();
                release.Wait(TimeSpan.FromSeconds(30));
            }
        }));

        // A background write is stuck mid-way (slow disk) when the crash comes.
        store.Update(OneWindow(Tab("t", Edit(a, "first "), true)));
        Task<SessionFlushResult> background = Task.Run(() => store.FlushAsync(Ct), Ct);
        Assert.True(inWrite.Wait(TimeSpan.FromSeconds(10), Ct));
        TextDocument latest = Edit(a, "latest ");
        store.Update(OneWindow(Tab("t", latest, true)));

        CrashFlushResult timedOut = store.FlushForCrash(TimeSpan.FromMilliseconds(200));
        Assert.Equal(CrashFlushOutcome.TimedOut, timedOut.Outcome);
        Assert.InRange(timedOut.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(5));

        // Two crash handlers at once (two threads failing): exactly one runs.
        // The first waits for the stuck background write (it holds the crash flag meanwhile).
        using var firstStarted = new ManualResetEventSlim();
        Task<CrashFlushResult> first = Task.Run(() =>
        {
            firstStarted.Set();
            return store.FlushForCrash(Generous);
        }, Ct);
        Assert.True(firstStarted.Wait(TimeSpan.FromSeconds(10), Ct));
        await Task.Delay(500, Ct); // the first has taken the flag and waits on the write gate
        CrashFlushResult second = store.FlushForCrash(Generous);
        Assert.Equal(CrashFlushOutcome.AlreadyRunning, second.Outcome);
        Assert.True(second.Elapsed < TimeSpan.FromSeconds(1), "a second crash flush must return at once");
        Assert.False(first.IsCompleted);

        release.Set();
        Assert.True((await background).Written);
        Assert.Equal(CrashFlushOutcome.Written, (await first.WaitAsync(TimeSpan.FromSeconds(30), Ct)).Outcome);
        using SessionStore next = dir.CreateStore();
        SameDocument(latest, Assert.IsType<TabRestoreOutcome.DirtyRestored>(SingleTab(await next.RestoreAsync(Ct)).Outcome).Buffer);
    }

    [Fact]
    public async Task A_failing_write_is_reported_never_thrown_and_the_previous_session_survives()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a");
        TextDocument kept = Edit(a, "kept ");
        bool fail = false;
        using SessionStore store = dir.CreateStore(TempSessionDir.Options(hook: step =>
        {
            if (fail && step == SessionWriteStep.BeforeSessionCommit)
            {
                throw new SimulatedCrashException();
            }
        }));
        store.Update(OneWindow(Tab("t", kept, true)));
        Assert.True((await store.FlushAsync(Ct)).Written);

        fail = true;
        store.Update(OneWindow(Tab("t", Edit(a, "lost "), true)));
        CrashFlushResult result = store.FlushForCrash(Generous);

        Assert.Equal(CrashFlushOutcome.Failed, result.Outcome);
        Assert.Contains(nameof(SimulatedCrashException), result.Error, StringComparison.Ordinal);
        using SessionStore next = dir.CreateStore();
        SameDocument(kept, Assert.IsType<TabRestoreOutcome.DirtyRestored>(SingleTab(await next.RestoreAsync(Ct)).Outcome).Buffer);

        // Not stuck: the flag and the write gate were released.
        fail = false;
        Assert.Equal(CrashFlushOutcome.Written, store.FlushForCrash(Generous).Outcome);
    }

    [Fact]
    public async Task With_hot_exit_off_the_crash_path_writes_no_buffer()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "a");
        using SessionStore store = dir.CreateStore(TempSessionDir.Options(hotExit: false));

        store.Update(OneWindow(Tab("t", Edit(a, "x"), true)));
        CrashFlushResult result = store.FlushForCrash(Generous);

        Assert.Equal(CrashFlushOutcome.Written, result.Outcome);
        Assert.Equal(["t"], result.Write!.UnprotectedTabIds);
        Assert.Empty(dir.BufferFiles());
    }
}
