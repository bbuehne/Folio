using Folio.Core.Watching;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Watching;

/// <summary>Folder watching for the workspace tree (M5 uses it): tree events, coalescing, renames, rescans, polling.</summary>
public sealed class FolderWatchTests
{
    private static readonly string Root = Here(@"C:\work\ws");

    private static EngineHarness Watched(Func<string, bool>? exclude = null)
    {
        var h = new EngineHarness();
        h.Fs.AddDirectory(Root);
        h.Fs.Write(Path.Combine(Root, "readme.md"), "r");
        h.Fs.Write(Path.Combine(Root, "docs", "a.md"), "a");
        h.Engine.AddFolder(Root, exclude);
        h.RunMs(10);
        Assert.Empty(h.Events); // The first scan is the baseline.
        return h;
    }

    private static string R(params string[] parts) => Path.Combine([Root, .. parts]);

    private static List<FolderEntryChange> Changes(EngineHarness h) => h.Events.OfType<FolderEntryChange>().ToList();

    [Fact]
    public void CreateChangeDelete_OfFiles_AreReported()
    {
        using EngineHarness h = Watched();
        h.Fs.Write(R("new.md"), "n");
        h.Watchers.Created(R("new.md"));
        h.Watchers.Changed(R("new.md"));
        h.RunMs(200);
        h.Fs.Write(R("readme.md"), "r2");
        h.Watchers.Changed(R("readme.md"));
        h.RunMs(200);
        h.Fs.Delete(R("docs", "a.md"));
        h.Watchers.Deleted(R("docs", "a.md"));
        h.RunMs(200);

        Assert.Equal(
            [
                (R("new.md"), FolderEntryChangeKind.Created),
                (R("readme.md"), FolderEntryChangeKind.Changed),
                (R("docs", "a.md"), FolderEntryChangeKind.Deleted),
            ],
            Changes(h).Select(c => (c.Path, c.Kind)).ToList());
        Assert.All(Changes(h), c => Assert.Equal(Root, c.Root));
    }

    [Fact]
    public void FailedStat_OfAnEntry_IsNotADeletion_ARescanReportsWhatReallyChanged()
    {
        // folio-dhs: a stat that fails (access denied, delete-pending during a rename-over) says nothing about the entry.
        using EngineHarness h = Watched();
        h.Fs.Write(R("readme.md"), "rewritten");
        h.Fs.FailTransiently(R("readme.md"), reads: 0, stats: 1);
        h.Watchers.Changed(R("readme.md"));
        h.RunMs(200);

        FolderEntryChange change = Assert.Single(Changes(h));
        Assert.Equal((R("readme.md"), FolderEntryChangeKind.Changed), (change.Path, change.Kind));
    }

    [Fact]
    public void FileEvents_CarryTheSizeFromTheStat_FoldersAndDeletionsDoNot()
    {
        // The activity feed shows a size without opening the file (ADR 0835): it comes from the stat the watch compares.
        using EngineHarness h = Watched();
        h.Fs.Write(R("new.md"), "12345");
        h.Watchers.Created(R("new.md"));
        h.RunMs(200);
        h.Fs.Write(R("readme.md"), "longer text");
        h.Watchers.Changed(R("readme.md"));
        h.RunMs(200);
        h.Fs.Rename(R("new.md"), R("moved.md"));
        h.Watchers.Renamed(R("new.md"), R("moved.md"));
        h.RunMs(200);
        h.Fs.Write(R("sub", "x.md"), "x");
        h.Watchers.Created(R("sub"));
        h.RunMs(200);
        h.Fs.Delete(R("docs", "a.md"));
        h.Watchers.Deleted(R("docs", "a.md"));
        h.RunMs(200);

        Assert.Equal(
            [
                (R("new.md"), FolderEntryChangeKind.Created, (long?)5),
                (R("readme.md"), FolderEntryChangeKind.Changed, (long?)11),
                (R("moved.md"), FolderEntryChangeKind.Renamed, (long?)5),
                (R("sub"), FolderEntryChangeKind.Created, (long?)null),
                (R("docs", "a.md"), FolderEntryChangeKind.Deleted, (long?)null),
            ],
            Changes(h).Select(c => (c.Path, c.Kind, c.Length)).ToList());
    }

