using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Html;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Folio.Core.Net;
using Folio.Core.Preview;

namespace Folio.Core.Export;

/// <summary>What the isolated HTML view allows the document right now (ADR 0404, 0405, 0407): the export follows the same state.</summary>
public sealed record HtmlDocumentExportOptions
{
    /// <summary>Scripts run in the view (the per-document "Disable scripts" toggle, else <c>html.scriptsEnabledByDefault</c>).</summary>
    public bool ScriptsEnabled { get; init; }

    /// <summary>Remote content loads in the view (the per-document bar, or <c>html.allowRemoteContent</c>).</summary>
    public bool RemoteAllowed { get; init; }

    /// <summary>The host's remote fetcher (public addresses only, ADR 0407); null: nothing remote is embedded.</summary>
    public Func<RemoteFetchRequest, CancellationToken, Task<RemoteFetchResponse>>? FetchRemote { get; init; }
}

/// <summary>An exported HTML document, ready for <see cref="HtmlExportFile.Write"/>.</summary>
/// <param name="Html">The whole file.</param>
/// <param name="Embedded">Files (stylesheets, images, fonts, media, scripts) now in the file; each use counts.</param>
/// <param name="Missing">References the view would load that are not in the file, plus frames and objects left out.</param>
/// <param name="Problems">One line per distinct problem (URL and reason), for the log and the message.</param>
/// <param name="RemoteBlocked">Distinct remote URLs left out because remote content is blocked for the document (its policy, not an omission).</param>
/// <param name="ScriptsRemoved">Script elements removed because scripts are off for the document.</param>
/// <param name="ScriptsKept">True when the document's scripts are in the file (in a sandboxed frame, ADR 0630).</param>
public sealed record HtmlDocumentExportResult(
    string Html,
    int Embedded,
    int Missing,
    IReadOnlyList<string> Problems,
    int RemoteBlocked,
    int ScriptsRemoved,
    bool ScriptsKept);

/// <summary>
/// File &gt; Export &gt; HTML for an HTML document (folio-u6y.5, ADR 0630): a self-contained copy of the page assembled in the
/// host from the text the view shows (Core's buffer, ADR 0402), with every file it loads from its folder (stylesheets and the
/// files they import, fonts, images, media, scripts) embedded as <c>data:</c> URLs. The isolated view and its WebView2 take no
/// part, so the view never gets a bridge.
/// </summary>
/// <remarks>
/// <para>The export may never be more capable than the view (ADR 0630):</para>
/// <list type="bullet">
/// <item>files are read only through <see cref="ExportResources"/>: the view's own resolver for the folder, and the host's
/// fetcher for public remote addresses only when remote content is allowed;</item>
/// <item>with scripts off, no script is written (script elements and <c>on*</c> attributes removed, <c>noscript</c> shown) and
/// the file's CSP has <c>script-src 'none'</c>;</item>
/// <item>with scripts on, the page is put in an <c>&lt;iframe sandbox="allow-scripts allow-top-navigation-by-user-activation"
/// srcdoc&gt;</c>: an opaque origin with no storage, no popups, no modals and no forms, inside a CSP with no network at all;</item>
/// <item>frames, objects and embeds are left out and reported; <c>&lt;base&gt;</c>, meta refresh, the page's own CSP and charset
/// are removed; <c>javascript:</c> URLs are removed.</item>
/// </list>
/// <para>The file is a new document: the parsed page serialized again (attribute quoting and character references may differ from
/// the source), in UTF-8 with <c>&lt;meta charset="utf-8"&gt;</c>. The source file is never read or written here.</para>
/// </remarks>
public static class HtmlDocumentExport
{
    /// <summary>The most bytes the embedded files may add to one export (each use counts).</summary>
    public const long MaxTotalBytes = 256L * 1024 * 1024;

    /// <summary>The deepest chain of <c>@import</c> rules followed.</summary>
    public const int MaxImportDepth = 8;

    /// <summary>The <c>sandbox</c> of the frame that holds a scripted page.</summary>
    public const string FrameSandbox = "allow-scripts allow-top-navigation-by-user-activation";

