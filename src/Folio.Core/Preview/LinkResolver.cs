using System.Text.RegularExpressions;
using Folio.Core.Paths;

namespace Folio.Core.Preview;

/// <summary>What a preview link click resolves to (<see cref="LinkResolver.Resolve"/>).</summary>
public enum LinkTargetKind
{
    /// <summary>Not opened: an unknown scheme, a malformed URL, a root-absolute or UNC path, or a relative link in an untitled document.</summary>
    Refused,

    /// <summary>An <c>http</c>, <c>https</c> or <c>mailto</c> URL: opened by the system's handler for it.</summary>
    External,

    /// <summary>A path relative to the document's folder: opened in Folio, never through the shell.</summary>
    LocalFile,
}

/// <summary>Why a path link was refused when it is one of the path forms the preview never opens (folio-d64.10.1).</summary>
public enum LinkRefusal
{
    /// <summary>Some other reason (unknown scheme, malformed URL, control characters, an untitled document).</summary>
    Other,

    /// <summary>A root-absolute path: <c>/docs/a.md</c> or <c>\docs\a.md</c>.</summary>
    RootAbsolute,

    /// <summary>A drive path: <c>C:/x.md</c> or <c>C:\x.md</c>.</summary>
    DrivePath,

    /// <summary>A network path: <c>\\server\share</c> or <c>//server/share</c>.</summary>
    Network,
}

/// <summary>A resolved preview link.</summary>
/// <param name="Kind">What to do with it.</param>
/// <param name="Uri">The URL for <see cref="LinkTargetKind.External"/>.</param>
/// <param name="Path">The full file path for <see cref="LinkTargetKind.LocalFile"/>.</param>
/// <param name="Fragment">The decoded <c>#fragment</c> of a local link (without <c>#</c>), if any.</param>
/// <param name="Reason">Why a link was refused, for the log.</param>
/// <param name="Refusal">For a refused link: which path form it was (<see cref="LinkRefusal.Other"/> when none).</param>
public sealed record LinkTarget(LinkTargetKind Kind, Uri? Uri = null, string? Path = null, string? Fragment = null, string? Reason = null, LinkRefusal Refusal = LinkRefusal.Other)
{
    public static LinkTarget Refuse(string reason, LinkRefusal refusal = LinkRefusal.Other) => new(LinkTargetKind.Refused, Reason: reason, Refusal: refusal);
}

