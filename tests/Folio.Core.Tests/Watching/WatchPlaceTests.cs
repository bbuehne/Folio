using Folio.Core.Watching;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Watching;

/// <summary>Which place (drive or share) a path belongs to, and where links lead (folio-5xd.3, ADR 0858).</summary>
public sealed class WatchPlaceTests
{
    [Theory]
    [InlineData(@"C:\work\a.md", "C:")]
    [InlineData(@"C:\", "C:")]
    [InlineData(@"\\?\C:\work\a.md", "C:")]
    [InlineData(@"\\server\share\a.md", @"\\server\share")]
    [InlineData(@"\\server\share", @"\\server\share")]
    [InlineData(@"\\?\UNC\server\share\folder\a.md", @"\\server\share")]
    [InlineData(@"\\wsl.localhost\Ubuntu\home\a.md", @"\\wsl.localhost\Ubuntu")]
    public void PlaceOf_IsTheDriveOrShare(string path, string place)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsForms);
        Assert.Equal(place, PathPolicy.PlaceOf(path));
    }

    [Theory]
    [InlineData("/Users/me/a.md", "/")]
    [InlineData("/", "/")]
    [InlineData("/Volumes", "/")]
    [InlineData("/Volumes/USB", "/Volumes/USB")]
    [InlineData("/Volumes/My Share/docs/a.md", "/Volumes/My Share")]
    [InlineData("/net/server/docs/a.md", "/net/server")]
    [InlineData("/dev/null", "/")]
    public void PlaceOf_OnAMac_IsTheVolume(string path, string place)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Volumes have drive letters on Windows.");
        Assert.Equal(place, PathPolicy.PlaceOf(path));
    }

    [Theory]
    [InlineData(@"\\server\share\PROGRA~1\x\..\a~1.md", @"\\server\share\PROGRA~1\a~1.md")]
    [InlineData(@"\\server\share\folder~\", @"\\server\share\folder~")]
    [InlineData(@"//server/share/a~1.md", @"\\server\share\a~1.md")]
    public void Normalize_KeepsShortNamesOnAShare(string path, string expected)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsForms);
        Assert.Equal(expected, PathPolicy.Normalize(path));
    }

    [Theory]
    [InlineData(@"C:\work\plain\a.md", null)]
    [InlineData(@"C:\share\sub\a.md", @"\\dead\share\sub\a.md")] // a folder on the way
    [InlineData(@"C:\work\file.md", @"\\dead\share\real.md")] // the file itself
    [InlineData(@"C:\near\a.md", null)] // stays on the drive
    [InlineData(@"C:\near\far\a.md", @"\\dead\share\a.md")] // through a link on the drive, then off it
    [InlineData(@"C:\up\a.md", @"D:\data\a.md")]
    [InlineData(@"C:\loop\a.md", null)]
    public void Leaves_FollowsLinksToTheFirstOtherPlace_AndLooksNoFurther(string path, string? expected)
    {
        var links = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [Here(@"C:\share")] = Here(@"\\dead\share"),
            [Here(@"C:\work\file.md")] = Here(@"\\dead\share\real.md"),
            [Here(@"C:\near")] = Here(@"..\work"), // relative, clamped at the root
            [Here(@"C:\work\far")] = Here(@"\\dead\share"),
            [Here(@"C:\up")] = Here(@"D:\data"),
            [Here(@"C:\loop")] = Here(@"C:\loop"),
        };

        string? leads = LinkPlaces.Leaves(Here(path), asked =>
        {
            Assert.StartsWith(Here(@"C:\"), asked, StringComparison.OrdinalIgnoreCase); // nothing behind the link is touched
            return links.GetValueOrDefault(asked);
        });

        Assert.Equal(expected is null ? null : Here(expected), leads);
    }

    [Fact]
    public void ACreatedLinkToAShare_IsAnEntry_ThatIsNotLookedInto()
    {
        var fs = new FakeFileSystem();
        using var h = new EngineHarness(fileSystem: new LinkEntries(fs));
        fs.AddDirectory(EngineHarness.Dir);
        h.Engine.AddFolder(EngineHarness.Dir, null);
        h.Pump();
        int listings = fs.ListingCount;

        string link = EngineHarness.P("link");
        fs.AddDirectory(link);
        h.Watchers.Created(link);
        h.RunFor(TimeSpan.FromSeconds(1));

        Assert.Equal(link, Assert.Single(h.Events.OfType<FolderEntryChange>()).Path);
        Assert.Equal(listings, fs.ListingCount);
        Assert.Equal(0, fs.StatsOf(link)); // a stat would follow it
    }

    /// <summary>Every folder entry called "link" leads to another place.</summary>
    private sealed class LinkEntries(FakeFileSystem fs) : IFileSystemAccess
    {
        public FileStat Stat(string path) => fs.Stat(path);

        public FileStat StatEntry(string path) =>
            path.EndsWith(Path.DirectorySeparatorChar + "link", StringComparison.Ordinal) ? new FileStat(true, true, 0, default, LeadsElsewhere: true) : fs.Stat(path);

        public FileReadResult Read(string path, long maxContentBytes, long sizeHint, CancellationToken cancellationToken) =>
            fs.Read(path, maxContentBytes, sizeHint, cancellationToken);

        public TreeListing EnumerateTree(string root, Func<string, bool> exclude, Func<string, bool> doNotDescend, bool recursive, CancellationToken cancellationToken) =>
            fs.EnumerateTree(root, exclude, doNotDescend, recursive, cancellationToken);

        public bool IsPollOnly(string path) => fs.IsPollOnly(path);

        public string? LinkTargetDirectory(string path) => fs.LinkTargetDirectory(path);
    }
}