    /// <summary>The file's Content-Security-Policy: nothing but the file itself, no network, no frames, no forms.</summary>
    public static string ContentSecurityPolicy(bool scriptsKept) => string.Join("; ",
        "default-src 'none'",
        scriptsKept ? "script-src 'unsafe-inline' 'unsafe-eval' data:" : "script-src 'none'",
        "style-src 'unsafe-inline' data:",
        "img-src data: blob:",
        "font-src data:",
        "media-src data: blob:",
        "connect-src 'none'",
        "worker-src 'none'",
        "frame-src 'none'",
        "object-src 'none'",
        "manifest-src 'none'",
        "base-uri 'none'",
        "form-action 'none'");

    private static readonly string[] FrameElements = ["iframe", "frame", "frameset", "object", "embed", "applet", "portal", "fencedframe"];

    private static readonly string[] UrlAttributes = ["href", "src", "action", "formaction", "data", "poster", "background", "cite"];

    /// <summary>
    /// Builds the exported file for the HTML document whose text is <paramref name="text"/> and whose file is
    /// <paramref name="documentPath"/> (null for an untitled document: then nothing of a folder can be embedded). Reads files of
    /// the document's folder and, when allowed, the network; never writes.
    /// </summary>
    public static async Task<HtmlDocumentExportResult> AssembleAsync(
        string text, string? documentPath, HtmlDocumentExportOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(options);

        // The same folder, host and document URL the view uses (HtmlPreviewSession), so relative references resolve alike.
        string? folder = documentPath is null ? null : DocumentFolderHost.Normalize(Path.GetDirectoryName(documentPath));
        string? host = folder is null ? null : UserContentHost.HostFor(folder);
        Uri? viewUri = host is null ? null : UserContentHost.DocumentUri(documentPath);
        Uri documentUri = viewUri ?? new Uri("https://untitled" + UserContentHost.Suffix + "/document.html");
        var resources = new ExportResources(viewUri is null ? null : folder, documentUri.Host, options);

        bool keepScripts = options.ScriptsEnabled;
        var parser = new HtmlParser(new HtmlParserOptions { IsScripting = keepScripts });
        IHtmlDocument document = await parser.ParseDocumentAsync(text, cancellationToken).ConfigureAwait(false);

        Uri baseUri = BaseOf(document, documentUri);
        int scriptsRemoved = RemoveWhatTheFileMayNotHave(document, keepScripts, resources);
        await EmbedResourcesAsync(document, baseUri, keepScripts, resources, cancellationToken).ConfigureAwait(false);
        AddHead(document, keepScripts);

        string html = keepScripts ? WrapInSandbox(document) : document.ToHtml(HtmlMarkupFormatter.Instance);
        return new HtmlDocumentExportResult(
            html, resources.Embedded, resources.Missing, resources.Problems, resources.RemoteBlocked, scriptsRemoved, keepScripts);
    }

    /// <summary>
    /// The document's base URL as the view sees it: the first <c>&lt;base href&gt;</c> when it stays on the document's own host
    /// (the view's CSP has <c>base-uri 'self'</c>, so any other base is ignored there), else the document URL.
    /// </summary>
    private static Uri BaseOf(IDocument document, Uri documentUri)
    {
        if (document.QuerySelector("base[href]")?.GetAttribute("href") is { } href
            && Uri.TryCreate(documentUri, href.Trim(), out Uri? candidate)
            && candidate.Scheme == Uri.UriSchemeHttps && candidate.IsDefaultPort && candidate.UserInfo.Length == 0
            && string.Equals(candidate.Host, documentUri.Host, StringComparison.OrdinalIgnoreCase))
        {
            return candidate;
        }

        return documentUri;
    }

    /// <summary>Every element, including those inside <c>&lt;template&gt;</c> contents (declarative shadow roots render).</summary>
    private static List<IElement> AllElements(IDocument document)
    {
        var all = new List<IElement>();
        var pending = new Queue<IParentNode>();
        pending.Enqueue(document);
        while (pending.Count > 0)
        {
            foreach (IElement element in pending.Dequeue().QuerySelectorAll("*"))
            {
                all.Add(element);
                if (element is IHtmlTemplateElement template)
                {
                    pending.Enqueue(template.Content);
                }
            }
        }

        return all;
    }

