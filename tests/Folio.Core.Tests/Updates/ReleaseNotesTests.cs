using Folio.Core.Updates;
using Xunit;

namespace Folio.Core.Tests.Updates;

/// <summary>ADR 0822: version comparison, which notes an update shows, the release page link and the document built from them.</summary>
public sealed class ReleaseNotesTests
{
    private static readonly Uri Repository = new("https://github.com/bbuehne/Folio");

    // ---- version comparison ----

    [Theory]
    [InlineData("0.9.2", "0.9.1", 1)]
    [InlineData("0.9.1", "0.9.1", 0)]
    [InlineData("0.9.1", "0.9.2", -1)]
    [InlineData("0.10.0", "0.9.9", 1)] // numeric, not text, order
    [InlineData("1.0.0", "0.99.99", 1)]
    [InlineData("1.0.0", "1.0.0-beta.1", 1)] // a release is newer than its own pre-release
    [InlineData("1.0.0-beta.2", "1.0.0-beta.10", -1)]
    [InlineData("1.0.0-alpha", "1.0.0-beta", -1)]
    [InlineData("1.0.0-1", "1.0.0-alpha", -1)]
    [InlineData("1.0.0-beta", "1.0.0-beta.1", -1)]
    [InlineData("0.9.1+abc123", "0.9.1", 0)] // build metadata is ignored
    [InlineData("0.9.2+abc123", "0.9.1+zzz", 1)]
    public void Versions_compare_by_semver_precedence(string left, string right, int expected)
    {
        Assert.True(SemanticVersion.TryParse(left, out SemanticVersion? a));
        Assert.True(SemanticVersion.TryParse(right, out SemanticVersion? b));

        Assert.Equal(expected, Math.Sign(a!.CompareTo(b)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("1.2")]
    [InlineData("v1.2.3")]
    [InlineData("01.2.3")]
    [InlineData("1.2.3-")]
    [InlineData("1.2.3.4")]
    public void Text_that_is_not_a_version_does_not_parse(string? text) =>
        Assert.False(SemanticVersion.TryParse(text, out _));

    [Fact]
    public void ToString_drops_build_metadata_and_keeps_the_prerelease_part() =>
        Assert.Equal("0.9.1-beta.2", Parse("0.9.1-beta.2+sha.5114f85").ToString());

    // ---- the release page link ----

    [Theory]
    [InlineData("0.9.2", "https://github.com/bbuehne/Folio/releases/tag/v0.9.2")]
    [InlineData("1.0.0-beta.1", "https://github.com/bbuehne/Folio/releases/tag/v1.0.0-beta.1")]
    [InlineData("0.9.2+5114f85", "https://github.com/bbuehne/Folio/releases/tag/v0.9.2")]
    public void The_release_page_is_the_tag_of_the_version(string version, string expected) =>
        Assert.Equal(expected, ReleaseNotes.PageUrl(Repository, version).AbsoluteUri);

    [Fact]
    public void A_repository_url_with_a_trailing_slash_gives_the_same_link() =>
        Assert.Equal(
            "https://github.com/bbuehne/Folio/releases/tag/v0.9.2",
            ReleaseNotes.PageUrl(new Uri("https://github.com/bbuehne/Folio/"), "0.9.2").AbsoluteUri);

    [Theory]
    [InlineData("unknown")]
    [InlineData("0.9.2/../../x")]
    [InlineData("")]
    public void A_version_that_is_not_a_version_never_reaches_the_link(string version) =>
        Assert.Throws<ArgumentException>(() => ReleaseNotes.PageUrl(Repository, version));

    // ---- which notes are shown ----

    [Fact]
    public void The_target_notes_come_first_then_in_between_versions_newest_first()
    {
        IReadOnlyList<VersionNotes> picked = ReleaseNotes.Select(
            "0.9.3",
            "0.9.0",
            [new("0.9.1", "one"), new("0.9.3", "three"), new("0.9.2", "two")]);

        Assert.Equal(["0.9.3", "0.9.2", "0.9.1"], picked.Select(n => n.Version));
    }

    [Fact]
    public void Versions_outside_the_range_and_blank_or_repeated_notes_are_left_out()
    {
        IReadOnlyList<VersionNotes> picked = ReleaseNotes.Select(
            "0.9.3",
            "0.9.1",
            [
                new("0.9.1", "already installed"),
                new("0.9.0", "older"),
                new("0.9.4", "newer than the target"),
                new("0.9.2", "  "),
                new("0.9.3", "target"),
                new("0.9.3", "target again"),
                new("not-a-version", "junk"),
            ]);

        VersionNotes only = Assert.Single(picked);
        Assert.Equal(("0.9.3", "target"), (only.Version, only.Markdown));
    }

    [Fact]
    public void Without_notes_for_the_target_the_in_between_notes_still_show()
    {
        IReadOnlyList<VersionNotes> picked = ReleaseNotes.Select("0.9.3", "0.9.0", [new("0.9.3", null), new("0.9.2", "two")]);

        Assert.Equal("0.9.2", Assert.Single(picked).Version);
    }

    [Fact]
    public void A_target_without_any_notes_selects_nothing() =>
        Assert.Empty(ReleaseNotes.Select("0.9.3", "0.9.0", [new("0.9.3", "")]));

    // ---- the document ----

    [Fact]
    public void The_document_is_the_notes_then_the_release_page_link_and_not_the_installer_section()
    {
        const string notes = "# Folio 0.9.2 beta\n\nWhat changed.\n\n## Install\n\nDownload Folio-Setup.exe.\n";

        string document = ReleaseNotes.BuildDocument("0.9.2", [new("0.9.2", notes)], ReleaseNotes.PageUrl(Repository, "0.9.2"));

        Assert.StartsWith("# Folio 0.9.2 beta\n\nWhat changed.", document, StringComparison.Ordinal);
        Assert.DoesNotContain("Download Folio-Setup.exe", document, StringComparison.Ordinal);
        Assert.EndsWith("[Release page](https://github.com/bbuehne/Folio/releases/tag/v0.9.2)\n", document, StringComparison.Ordinal);
    }

    [Fact]
    public void Notes_without_a_heading_get_one_and_a_lead_sentence_goes_above_everything()
    {
        string document = ReleaseNotes.BuildDocument("0.9.2", [new("0.9.2", "Just text.")], ReleaseNotes.PageUrl(Repository, "0.9.2"), "You have 0.9.1.");

        Assert.StartsWith("*You have 0.9.1.*\n\n# Folio 0.9.2\n\nJust text.", document, StringComparison.Ordinal);
    }

    [Fact]
    public void Several_versions_are_separated_and_each_keeps_its_own_heading()
    {
        string document = ReleaseNotes.BuildDocument(
            "0.9.3",
            [new("0.9.3", "# Folio 0.9.3\n\nthree"), new("0.9.2", "two")],
            ReleaseNotes.PageUrl(Repository, "0.9.3"));

        int three = document.IndexOf("# Folio 0.9.3", StringComparison.Ordinal);
        int two = document.IndexOf("# Folio 0.9.2", StringComparison.Ordinal);
        Assert.InRange(three, 0, two - 1);
        Assert.Contains("\n\n---\n\n# Folio 0.9.2\n\ntwo", document, StringComparison.Ordinal);
    }

    [Fact]
    public void A_release_without_notes_still_gives_a_document_with_the_link()
    {
        string document = ReleaseNotes.BuildDocument("0.9.2", [], ReleaseNotes.PageUrl(Repository, "0.9.2"));

        Assert.Contains("# Folio 0.9.2", document, StringComparison.Ordinal);
        Assert.Contains("no release notes", document, StringComparison.Ordinal);
        Assert.Contains("(https://github.com/bbuehne/Folio/releases/tag/v0.9.2)", document, StringComparison.Ordinal);
    }

    [Fact]
    public void Notes_beyond_the_size_cap_are_cut()
    {
        string huge = "# Folio\n\n" + new string('x', ReleaseNotes.MaxMarkdownLength * 2);

        string document = ReleaseNotes.BuildDocument("0.9.2", [new("0.9.2", huge)], ReleaseNotes.PageUrl(Repository, "0.9.2"));

        Assert.True(document.Length < ReleaseNotes.MaxMarkdownLength + 1024);
    }

    [Fact]
    public void Real_release_notes_of_this_repository_lose_only_the_install_section()
    {
        string root = FindRepositoryRoot();
        string notes = File.ReadAllText(Path.Combine(root, "docs", "release-notes", "0.9.1.md"));

        string stripped = ReleaseNotes.StripInstallSection(notes);

        Assert.Contains("## Security", stripped, StringComparison.Ordinal);
        Assert.DoesNotContain("## Install", stripped, StringComparison.Ordinal);
        Assert.DoesNotContain("SmartScreen", stripped, StringComparison.Ordinal);
    }

    // ---- when "What's new" shows by itself ----

    [Theory]
    [InlineData("0.9.1", "0.9.2", true, true)] // updated
    [InlineData("0.9.1", "0.9.2+5114f85", true, true)] // build metadata does not matter
    [InlineData("0.9.1", "1.0.0", true, true)]
    [InlineData("0.9.2", "0.9.2", true, false)] // same version again: once only
    [InlineData("0.9.2", "0.9.1", true, false)] // downgrade
    [InlineData(null, "0.9.2", true, false)] // fresh install or first run: the first-run notice covers it
    [InlineData("garbage", "0.9.2", true, false)]
    [InlineData("0.9.1", "unknown", true, false)]
    [InlineData("0.9.1", "0.9.2", false, false)] // a dev or test build carries no notes
    [InlineData("1.0.0-beta.1", "1.0.0", true, true)]
    public void The_notice_shows_only_for_a_newer_version_with_notes(string? last, string running, bool notes, bool expected) =>
        Assert.Equal(expected, WhatsNewPolicy.ShouldShow(last, running, notes));

    private static SemanticVersion Parse(string text)
    {
        Assert.True(SemanticVersion.TryParse(text, out SemanticVersion? version));
        return version!;
    }

    private static string FindRepositoryRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SPEC.md")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("The repository root (SPEC.md) was not found above the test output.");
    }
}
