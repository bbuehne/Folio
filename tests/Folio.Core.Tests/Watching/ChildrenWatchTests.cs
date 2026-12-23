using Folio.Core.Watching;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Watching;

/// <summary>
/// Children-only folder watches (folio-y2u.10, ADR 0523 addendum): the workspace watch skips node_modules, .git, bin and obj,
/// and an expanded skipped folder gets a watch of its own direct children. It must update the tree, stay cheap on a huge folder
/// (one non-recursive watcher, one listing of one folder, a storm becomes one listing), and follow the listing-failure rules
/// (folio-pfn: a failed listing is "unknown", not "gone").
/// </summary>
public sealed class ChildrenWatchTests
{
    private static readonly string Root = Here(@"C:\work\ws");

    private static readonly string NodeModules = Path.Combine(Root, "node_modules");

    private static string R(params string[] parts) => Path.Combine([Root, .. parts]);

    private static string Nm(params string[] parts) => Path.Combine([NodeModules, .. parts]);

    private static bool SkipNodeModules(string path) => string.Equals(Path.GetFileName(path), "node_modules", StringComparison.OrdinalIgnoreCase);

    private static List<FolderEntryChange> Changes(EngineHarness h) => h.Events.OfType<FolderEntryChange>().ToList();

    // The workspace root watched as the app does (node_modules skipped), plus node_modules' children as when it is expanded.
    private static EngineHarness Watched(FileChangeMonitorOptions? options = null, bool childWatch = true)
    {
        var h = new EngineHarness(options);
        h.Fs.Write(R("readme.md"), "r");
        h.Fs.Write(Nm("left-pad", "index.js"), "x");
        h.Fs.Write(Nm("left-pad", "lib", "deep.js"), "d");
        h.Fs.Write(Nm(".package-lock.json"), "{}");
        h.Engine.AddFolder(Root, SkipNodeModules);
        if (childWatch)
        {
            h.Engine.AddFolder(NodeModules, null, recursive: false);
        }

        h.RunMs(10);
        Assert.Empty(h.Events); // The first listings are the baseline.
        return h;
    }

    [Fact]
    public void ChildrenWatch_UsesOneNonRecursiveWatcher_AndListsOnlyTheFolderItself()
    {
        using EngineHarness h = Watched();

        FakeWatcherFactory.FakeWatcher child = Assert.Single(h.Watchers.Active, w => string.Equals(w.Directory, NodeModules, StringComparison.OrdinalIgnoreCase));
        Assert.False(child.Recursive);
        Assert.Equal(1, h.Fs.ChildListingCount);
        Assert.Equal(2, h.Engine.FolderWatchCount);
    }

    [Fact]
    public void CreateDeleteRename_OfDirectChildren_AreReported_AsChildrenOnlyEvents_OfThatFolder()
    {
        using EngineHarness h = Watched();
        h.Fs.Write(Nm("new-pkg", "index.js"), "n");
        h.Watchers.Created(Nm("new-pkg"));
        h.RunMs(200);
        h.Fs.Delete(Nm(".package-lock.json"));
        h.Watchers.Deleted(Nm(".package-lock.json"));
        h.RunMs(200);
        h.Fs.Rename(Nm("left-pad"), Nm("right-pad"));
        h.Watchers.Renamed(Nm("left-pad"), Nm("right-pad"));
        h.RunMs(200);

        Assert.Equal(
            [
                (Nm("new-pkg"), FolderEntryChangeKind.Created, (string?)null),
                (Nm(".package-lock.json"), FolderEntryChangeKind.Deleted, null),
                (Nm("right-pad"), FolderEntryChangeKind.Renamed, Nm("left-pad")),
            ],
            Changes(h).Select(c => (c.Path, c.Kind, c.OldPath)).ToList());
        Assert.All(Changes(h), c => Assert.True(c.ChildrenOnly));
        Assert.All(Changes(h), c => Assert.Equal(NodeModules, c.Root));

        // A created child folder is not looked into: still the one listing of the baseline.
        Assert.Equal(1, h.Fs.ChildListingCount);
    }

    [Fact]
    public void ChangesBelowTheChildren_AreNotProcessed_ByEitherWatch()
    {
        using EngineHarness h = Watched();
        h.Fs.Write(Nm("left-pad", "lib", "deep.js"), "changed");
        h.Watchers.Changed(Nm("left-pad", "lib", "deep.js"));
        h.Fs.Write(Nm("left-pad", "lib", "more.js"), "m");
        h.Watchers.Created(Nm("left-pad", "lib", "more.js"));
        h.RunMs(200);

        Assert.Empty(h.Events);
        Assert.Equal(0, h.Fs.StatsOf(Nm("left-pad", "lib", "deep.js")));
        Assert.Equal(0, h.Fs.StatsOf(Nm("left-pad", "lib", "more.js")));
    }