    private static bool IsHtml(IElement element) => element.NamespaceUri == NamespaceNames.HtmlUri;

    private static int RemoveWhatTheFileMayNotHave(IDocument document, bool keepScripts, ExportResources resources)
    {
        int scriptsRemoved = 0;
        foreach (IElement element in AllElements(document))
        {
            string name = element.LocalName;
            if (IsHtml(element) && FrameElements.Contains(name))
            {
                string source = element.GetAttribute(name == "object" ? "data" : "src") ?? string.Empty;
                resources.Omit($"<{name}>{(source.Length == 0 ? string.Empty : " " + ExportResources.Shorten(source.Trim()))}",
                    "frames and embedded objects are not included");
                element.Remove();
                continue;
            }

            if (IsHtml(element) && name == "base")
            {
                element.Remove();
                continue;
            }

            if (IsHtml(element) && name == "meta" && IsMetaToRemove(element))
            {
                element.Remove();
                continue;
            }

            if (IsHtml(element) && name == "link" && !IsStylesheetLink(element) && !IsIconLink(element))
            {
                element.Remove(); // preconnect, prefetch, preload, manifest, alternate...: loads nothing the page shows
                continue;
            }

            if (!keepScripts && name == "script")
            {
                scriptsRemoved++;
                element.Remove();
                continue;
            }

            if (!keepScripts && IsHtml(element) && name == "noscript")
            {
                // The view with scripts off shows noscript content (parsed as markup with IsScripting off): unwrap it.
                element.Replace([.. element.ChildNodes]);
                continue;
            }

            foreach (IAttr attribute in element.Attributes.ToList())
            {
                string attributeName = attribute.LocalName;
                if (!keepScripts && attributeName.StartsWith("on", StringComparison.OrdinalIgnoreCase))
                {
                    element.RemoveAttribute(attribute.NamespaceUri, attribute.LocalName);
                }
                else if (attributeName == "ping" || (UrlAttributes.Contains(attributeName) && IsScriptUrl(attribute.Value)))
                {
                    element.RemoveAttribute(attribute.NamespaceUri, attribute.LocalName);
                }
            }
        }

        return scriptsRemoved;
    }

    private static bool IsMetaToRemove(IElement meta)
    {
        if (meta.HasAttribute("charset"))
        {
            return true;
        }

        string equiv = (meta.GetAttribute("http-equiv") ?? string.Empty).Trim().ToLowerInvariant();
        return equiv is "refresh" or "content-security-policy" or "content-security-policy-report-only" or "content-type" or "set-cookie"
            or "default-style" or "x-dns-prefetch-control";
    }

    private static string[] RelTokens(IElement link) =>
        (link.GetAttribute("rel") ?? string.Empty).ToLowerInvariant().Split([' ', '\t', '\n', '\f', '\r'], StringSplitOptions.RemoveEmptyEntries);

    private static bool IsStylesheetLink(IElement link)
    {
        string[] rel = RelTokens(link);
        return rel.Contains("stylesheet") && !rel.Contains("alternate") && !link.HasAttribute("disabled");
    }

    private static bool IsIconLink(IElement link) => RelTokens(link).Any(t => t is "icon" or "apple-touch-icon");

