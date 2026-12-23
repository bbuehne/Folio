using Folio.Core.Watching;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Watching;

/// <summary>
/// The workspace watch and the always-skipped folders (folio-844, ADR 0523 addendum): node_modules, .git, bin and obj are entries
/// of their parent like any other folder, so `npm install` creating node_modules or `rm -rf node_modules` deleting it is reported
/// at once (the tree's row appears or goes), but nothing inside them is ever stat'ed, listed or reported.
/// </summary>
public sealed class SkippedFolderEntryTests
{
    private static readonly string Root = Here(@"C:\work\ws");

    private static string R(params string[] parts) => Path.Combine([Root, .. parts]);

    // As the app's workspace watch does (WorkspaceViewModel.IsWatchExcluded).
    private static bool Skip(string path) =>
        new[] { "node_modules", ".git", "bin", "obj" }.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase);

    private static List<FolderEntryChange> Changes(EngineHarness h) => h.Events.OfType<FolderEntryChange>().ToList();

    private static EngineHarness Watched(Action<FakeFileSystem>? before = null)
    {
        var h = new EngineHarness();
        h.Fs.Write(R("readme.md"), "r");
        h.Fs.Write(R("docs", "a.md"), "a");
        before?.Invoke(h.Fs);
        h.Engine.AddFolder(Root, Skip);
        h.RunMs(10);
        Assert.Empty(h.Events); // The first listing is the baseline.
        return h;
    }

    // A skipped folder with a few packages inside, as npm leaves it.
    private static void Populate(FakeFileSystem fs, string nm)
    {
        fs.Write(Path.Combine(nm, "left-pad", "index.js"), "x");
        fs.Write(Path.Combine(nm, "left-pad", "lib", "deep.js"), "d");
        fs.Write(Path.Combine(nm, ".package-lock.json"), "{}");
    }

    private static void AssertOnlyTheFolder(EngineHarness h, string folder, FolderEntryChangeKind kind)
    {
        FolderEntryChange change = Assert.Single(Changes(h));
        Assert.Equal((folder, kind, true, false, Root), (change.Path, change.Kind, change.IsDirectory, change.ChildrenOnly, change.Root));
        Assert.Equal(0, h.Fs.OpensAtOrBelow(folder));
        Assert.Equal(0, h.Fs.StatsOf(Path.Combine(folder, "left-pad")));
        Assert.Equal(0, h.Fs.StatsOf(Path.Combine(folder, "left-pad", "index.js")));
        Assert.Equal(0, h.Fs.StatsOf(Path.Combine(folder, ".package-lock.json")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("docs")]
    public void CreatingASkippedFolder_IsOneEntryChange_ForTheFolderItself(string parent)
    {
        using EngineHarness h = Watched();
        string nm = Path.Combine(R(parent), "node_modules");
        Populate(h.Fs, nm);
        h.Watchers.Created(nm);
        h.Watchers.Created(Path.Combine(nm, "left-pad"));
        h.Watchers.Created(Path.Combine(nm, "left-pad", "index.js"));
        h.Watchers.Created(Path.Combine(nm, ".package-lock.json"));
        h.Watchers.Changed(nm); // Windows reports the folder's own write time changing as its children are added.
        h.RunMs(200);

        AssertOnlyTheFolder(h, nm, FolderEntryChangeKind.Created);
    }

    [Theory]
    [InlineData("")]
    [InlineData("docs")]
    public void DeletingASkippedFolder_IsOneEntryChange_ForTheFolderItself(string parent)
    {
        string nm = Path.Combine(R(parent), "node_modules");
        using EngineHarness h = Watched(fs => Populate(fs, nm));
        Assert.Equal(0, h.Fs.OpensAtOrBelow(nm)); // The baseline listing knew node_modules is there without opening it.

        h.Fs.Delete(nm);
        h.Watchers.Deleted(Path.Combine(nm, "left-pad", "lib", "deep.js"));
        h.Watchers.Deleted(Path.Combine(nm, "left-pad", "index.js"));
        h.Watchers.Deleted(Path.Combine(nm, "left-pad"));
        h.Watchers.Deleted(nm);
        h.RunMs(200);

        AssertOnlyTheFolder(h, nm, FolderEntryChangeKind.Deleted);
    }

    [Theory]
    [InlineData("")]
    [InlineData("docs")]
    public void RenamingAFolderToASkippedName_IsOneRename_AndTheNewFolderIsNotOpened(string parent)
    {
        string staging = Path.Combine(R(parent), "staging");
        string nm = Path.Combine(R(parent), "node_modules");
        using EngineHarness h = Watched(fs => Populate(fs, staging));

        h.Fs.Rename(staging, nm);
        h.Watchers.Renamed(staging, nm);
        h.RunMs(200);

        FolderEntryChange change = Assert.Single(Changes(h));
        Assert.Equal((nm, FolderEntryChangeKind.Renamed, staging, true), (change.Path, change.Kind, change.OldPath, change.IsDirectory));
        Assert.Equal(0, h.Fs.OpensAtOrBelow(nm));

        // What was known inside the old name is not kept under the new one: a change in there is never reported.
        h.Fs.Write(Path.Combine(nm, "left-pad", "index.js"), "changed");
        h.Watchers.Changed(Path.Combine(nm, "left-pad", "index.js"));
        h.Engine.RescanAll();
        h.RunMs(200);
        Assert.Single(Changes(h));
    }

    [Theory]
    [InlineData("")]
    [InlineData("docs")]
    public void RenamingASkippedFolderAway_IsOneRename_AndTheFolderIsAnOrdinaryOneAfterwards(string parent)
    {
        string nm = Path.Combine(R(parent), "node_modules");
        string old = Path.Combine(R(parent), "node_modules.old");
        using EngineHarness h = Watched(fs => Populate(fs, nm));

        h.Fs.Rename(nm, old);
        h.Watchers.Renamed(nm, old);
        h.RunMs(200);

        FolderEntryChange change = Assert.Single(Changes(h));
        Assert.Equal((old, FolderEntryChangeKind.Renamed, nm, true), (change.Path, change.Kind, change.OldPath, change.IsDirectory));

        // node_modules.old is not a skipped name: it was listed under its new name, so a change inside it is reported.
        h.Fs.Write(Path.Combine(old, ".package-lock.json"), "{ }");
        h.Watchers.Changed(Path.Combine(old, ".package-lock.json"));
        h.RunMs(200);
        Assert.Equal((Path.Combine(old, ".package-lock.json"), FolderEntryChangeKind.Changed), (Changes(h)[^1].Path, Changes(h)[^1].Kind));
        Assert.Equal(2, Changes(h).Count);
    }

    [Fact]
    public void AStormInsideASkippedFolder_CostsNothing()
    {
        string nm = R("node_modules");
        using EngineHarness h = Watched(fs => Populate(fs, nm));
        int listings = h.Fs.ListingCount;
        for (int i = 0; i < 1000; i++)
        {
            string pkg = Path.Combine(nm, $"pkg{i:D4}");
            h.Fs.Write(Path.Combine(pkg, "index.js"), "x");
            h.Watchers.Created(pkg);
            h.Watchers.Created(Path.Combine(pkg, "index.js"));
            h.Watchers.Changed(nm);
        }

        h.RunMs(5000);

        Assert.Empty(h.Events);
        Assert.Equal(listings, h.Fs.ListingCount);
        Assert.Equal(0, h.Fs.OpensAtOrBelow(nm));
        Assert.Equal(0, h.Fs.StatsOf(Path.Combine(nm, "pkg0000")));
        Assert.Equal(0, h.Fs.StatsOf(Path.Combine(nm, "pkg0999", "index.js")));
        Assert.True(h.Fs.StatsOf(nm) <= 2, $"node_modules itself stat'ed {h.Fs.StatsOf(nm)} times"); // At most once per coalesced burst.
    }

    [Fact]
    public void ARescan_Agrees_TheSkippedFoldersAreEntries_TheirContentsAreNot()
    {
        using EngineHarness h = Watched();
        Populate(h.Fs, R("node_modules"));
        h.Fs.AddDirectory(R("docs", ".git", "objects"));
        h.Fs.Write(R("bin", "Debug", "app.dll"), "b");
        h.Engine.RescanAll();
        h.RunMs(10);

        Assert.Equal(
            [R("bin"), R("docs", ".git"), R("node_modules")],
            Changes(h).Where(c => c.Kind == FolderEntryChangeKind.Created).Select(c => c.Path).Order(StringComparer.Ordinal).ToList());
        Assert.Equal(3, Changes(h).Count);
        Assert.Equal(0, h.Fs.OpensAtOrBelow(R("node_modules")) + h.Fs.OpensAtOrBelow(R("docs", ".git")) + h.Fs.OpensAtOrBelow(R("bin")));

        h.Events.Clear();
        h.Fs.Delete(R("node_modules"));
        h.Fs.Delete(R("bin"));
        h.Engine.RescanAll();
        h.RunMs(10);

        Assert.Equal(
            [(R("bin"), FolderEntryChangeKind.Deleted), (R("node_modules"), FolderEntryChangeKind.Deleted)],
            Changes(h).Select(c => (c.Path, c.Kind)).Order().ToList());
    }

    [Fact]
    public void AFileWithASkippedName_IsAnOrdinaryEntry()
    {
        // The tree skips folders by name, not files (WorkspaceTreeLister); a file called "bin" was invisible to the watch before.
        using EngineHarness h = Watched();
        h.Fs.Write(R("docs", "bin"), "#!/bin/sh");
        h.Watchers.Created(R("docs", "bin"));
        h.RunMs(200);

        FolderEntryChange change = Assert.Single(Changes(h));
        Assert.Equal((R("docs", "bin"), FolderEntryChangeKind.Created, false), (change.Path, change.Kind, change.IsDirectory));
    }

    [Fact]
    public void ParentFailingToList_KeepsTheSkippedFolder_ThenTheRelistReportsWhatReallyChanged()
    {
        // folio-pfn applies unchanged: a parent that cannot be listed is unknown, so its node_modules is not reported gone.
        string nm = R("docs", "node_modules");
        using EngineHarness h = Watched(fs => Populate(fs, nm));
        h.Fs.Delete(nm); // A real change, hidden while docs cannot be listed.
        h.Fs.FailListing(R("docs"), 1);
        h.Engine.RescanAll();
        h.RunMs(1);

        Assert.Empty(Changes(h));

        h.RunMs(200); // The relist, after the read backoff's first step.
        FolderEntryChange change = Assert.Single(Changes(h));
        Assert.Equal((nm, FolderEntryChangeKind.Deleted, true), (change.Path, change.Kind, change.IsDirectory));
    }

    [Fact]
    public void ASkippedFolderThatCannotBeListed_IsNeverTried_SoItIsNeitherUnknownNorGone()
    {
        string nm = R("node_modules");
        using EngineHarness h = Watched(fs => Populate(fs, nm));
        h.Fs.FailListing(nm, 3);
        int listings = h.Fs.ListingCount;
        h.Engine.RescanAll();
        h.RunFor(TimeSpan.FromSeconds(10));

        Assert.Empty(Changes(h));
        Assert.Equal(listings + 1, h.Fs.ListingCount); // The one rescan; no relist backoff for a folder never opened.
        Assert.Equal(0, h.Fs.OpensAtOrBelow(nm));
    }
}