    [Fact]
    public void WithoutAChildWatch_EventsInASkippedFolder_AreDroppedOnArrival()
    {
        // The workspace watch alone (the folder is collapsed): node_modules events are not even remembered, so nothing is stat'ed.
        using EngineHarness h = Watched(childWatch: false);
        h.Fs.Write(Nm("new-pkg", "index.js"), "n");
        h.Watchers.Created(Nm("new-pkg"));
        h.Watchers.Created(Nm("new-pkg", "index.js"));
        h.RunMs(200);

        Assert.Empty(h.Events);
        Assert.Equal(0, h.Fs.StatsOf(Nm("new-pkg")));
        Assert.Equal(0, h.Fs.StatsOf(Nm("new-pkg", "index.js")));
    }

    [Fact]
    public void RemovingTheChildWatch_StopsItsWatcher_AndNothingIsProcessedAfterwards()
    {
        using EngineHarness h = Watched();
        int watchers = h.Engine.ActiveWatcherCount;

        h.Engine.RemoveFolder(NodeModules, recursive: false);

        Assert.Equal(watchers - 1, h.Engine.ActiveWatcherCount);
        Assert.Equal(1, h.Engine.FolderWatchCount);
        Assert.DoesNotContain(h.Watchers.Active, w => string.Equals(w.Directory, NodeModules, StringComparison.OrdinalIgnoreCase));

        h.Fs.Write(Nm("new-pkg", "index.js"), "n");
        h.Watchers.Created(Nm("new-pkg")); // Still delivered by the workspace's recursive watcher, as Windows does.
        h.RunFor(TimeSpan.FromMinutes(1));

        Assert.Empty(h.Events);
        Assert.Equal(0, h.Fs.StatsOf(Nm("new-pkg")));
        Assert.Equal(1, h.Fs.ChildListingCount); // No poll of the folder either.
    }

    [Fact]
    public void AStormOfChildEvents_BecomesOneListing_NotAStatPerName()
    {
        var options = new FileChangeMonitorOptions { MaxPendingChildChanges = 50 };
        using EngineHarness h = Watched(options);
        const int count = 1000;
        for (int i = 0; i < count; i++)
        {
            string pkg = Nm($"pkg{i:D4}");
            h.Fs.Write(Path.Combine(pkg, "index.js"), "x");
            h.Watchers.Created(pkg);
            h.Watchers.Created(Path.Combine(pkg, "index.js")); // Below the children: ignored on arrival.
        }

        h.RunMs(5000);

        List<FolderEntryChange> changes = Changes(h);
        Assert.Equal(count, changes.Count);
        Assert.All(changes, c => Assert.Equal((FolderEntryChangeKind.Created, true, true), (c.Kind, c.IsDirectory, c.ChildrenOnly)));
        Assert.Equal(2, h.Fs.ChildListingCount); // The baseline and one listing for the whole storm.
        Assert.Equal(0, h.Fs.StatsOf(Nm("pkg0999")));
        Assert.Equal(0, h.Fs.StatsOf(Nm("pkg0000", "index.js")));
    }

    [Fact]
    public void AFewChildEvents_StayPerName_WithoutAListing()
    {
        using EngineHarness h = Watched();
        h.Fs.Write(Nm("a.txt"), "a");
        h.Watchers.Created(Nm("a.txt"));
        h.Watchers.Changed(Nm("a.txt"));
        h.Watchers.Changed(Nm("a.txt"));
        h.RunMs(200);

        FolderEntryChange change = Assert.Single(Changes(h));
        Assert.Equal((Nm("a.txt"), FolderEntryChangeKind.Created), (change.Path, change.Kind));
        Assert.Equal(1, h.Fs.ChildListingCount);
    }

    [Fact]
    public void AFailedListing_OfTheWatchedFolder_IsUnknown_NotEmpty_ThenTheRelistReportsWhatReallyChanged()
    {
        using EngineHarness h = Watched();
        h.Fs.Delete(Nm(".package-lock.json")); // A real change, hidden while node_modules cannot be listed.
        h.Fs.FailListing(NodeModules, 1);
        h.Engine.RescanAll();
        h.RunMs(1);

        Assert.Empty(Changes(h)); // Not "every child deleted".

        h.RunMs(200); // The relist, after the read backoff's first step.
        FolderEntryChange change = Assert.Single(Changes(h));
        Assert.Equal((Nm(".package-lock.json"), FolderEntryChangeKind.Deleted, true), (change.Path, change.Kind, change.ChildrenOnly));
    }