    /// <summary>A <c>javascript:</c> or <c>vbscript:</c> URL, read as a browser reads it (control characters and tabs ignored).</summary>
    internal static bool IsScriptUrl(string value)
    {
        string compact = new([.. value.Where(c => c > ' ' && c != '\u007f')]);
        return compact.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) || compact.StartsWith("vbscript:", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task EmbedResourcesAsync(
        IDocument document, Uri baseUri, bool keepScripts, ExportResources resources, CancellationToken cancellationToken)
    {
        foreach (IElement element in AllElements(document))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (element.HasAttribute("style"))
            {
                string css = await RewriteCssAsync(element.GetAttribute("style")!, baseUri, resources, 0, [], cancellationToken).ConfigureAwait(false);
                element.SetAttribute("style", css);
            }

            string name = element.LocalName;
            if (!IsHtml(element))
            {
                await EmbedForeignAsync(element, name, baseUri, keepScripts, resources, cancellationToken).ConfigureAwait(false);
                continue;
            }

            switch (name)
            {
                case "link" when IsStylesheetLink(element):
                    await InlineStylesheetAsync(element, baseUri, resources, cancellationToken).ConfigureAwait(false);
                    break;
                case "link":
                    await EmbedAttributeAsync(element, "href", baseUri, ExportResourceKind.Image, resources, cancellationToken).ConfigureAwait(false);
                    if (string.IsNullOrEmpty(element.GetAttribute("href")))
                    {
                        element.Remove();
                    }

                    break;
                case "style":
                    string text = await RewriteCssAsync(element.TextContent, baseUri, resources, 0, [], cancellationToken).ConfigureAwait(false);
                    element.TextContent = ExportCss.ForStyleElement(text);
                    break;
                case "img":
                case "source":
                    // A source belongs to a picture or, with src, to audio or video.
                    ExportResourceKind kind = name == "source" && element.ParentElement?.LocalName is "audio" or "video"
                        ? ExportResourceKind.Media
                        : ExportResourceKind.Image;
                    await EmbedAttributeAsync(element, "src", baseUri, kind, resources, cancellationToken).ConfigureAwait(false);
                    await EmbedSrcSetAsync(element, baseUri, resources, cancellationToken).ConfigureAwait(false);
                    break;
                case "video":
                    await EmbedAttributeAsync(element, "src", baseUri, ExportResourceKind.Media, resources, cancellationToken).ConfigureAwait(false);
                    await EmbedAttributeAsync(element, "poster", baseUri, ExportResourceKind.Image, resources, cancellationToken).ConfigureAwait(false);
                    break;
                case "audio":
                    await EmbedAttributeAsync(element, "src", baseUri, ExportResourceKind.Media, resources, cancellationToken).ConfigureAwait(false);
                    break;
                case "track":
                    await EmbedAttributeAsync(element, "src", baseUri, ExportResourceKind.TextTrack, resources, cancellationToken).ConfigureAwait(false);
                    break;
                case "input" when string.Equals(element.GetAttribute("type")?.Trim(), "image", StringComparison.OrdinalIgnoreCase):
                    await EmbedAttributeAsync(element, "src", baseUri, ExportResourceKind.Image, resources, cancellationToken).ConfigureAwait(false);
                    break;
                case "body" or "table" or "td" or "th" or "tr":
                    await EmbedAttributeAsync(element, "background", baseUri, ExportResourceKind.Image, resources, cancellationToken).ConfigureAwait(false);
                    break;
                case "script" when keepScripts && element.HasAttribute("src"):
                    await EmbedAttributeAsync(element, "src", baseUri, ExportResourceKind.Script, resources, cancellationToken).ConfigureAwait(false);
                    if (string.IsNullOrEmpty(element.GetAttribute("src")))
                    {
                        element.Remove(); // a script whose file is not in the export must not run its inline text instead
                    }

                    break;
                case "a" or "area" when keepScripts:
                    // In the sandboxed frame a followed link replaces the whole page, as a click in the view leaves the view.
                    if (element.GetAttribute("href") is { } href && !href.TrimStart().StartsWith('#'))
                    {
                        element.SetAttribute("target", "_top");
                    }

                    break;
            }
        }
    }

    /// <summary>SVG and MathML elements: images (<c>image</c>, <c>feImage</c>), <c>use</c>, styles and scripts.</summary>
    private static async Task EmbedForeignAsync(
        IElement element, string name, Uri baseUri, bool keepScripts, ExportResources resources, CancellationToken cancellationToken)
    {
        switch (name)
        {
            case "style":
                string text = await RewriteCssAsync(element.TextContent, baseUri, resources, 0, [], cancellationToken).ConfigureAwait(false);
                element.TextContent = text;
                break;
            case "image" or "feImage":
                await EmbedAttributeAsync(element, "href", baseUri, ExportResourceKind.Image, resources, cancellationToken).ConfigureAwait(false);
                await EmbedAttributeAsync(element, "href", baseUri, ExportResourceKind.Image, resources, cancellationToken, NamespaceNames.XLinkUri)
                    .ConfigureAwait(false);
                break;
            case "use":
                foreach (string? ns in new[] { null, NamespaceNames.XLinkUri })
                {
                    if (element.GetAttribute(ns, "href") is { } href && !href.TrimStart().StartsWith('#'))
                    {
                        resources.Omit(ExportResources.Shorten(href.Trim()), "SVG references to other files are not included");
                        element.RemoveAttribute(ns, "href");
                    }
                }

                break;
            case "script" when keepScripts:
                foreach (string? ns in new[] { null, NamespaceNames.XLinkUri })
                {
                    if (element.GetAttribute(ns, "href") is { } href && href.Trim().Length > 0)
                    {
                        resources.Omit(ExportResources.Shorten(href.Trim()), "SVG scripts from other files are not included");
                        element.Remove();
                        break;
                    }
                }

                break;
        }
    }