/// <summary>
/// The host's decision for a <c>link.open</c> request from the preview (folio-7aq.5, ADR 0232). The page already
/// keeps only http, https, mailto, relative and fragment hrefs; this check does not trust that.
/// <list type="bullet">
/// <item><c>http</c>/<c>https</c> with a host and no user name or password, and <c>mailto</c>: external, handed to the
/// shell. Nothing else ever reaches the shell (no <c>file:</c>, no custom protocols, no executables).</item>
/// <item>A relative path (with optional <c>?query</c>, dropped, and <c>#fragment</c>): resolved against the document's
/// folder and opened in Folio. It may climb out of the folder (<c>../other.md</c> is a normal link between notes),
/// but must stay on the document's drive or share, and on a Mac out of the places of <see cref="MacPlaces"/>.</item>
/// <item>Refused: everything else, including root-absolute (<c>/x</c>), drive (<c>C:\x</c>, <c>C:x</c>), UNC
/// (<c>\\server</c>, <c>//server</c>) and device paths, NUL and control characters, alternate data streams
/// (<c>a.md:stream</c>), and every relative link of an untitled document (it has no folder).</item>
/// </list>
/// </summary>
public static partial class LinkResolver
{
    private const int MaxHrefLength = 8192;

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9+.-]*:", RegexOptions.CultureInvariant)]
    private static partial Regex SchemePattern();

    /// <summary>Resolves <paramref name="href"/> from a document at <paramref name="documentPath"/> (null when untitled).</summary>
    public static LinkTarget Resolve(string? href, string? documentPath)
    {
        if (string.IsNullOrEmpty(href))
        {
            return LinkTarget.Refuse("empty link");
        }

        if (href.Length > MaxHrefLength)
        {
            return LinkTarget.Refuse("link too long");
        }

        // Browsers strip leading and trailing C0 controls and spaces and drop tab and newline anywhere: read the
        // link as the page's URL parser would, so `java\tscript:` cannot pass as a relative path here.
        string trimmed = href.Trim(TrimmedChars);
        string link = trimmed.Replace("\t", string.Empty, StringComparison.Ordinal)
            .Replace("\n", string.Empty, StringComparison.Ordinal)
            .Replace("\r", string.Empty, StringComparison.Ordinal);
        if (link.Length == 0)
        {
            return LinkTarget.Refuse("empty link");
        }

        if (link.Any(char.IsControl))
        {
            return LinkTarget.Refuse("control character in the link");
        }

        if (link[0] == '#')
        {
            return LinkTarget.Refuse("fragment links scroll in the page");
        }

        Match scheme = SchemePattern().Match(link);
        if (scheme.Success)
        {
            // A one-letter "scheme" is a drive letter (C:\x, C:x).
            return scheme.Length == 2 ? LinkTarget.Refuse("absolute drive path", LinkRefusal.DrivePath) : ResolveExternal(link, scheme.Value[..^1].ToLowerInvariant());
        }

        if (link[0] is '/' or '\\')
        {
            return LinkTarget.Refuse("root-absolute or UNC path", IsSeparator(link, 1) ? LinkRefusal.Network : LinkRefusal.RootAbsolute);
        }

        return ResolveRelative(link, documentPath);
    }

    private static bool IsSeparator(string value, int index) => index < value.Length && value[index] is '/' or '\\';

    private static readonly char[] TrimmedChars = [.. Enumerable.Range(0, 0x21).Select(i => (char)i)];

    private static LinkTarget ResolveExternal(string link, string scheme)
    {
        if (scheme is not ("http" or "https" or "mailto"))
        {
            return LinkTarget.Refuse($"scheme '{scheme}' is not opened");
        }

        if (!Uri.TryCreate(link, UriKind.Absolute, out Uri? uri) || !string.Equals(uri.Scheme, scheme, StringComparison.OrdinalIgnoreCase))
        {
            return LinkTarget.Refuse("malformed URL");
        }

        if (scheme == "mailto")
        {
            return new LinkTarget(LinkTargetKind.External, Uri: uri);
        }

        if (string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo) || uri.IsUnc || uri.IsFile)
        {
            return LinkTarget.Refuse("URL without a host or with a user name");
        }

        return new LinkTarget(LinkTargetKind.External, Uri: uri);
    }

    private static LinkTarget ResolveRelative(string link, string? documentPath)
    {
        if (string.IsNullOrEmpty(documentPath) || !Path.IsPathFullyQualified(documentPath)
            || Path.GetDirectoryName(Path.GetFullPath(documentPath)) is not { Length: > 0 } folder)
        {
            return LinkTarget.Refuse("the document is not saved, so it has no folder");
        }

        string pathPart = link;
        string? fragment = null;
        int hash = pathPart.IndexOf('#', StringComparison.Ordinal);
        if (hash >= 0)
        {
            fragment = Unescape(pathPart[(hash + 1)..]);
            pathPart = pathPart[..hash];
        }

        int query = pathPart.IndexOf('?', StringComparison.Ordinal);
        if (query >= 0)
        {
            pathPart = pathPart[..query];
        }

        string? decoded = Unescape(pathPart);
        if (decoded is null)
        {
            return LinkTarget.Refuse("malformed percent-encoding");
        }

        if (decoded.Length == 0)
        {
            return LinkTarget.Refuse("link to the document itself");
        }

        if (decoded.Any(char.IsControl) || decoded.Contains(':', StringComparison.Ordinal)
            || decoded.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || decoded.Contains('*') || decoded.Contains('?')
            || decoded.Contains('"') || decoded.Contains('<') || decoded.Contains('>') || decoded.Contains('|'))
        {
            return LinkTarget.Refuse("characters a relative path must not have");
        }

        // A backslash separates folders on every system, as in a browser: documents written on Windows have such links.
        string relative = decoded.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar);
        if (relative[0] == Path.DirectorySeparatorChar || Path.IsPathRooted(relative))
        {
            return LinkTarget.Refuse("root-absolute or UNC path", IsSeparator(decoded, 1) ? LinkRefusal.Network : LinkRefusal.RootAbsolute);
        }

        string last = relative[(relative.LastIndexOf(Path.DirectorySeparatorChar) + 1)..];
        if (last is "" or "." or "..")
        {
            return LinkTarget.Refuse("not a file name");
        }

        string full;
        try
        {
            full = Path.GetFullPath(Path.Combine(folder, relative));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return LinkTarget.Refuse("invalid path");
        }

        string documentRoot = Path.GetPathRoot(folder) ?? string.Empty;
        string targetRoot = Path.GetPathRoot(full) ?? string.Empty;
        if (documentRoot.Length == 0 || !PathIdentity.Equals(documentRoot, targetRoot))
        {
            return LinkTarget.Refuse("the link leaves the document's drive or share");
        }

        // On a Mac every path has the root "/".
        if (!OperatingSystem.IsWindows() && MacPlaces.IsElsewhere(full, folder))
        {
            return LinkTarget.Refuse("the link leads to a device or another computer");
        }

        if (full.EndsWith(Path.DirectorySeparatorChar) || full.EndsWith('.') || full.EndsWith(' '))
        {
            return LinkTarget.Refuse("not a file name");
        }

        return new LinkTarget(LinkTargetKind.LocalFile, Path: full, Fragment: string.IsNullOrEmpty(fragment) ? null : fragment);
    }

    private static string? Unescape(string value)
    {
        try
        {
            return Uri.UnescapeDataString(value);
        }
        catch (UriFormatException)
        {
            return null;
        }
    }
}
