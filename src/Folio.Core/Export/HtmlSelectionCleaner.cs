using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Preview;

namespace Folio.Core.Export;

/// <summary>What the isolated HTML view answered to <see cref="UserContentScripts.ReadSelection"/> (<see cref="HtmlSelectionRead.Parse"/>).</summary>
public enum HtmlSelectionKind
{
    /// <summary>Nothing selected (or a password field): the clipboard is left alone.</summary>
    None,

    /// <summary>Text selected in a text field: copied as plain text only.</summary>
    Field,

    /// <summary>A selection of the document: HTML to clean.</summary>
    Selection,

    /// <summary>Larger than <see cref="UserContentScripts.MaxSelectionChars"/>.</summary>
    TooLarge,

    /// <summary>Not an answer the script gives (a page that replaced the script's functions, or a failed run).</summary>
    Invalid,
}

/// <summary>The view's answer, read as untrusted JSON.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Value">The field's text (<see cref="HtmlSelectionKind.Field"/>) or the selection's HTML; else empty.</param>
public sealed record HtmlSelectionRead(HtmlSelectionKind Kind, string Value)
{
    /// <summary>
    /// Reads the JSON the view returned. Anything but exactly the script's shapes is <see cref="HtmlSelectionKind.Invalid"/>;
    /// strings longer than <see cref="UserContentScripts.MaxSelectionChars"/> are <see cref="HtmlSelectionKind.TooLarge"/>.
    /// </summary>
    public static HtmlSelectionRead Parse(string? json)
    {
        var invalid = new HtmlSelectionRead(HtmlSelectionKind.Invalid, string.Empty);
        if (string.IsNullOrEmpty(json))
        {
            return invalid;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 4 });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("kind", out JsonElement kind) || kind.ValueKind != JsonValueKind.String)
            {
                return invalid;
            }

            string? value = null;
            switch (kind.GetString())
            {
                case "none":
                    return new HtmlSelectionRead(HtmlSelectionKind.None, string.Empty);
                case "tooLarge":
                    return new HtmlSelectionRead(HtmlSelectionKind.TooLarge, string.Empty);
                case "field" when root.TryGetProperty("text", out JsonElement text) && text.ValueKind == JsonValueKind.String:
                    value = text.GetString();
                    return Sized(HtmlSelectionKind.Field, value);
                case "selection" when root.TryGetProperty("html", out JsonElement html) && html.ValueKind == JsonValueKind.String:
                    value = html.GetString();
                    return Sized(HtmlSelectionKind.Selection, value);
                default:
                    return invalid;
            }
        }
        catch (JsonException)
        {
            return invalid;
        }
    }

    private static HtmlSelectionRead Sized(HtmlSelectionKind kind, string? value) =>
        value is null ? new HtmlSelectionRead(HtmlSelectionKind.Invalid, string.Empty)
        : value.Length > UserContentScripts.MaxSelectionChars ? new HtmlSelectionRead(HtmlSelectionKind.TooLarge, string.Empty)
        : value.Length == 0 ? new HtmlSelectionRead(HtmlSelectionKind.None, string.Empty)
        : new HtmlSelectionRead(kind, value);
}

/// <summary>
/// Cleans the selection of an isolated HTML view for the clipboard (folio-u6y.8, ADR 0623), on the host: the page's HTML is
/// untrusted input, and this is the only code that decides what of it leaves the app. The result has the shape the Markdown
/// preview's page sends (<see cref="ClipboardRichSelectionResult"/>, ADR 0620), so <see cref="RichClipboard.BuildAsync"/> then
/// decides each image and builds CF_HTML exactly as for Markdown.
/// <list type="bullet">
/// <item><b>Dropped with their content:</b> <c>script</c>, <c>style</c>, <c>template</c>, frames and embedded objects
/// (<c>iframe</c>, <c>frame</c>, <c>object</c>, <c>embed</c>), <c>link</c>, <c>meta</c> (refresh), <c>base</c>, <c>title</c>,
/// form controls but task check boxes (which become ☑ / ☐), media and canvas, <c>svg</c> (with any script in it), <c>noscript</c>
/// when the view runs scripts (it is not shown then), any element with the <c>hidden</c> attribute, comments (they could
/// imitate the CF_HTML markers). Content hidden only by CSS cannot be told apart here and is kept.</item>
/// <item><b>Kept:</b> a fixed vocabulary of text elements (headings, paragraphs, lists, tables, quotes, code, emphasis, links,
/// images, rules, line breaks, figures, sections); every other element (a custom element, <c>font</c>, <c>form</c>,
/// <c>span</c>...) is replaced by its content. <c>math</c> becomes its text.</item>
/// <item><b>Attributes:</b> an allowlist per element (the Markdown copy's); <c>style</c>, <c>class</c>, <c>id</c>, every
/// <c>on*</c> handler, <c>srcset</c> and the rest are gone, so no CSS (and no <c>url()</c>) travels; the few styles that carry
/// meaning (monospace code, table borders, the quote bar, cell alignment) are written by Folio.</item>
/// <item><b>Links:</b> only absolute <c>http</c>, <c>https</c> and <c>mailto</c> targets, with no control character or space
/// in them; any other link (relative, <c>#</c>, <c>javascript:</c>, <c>data:</c>, <c>file:</c>) is replaced by its text.</item>
/// <item><b>Images:</b> the source is resolved against the document's own address (never the page's <c>base</c>), and each one
/// gets a token the host decides under the view's rules (<see cref="RichClipboardSources"/>): a folder image by the view's
/// folder resolver, a remote one only when remote content is allowed and then as a link the pasting program may load; never
/// fetched. An inline raster <c>data:image/png|jpeg|gif|webp</c> image stays; any other source becomes the alt text.</item>
/// </list>
/// Pure: parses and writes strings.
/// </summary>
public static partial class HtmlSelectionCleaner
{
    /// <summary>
    /// Elements nested deeper than this become siblings when the selection is parsed, so nothing is lost: the cleaner and the RTF
    /// (<see cref="HtmlClipboardRtf"/>) and text (<see cref="HtmlClipboardText"/>) writers walk the tree recursively.
    /// </summary>
    internal const int MaximumDepth = 256;