    private static async Task EmbedAttributeAsync(
        IElement element, string attribute, Uri baseUri, ExportResourceKind kind, ExportResources resources, CancellationToken cancellationToken,
        string? namespaceUri = null)
    {
        if (element.GetAttribute(namespaceUri, attribute) is not { } value)
        {
            return;
        }

        string? replacement = await resources.EmbedAsync(value, baseUri, kind, cancellationToken).ConfigureAwait(false);
        if (replacement is null)
        {
            element.RemoveAttribute(namespaceUri, attribute);
        }
        else if (!ReferenceEquals(replacement, value))
        {
            element.SetAttribute(namespaceUri, namespaceUri is null ? attribute : "xlink:" + attribute, replacement);
        }
    }

    private static async Task EmbedSrcSetAsync(IElement element, Uri baseUri, ExportResources resources, CancellationToken cancellationToken)
    {
        if (element.GetAttribute("srcset") is not { } srcset)
        {
            return;
        }

        var kept = new List<(string, string)>();
        foreach ((string url, string descriptors) in ExportSrcSet.Parse(srcset))
        {
            if (await resources.EmbedAsync(url, baseUri, ExportResourceKind.Image, cancellationToken).ConfigureAwait(false) is { } replacement)
            {
                kept.Add((replacement, descriptors));
            }
        }

        if (kept.Count == 0)
        {
            element.RemoveAttribute("srcset");
        }
        else
        {
            element.SetAttribute("srcset", ExportSrcSet.Format(kept));
        }
    }

    /// <summary>Replaces <c>&lt;link rel=stylesheet&gt;</c> with a <c>&lt;style&gt;</c> holding the file (its imports and URLs embedded), keeping <c>media</c>.</summary>
    private static async Task InlineStylesheetAsync(IElement link, Uri baseUri, ExportResources resources, CancellationToken cancellationToken)
    {
        string href = link.GetAttribute("href") ?? string.Empty;
        if (await resources.LoadStylesheetAsync(href, baseUri, cancellationToken).ConfigureAwait(false) is not { } sheet)
        {
            link.Remove();
            return;
        }

        string css = await RewriteCssAsync(sheet.Css, sheet.Url, resources, 1, [sheet.Url.GetLeftPart(UriPartial.Query)], cancellationToken)
            .ConfigureAwait(false);
        if (!resources.ChargeText(ExportResources.Shorten(sheet.Url.GetLeftPart(UriPartial.Query)), css))
        {
            link.Remove();
            return;
        }

        IElement style = link.Owner!.CreateElement("style");
        if (link.GetAttribute("media") is { } media)
        {
            style.SetAttribute("media", media);
        }

        style.TextContent = ExportCss.ForStyleElement(css);
        link.Replace(style);
    }

