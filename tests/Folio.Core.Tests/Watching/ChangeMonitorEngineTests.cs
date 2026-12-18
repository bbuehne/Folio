using Folio.Core.Watching;
using Xunit;

namespace Folio.Core.Tests.Watching;

/// <summary>
/// The monitor's logic on a fake clock, file system and watchers (ADR 0340, 0342): coalescing, atomic save patterns,
/// hash comparison, retries, overflow, polling. Every ordering here is deterministic.
/// </summary>
public sealed class ChangeMonitorEngineTests
{
    [Fact]
    public void Change_IsReportedOnce_AfterTheQuietPeriod_WithTheNewContent()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "one");

        h.Fs.Write(path, "two");
        h.Watchers.Changed(path);
        h.Pump();
        Assert.Empty(h.Events); // Still inside the quiet period.

        h.RunMs(100);
        FileChange change = Assert.Single(h.FileChanges);
        Assert.Equal(FileChangeKind.Changed, change.Kind);
        Assert.Equal(path, change.Path);
        Assert.Equal(EngineHarness.Hash("one"), change.PreviousSha256);
        Assert.Equal(EngineHarness.Hash("two"), change.Content!.Sha256);
        Assert.Equal("two", System.Text.Encoding.UTF8.GetString(change.Content.Bytes!.Value.Span));
        Assert.True(change.ContentDiffers);
    }

    [Fact]
    public void Burst_OfWrites_CoalescesIntoOneProbe_ThatLandsOnTheFinalContent()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "v0");
        int readsBefore = h.Fs.ReadsOf(path);

        for (int i = 1; i <= 10; i++)
        {
            h.Fs.Write(path, $"v{i}");
            h.Watchers.Changed(path);
            h.Watchers.Changed(path);
            h.RunMs(10);
        }

        h.RunMs(200);
        FileChange change = Assert.Single(h.FileChanges);
        Assert.Equal(EngineHarness.Hash("v10"), change.Content!.Sha256);
        Assert.Equal(1, h.Fs.ReadsOf(path) - readsBefore);
    }

    [Fact]
    public void ContinuousStream_IsStillProbedEveryMaxDelay()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "v0");

        // An event every 50 ms forever: the quiet period never ends, the cap (400 ms) still forces probes.
        for (int i = 1; i <= 20; i++)
        {
            h.Fs.Write(path, $"v{i}");
            h.Watchers.Changed(path);
            h.RunMs(50);
        }

        Assert.InRange(h.FileChanges.Count(), 2, 3);
        h.RunMs(500);
        Assert.Equal(EngineHarness.Hash("v20"), h.FileChanges.Last().Content!.Sha256);
    }

    [Fact]
    public void UnchangedContent_IsIgnored_AndTheNewTimeBecomesKnown()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "same");

        h.Fs.Touch(path);
        h.Watchers.Changed(path);
        h.RunMs(200);
        Assert.Empty(h.Events);

        // The new size/time is now known, so the stat poll does not keep re-reading the file.
        int reads = h.Fs.ReadsOf(path);
        h.RunFor(TimeSpan.FromSeconds(10));
        Assert.Equal(reads, h.Fs.ReadsOf(path));
        Assert.Empty(h.Events);
    }

    [Fact]
    public void TempThenRename_IsOneChanged()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "old");
        string temp = EngineHarness.P("a.md.tmp.123");

        h.Fs.Write(temp, "new");
        h.Watchers.Created(temp);
        h.Watchers.Changed(temp);
        h.Fs.Rename(temp, path);
        h.Watchers.Renamed(temp, path);
        h.RunMs(500);

        FileChange change = Assert.Single(h.FileChanges);
        Assert.Equal(FileChangeKind.Changed, change.Kind);
        Assert.Equal(EngineHarness.Hash("new"), change.Content!.Sha256);
    }

    [Fact]
    public void FileReplacePattern_IsOneChanged()
    {
        // ReplaceFile: target -> backup, replacement -> target, backup deleted.
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "old");
        string replacement = EngineHarness.P("a.md.new");
        string backup = EngineHarness.P("a.md.bak");

        h.Fs.Write(replacement, "new");
        h.Watchers.Created(replacement);
        h.Fs.Rename(path, backup);
        h.Watchers.Renamed(path, backup);
        h.Fs.Rename(replacement, path);
        h.Watchers.Renamed(replacement, path);
        h.Fs.Delete(backup);
        h.Watchers.Deleted(backup);
        h.RunMs(1000);

        FileChange change = Assert.Single(h.FileChanges);
        Assert.Equal(FileChangeKind.Changed, change.Kind);
        Assert.Equal(EngineHarness.Hash("new"), change.Content!.Sha256);
    }

    [Fact]
    public void DeleteThenCreate_WithinTheConfirmDelay_IsOneChanged()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "old");

        h.Fs.Delete(path);
        h.Watchers.Deleted(path);
        h.RunMs(200); // Probed: missing, not yet confirmed.
        Assert.Empty(h.Events);

        h.Fs.Write(path, "new");
        h.Watchers.Created(path);
        h.RunMs(1000);

        FileChange change = Assert.Single(h.FileChanges);
        Assert.Equal(FileChangeKind.Changed, change.Kind);
        Assert.Equal(EngineHarness.Hash("new"), change.Content!.Sha256);
    }

    [Fact]
    public void GitCheckout_OfTheSameContent_ReportsNothing()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "same");

        h.Fs.Delete(path);
        h.Watchers.Deleted(path);
        h.Fs.Write(path, "same");
        h.Watchers.Created(path);
        h.RunMs(1000);

        Assert.Empty(h.Events);
    }

    [Fact]
    public void VimBackupRename_IsOneChanged()
    {
        // vim (backupcopy=no): rename target to target~, write a fresh target, delete the backup.
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "old");
        string backup = path + "~";

        h.Fs.Rename(path, backup);
        h.Watchers.Renamed(path, backup);
        h.RunMs(60);
        h.Fs.Write(path, "new");
        h.Watchers.Created(path);
        h.Watchers.Changed(path);
        h.Fs.Delete(backup);
        h.Watchers.Deleted(backup);
        h.RunMs(1000);

        FileChange change = Assert.Single(h.FileChanges);
        Assert.Equal(FileChangeKind.Changed, change.Kind);
        Assert.Null(change.RenamedTo);
        Assert.Equal(EngineHarness.Hash("new"), change.Content!.Sha256);
    }

    [Fact]
    public void Delete_IsReportedAfterTheConfirmDelay_ThenReappearIsReportedWithItsContent()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "old");

        h.Fs.Delete(path);
        h.Watchers.Deleted(path);
        h.RunMs(300);
        Assert.Empty(h.Events);
        h.RunMs(200);
        FileChange deleted = Assert.Single(h.FileChanges);
        Assert.Equal(FileChangeKind.Deleted, deleted.Kind);
        Assert.Null(deleted.Content);
        Assert.Equal(EngineHarness.Hash("old"), deleted.PreviousSha256);
        Assert.False(deleted.ContentDiffers);

        // Nothing more while it stays away, even through many polls.
        h.RunFor(TimeSpan.FromSeconds(20));
        Assert.Single(h.Events);

        h.Fs.Write(path, "old");
        h.Watchers.Created(path);
        h.RunMs(200);
        FileChange back = h.FileChanges.Last();
        Assert.Equal(FileChangeKind.Reappeared, back.Kind);
        Assert.Equal(EngineHarness.Hash("old"), back.Content!.Sha256);
        Assert.False(back.ContentDiffers);

        h.Fs.Delete(path);
        h.Watchers.Deleted(path);
        h.RunMs(1000);
        h.Fs.Write(path, "different");
        h.Watchers.Created(path);
        h.RunMs(200);
        FileChange again = h.FileChanges.Last();
        Assert.Equal(FileChangeKind.Reappeared, again.Kind);
        Assert.True(again.ContentDiffers);
        Assert.Equal(4, h.FileChanges.Count());
    }

    [Fact]
    public void RenameAway_ReportsDeleted_WithTheNewName()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "text");
        string moved = EngineHarness.P("b.md");

        h.Fs.Rename(path, moved);
        h.Watchers.Renamed(path, moved);
        h.RunMs(1000);

        FileChange change = Assert.Single(h.FileChanges);
        Assert.Equal(FileChangeKind.Deleted, change.Kind);
        Assert.Equal(moved, change.RenamedTo);
    }

    [Fact]
    public void RenameAway_WhoseTargetIsGoneAgain_HasNoRenamedTo()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "text");
        string moved = EngineHarness.P("b.md");

        h.Fs.Rename(path, moved);
        h.Watchers.Renamed(path, moved);
        h.Fs.Delete(moved);
        h.RunMs(1000);

        Assert.Null(Assert.Single(h.FileChanges).RenamedTo);
    }

    [Fact]
    public void SharingViolation_IsRetriedWithBackoff_ThenReportedOnce()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "old");
        int before = h.Fs.ReadsOf(path);

        h.Fs.Write(path, "new");
        h.Fs.LockFor(path, 4);
        h.Watchers.Changed(path);
        h.RunMs(75);
        Assert.Equal(1, h.Fs.ReadsOf(path) - before);
        h.RunMs(25 + 50 + 100 + 200 + 50);

        FileChange change = Assert.Single(h.FileChanges);
        Assert.Equal(EngineHarness.Hash("new"), change.Content!.Sha256);
        Assert.Equal(5, h.Fs.ReadsOf(path) - before); // 4 violations + 1 success, no busy loop.
    }

    [Fact]
    public void PersistentSharingViolation_ReportsUnreadableOnce_ThenTheChangeWhenReadable()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "old");

        h.Fs.Write(path, "new");
        h.Fs.LockFor(path, 12);
        h.Watchers.Changed(path);
        h.RunFor(TimeSpan.FromSeconds(6));
        FileChange unreadable = Assert.Single(h.FileChanges);
        Assert.Equal(FileChangeKind.Unreadable, unreadable.Kind);
        Assert.NotNull(unreadable.Error);

        h.RunFor(TimeSpan.FromSeconds(10));
        Assert.Equal(2, h.FileChanges.Count());
        FileChange change = h.FileChanges.Last();
        Assert.Equal(FileChangeKind.Changed, change.Kind);
        Assert.Equal(EngineHarness.Hash("new"), change.Content!.Sha256);
    }

    // folio-dhs: a failed stat (access denied, delete-pending during another program's rename-over) is not "missing".
    // CI run 50224985713 reported Deleted then Reappeared for 40 rename-overs because such failures counted as missing.

    [Fact]
    public void TransientError_DuringAPendingDeletion_DoesNotConfirmIt_AndTheRenamedOverFileIsOneChanged()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "old");

        h.Fs.Delete(path);
        h.Watchers.Deleted(path);
        h.RunMs(100); // Probed: not found, the deletion is pending until it is confirmed.
        Assert.Empty(h.Events);

        // The new file lands, but the confirming probe's read and stat both fail as they do during a rename-over.
        h.Fs.Write(path, "new");
        h.Fs.FailTransiently(path, reads: 1, stats: 1);
        h.RunFor(TimeSpan.FromSeconds(3));

        FileChange change = Assert.Single(h.FileChanges);
        Assert.Equal(FileChangeKind.Changed, change.Kind);
        Assert.Equal(EngineHarness.Hash("new"), change.Content!.Sha256);
    }

    [Fact]
    public void TransientError_DuringAPendingDeletion_RestartsTheConfirmDelay_ThenARealDeletionIsReported()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "old");

        h.Fs.Delete(path);
        h.Watchers.Deleted(path);
        h.RunMs(100); // Not found at +75 ms: confirmation due at +375 ms.
        h.Fs.FailTransiently(path, reads: 1, stats: 1);
        h.RunMs(290); // The +375 ms probe failed: before folio-dhs this confirmed the deletion.
        Assert.Empty(h.Events);

        // Not found again right after the failure: a full confirm delay from there, then one Deleted.
        h.RunMs(200);
        Assert.Empty(h.Events);
        h.RunMs(300);
        FileChange deleted = Assert.Single(h.FileChanges);
        Assert.Equal(FileChangeKind.Deleted, deleted.Kind);
        Assert.Equal(EngineHarness.Hash("old"), deleted.PreviousSha256);
    }

    [Fact]
    public void TransientErrorAlone_NeverReportsDeleted_ButUnreadableOnce_ThenTheChange()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "old");

        h.Fs.FailTransiently(path, reads: 1000, stats: 1000);
        h.Watchers.Changed(path);
        h.RunFor(TimeSpan.FromSeconds(20)); // Probes, backoff retries and stat polls all fail.
        FileChange unreadable = Assert.Single(h.FileChanges);
        Assert.Equal(FileChangeKind.Unreadable, unreadable.Kind);

        h.Fs.FailTransiently(path, reads: 0, stats: 0);
        h.Fs.Write(path, "new");
        h.Watchers.Changed(path);
        h.RunFor(TimeSpan.FromSeconds(5));
        Assert.DoesNotContain(h.FileChanges, c => c.Kind == FileChangeKind.Deleted);
        Assert.Equal(FileChangeKind.Changed, h.FileChanges.Last().Kind);
        Assert.Equal(EngineHarness.Hash("new"), h.FileChanges.Last().Content!.Sha256);
    }

    [Fact]
    public void FailedRead_WhereTheStatFindsNothing_IsStillADeletionAfterTheConfirmDelay()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "old");

        h.Fs.Delete(path);
        h.Fs.FailTransiently(path, reads: 1000, stats: 0); // The read fails, but the stat says "not found".
        h.Watchers.Deleted(path);
        h.RunMs(300);
        Assert.Empty(h.Events);
        h.RunMs(200);
        FileChange deleted = Assert.Single(h.FileChanges);
        Assert.Equal(FileChangeKind.Deleted, deleted.Kind);
    }

    [Fact]
    public void TornRead_IsProbedAgain_InsteadOfReportingAHalfWrittenFile()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "old");
        bool raced = false;
        h.Fs.AfterRead = p =>
        {
            if (!raced)
            {
                raced = true;
                h.Fs.Write(p, "final"); // The writer finishes while the probe was reading.
            }
        };

        h.Fs.Write(path, "partial");
        h.Watchers.Changed(path);
        h.RunMs(1000);

        FileChange change = Assert.Single(h.FileChanges);
        Assert.Equal(EngineHarness.Hash("final"), change.Content!.Sha256);
    }

    [Fact]
    public void BufferOverflow_RescansTheWatchersPaths()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "old");

        h.Fs.Write(path, "new"); // Its notification was lost in the overflow.
        h.Watchers.Error(EngineHarness.Dir, overflow: true);
        h.RunMs(50);

        FileChange change = Assert.Single(h.FileChanges);
        Assert.Equal(EngineHarness.Hash("new"), change.Content!.Sha256);
        Assert.Single(h.Watchers.Active); // An overflow keeps the same watcher.
    }

    [Fact]
    public void WatcherError_ReplacesTheWatcher_IgnoresTheOldOne_AndRescans()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "old");
        FakeWatcherFactory.FakeWatcher first = Assert.Single(h.Watchers.Active);

        h.Fs.Write(path, "new");
        h.Watchers.Error(EngineHarness.Dir, overflow: false);
        h.RunMs(50);

        Assert.True(first.Disposed);
        FakeWatcherFactory.FakeWatcher second = Assert.Single(h.Watchers.Active);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Single(h.FileChanges);

        // A late callback from the replaced watcher is ignored; the new watcher works.
        h.Fs.Write(path, "newer");
        first.Sink.OnEvent(first.Id, new RawEvent(RawEventKind.Changed, path));
        h.RunMs(200);
        Assert.Single(h.FileChanges);
        h.Watchers.Changed(path);
        h.RunMs(200);
        Assert.Equal(EngineHarness.Hash("newer"), h.FileChanges.Last().Content!.Sha256);
    }

    [Fact]
    public void WatcherThatCannotStart_FallsBackToFastPolling_AndRetries()
    {
        var options = new FileChangeMonitorOptions();
        using var h = new EngineHarness(options);
        h.Watchers.Failing.Add(EngineHarness.Dir);
        string path = h.OpenWatched("a.md", "old");
        Assert.Empty(h.Watchers.Active);

        h.Fs.Write(path, "new");
        h.RunFor(options.PollOnlyInterval + TimeSpan.FromMilliseconds(100));
        Assert.Single(h.FileChanges);

        h.Watchers.Failing.Clear();
        h.RunFor(options.WatcherRetryInterval);
        Assert.Single(h.Watchers.Active);
    }

    [Fact]
    public void ChangeWithoutAnyNotification_IsFoundByTheStatPoll()
    {
        var options = new FileChangeMonitorOptions();
        using var h = new EngineHarness(options);
        string path = h.OpenWatched("a.md", "old");

        h.Fs.Write(path, "new and longer");
        h.RunFor(options.LocalPollInterval - TimeSpan.FromMilliseconds(100));
        Assert.Empty(h.Events);
        h.RunMs(200);
        Assert.Equal(EngineHarness.Hash("new and longer"), Assert.Single(h.FileChanges).Content!.Sha256);
    }

    [Fact]
    public void SameSizeSameTimeRewrite_IsFoundByTheHashSweep()
    {
        var options = new FileChangeMonitorOptions();
        using var h = new EngineHarness(options);
        string path = h.OpenWatched("a.md", "aaaa");

        h.Fs.WriteKeepingStat(path, "bbbb");
        h.RunFor(options.LocalPollInterval * 3);
        Assert.Empty(h.Events); // Size and time look unchanged.

        h.RunFor(options.HashSweepInterval);
        Assert.Equal(EngineHarness.Hash("bbbb"), Assert.Single(h.FileChanges).Content!.Sha256);
    }

    [Fact]
    public void PollOnlyPath_GetsNoWatcher_AndIsPolledAtThePollOnlyInterval()
    {
        var options = new FileChangeMonitorOptions();
        using var h = new EngineHarness(options);
        h.Fs.MarkPollOnly(EngineHarness.Dir);
        string path = h.OpenWatched("a.md", "old");
        Assert.Equal(0, h.Watchers.StartCount);

        h.Fs.Write(path, "new");
        h.RunFor(options.PollOnlyInterval + TimeSpan.FromMilliseconds(50));
        Assert.Single(h.FileChanges);
        Assert.Equal(0, h.Watchers.StartCount);
    }

    [Fact]
    public void KnownHashThatNoLongerMatches_IsReportedRightAfterWatching()
    {
        // The file changed between the document load and the start of watching.
        using var h = new EngineHarness();
        string path = EngineHarness.P("a.md");
        h.Fs.Write(path, "changed after load");
        h.Engine.AddFile(path, EngineHarness.Hash("as loaded"));
        h.Pump();

        FileChange change = Assert.Single(h.FileChanges);
        Assert.Equal(EngineHarness.Hash("as loaded"), change.PreviousSha256);
        Assert.Equal(EngineHarness.Hash("changed after load"), change.Content!.Sha256);
    }

    [Fact]
    public void WatchWithoutKnownHash_TakesTheCurrentContentSilently()
    {
        using var h = new EngineHarness();
        string path = EngineHarness.P("a.md");
        h.Fs.Write(path, "x");
        h.Engine.AddFile(path, null);
        h.RunFor(TimeSpan.FromSeconds(5));
        Assert.Empty(h.Events);

        h.Fs.Write(path, "y");
        h.Watchers.Changed(path);
        h.RunMs(200);
        Assert.Equal(EngineHarness.Hash("x"), Assert.Single(h.FileChanges).PreviousSha256);
    }

    [Fact]
    public void WatchingAMissingFile_ReportsItsAppearance()
    {
        using var h = new EngineHarness();
        string path = EngineHarness.P("new.md");
        h.Engine.AddFile(path, null);
        h.RunMs(500);
        Assert.Empty(h.Events);

        h.Fs.Write(path, "hello");
        h.Watchers.Created(path);
        h.RunMs(200);
        FileChange change = Assert.Single(h.FileChanges);
        Assert.Equal(FileChangeKind.Reappeared, change.Kind);
        Assert.Null(change.PreviousSha256);
    }

    [Fact]
    public void FolioScratchFiles_AreNeverProbedOrReported()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "x");
        string tmp = EngineHarness.P(".~a.md.0123456789ab.folio-tmp");
        string bak = EngineHarness.P(".~a.md.0123456789ab.folio-bak");
        h.Engine.AddFolder(EngineHarness.Dir, null);
        h.RunMs(10);
        h.Events.Clear();
        int reads = h.Fs.ReadCount;

        h.Fs.Write(tmp, "y");
        h.Watchers.Created(tmp);
        h.Watchers.Changed(tmp);
        h.Fs.Write(bak, "x");
        h.Watchers.Created(bak);
        h.Fs.Delete(bak);
        h.Watchers.Deleted(bak);
        h.RunMs(500);

        Assert.Empty(h.Events);
        Assert.Equal(reads, h.Fs.ReadCount);
        Assert.True(PathPolicy.IsFolioScratchFile(tmp));
        Assert.True(PathPolicy.IsFolioScratchFile(bak));
        Assert.False(PathPolicy.IsFolioScratchFile(path));
        Assert.False(PathPolicy.IsFolioScratchFile(EngineHarness.P("a.folio-tmp")));
    }

    [Fact]
    public void WatchingTwice_IsReferenceCounted_AndTheWatcherIsReleasedWithTheLastUser()
    {
        using var h = new EngineHarness();
        string a = h.OpenWatched("a.md", "a");
        string b = h.OpenWatched("b.md", "b");
        h.Engine.AddFile(a, null);
        Assert.Single(h.Watchers.Active); // One watcher for the folder.

        h.Engine.RemoveFile(a);
        h.Fs.Write(a, "a2");
        h.Watchers.Changed(a);
        h.RunMs(200);
        Assert.Single(h.FileChanges); // Still watched once.

        h.Engine.RemoveFile(a);
        h.Engine.RemoveFile(b);
        Assert.Empty(h.Watchers.Active);
        Assert.Equal(0, h.Engine.ActiveWatcherCount);
        h.Fs.Write(a, "a3");
        h.Fs.Write(b, "b3");
        h.RunFor(TimeSpan.FromMinutes(1));
        Assert.Single(h.FileChanges);
        Assert.Null(h.Engine.NextDue);
    }

    [Fact]
    public void SetKnown_ReChecksTheFile()
    {
        using var h = new EngineHarness();
        string path = h.OpenWatched("a.md", "one");
        h.Fs.Write(path, "two");

        h.Engine.SetKnown(path, EngineHarness.Hash("two")); // The caller reloaded "two" itself.
        h.RunMs(200);
        Assert.Empty(h.Events);

        h.Engine.SetKnown(path, EngineHarness.Hash("stale"));
        h.RunMs(200);
        Assert.Equal(EngineHarness.Hash("two"), Assert.Single(h.FileChanges).Content!.Sha256);
    }

    [Fact]
    public void LargeFile_IsReportedWithoutBytes()
    {
        using var h = new EngineHarness(new FileChangeMonitorOptions { MaxContentBytes = 4 });
        string path = h.OpenWatched("a.md", "ab");
        h.Fs.Write(path, "abcdefgh");
        h.Watchers.Changed(path);
        h.RunMs(200);
        FileChange change = Assert.Single(h.FileChanges);
        Assert.Null(change.Content!.Bytes);
        Assert.Equal(EngineHarness.Hash("abcdefgh"), change.Content.Sha256);
        Assert.Equal(8, change.Content.Length);
    }

    [Theory]
    [InlineData(@"\\server\share\a.md", true)]
    [InlineData(@"\\wsl$\Ubuntu\home\a.md", true)]
    [InlineData(@"\\wsl.localhost\Ubuntu\home\a.md", true)]
    [InlineData(@"\\?\UNC\server\share\a.md", true)]
    [InlineData(@"//server/share/a.md", true)]
    [InlineData(@"\\?\C:\work\a.md", false)]
    [InlineData(@"C:\work\a.md", false)]
    public void UncAndWslPaths_ArePollOnly(string path, bool unc)
    {
        Assert.Equal(unc, PathPolicy.IsUncPath(path));
        if (unc)
        {
            Assert.True(PathPolicy.IsPollOnly(path));
        }
    }
}
