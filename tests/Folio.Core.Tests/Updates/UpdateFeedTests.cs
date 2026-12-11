using Folio.Core.Updates;
using Xunit;

namespace Folio.Core.Tests.Updates;

/// <summary>ADR 0033, 0702: the feed is this public repository's GitHub Releases, stable channel, no token.</summary>
public sealed class UpdateFeedTests
{
    [Fact]
    public void The_default_feed_is_the_public_repository_stable_channel_without_prereleases()
    {
        UpdateFeed feed = UpdateFeed.Default;

        Assert.Equal("https://github.com/bbuehne/Folio", feed.RepositoryUrl.AbsoluteUri.TrimEnd('/'));
        Assert.Equal("win", feed.Channel);
        Assert.False(feed.IncludePrereleases);
        Assert.Equal("FolioApp", UpdateFeed.PackId);
    }

    [Fact]
    public void The_pack_id_is_not_the_data_folder_name()
    {
        // ADR 0010: uninstall deletes %LOCALAPPDATA%\{packId}; the data root is %LOCALAPPDATA%\Folio.
        Assert.NotEqual("Folio", UpdateFeed.PackId, StringComparer.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("https://github.com/someone/some-repo", "win", true)]
    [InlineData("https://GitHub.com/a/b.c", "beta", false)]
    [InlineData("https://github.com/a1/b_2", "win-preview-2", false)]
    public void Valid_feeds_are_accepted(string url, string channel, bool prerelease)
    {
        UpdateFeed feed = UpdateFeed.Create(url, channel, prerelease);
        Assert.Equal(channel, feed.Channel);
        Assert.Equal(prerelease, feed.IncludePrereleases);
    }

    [Theory]
    [InlineData("http://github.com/bbuehne/Folio")] // not https
    [InlineData("https://example.com/bbuehne/Folio")] // not GitHub
    [InlineData("https://github.com.evil.example/bbuehne/Folio")]
    [InlineData("https://github.com:8443/bbuehne/Folio")]
    [InlineData("https://user:secret@github.com/bbuehne/Folio")] // credentials in the URL
    [InlineData("https://github.com/bbuehne/Folio?token=x")]
    [InlineData("https://github.com/bbuehne/Folio#releases")]
    [InlineData("https://github.com/bbuehne")]
    [InlineData("https://github.com/bbuehne/Folio/releases")]
    [InlineData("https://github.com/bbuehne/Folio/")]
    [InlineData("file:///C:/releases")]
    [InlineData("C:\\releases")]
    [InlineData("")]
    public void Anything_but_a_plain_https_GitHub_repository_url_is_refused(string url)
    {
        Assert.Throws<ArgumentException>(() => UpdateFeed.Create(url, "win", false));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Win")]
    [InlineData("1win")]
    [InlineData("win beta")]
    [InlineData("win/../x")]
    [InlineData("abcdefghijabcdefghijabcdefghijabc")] // 33 characters
    public void Invalid_channel_names_are_refused(string channel)
    {
        Assert.Throws<ArgumentException>(() => UpdateFeed.Create(UpdateFeed.DefaultRepositoryUrl, channel, false));
    }
}
