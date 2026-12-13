using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Folio.Core.Updates;

/// <summary>The release notes (Markdown) of one version, as the update feed or the installed package carries them.</summary>
/// <param name="Version">The version the notes belong to, for example "0.9.2".</param>
/// <param name="Markdown">The notes, or null or blank when that release has none.</param>
public sealed record VersionNotes(string Version, string? Markdown);

/// <summary>
/// What the update flow shows about a release (ADR 0822): which notes to show, the link to the release page and the one
/// Markdown document that Folio's own renderer displays in a read-only tab. Pure text work, no I/O.
/// </summary>
public static partial class ReleaseNotes
{
    /// <summary>The longest notes text used; anything beyond it is dropped (a feed is data from outside the process).</summary>
    public const int MaxMarkdownLength = 256 * 1024;

    /// <summary>
    /// The GitHub release page of <paramref name="version"/>: <c>{repository}/releases/tag/v{version}</c>. Build metadata
    /// (<c>+abc</c>) is not part of a tag and is dropped.
    /// </summary>
    /// <exception cref="ArgumentException">The version is not a Semantic Versioning 2 version.</exception>
    public static Uri PageUrl(Uri repositoryUrl, string version)
    {
        ArgumentNullException.ThrowIfNull(repositoryUrl);
        if (!SemanticVersion.TryParse(version, out SemanticVersion? parsed))
        {
            throw new ArgumentException($"'{version}' is not a version number.", nameof(version));
        }

        return new Uri(repositoryUrl.AbsoluteUri.TrimEnd('/') + "/releases/tag/v" + parsed!, UriKind.Absolute);
    }

    /// <summary>
    /// Picks the notes to show for an update from <paramref name="currentVersion"/> to <paramref name="targetVersion"/>: the
    /// target's own notes first, then those of releases in between (newest first) when the feed carries them. Blank notes,
    /// repeated versions and versions outside the range are left out.
    /// </summary>
    /// <param name="targetVersion">The version being offered.</param>
    /// <param name="currentVersion">The running version; null keeps every version up to the target.</param>
    /// <param name="candidates">The notes the update information offers, in any order, the target's among them.</param>
    public static IReadOnlyList<VersionNotes> Select(string targetVersion, string? currentVersion, IEnumerable<VersionNotes> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        SemanticVersion.TryParse(targetVersion, out SemanticVersion? target);
        SemanticVersion.TryParse(currentVersion, out SemanticVersion? current);
        var picked = new List<(SemanticVersion Version, VersionNotes Notes)>();
        foreach (VersionNotes candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate.Markdown) || !SemanticVersion.TryParse(candidate.Version, out SemanticVersion? version))
            {
                continue;
            }

            bool isTarget = target is not null && version == target;
            if (!isTarget && ((target is not null && version! > target) || (current is not null && version! <= current)))
            {
                continue;
            }

            if (picked.Any(p => p.Version == version))
            {
                continue;
            }

            picked.Add((version!, candidate));
        }

        return [.. picked
            .OrderByDescending(p => target is not null && p.Version == target)
            .ThenByDescending(p => p.Version)
            .Select(p => p.Notes)];
    }

    /// <summary>
    /// The Markdown document shown in the read-only tab: an optional <paramref name="lead"/> line, the notes (each version
    /// under its own heading when there are several), and a link to the release page. The release workflow's trailing
    /// "Install" section is left out, because it explains downloading the installer, which makes no sense inside Folio.
    /// </summary>
    /// <param name="version">The version the document is about.</param>
    /// <param name="notes">The notes from <see cref="Select"/> or the bundled file; may be empty.</param>
    /// <param name="pageUrl">The release page, shown as the "Release page" link.</param>
    /// <param name="lead">One sentence put above the notes in italics, or null.</param>
    public static string BuildDocument(string version, IReadOnlyList<VersionNotes> notes, Uri pageUrl, string? lead = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentNullException.ThrowIfNull(pageUrl);

        var builder = new StringBuilder();
        bool first = true;
        foreach (VersionNotes entry in notes)
        {
            string body = StripInstallSection(Truncate(entry.Markdown ?? string.Empty)).Trim();
            if (body.Length == 0)
            {
                continue;
            }

            if (!first)
            {
                builder.Append("\n\n---\n\n");
            }

            first = false;
            if (!HeadingStart().IsMatch(body))
            {
                builder.Append("# Folio ").Append(entry.Version).Append("\n\n");
            }

            builder.Append(body);
        }

        if (first)
        {
            builder.Append("# Folio ").Append(version).Append("\n\nThis release has no release notes. The release page may say more.");
        }

        string document = builder.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
        string leadText = string.IsNullOrWhiteSpace(lead) ? string.Empty : "*" + lead.Trim() + "*\n\n";
        return leadText + document + string.Create(CultureInfo.InvariantCulture, $"\n\n---\n\n[Release page]({pageUrl.AbsoluteUri})\n");
    }

    /// <summary>Cuts a trailing <c>## Install</c> section (and whatever follows it) from release notes.</summary>
    public static string StripInstallSection(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        Match match = InstallHeading().Match(markdown);
        return match.Success ? markdown[..match.Index].TrimEnd() : markdown;
    }

    private static string Truncate(string markdown) =>
        markdown.Length <= MaxMarkdownLength ? markdown : markdown[..MaxMarkdownLength];

    [GeneratedRegex(@"\A\s*#\s", RegexOptions.CultureInvariant)]
    private static partial Regex HeadingStart();

    [GeneratedRegex(@"^##[ \t]+Install[ \t]*\r?$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex InstallHeading();
}