    [Fact]
    public void FileCreatedAndDeletedWithinTheQuietPeriod_ReportsNothing()
    {
        // Editors' temp files (vim's a.md~, agents' .tmp files) come and go between probes.
        using EngineHarness h = Watched();
        h.Fs.Write(R("a.md~"), "x");
        h.Watchers.Created(R("a.md~"));
        h.Fs.Delete(R("a.md~"));
        h.Watchers.Deleted(R("a.md~"));
        h.RunMs(200);
        Assert.Empty(h.Events);
    }

    [Fact]
    public void Rename_IsOneRenamedEvent_AndTheSnapshotFollows()
    {
        using EngineHarness h = Watched();
        h.Fs.Rename(R("readme.md"), R("README2.md"));
        h.Watchers.Renamed(R("readme.md"), R("README2.md"));
        h.RunMs(200);

        FolderEntryChange change = Assert.Single(Changes(h));
        Assert.Equal(FolderEntryChangeKind.Renamed, change.Kind);
        Assert.Equal(R("README2.md"), change.Path);
        Assert.Equal(R("readme.md"), change.OldPath);

        h.Fs.Write(R("README2.md"), "changed");
        h.Watchers.Changed(R("README2.md"));
        h.RunMs(200);
        Assert.Equal(FolderEntryChangeKind.Changed, Changes(h)[^1].Kind);
    }

    [Fact]
    public void FolderCreatedWithFiles_IsOneCreatedEvent_ForTheFolder()
    {
        using EngineHarness h = Watched();
        h.Fs.Write(R("sub", "x.md"), "x");
        h.Fs.Write(R("sub", "y.md"), "y");
        h.Watchers.Created(R("sub"));
        h.Watchers.Created(R("sub", "x.md"));
        h.Watchers.Created(R("sub", "y.md"));
        h.RunMs(200);

        FolderEntryChange change = Assert.Single(Changes(h));
        Assert.Equal((R("sub"), FolderEntryChangeKind.Created, true), (change.Path, change.Kind, change.IsDirectory));
    }

    [Fact]
    public void FolderRenamed_IsOneRenamedEvent()
    {
        using EngineHarness h = Watched();
        h.Fs.Rename(R("docs"), R("documents"));
        h.Watchers.Renamed(R("docs"), R("documents"));
        h.RunMs(200);

        FolderEntryChange change = Assert.Single(Changes(h));
        Assert.Equal((FolderEntryChangeKind.Renamed, true, R("docs")), (change.Kind, change.IsDirectory, change.OldPath));

        // Children moved with it in the snapshot: a change below the new name is a change, not a creation.
        h.Fs.Write(R("documents", "a.md"), "a2");
        h.Watchers.Changed(R("documents", "a.md"));
        h.RunMs(200);
        Assert.Equal((R("documents", "a.md"), FolderEntryChangeKind.Changed), (Changes(h)[^1].Path, Changes(h)[^1].Kind));
    }

    [Fact]
    public void Overflow_RescansAndReportsTheDifference_TopLevelOnly()
    {
        using EngineHarness h = Watched();
        h.Fs.Delete(R("docs"));
        h.Fs.Write(R("new", "deep", "x.md"), "x");
        h.Fs.Write(R("readme.md"), "longer readme");
        h.Watchers.Error(Root, overflow: true);
        h.RunMs(10);

        Assert.Equal(
            [
                (R("docs"), FolderEntryChangeKind.Deleted),
                (R("new"), FolderEntryChangeKind.Created),
                (R("readme.md"), FolderEntryChangeKind.Changed),
            ],
            Changes(h).Select(c => (c.Path, c.Kind)).ToList());
    }

    [Fact]
    public void ChangesWithoutNotifications_AreFoundByThePeriodicRescan()
    {
        var options = new FileChangeMonitorOptions();
        using EngineHarness h = Watched();
        h.Fs.Write(R("silent.md"), "s");
        h.RunFor(options.LocalFolderPollInterval + TimeSpan.FromSeconds(1));
        Assert.Equal((R("silent.md"), FolderEntryChangeKind.Created), (Changes(h).Single().Path, Changes(h).Single().Kind));
    }

