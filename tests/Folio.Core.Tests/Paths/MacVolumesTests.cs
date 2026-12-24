using Folio.Core.Git;
using Folio.Core.Paths;
using Folio.Core.Watching;
using Xunit;

namespace Folio.Core.Tests.Paths;

/// <summary>Which paths of a Mac are on a network volume (ADR 0342, amendment 2026-12-23).</summary>
public sealed class MacVolumesTests
{
    private static readonly MacVolume[] Volumes =
    [
        new("/", true),
        new("/System/Volumes/Data", true),
        new("/Volumes/Disk", true),
        new("/Volumes/Team", false),
        new("/Volumes/Team/image", true),
        new("/Volumes/Cafe\u0301", false),
        new("/Users/ada/mnt", false),
        new("/Volumes/Twice", true),
        new("/Volumes/Twice", false),
    ];

    [Theory]
    [InlineData("/", false)]
    [InlineData("/Users/ada/a.md", false)]
    [InlineData("/Volumes", false)]
    [InlineData("/Volumes/Disk/a.md", false)]
    [InlineData("/Volumes/Team", true)]
    [InlineData("/Volumes/Team/", true)]
    [InlineData("/Volumes/Team/docs/a.md", true)]
    [InlineData("/volumes/TEAM/a.md", true)]
    [InlineData("/System/Volumes/Data/Volumes/Team/a.md", true)]
    [InlineData("/Volumes/Team 2/a.md", false)]
    [InlineData("/Volumes/Team/image/a.md", false)] // a disk image mounted on a folder of the network volume
    [InlineData("/Volumes/Caf\u00e9/a.md", true)] // composed here, decomposed in the system's table
    [InlineData("/Users/ada/mnt/a.md", true)] // mounted elsewhere than in /Volumes
    [InlineData("/Volumes/Twice/a.md", true)] // the later one is on top
    [InlineData("/net/server/a.md", true)]
    [InlineData("/System/Volumes/Data/home/ada/a.md", true)]
    public void A_path_is_on_the_volume_mounted_closest_above_it(string path, bool network) =>
        Assert.Equal(network, MacVolumes.IsNetwork(path, Volumes));

    [Fact]
    public void A_name_that_is_no_valid_text_is_compared_as_it_is()
    {
        Assert.True(MacVolumes.IsNetwork("/Volumes/Team/\ud800\u00e9.md", Volumes));
        Assert.False(MacVolumes.IsNetwork("/Volumes/\ud800/a.md", Volumes));
    }

    [Fact]
    public void Without_a_table_only_automatic_mounts_are_network_places()
    {
        Assert.False(MacVolumes.IsNetwork("/Volumes/Team/a.md", []));
        Assert.True(MacVolumes.IsNetwork("/net/server/a.md", []));
    }

    [Fact]
    public void The_system_names_its_volumes_and_the_start_volume_is_local()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Reads the table of mounted volumes of a Mac.");
        IReadOnlyList<MacVolume> mounted = MacVolumes.Mounted();
        Assert.Contains(new MacVolume("/", true), mounted);
        Assert.All(mounted, v => Assert.StartsWith("/", v.MountPoint, StringComparison.Ordinal));

        string here = Path.GetTempPath();
        Assert.False(PathPolicy.IsPollOnly(here));
        Assert.True(GitRepository.IsOnThisComputer(here));
        Assert.True(PathPolicy.IsPollOnly("/net/server/a.md"));
        Assert.False(GitRepository.IsOnThisComputer("/net/server/repo"));
    }
}