    [Fact]
    public void AFailedStat_OfAChild_IsNotADeletion()
    {
        // folio-dhs, as for the workspace watch: a stat that fails says nothing about the entry.
        using EngineHarness h = Watched();
        h.Fs.FailTransiently(Nm(".package-lock.json"), reads: 0, stats: 1);
        h.Watchers.Changed(Nm(".package-lock.json"));
        h.RunMs(200);

        Assert.DoesNotContain(Changes(h), c => c.Kind == FolderEntryChangeKind.Deleted);
    }

    [Fact]
    public void TheWatchedFolderDeleted_ReportsItsChildrenGone()
    {
        using EngineHarness h = Watched();
        h.Fs.Delete(NodeModules);
        h.Engine.RescanAll();
        h.RunMs(10);

        Assert.Equal(
            [Nm(".package-lock.json"), Nm("left-pad")],
            Changes(h).Where(c => c.ChildrenOnly && c.Kind == FolderEntryChangeKind.Deleted).Select(c => c.Path).Order(StringComparer.Ordinal).ToList());
        // The workspace watch reports node_modules itself gone (folio-844; before it, nothing), never what was inside it.
        FolderEntryChange own = Assert.Single(Changes(h), c => !c.ChildrenOnly);
        Assert.Equal((NodeModules, FolderEntryChangeKind.Deleted, Root), (own.Path, own.Kind, own.Root));
    }

    [Fact]
    public void FolderBaselined_WaitsForAListingThatWorks()
    {
        // As when the folder is made in the moment it is listed: the listing after it is the baseline, so what it finds is not reported.
        // Whoever reads the folder when it is "listed" must not be told before that one.
        using var h = new EngineHarness();
        h.Fs.Write(Nm("a.js"), "x");
        h.Fs.FailListing(NodeModules, 1);
        var baselined = new List<string>();
        h.Engine.FolderBaselined = (p, _) => baselined.Add(p);
        h.Engine.AddFolder(NodeModules, null, recursive: false);
        h.RunMs(1);
        Assert.Empty(baselined);

        h.Fs.Write(Nm("b.js"), "y");
        h.RunMs(200);
        Assert.Equal([NodeModules], baselined);
        Assert.Empty(Changes(h));

        h.Fs.Write(Nm("c.js"), "z");
        h.Watchers.Created(Nm("c.js"));
        h.RunMs(200);
        Assert.Equal(Nm("c.js"), Assert.Single(Changes(h)).Path);
        Assert.Single(baselined);
    }

    [Fact]
    public void FolderBaselined_IsRaisedOncePerFolderWatch_OnlyAfterItsFirstListing_AndReleasedWhenUnwatched()
    {
        var h = new EngineHarness();
        using (h)
        {
            h.Fs.Write(R("readme.md"), "r");
            h.Fs.Write(Nm("a.js"), "x");
            var baselined = new List<(string Path, bool Recursive)>();
            var released = new List<(string Path, bool Recursive)>();
            h.Engine.FolderBaselined = (p, r) => baselined.Add((p, r));
            h.Engine.FolderReleased = (p, r) => released.Add((p, r));

            h.Engine.AddFolder(NodeModules, null, recursive: false);
            Assert.Empty(baselined); // Added, not yet listed: the listing runs on the loop.
            h.RunMs(10);
            Assert.Equal([(NodeModules, false)], baselined);

            h.Engine.AddFolder(Root, SkipNodeModules);
            h.RunMs(10);
            Assert.Equal([(NodeModules, false), (Root, true)], baselined);

            h.Fs.Write(Nm("b.js"), "y");
            h.Watchers.Created(Nm("b.js"));
            h.RunMs(200);
            Assert.Equal(2, baselined.Count); // A later listing is not a baseline.

            h.Engine.AddFolder(NodeModules, null, recursive: false); // second user of the same watch
            h.Engine.RemoveFolder(NodeModules, recursive: false);
            Assert.Empty(released);
            h.Engine.RemoveFolder(NodeModules, recursive: false);
            Assert.Equal([(NodeModules, false)], released);
        }
    }
}
