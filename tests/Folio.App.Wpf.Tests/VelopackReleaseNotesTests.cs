using Folio.App.Wpf.Updates;
using Folio.ViewModels.Updates;
using Velopack;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>ADR 0822: the update offer carries the release notes Velopack's update information holds, and nothing else.</summary>
public sealed class VelopackReleaseNotesTests
{
    private static VelopackAsset Asset(string version, string? notes, VelopackAssetType type = VelopackAssetType.Full) => new()
    {
        PackageId = "FolioApp",
        Version = Velopack.SemanticVersion.Parse(version),
        Type = type,
        FileName = $"FolioApp-{version}-{type}.nupkg",
        Size = 1234,
        NotesMarkdown = notes,
    };

    [Fact]
    public void The_offer_carries_the_target_notes_from_the_update_info()
    {
        var info = new UpdateInfo(Asset("0.9.2", "# Folio 0.9.2\n\nNew."), isDowngrade: false, Asset("0.9.1", "old"));

        UpdateOffer offer = VelopackUpdateService.BuildOffer(info, "0.9.1");

        Assert.Equal("0.9.2", offer.Version);
        Assert.Equal(1234, offer.SizeBytes);
        Assert.Same(info, offer.Handle);
        VersionNotesCheck.Single(offer, "0.9.2", "# Folio 0.9.2\n\nNew.");
    }

    [Fact]
    public void Notes_of_in_between_versions_come_from_the_delta_packages_newest_after_the_target()
    {
        var info = new UpdateInfo(
            Asset("0.9.3", "three"),
            isDowngrade: false,
            Asset("0.9.0", "zero"),
            [Asset("0.9.1", "one", VelopackAssetType.Delta), Asset("0.9.2", "two", VelopackAssetType.Delta), Asset("0.9.3", "three", VelopackAssetType.Delta)]);

        UpdateOffer offer = VelopackUpdateService.BuildOffer(info, "0.9.0");

        Assert.Equal(["0.9.3", "0.9.2", "0.9.1"], offer.Notes.Select(n => n.Version));
    }

    [Fact]
    public void Without_deltas_only_the_target_notes_exist_and_a_release_without_notes_gives_an_empty_list()
    {
        var withNotes = new UpdateInfo(Asset("0.9.3", "three"), isDowngrade: false, Asset("0.9.0", null));
        var without = new UpdateInfo(Asset("0.9.3", null), isDowngrade: false, Asset("0.9.0", null));

        Assert.Equal(["0.9.3"], VelopackUpdateService.BuildOffer(withNotes, "0.9.0").Notes.Select(n => n.Version));
        Assert.Empty(VelopackUpdateService.BuildOffer(without, "0.9.0").Notes);
    }

    private static class VersionNotesCheck
    {
        public static void Single(UpdateOffer offer, string version, string markdown)
        {
            Folio.Core.Updates.VersionNotes only = Assert.Single(offer.Notes);
            Assert.Equal((version, markdown), (only.Version, only.Markdown));
        }
    }
}