    /// <summary>
    /// Rewrites the URLs of <paramref name="css"/> (whose URLs are relative to <paramref name="baseUri"/>): each <c>url()</c>
    /// becomes a <c>data:</c> URL; each <c>@import</c> becomes a <c>data:text/css</c> URL of the imported file, itself rewritten,
    /// so its media, layer and supports conditions keep their meaning. Import cycles and chains deeper than
    /// <see cref="MaxImportDepth"/> are dropped and reported.
    /// </summary>
    private static Task<string> RewriteCssAsync(
        string css, Uri baseUri, ExportResources resources, int depth, IReadOnlyList<string> chain, CancellationToken cancellationToken) =>
        ExportCss.RewriteAsync(css, async (url, isImport) =>
        {
            if (!isImport)
            {
                return await resources.EmbedAsync(url, baseUri, ExportResourceKind.ImageOrFont, cancellationToken).ConfigureAwait(false);
            }

            if (!Uri.TryCreate(baseUri, url.Trim(), out Uri? target))
            {
                resources.Omit(ExportResources.Shorten(url), "not a valid URL");
                return null;
            }

            string key = target.GetLeftPart(UriPartial.Query);
            if (chain.Contains(key) || depth >= MaxImportDepth)
            {
                resources.Omit(ExportResources.Shorten(key), chain.Contains(key) ? "the stylesheet imports itself" : "stylesheet imports nested too deeply");
                return null;
            }

            if (await resources.LoadStylesheetAsync(url, baseUri, cancellationToken).ConfigureAwait(false) is not { } sheet)
            {
                return null;
            }

            string inner = await RewriteCssAsync(sheet.Css, sheet.Url, resources, depth + 1, [.. chain, key], cancellationToken).ConfigureAwait(false);
            string dataUrl = "data:text/css;charset=utf-8;base64," + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(inner));
            return resources.ChargeText(ExportResources.Shorten(key), dataUrl) ? dataUrl : null;
        });

    /// <summary>Puts the charset, the CSP and the referrer policy first in the head, before anything that could load.</summary>
    private static void AddHead(IHtmlDocument document, bool scriptsKept)
    {
        IElement head = document.Head ?? document.DocumentElement.AppendElement(document.CreateElement("head"));
        head.Prepend(CreateHeadMetas(document, scriptsKept));
    }

    private static INode[] CreateHeadMetas(IDocument document, bool scriptsKept)
    {
        IElement charset = document.CreateElement("meta");
        charset.SetAttribute("charset", "utf-8");
        IElement csp = document.CreateElement("meta");
        csp.SetAttribute("http-equiv", "Content-Security-Policy");
        csp.SetAttribute("content", ContentSecurityPolicy(scriptsKept));
        IElement referrer = document.CreateElement("meta");
        referrer.SetAttribute("name", "referrer");
        referrer.SetAttribute("content", "no-referrer");
        return [charset, csp, referrer];
    }

    /// <summary>
    /// The file for a page whose scripts are kept: a small page holding the exported page in a sandboxed <c>srcdoc</c> frame
    /// (<see cref="FrameSandbox"/>) that fills the window. The frame's document inherits the outer CSP and has its own copy.
    /// </summary>
    private static string WrapInSandbox(IHtmlDocument page)
    {
        string inner = page.ToHtml(HtmlMarkupFormatter.Instance);
        var parser = new HtmlParser();
        IHtmlDocument outer = parser.ParseDocument("<!DOCTYPE html><html><head></head><body></body></html>");
        foreach (string attribute in new[] { "lang", "dir" })
        {
            if (page.DocumentElement.GetAttribute(attribute) is { } value)
            {
                outer.DocumentElement.SetAttribute(attribute, value);
            }
        }

        IElement head = outer.Head!;
        head.Append(CreateHeadMetas(outer, scriptsKept: true));
        IElement viewport = outer.CreateElement("meta");
        viewport.SetAttribute("name", "viewport");
        viewport.SetAttribute("content", "width=device-width, initial-scale=1");
        IElement title = outer.CreateElement("title");
        title.TextContent = page.Title ?? string.Empty;
        IElement style = outer.CreateElement("style");
        style.TextContent = "html,body{margin:0;padding:0;height:100%;overflow:hidden}iframe{display:block;border:0;width:100%;height:100%}";
        head.Append(viewport, title, style);

        IElement frame = outer.CreateElement("iframe");
        frame.SetAttribute("title", string.IsNullOrWhiteSpace(page.Title) ? "Exported page" : page.Title);
        frame.SetAttribute("sandbox", FrameSandbox);
        frame.SetAttribute("srcdoc", inner);
        outer.Body!.AppendChild(frame);
        return outer.ToHtml(HtmlMarkupFormatter.Instance);
    }
}