    [Fact]
    public void ExcludedFolder_IsReportedItself_ItsContentsAreNeitherScannedNorReported()
    {
        // Before folio-844 the excluded folder itself was dropped too, so `npm install` creating node_modules was never reported
        // and the tree's row appeared only on a later re-list. The folder is an entry now; what is inside it still is not.
        using EngineHarness h = Watched(path => Path.GetFileName(path) == "node_modules");
        h.Fs.Write(R("node_modules", "pkg", "index.js"), "x");
        h.Watchers.Created(R("node_modules"));
        h.Watchers.Created(R("node_modules", "pkg", "index.js"));
        h.RunMs(200);
        h.Watchers.Error(Root, overflow: true);
        h.RunMs(10);

        FolderEntryChange change = Assert.Single(Changes(h));
        Assert.Equal((R("node_modules"), FolderEntryChangeKind.Created, true), (change.Path, change.Kind, change.IsDirectory));
        Assert.Equal(0, h.Fs.StatsOf(R("node_modules", "pkg", "index.js")));
        Assert.Equal(0, h.Fs.OpensAtOrBelow(R("node_modules"))); // The overflow's rescan listed the root, not node_modules.
    }

    [Fact]
    public void FolderAndFileWatch_Together_ReportBothKinds()
    {
        using EngineHarness h = Watched();
        h.Engine.AddFile(R("readme.md"), EngineHarness.Hash("r"));
        h.RunMs(10);
        h.Fs.Write(R("readme.md"), "r2");
        h.Watchers.Changed(R("readme.md"));
        h.RunMs(200);

        Assert.Single(h.Events.OfType<FileChange>());
        Assert.Single(Changes(h));
    }

    [Fact]
    public void Unwatch_ReleasesTheRecursiveWatcher()
    {
        using EngineHarness h = Watched();
        Assert.Contains(h.Watchers.Active, w => w.Recursive);
        h.Engine.RemoveFolder(Root);
        Assert.DoesNotContain(h.Watchers.Active, w => w.Recursive);
    }

    // ---------------------------------------------------------------- folders that cannot be listed (folio-pfn)

    private static EngineHarness WatchedDeep()
    {
        EngineHarness h = Watched();
        h.Fs.Write(R("docs", "deep", "b.md"), "b");
        h.Engine.RescanAll();
        h.RunMs(10);
        h.Events.Clear();
        return h;
    }

    [Fact]
    public void SubfolderFailingToListOnce_KeepsItsSubtree_ThenTheRelistReportsWhatReallyChanged()
    {
        using EngineHarness h = WatchedDeep();
        h.Fs.Delete(R("docs", "a.md")); // A real change, hidden while docs cannot be listed.
        h.Fs.FailListing(R("docs"), 1);
        h.Engine.RescanAll();
        h.RunMs(1);

        // Before folio-pfn the listing without docs' contents reported a.md and deep deleted.
        Assert.Empty(Changes(h));

        h.RunMs(200); // The relist, after the read backoff's first step.
        FolderEntryChange change = Assert.Single(Changes(h));
        Assert.Equal((R("docs", "a.md"), FolderEntryChangeKind.Deleted), (change.Path, change.Kind));

        h.Fs.Write(R("docs", "deep", "c.md"), "c");
        h.Engine.RescanAll();
        h.RunMs(10);
        Assert.Equal((R("docs", "deep", "c.md"), FolderEntryChangeKind.Created), (Changes(h)[^1].Path, Changes(h)[^1].Kind));
        Assert.Equal(2, Changes(h).Count);
    }