    /// <summary>Elements removed with everything in them.</summary>
    private static readonly HashSet<string> Dropped = new(StringComparer.Ordinal)
    {
        "script", "style", "template", "iframe", "frame", "frameset", "object", "embed", "applet", "param", "link", "meta",
        "base", "title", "head", "noembed", "noframes", "xmp", "plaintext", "textarea", "select", "option", "optgroup", "datalist",
        "button", "audio", "video", "source", "track", "canvas", "svg", "map", "area", "progress", "meter", "dialog", "portal",
        "fencedframe", "slot", "search", "menu",
    };

    /// <summary>Elements kept (with <see cref="KeptAttributes"/>); any other element is replaced by its content.</summary>
    private static readonly HashSet<string> Kept = new(StringComparer.Ordinal)
    {
        "div", "p", "h1", "h2", "h3", "h4", "h5", "h6", "pre", "code", "kbd", "samp", "var", "blockquote", "ul", "ol", "li", "dl",
        "dt", "dd", "table", "caption", "thead", "tbody", "tfoot", "tr", "td", "th", "colgroup", "col", "strong", "b", "em", "i",
        "u", "s", "strike", "del", "ins", "sub", "sup", "mark", "small", "cite", "dfn", "abbr", "q", "br", "hr", "a", "img",
        "figure", "figcaption", "details", "summary", "section", "article", "header", "footer", "aside", "nav", "main", "address",
    };

    private static readonly Dictionary<string, string[]> KeptAttributes = new(StringComparer.Ordinal)
    {
        ["a"] = ["href", "title"],
        ["img"] = ["src", "alt", "title", "width", "height"],
        ["ol"] = ["start", "type"],
        ["li"] = ["value"],
        ["td"] = ["colspan", "rowspan"],
        ["th"] = ["colspan", "rowspan", "scope"],
        ["col"] = ["span"],
        ["colgroup"] = ["span"],
        ["abbr"] = ["title"],
    };

    private const string Mono = "font-family:Consolas,'Courier New',monospace";

    /// <summary>Inline styles written per element (the Markdown copy's, clean.ts): no stylesheet travels with a fragment.</summary>
    private static readonly Dictionary<string, string> InlineStyles = new(StringComparer.Ordinal)
    {
        ["pre"] = Mono + ";font-size:10pt;background:#f6f8fa;padding:8px;white-space:pre-wrap",
        ["code"] = Mono,
        ["kbd"] = Mono,
        ["samp"] = Mono,
        ["table"] = "border-collapse:collapse",
        ["th"] = "border:1px solid #d0d7de;padding:4px 8px;font-weight:bold",
        ["td"] = "border:1px solid #d0d7de;padding:4px 8px",
        ["blockquote"] = "border-left:3px solid #d0d7de;margin-left:0;padding-left:12px;color:#57606a",
    };

    [GeneratedRegex("^[0-9a-f]{32}$", RegexOptions.CultureInvariant)]
    private static partial Regex NonceShape();

