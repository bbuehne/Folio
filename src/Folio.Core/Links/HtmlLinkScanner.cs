using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Folio.Core.Links;

/// <summary>
/// Finds the links, resources and anchors (<c>id</c>, <c>&lt;a name&gt;</c>) of an HTML document for the link checker and backlinks
/// (folio-d64.10, ADR 0845), with AngleSharp's HTML5 parser (already used by HTML export, ADR 0630) keeping each element's source
/// position. Parsing only: no scripts run, no style sheet or resource is loaded, nothing is fetched.
/// </summary>
public static class HtmlLinkScanner
{
    /// <summary>
    /// Elements nested deeper than this become siblings (as in Chromium at 512): the walk over the tree is recursive, and unclosed
    /// formatting elements are repeated in every following block. No link is lost by it (ADR 0845, folio-yzu.2).
    /// </summary>
    internal const int MaximumDepth = 128;

    private static readonly HtmlParserOptions Options = new()
    {
        MaximumDepth = MaximumDepth,
        IsKeepingSourceReferences = true,
        IsScripting = false,
    };

    /// <summary>Scans <paramref name="text"/>. Thread-safe (each call has its own parser).</summary>
    /// <param name="text">The document's text.</param>
    /// <param name="maxLinks">Links recorded at most.</param>
    /// <param name="cancellationToken">Stops the scan (checked before parsing and at each element, not inside the parser).</param>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static ScannedLinks Scan(string text, int maxLinks = MarkdownLinkScanner.DefaultMaxLinks, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(maxLinks);
        cancellationToken.ThrowIfCancellationRequested();
        var parser = new HtmlParser(Options);
        using IDocument document = parser.ParseDocument(text);
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        var links = new List<LinkReference>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        bool hasBase = false;
        bool truncated = false;

        foreach (IElement element in document.All)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string tag = element.LocalName;
            if (element.GetAttribute("id") is { Length: > 0 } id)
            {
                ids.Add(id);
            }

            if (tag == "a" && element.GetAttribute("name") is { Length: > 0 } name)
            {
                ids.Add(name);
            }

            if (tag == "base" && element.HasAttribute("href"))
            {
                hasBase = true;
            }

            AddIfPresent(element, "href", tag is "base" ? null : LinkReferenceKind.Link);
            AddIfPresent(element, "src", KindOfSource(tag));
            AddIfPresent(element, "poster", tag == "video" ? LinkReferenceKind.Image : null);
        }

        return new ScannedLinks(links, [], ids, hasBase, truncated);

        void AddIfPresent(IElement element, string attribute, LinkReferenceKind? kind)
        {
            if (kind is not { } k || element.GetAttribute(attribute) is not { } value || string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            if (links.Count >= maxLinks)
            {
                truncated = true;
                return;
            }

            int line = Math.Max(1, element.SourceReference?.Position.Line ?? 1);
            int column = Math.Max(1, element.SourceReference?.Position.Column ?? 1);
            string context = line <= lines.Length ? ScannedLinks.ContextOf(lines[line - 1]) : string.Empty;
            links.Add(new LinkReference(line, column, value, k, context));
        }
    }

    /// <summary>The kind of a <c>src</c> attribute on <paramref name="tag"/>: an image for pictures, a link for scripts, frames and media.</summary>
    internal static LinkReferenceKind KindOfSource(string tag) => tag.ToLowerInvariant() switch
    {
        "img" or "source" or "input" or "image" => LinkReferenceKind.Image,
        _ => LinkReferenceKind.Link,
    };
}