    [Fact]
    public void SubfolderFailingToListRepeatedly_StaysUnknown_WithBackoff_ThenRecovers()
    {
        var options = new FileChangeMonitorOptions();
        using EngineHarness h = WatchedDeep();
        h.Fs.FailListing(R("docs"), int.MaxValue);
        int before = h.Fs.ListingCount;
        h.Engine.RescanAll();
        h.RunFor(TimeSpan.FromMinutes(2)); // RunFor fails if the engine lists in a loop without the clock moving.

        Assert.Empty(Changes(h));

        // The read backoff's tries (MaxReadAttempts listings in all), then only the 30 s folder poll (4 in 2 minutes).
        Assert.InRange(h.Fs.ListingCount - before, options.MaxReadAttempts, options.MaxReadAttempts + 5);

        h.Fs.FailListing(R("docs"), 0);
        h.Fs.Write(R("docs", "new.md"), "n");
        h.RunFor(options.LocalFolderPollInterval + TimeSpan.FromSeconds(1));
        FolderEntryChange change = Assert.Single(Changes(h));
        Assert.Equal((R("docs", "new.md"), FolderEntryChangeKind.Created), (change.Path, change.Kind));
    }

    [Fact]
    public void SubfolderReallyDeleted_IsStillReportedDeleted()
    {
        using EngineHarness h = WatchedDeep();
        h.Fs.Delete(R("docs"));
        h.Engine.RescanAll();
        h.RunMs(10);

        FolderEntryChange change = Assert.Single(Changes(h));
        Assert.Equal((R("docs"), FolderEntryChangeKind.Deleted, true), (change.Path, change.Kind, change.IsDirectory));
        h.Fs.AddDirectory(R("docs"));
        h.Engine.RescanAll();
        h.RunMs(10);
        Assert.Equal((R("docs"), FolderEntryChangeKind.Created), (Changes(h)[^1].Path, Changes(h)[^1].Kind)); // a.md and deep are gone
    }

    [Fact]
    public void RootFailingToList_KeepsTheTree_ThenTheRelistReportsWhatReallyChanged()
    {
        using EngineHarness h = WatchedDeep();
        h.Fs.Delete(R("readme.md"));
        h.Fs.FailListing(Root, 1);
        h.Engine.RescanAll();
        h.RunMs(1);

        Assert.Empty(Changes(h)); // Before folio-pfn: readme.md and docs deleted.

        h.RunMs(200);
        FolderEntryChange change = Assert.Single(Changes(h));
        Assert.Equal((R("readme.md"), FolderEntryChangeKind.Deleted), (change.Path, change.Kind));
    }

    [Theory]
    [InlineData("")]
    [InlineData("docs")]
    public void FolderFailingToList_AtTheBaseline_IsBaselinedSilentlyWhenItCanBeListed(string sub)
    {
        using var h = new EngineHarness();
        h.Fs.AddDirectory(Root);
        h.Fs.Write(R("readme.md"), "r");
        h.Fs.Write(R("docs", "a.md"), "a");
        h.Fs.FailListing(sub.Length == 0 ? Root : R(sub), 1);
        h.Engine.AddFolder(Root, null);
        h.RunMs(200); // The baseline (docs unknown), then the relist.

        Assert.Empty(Changes(h)); // Not "created": the files were there all along.

        h.Fs.Delete(R("docs", "a.md"));
        h.Watchers.Deleted(R("docs", "a.md"));
        h.RunMs(200);
        FolderEntryChange change = Assert.Single(Changes(h)); // The relist did put a.md in the snapshot.
        Assert.Equal((R("docs", "a.md"), FolderEntryChangeKind.Deleted), (change.Path, change.Kind));
    }

    [Fact]
    public void RenamedFolder_ThatCannotBeListedUnderItsNewName_KeepsItsContents()
    {
        using EngineHarness h = WatchedDeep();
        h.Fs.Rename(R("docs"), R("notes"));
        h.Fs.FailListing(R("notes"), 1);
        h.Watchers.Renamed(R("docs"), R("notes"));
        h.RunMs(200); // The rename, then the relist of notes.

        FolderEntryChange change = Assert.Single(Changes(h)); // No "created" for notes\a.md and notes\deep on the relist.
        Assert.Equal((R("notes"), FolderEntryChangeKind.Renamed), (change.Path, change.Kind));

        h.Fs.Delete(R("notes", "deep", "b.md"));
        h.Watchers.Deleted(R("notes", "deep", "b.md"));
        h.RunMs(200);
        Assert.Equal((R("notes", "deep", "b.md"), FolderEntryChangeKind.Deleted), (Changes(h)[^1].Path, Changes(h)[^1].Kind));
        Assert.Equal(2, Changes(h).Count);
    }
}