    [GeneratedRegex("^data:image/(png|jpeg|gif|webp);base64,[A-Za-z0-9+/=\\s]*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex InlineRasterImage();

    [GeneratedRegex("^(https?|mailto):", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex LinkScheme();

    [GeneratedRegex("text-align\\s*:\\s*(left|right|center)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex TextAlign();

    /// <summary>
    /// Cleans <paramref name="html"/> (the view's <c>selection</c> answer) into the Markdown copy's shape: one <c>div</c> of HTML
    /// with image tokens, the RTF (<see cref="HtmlClipboardRtf"/>) and the plain text (<see cref="HtmlClipboardText"/>). Empty
    /// (<see cref="ClipboardRichSelectionResult.Empty"/>) when nothing with text or an image is left.
    /// </summary>
    /// <param name="html">The selection's HTML, untrusted.</param>
    /// <param name="documentUri">The document's address in the view (relative image sources resolve against it), or null.</param>
    /// <param name="nonce">32 lowercase hex digits for the image tokens (<c>folio-export-image-&lt;nonce&gt;-&lt;n&gt;</c>, ADR 0601).</param>
    /// <param name="scriptsEnabled">True when the view runs the page's scripts: <c>noscript</c> content is then not shown and is dropped.</param>
    public static ClipboardRichSelectionResult Clean(string html, Uri? documentUri, string nonce, bool scriptsEnabled = true)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(nonce);
        if (!NonceShape().IsMatch(nonce))
        {
            throw new ArgumentException("The nonce must be 32 lowercase hex digits.", nameof(nonce));
        }

        var parser = new HtmlParser(new HtmlParserOptions { IsScripting = scriptsEnabled, MaximumDepth = MaximumDepth });
        IHtmlDocument document = parser.ParseDocument("<!DOCTYPE html><html><head></head><body></body></html>");
        IElement body = document.Body!;
        IElement root = document.CreateElement("div");
        foreach (INode node in parser.ParseFragment(html, body).ToArray())
        {
            root.AppendChild(node);
        }

        body.AppendChild(root);
        RemoveComments(root);
        CleanChildren(root, scriptsEnabled);
        var images = new List<RichClipboardImage>();
        Finish(root, documentUri, nonce, images);

        bool hasContent = root.TextContent.Trim().Length > 0 || root.QuerySelector("img") is not null;
        if (!hasContent)
        {
            return new ClipboardRichSelectionResult { Empty = true, Html = string.Empty, Text = string.Empty, Rtf = string.Empty, Images = [] };
        }

        return new ClipboardRichSelectionResult
        {
            Empty = false,
            Html = root.OuterHtml,
            Text = HtmlClipboardText.Write(root),
            Rtf = HtmlClipboardRtf.Write(root),
            Images = images,
        };
    }

    private static void RemoveComments(INode root)
    {
        var doomed = new List<INode>();
        Collect(root);
        foreach (INode node in doomed)
        {
            node.Parent?.RemoveChild(node);
        }

        void Collect(INode node)
        {
            foreach (INode child in node.ChildNodes)
            {
                if (child.NodeType is NodeType.Comment or NodeType.ProcessingInstruction or NodeType.DocumentType)
                {
                    doomed.Add(child);
                }
                else
                {
                    Collect(child);
                }
            }
        }
    }

    /// <summary>Drops, unwraps and keeps the element children of <paramref name="parent"/>, depth first.</summary>
    private static void CleanChildren(IElement parent, bool scriptsEnabled)
    {
        foreach (INode child in parent.ChildNodes.ToArray())
        {
            if (child is not IElement element)
            {
                continue;
            }

            string tag = element.LocalName;
            bool html = element.NamespaceUri == AngleSharp.Dom.NamespaceNames.HtmlUri;
            if (!html)
            {
                // SVG and MathML content: a formula becomes its text, any other foreign element goes.
                if (tag == "math")
                {
                    element.Replace(element.Owner!.CreateTextNode(element.TextContent));
                }
                else
                {
                    element.Remove();
                }

                continue;
            }

            if (tag == "input")
            {
                // A task check box is a character (mail and word processors drop form controls); any other input goes.
                bool checkbox = string.Equals(element.GetAttribute("type"), "checkbox", StringComparison.OrdinalIgnoreCase);
                if (checkbox)
                {
                    element.Replace(element.Owner!.CreateTextNode(element.HasAttribute("checked") ? "☑" : "☐"));
                }
                else
                {
                    element.Remove();
                }

                continue;
            }

            // An element with the hidden attribute is not shown (a browser's copy leaves it out too).
            if (Dropped.Contains(tag) || (tag == "noscript" && scriptsEnabled) || element.HasAttribute("hidden"))
            {
                element.Remove();
                continue;
            }

            CleanChildren(element, scriptsEnabled);
            if (!Kept.Contains(tag))
            {
                INode[] content = [.. element.ChildNodes];
                foreach (INode node in content)
                {
                    parent.InsertBefore(node, element);
                }

                element.Remove();
            }
        }
    }

    /// <summary>Attributes, links, images and the inline styles, on the cleaned tree.</summary>
    private static void Finish(IElement root, Uri? documentUri, string nonce, List<RichClipboardImage> images)
    {
        // Links first: an unwrapped link leaves its content (an image too) where it was.
        foreach (IElement a in root.QuerySelectorAll("a").ToArray())
        {
            if (SafeLink(a.GetAttribute("href")) is { } href)
            {
                a.SetAttribute("href", href);
            }
            else
            {
                Unwrap(a);
            }
        }

        int n = 0;
        foreach (IElement img in root.QuerySelectorAll("img").ToArray())
        {
            string alt = img.GetAttribute("alt") ?? string.Empty;
            string src = (img.GetAttribute("src") ?? string.Empty).Trim();
            if (src.Length > 0 && InlineRasterImage().IsMatch(src))
            {
                continue; // an inline raster image fetches nothing; RTF shows its alt text
            }

            Uri? url = src.Length == 0 || HasControl(src) ? null
                : documentUri is not null && Uri.TryCreate(documentUri, src, out Uri? resolved) ? resolved
                : Uri.TryCreate(src, UriKind.Absolute, out Uri? absolute) ? absolute : null;
            if (url is null || (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
            {
                img.Replace(img.Owner!.CreateTextNode(alt.Length == 0 ? string.Empty : $"[{alt}]"));
                continue;
            }

            string token = $"folio-export-image-{nonce}-{n.ToString(CultureInfo.InvariantCulture)}";
            n++;
            img.SetAttribute("src", token);
            long? width = Dimension(img.GetAttribute("width"));
            long? height = Dimension(img.GetAttribute("height"));
            images.Add(new RichClipboardImage { Token = token, Url = url.AbsoluteUri, Alt = alt, Width = width, Height = height });
        }

        foreach (IElement element in new[] { root }.Concat(root.QuerySelectorAll("*")))
        {
            string tag = element.LocalName;
            string? align = tag is "td" or "th"
                ? (element.GetAttribute("align") is { } a && a.ToLowerInvariant() is "left" or "right" or "center" ? a.ToLowerInvariant() : null)
                  ?? (TextAlign().Match(element.GetAttribute("style") ?? string.Empty) is { Success: true } m ? m.Groups[1].Value.ToLowerInvariant() : null)
                : null;
            string[] kept = KeptAttributes.GetValueOrDefault(tag) ?? [];
            foreach (IAttr attribute in element.Attributes.ToArray())
            {
                string name = attribute.Name.ToLowerInvariant();
                if (!kept.Contains(name, StringComparer.Ordinal) || !ValidValue(tag, name, attribute.Value))
                {
                    element.RemoveAttribute(attribute.NamespaceUri, attribute.LocalName);
                }
            }

            var styles = new List<string>(3);
            if (InlineStyles.TryGetValue(tag, out string? style))
            {
                styles.Add(style);
            }

            if (align is not null)
            {
                styles.Add("text-align:" + align);
            }
            else if (tag == "th")
            {
                styles.Add("text-align:left");
            }

            if (styles.Count > 0 && !(tag == "code" && element.ParentElement?.LocalName == "pre"))
            {
                element.SetAttribute("style", string.Join(';', styles));
            }
        }
    }

    /// <summary>The link target kept on the clipboard, or null: absolute http, https or mailto, no control character or space.</summary>
    internal static string? SafeLink(string? href)
    {
        if (href is null)
        {
            return null;
        }

        string value = href.Trim();
        if (value.Length == 0 || HasControl(value) || value.Contains(' ', StringComparison.Ordinal) || !LinkScheme().IsMatch(value)
            || !Uri.TryCreate(value, UriKind.Absolute, out Uri? uri))
        {
            return null;
        }

        if (uri.Scheme == Uri.UriSchemeMailto)
        {
            return value;
        }

        return (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && uri.UserInfo.Length == 0 ? uri.AbsoluteUri : null;
    }

    private static bool HasControl(string value) => value.Any(c => c < ' ' || c == '\x7f');

    private static bool ValidValue(string tag, string name, string value) => name switch
    {
        "width" or "height" => Dimension(value) is not null,
        "colspan" or "rowspan" or "span" or "start" or "value" => int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number)
            && number is >= -1_000_000 and <= 1_000_000,
        "type" => tag == "ol" && value is "1" or "a" or "A" or "i" or "I",
        "scope" => value.ToLowerInvariant() is "row" or "col" or "rowgroup" or "colgroup",
        _ => true,
    };

    private static long? Dimension(string? value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long number) && number is > 0 and <= 100_000 ? number : null;

    private static void Unwrap(IElement element)
    {
        INode parent = element.Parent!;
        foreach (INode node in element.ChildNodes.ToArray())
        {
            parent.InsertBefore(node, element);
        }

        element.Remove();
    }
}
