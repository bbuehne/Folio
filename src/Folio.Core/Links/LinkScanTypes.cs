namespace Folio.Core.Links;

/// <summary>What a link in a document points at, as far as checking it goes.</summary>
public enum LinkReferenceKind
{
    /// <summary>A link to another document or file (Markdown <c>[text](target)</c>, HTML <c>href</c>, a script or frame <c>src</c>).</summary>
    Link = 0,

    /// <summary>An image (Markdown <c>![alt](target)</c>, HTML <c>img src</c>, <c>video poster</c>, <c>input type=image</c>).</summary>
    Image,
}

/// <summary>One link found in a document's source.</summary>
/// <param name="Line">1-based line of the link's start (<c>[</c>, <c>!</c> or the HTML tag's <c>&lt;</c>).</param>
/// <param name="Column">1-based column of that character, in UTF-16 code units (the editor's columns).</param>
/// <param name="Target">The destination as the preview receives it: backslash escapes and character references decoded, not yet percent-decoded.</param>
/// <param name="Kind">Link or image.</param>
/// <param name="Context">The source line, trimmed and shortened, for the panels.</param>
public sealed record LinkReference(int Line, int Column, string Target, LinkReferenceKind Kind, string Context);

/// <summary>The links and link targets (anchors) of one document, from <see cref="MarkdownLinkScanner"/> or <see cref="HtmlLinkScanner"/>.</summary>
public sealed class ScannedLinks
{
    private readonly Lazy<HashSet<string>> _slugs;
    private readonly Lazy<HashSet<string>> _lowerSlugs;

    /// <param name="links">Links in source order.</param>
    /// <param name="headingSlugs">Markdown heading slugs in document order (the preview's heading ids without the <c>user-content-</c> prefix); empty for HTML.</param>
    /// <param name="explicitIds">Element <c>id</c>s and anchor <c>name</c>s written in the source (raw HTML in Markdown, or the HTML document's).</param>
    /// <param name="hasBaseElement">An HTML <c>&lt;base&gt;</c> element changes how relative links resolve; such a document's relative links are not checked.</param>
    /// <param name="linksTruncated">Not every link was recorded: more than the scanner's cap, or syntax nested or repeated beyond its bounds.</param>
    public ScannedLinks(
        IReadOnlyList<LinkReference> links,
        IReadOnlyList<string> headingSlugs,
        IReadOnlyCollection<string> explicitIds,
        bool hasBaseElement = false,
        bool linksTruncated = false)
    {
        Links = links ?? throw new ArgumentNullException(nameof(links));
        HeadingSlugs = headingSlugs ?? throw new ArgumentNullException(nameof(headingSlugs));
        ExplicitIds = explicitIds ?? throw new ArgumentNullException(nameof(explicitIds));
        HasBaseElement = hasBaseElement;
        LinksTruncated = linksTruncated;
        _slugs = new(() => new HashSet<string>(HeadingSlugs, StringComparer.Ordinal));
        _lowerSlugs = new(() => new HashSet<string>(HeadingSlugs.Select(slug => slug.ToLowerInvariant()), StringComparer.Ordinal));
    }

    public IReadOnlyList<LinkReference> Links { get; }

    public IReadOnlyList<string> HeadingSlugs { get; }

    public IReadOnlyCollection<string> ExplicitIds { get; }

    public bool HasBaseElement { get; }

    public bool LinksTruncated { get; }

    /// <summary>Whether a heading has exactly this slug, or (<paramref name="ignoreCase"/>) one that differs only in letter case.</summary>
    internal bool HasSlug(string slug, bool ignoreCase) =>
        ignoreCase ? _lowerSlugs.Value.Contains(slug.ToLowerInvariant()) : _slugs.Value.Contains(slug);

    /// <summary>Shortens a source line for <see cref="LinkReference.Context"/>.</summary>
    internal static string ContextOf(string line)
    {
        ReadOnlySpan<char> trimmed = line.AsSpan().Trim(); // a span: a long line can hold thousands of links
        return trimmed.Length <= MaxContextLength ? trimmed.ToString() : string.Concat(trimmed[..(MaxContextLength - 1)], "\u2026");
    }

    /// <summary>The longest context kept, in UTF-16 code units.</summary>
    internal const int MaxContextLength = 160;
}
