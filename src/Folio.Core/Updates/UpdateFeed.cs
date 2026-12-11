using System.Text.RegularExpressions;

namespace Folio.Core.Updates;

/// <summary>
/// Where an installed Folio looks for updates (ADR 0033, 0702): the GitHub Releases of a public repository, one Velopack
/// channel, stable releases only unless <see cref="IncludePrereleases"/>. The shell hands these values to Velopack's
/// GitHub source; no access token is ever used, so the feed must be public. The packaging script
/// (<c>tools/packaging/Pack-Folio.ps1</c>) and the release workflow use the same pack id and channel; a test checks that.
/// </summary>
public sealed partial record UpdateFeed
{
    /// <summary>
    /// Velopack pack id (ADR 0010): the install root is <c>%LOCALAPPDATA%\FolioApp</c>, never <c>%LOCALAPPDATA%\Folio</c>
    /// (the data root), because uninstall deletes the whole install root. Effectively permanent: changing it makes existing
    /// installs a different app to the updater.
    /// </summary>
    public const string PackId = "FolioApp";

    /// <summary>The public repository whose Releases are the feed (owner decision q3, ADR 0033).</summary>
    public const string DefaultRepositoryUrl = "https://github.com/bbuehne/Folio";

    /// <summary>The channel every release is packed into: Velopack's default channel name on Windows.</summary>
    public const string StableChannel = "win";

    private UpdateFeed(Uri repositoryUrl, string channel, bool includePrereleases)
    {
        RepositoryUrl = repositoryUrl;
        Channel = channel;
        IncludePrereleases = includePrereleases;
    }

    /// <summary>The feed every installed build uses: this repository's stable releases on the <c>win</c> channel.</summary>
    public static UpdateFeed Default { get; } = Create(DefaultRepositoryUrl, StableChannel, includePrereleases: false);

    /// <summary><c>https://github.com/{owner}/{repo}</c>, nothing else (no query, fragment, credentials or extra path).</summary>
    public Uri RepositoryUrl { get; }

    /// <summary>Velopack channel name (<c>releases.{channel}.json</c>).</summary>
    public string Channel { get; }

    /// <summary>True to also consider GitHub releases marked pre-release.</summary>
    public bool IncludePrereleases { get; }

    /// <summary>Validates and builds a feed.</summary>
    /// <exception cref="ArgumentException">The URL is not an https GitHub repository URL, or the channel name is not valid.</exception>
    public static UpdateFeed Create(string repositoryUrl, string channel, bool includePrereleases)
    {
        ArgumentNullException.ThrowIfNull(repositoryUrl);
        ArgumentNullException.ThrowIfNull(channel);
        if (!Uri.TryCreate(repositoryUrl, UriKind.Absolute, out Uri? uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)
            || !uri.IsDefaultPort
            || uri.UserInfo.Length > 0
            || uri.Query.Length > 0
            || uri.Fragment.Length > 0
            || !RepositoryPath().IsMatch(uri.AbsolutePath))
        {
            throw new ArgumentException(
                $"The update feed must be an https GitHub repository URL (https://github.com/owner/repo), but was '{repositoryUrl}'.",
                nameof(repositoryUrl));
        }

        if (!ChannelName().IsMatch(channel))
        {
            throw new ArgumentException(
                $"A channel name is 1 to 32 lowercase letters, digits or '-', starting with a letter, but was '{channel}'.", nameof(channel));
        }

        return new UpdateFeed(uri, channel, includePrereleases);
    }

    [GeneratedRegex(@"^/[A-Za-z0-9](?:[A-Za-z0-9-]{0,38})/[A-Za-z0-9._-]{1,100}$", RegexOptions.CultureInvariant)]
    private static partial Regex RepositoryPath();

    [GeneratedRegex(@"^[a-z][a-z0-9-]{0,31}$", RegexOptions.CultureInvariant)]
    private static partial Regex ChannelName();
}
