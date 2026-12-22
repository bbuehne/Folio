using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Folio.Core.Bridge.Protocol;
using Folio.Core.IO;
using Folio.Core.Preview;

namespace Folio.Core.Export;

/// <summary>Where the images of a copied selection may come from: the view's own rules (ADR 0233, 0234; 0401 for HTML).</summary>
/// <param name="Folder">The document's folder, or null (untitled, or a folder that cannot be served).</param>
/// <param name="Host">The folder's host: <c>doc-&lt;hash&gt;.folio.invalid</c> for the Markdown preview, or the isolated HTML view's
/// <c>&lt;hash&gt;.folio-user.invalid</c> when <paramref name="UserContent"/>; null when there is none.</param>
/// <param name="RemoteAllowed">True when the view may load remote images for this document.</param>
/// <param name="UserContent">True for a selection of the isolated HTML view (folio-u6y.8, ADR 0623): a folder image is then
/// resolved with that view's rules (<see cref="UserContentFiles.Resolve"/>, which also refuses names starting with a dot) and
/// must still be an image type.</param>
public sealed record RichClipboardSources(string? Folder, string? Host, bool RemoteAllowed, bool UserContent = false);

/// <summary>What goes on the clipboard for one copy (folio-u6y.3, ADR 0620 to 0622).</summary>
/// <param name="CfHtml">The "HTML Format" block (<see cref="Export.CfHtml"/>), UTF-8 bytes with exact offsets.</param>
/// <param name="Html">The fragment inside it, images resolved.</param>
/// <param name="Rtf">The RTF document, pictures embedded; null when the page sent none (or none that is RTF).</param>
/// <param name="Text">The plain text, CRLF line ends.</param>
/// <param name="ImagesLinked">Images in the HTML as a <c>file:</c> URL of the document folder or an allowed remote URL.</param>
/// <param name="ImagesEmbedded">Pictures in the RTF.</param>
/// <param name="ImagesMissing">Images shown as their alt text in the HTML (not found, refused).</param>
/// <param name="Problems">One line per image that is not fully on the clipboard, and per formula or diagram copied as its
/// source though the page offered it as a picture: what and why.</param>
/// <param name="BlocksPictured">Formulas, diagrams, charts and maps put as pictures in the HTML and the RTF (folio-u6y.6).</param>
/// <param name="BlocksAsSource">Of those the page offered as pictures, the ones copied as their source instead.</param>
public sealed record RichClipboardContent(
    byte[] CfHtml,
    string Html,
    string? Rtf,
    string Text,
    int ImagesLinked,
    int ImagesEmbedded,
    int ImagesMissing,
    IReadOnlyList<string> Problems,
    int BlocksPictured = 0,
    int BlocksAsSource = 0);

/// <summary>
/// The host's half of Copy as Rich Text (folio-u6y.3, ADR 0622): the page's selection (<c>clipboard.richSelection</c>) has
/// a token for each image the preview shows; here each one is decided again under the document's current rules, never on
/// the page's word:
/// <list type="bullet">
/// <item>an image of the document's folder, only through <see cref="DocumentFolderFiles.Resolve"/>: in the HTML its
/// <c>file:</c> URL (Word and Outlook read it when pasting), in the RTF the picture itself when it is PNG or JPEG and the
/// copy's picture budget (<see cref="MaxRtfImageBytes"/>) allows;</item>
/// <item>a remote image, only when remote content is allowed: its https URL in the HTML (the program pasting into loads
/// it, as from a browser copy); nothing is fetched for the RTF, which shows the alt text;</item>
/// <item>anything else, a malformed or repeated token, or a token not exactly once in the HTML: the alt text in brackets.
/// Every token left over is removed from both forms.</item>
/// </list>
/// Formulas, diagrams, charts and maps the page offered as pictures (folio-u6y.6, ADR 0621 amendment; <c>blocks</c>, tokens
/// <c>folio-block-picture-&lt;nonce&gt;-&lt;n&gt;</c>) get the PNG the shell cut from a capture of the page: in the HTML an
/// <c>img</c> with a <c>data:</c> URL and the source as its alt text, in the RTF a <c>\pngblip</c> picture, both at the size the
/// page gave (100 % content zoom), within <see cref="BlockPictureLimits"/>. A block without a usable picture gets its source
/// as code, as before pictures existed. The plain text always has the source.
/// Pure but for reading folder images.
/// </summary>
public static partial class RichClipboard
{
    /// <summary>The code font of the page's clipboard HTML (clean.ts), for a block copied as its source.</summary>
    private const string MonoStyle = "font-family:Consolas,'Courier New',monospace";

    /// <summary>The page's style of a code block on the clipboard (clean.ts).</summary>
    private const string PreStyle = MonoStyle + ";font-size:10pt;background:#f6f8fa;padding:8px;white-space:pre-wrap";

    private const string BlockTokenPrefix = "folio-block-picture-";

    [GeneratedRegex("^folio-block-picture-[0-9a-f]{32}-[0-9]{1,6}$", RegexOptions.CultureInvariant)]
    private static partial Regex BlockTokenShape();

    [GeneratedRegex("\\{\\\\\\*\\\\folioblock [^}]*\\}", RegexOptions.CultureInvariant)]
    private static partial Regex AnyRtfBlock();

    private const string LimitReached = "the copy's picture size limit was reached";

    /// <summary>The most picture bytes one copy puts in the RTF (before hex, which doubles them; a picture used twice counts twice).</summary>
    public const long MaxRtfImageBytes = 32L * 1024 * 1024;

    /// <summary>The widest a picture is placed in the RTF, in twips (6.5 in, a Letter page between 1 in margins).</summary>
    public const int MaxPictureWidthTwips = 9360;

    /// <summary>Twips per CSS pixel (1/96 in).</summary>
    private const int TwipsPerPixel = 15;

    [GeneratedRegex("^folio-export-image-[0-9a-f]{32}-[0-9]{1,6}$", RegexOptions.CultureInvariant)]
    private static partial Regex TokenShape();

    [GeneratedRegex("\\{\\\\\\*\\\\folioimage [^}]*\\}", RegexOptions.CultureInvariant)]
    private static partial Regex AnyRtfImage();

    [GeneratedRegex("\\r\\n|\\r|\\n", RegexOptions.CultureInvariant)]
    private static partial Regex LineBreak();

    /// <summary>Resolves the images of <paramref name="selection"/> and builds every clipboard form. Reads folder images.</summary>
    /// <param name="selection">The page's answer; must not be empty.</param>
    /// <param name="sources">The document's image rules now.</param>
    /// <param name="sourceUrl">The document's own location for CF_HTML's <c>SourceURL</c>, or null.</param>
    /// <param name="cancellationToken">Cancels the image reads.</param>
    /// <exception cref="ArgumentException">The selection is empty, or its HTML contains CF_HTML marker comments.</exception>
    public static Task<RichClipboardContent> BuildAsync(
        ClipboardRichSelectionResult selection,
        RichClipboardSources sources,
        Uri? sourceUrl = null,
        CancellationToken cancellationToken = default) =>
        BuildAsync(selection, sources, sourceUrl, (IReadOnlyList<BlockPicture?>?)null, cancellationToken);

    /// <summary>
    /// As <see cref="BuildAsync(ClipboardRichSelectionResult, RichClipboardSources, Uri?, CancellationToken)"/>, with the
    /// pictures of the page's <c>blocks</c> (folio-u6y.6): <paramref name="blockPictures"/>[i] is the PNG of block i, or null
    /// when it was not captured. Null (or a short list) copies the remaining blocks as their source.
    /// </summary>
    /// <exception cref="ArgumentException">The selection is empty, or its HTML contains CF_HTML marker comments.</exception>
    public static Task<RichClipboardContent> BuildAsync(
        ClipboardRichSelectionResult selection,
        RichClipboardSources sources,
        Uri? sourceUrl,
        IReadOnlyList<byte[]?>? blockPictures,
        CancellationToken cancellationToken = default) =>
        BuildAsync(selection, sources, sourceUrl, blockPictures?.Select(static png => png is null ? null : new BlockPicture(png)).ToList(), cancellationToken);

    /// <summary>
    /// As <see cref="BuildAsync(ClipboardRichSelectionResult, RichClipboardSources, Uri?, IReadOnlyList{byte[]?}?, CancellationToken)"/>,
    /// with each picture's paste size when it has its own (folio-5ct: a block drawn on the capture surface is pasted at the size
    /// the surface drew it, the page gave none).
    /// </summary>
    /// <exception cref="ArgumentException">The selection is empty, or its HTML contains CF_HTML marker comments.</exception>
    public static async Task<RichClipboardContent> BuildAsync(
        ClipboardRichSelectionResult selection,
        RichClipboardSources sources,
        Uri? sourceUrl,
        IReadOnlyList<BlockPicture?>? blockPictures,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(sources);
        if (selection.Empty)
        {
            throw new ArgumentException("The selection is empty.", nameof(selection));
        }

        string html = selection.Html ?? string.Empty;
        string? rtf = IsRtfDocument(selection.Rtf) ? selection.Rtf : null;
        var problems = new List<string>();
        var htmlReplacements = new Dictionary<string, string?>(StringComparer.Ordinal);
        var rtfReplacements = new Dictionary<string, string>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pictures = new Dictionary<string, (byte[]? Bytes, string? Problem)>(StringComparer.Ordinal);
        long budget = MaxRtfImageBytes;
        int linked = 0;
        int embedded = 0;
        int missing = 0;

        foreach (RichClipboardImage image in selection.Images ?? [])
        {
            cancellationToken.ThrowIfCancellationRequested();
            string token = image.Token ?? string.Empty;
            string url = image.Url ?? string.Empty;
            string altText = image.Alt ?? string.Empty;
            if (!TokenShape().IsMatch(token) || !seen.Add(token) || Occurrences(html, $"src=\"{token}\"") != 1)
            {
                missing++;
                problems.Add($"{Shorten(url)}: the page's image reference was not valid");
                continue;
            }

            string alt = altText.Length == 0 ? string.Empty : $"[{altText}]";
            ImageSource source = Classify(url, sources);
            switch (source.Kind)
            {
                case ImageKind.Folder:
                    htmlReplacements[token] = source.FileUrl;
                    linked++;
                    if (rtf is null)
                    {
                        break;
                    }

                    if (!pictures.TryGetValue(source.Path!, out (byte[]? Bytes, string? Problem) picture))
                    {
                        picture = await ReadPictureAsync(source.Path!, budget, cancellationToken).ConfigureAwait(false);
                        pictures[source.Path!] = picture;
                    }
                    else if (picture.Bytes?.LongLength > budget)
                    {
                        picture = (null, LimitReached); // it fitted before; the RTF would hold it once more
                    }

                    if (picture.Bytes is { } bytes && Picture(bytes, image.Width, image.Height) is { } group)
                    {
                        budget -= bytes.LongLength; // every use: RTF cannot refer to a picture it already has
                        rtfReplacements[token] = group;
                        embedded++;
                    }
                    else
                    {
                        rtfReplacements[token] = EscapeRtf(alt);
                        problems.Add($"{Shorten(url)}: not embedded in the RTF ({picture.Problem ?? "not a PNG or JPEG image"})");
                    }

                    break;
                case ImageKind.Remote:
                    htmlReplacements[token] = url;
                    linked++;
                    rtfReplacements[token] = EscapeRtf(alt);
                    break;
                default:
                    htmlReplacements[token] = null;
                    rtfReplacements[token] = EscapeRtf(alt);
                    missing++;
                    problems.Add($"{Shorten(url)}: {source.Problem}");
                    break;
            }
        }

        (Dictionary<string, string> blockHtml, Dictionary<string, string> blockRtf, int pictured, int asSource) =
            ResolveBlocks(selection.Blocks ?? [], html, blockPictures, problems);
        string resolvedHtml = ReplaceHtmlImages(html, htmlReplacements, blockHtml);
        string? resolvedRtf = rtf is null ? null : AnyRtfImage().Replace(rtf, m =>
        {
            string token = m.Value["{\\*\\folioimage ".Length..^1];
            return rtfReplacements.TryGetValue(token, out string? value) ? value : string.Empty;
        });
        resolvedRtf = resolvedRtf is null ? null : AnyRtfBlock().Replace(resolvedRtf, m =>
        {
            string token = m.Value["{\\*\\folioblock ".Length..^1];
            return blockRtf.TryGetValue(token, out string? value) ? value : string.Empty;
        });

        string text = LineBreak().Replace(selection.Text ?? string.Empty, "\r\n");
        return new RichClipboardContent(
            Export.CfHtml.Build(resolvedHtml, sourceUrl), resolvedHtml, resolvedRtf, text, linked, embedded, missing, problems, pictured, asSource);
    }

    /// <summary>
    /// Decides each block of the page: its picture when there is a valid PNG within the caps, else its source as code. Returns
    /// the replacement of each valid token's whole <c>img</c> tag in the HTML and of its group in the RTF.
    /// </summary>
    private static (Dictionary<string, string> Html, Dictionary<string, string> Rtf, int Pictured, int AsSource) ResolveBlocks(
        IReadOnlyList<RichClipboardBlock> blocks, string html, IReadOnlyList<BlockPicture?>? pictures, List<string> problems)
    {
        var htmlParts = new Dictionary<string, string>(StringComparer.Ordinal);
        var rtfParts = new Dictionary<string, string>(StringComparer.Ordinal);
        long budget = BlockPictureLimits.MaxTotalPngBytes;
        int pictured = 0;
        int asSource = 0;
        for (int i = 0; i < blocks.Count; i++)
        {
            RichClipboardBlock block = blocks[i];
            string token = block.Token ?? string.Empty;
            string kind = string.IsNullOrEmpty(block.Kind) ? "block" : block.Kind;
            if (!BlockTokenShape().IsMatch(token) || htmlParts.ContainsKey(token) || Occurrences(html, $"src=\"{token}\"") != 1)
            {
                problems.Add($"{kind}: the page's picture reference was not valid");
                continue;
            }

            string source = block.Source ?? string.Empty;
            BlockPicture? picture = pictures is not null && i < pictures.Count ? pictures[i] : null;
            byte[]? png = picture?.Png;
            string? problem = png switch
            {
                null => "not captured (the capture surface could not draw it, or the capture failed)",
                _ when !BlockPictureLimits.IsPng(png) => "the capture was not a PNG image",
                _ when png.Length > BlockPictureLimits.MaxPngBytes => "the picture is over the size limit",
                _ when png.LongLength > budget => LimitReached,
                _ => null,
            };
            // The picture's own size (drawn on the capture surface) or the page's (cut from it); else the PNG's pixels.
            (long? width, long? height) = (picture?.PasteWidth ?? block.PasteWidth, picture?.PasteHeight ?? block.PasteHeight) is ({ } w, { } h)
                ? (Math.Clamp(w, 1, 10_000), Math.Clamp(h, 1, 10_000))
                : ((long?)null, (long?)null);
            if (problem is null && png is not null && Picture(png, width, height) is { } group)
            {
                budget -= png.LongLength;
                string style = block.Display ? string.Empty : " style=\"vertical-align:middle\"";
                string alt = EscapeText(source).Replace("\"", "&quot;", StringComparison.Ordinal);
                string size = width is { } sw && height is { } sh ? string.Create(CultureInfo.InvariantCulture, $" width=\"{sw}\" height=\"{sh}\"") : string.Empty;
                htmlParts[token] = string.Create(
                    CultureInfo.InvariantCulture,
                    $"<img src=\"data:image/png;base64,{Convert.ToBase64String(png)}\" alt=\"{alt}\"{size}{style}>");
                rtfParts[token] = group;
                pictured++;
                continue;
            }

            problems.Add($"{kind}: copied as its source ({problem ?? "the picture could not be read"})");
            htmlParts[token] = block.Display
                ? $"<pre style=\"{PreStyle}\"><code>{EscapeText(source)}</code></pre>"
                : $"<code style=\"{MonoStyle}\">{EscapeText(source)}</code>";
            rtfParts[token] = SourceRtf(source);
            asSource++;
        }

        return (htmlParts, rtfParts, pictured, asSource);
    }

    /// <summary>A block's source in the RTF: code font, one <c>\line</c> per line break, tabs as four spaces.</summary>
    private static string SourceRtf(string source)
    {
        IEnumerable<string> lines = LineBreak().Split(source.TrimEnd('\r', '\n')).Select(l => EscapeRtf(l.Replace("\t", "    ", StringComparison.Ordinal)));
        return $"{{\\f1\\fs20 {string.Join("\\line ", lines)}}}";
    }

    private static string EscapeText(string value) =>
        value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);

    private enum ImageKind
    {
        Refused,
        Folder,
        Remote,
    }

    private sealed record ImageSource(ImageKind Kind, string? Path = null, string? FileUrl = null, string? Problem = null);

    private static ImageSource Classify(string url, RichClipboardSources sources)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            return new ImageSource(ImageKind.Refused, Problem: "not an absolute URL");
        }

        if (sources is { Folder: { } folder, Host: { } host } && uri.Scheme == Uri.UriSchemeHttps && string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase))
        {
            DocumentFileResult file = sources.UserContent ? UserContentFiles.Resolve(folder, host, url) : DocumentFolderFiles.Resolve(folder, host, url);
            if (!file.IsServed)
            {
                return new ImageSource(ImageKind.Refused, Problem: file.Problem == DocumentFileProblem.NotFound ? "file not found" : file.Reason ?? "refused");
            }

            if (sources.UserContent && !(file.ContentType ?? string.Empty).StartsWith("image/", StringComparison.Ordinal))
            {
                return new ImageSource(ImageKind.Refused, Problem: "not an image file");
            }

            return new ImageSource(ImageKind.Folder, file.Path, new Uri(file.Path!).AbsoluteUri);
        }

        if (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        {
            string hostName = uri.IdnHost.TrimEnd('.');
            if (hostName.EndsWith(".invalid", StringComparison.OrdinalIgnoreCase) || hostName.Equals("invalid", StringComparison.OrdinalIgnoreCase))
            {
                return new ImageSource(ImageKind.Refused, Problem: "not a URL the preview loads");
            }

            return sources.RemoteAllowed && uri.UserInfo.Length == 0
                ? new ImageSource(ImageKind.Remote)
                : new ImageSource(ImageKind.Refused, Problem: "remote content is blocked for this document");
        }

        return new ImageSource(ImageKind.Refused, Problem: "not a URL the preview loads");
    }

    private static async Task<(byte[]? Bytes, string? Problem)> ReadPictureAsync(string path, long budget, CancellationToken cancellationToken)
    {
        try
        {
            long length = new FileInfo(path).Length;
            if (length > budget)
            {
                return (null, LimitReached);
            }

            // Shared with writers and deleters, closed before it returns (ADR 0813, 0375); one byte past the budget shows growth.
            byte[] bytes = await SharedFile.ReadUpToAsync(path, budget + 1, cancellationToken).ConfigureAwait(false);
            return bytes.LongLength > budget ? (null, LimitReached)
                : ImageSize(bytes) is null ? (null, "not a PNG or JPEG image") // not kept: nothing of it is written
                : (bytes, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (null, $"could not be read ({e.GetType().Name})");
        }
    }

    /// <summary>
    /// The RTF picture group for a PNG or JPEG (<c>\pngblip</c>, <c>\jpegblip</c>), sized to the preview's drawing when known
    /// (<paramref name="width"/> by <paramref name="height"/> CSS pixels), else to the image's own pixels, and never wider than
    /// <see cref="MaxPictureWidthTwips"/>. Null for any other format or an image whose size cannot be read.
    /// </summary>
    public static string? Picture(ReadOnlySpan<byte> bytes, long? width = null, long? height = null)
    {
        if (ImageSize(bytes) is not { } size)
        {
            return null;
        }

        long goalWidth = (width is > 0 and <= 100_000 && height is > 0 and <= 100_000 ? width.Value : size.Width) * TwipsPerPixel;
        long goalHeight = (width is > 0 and <= 100_000 && height is > 0 and <= 100_000 ? height.Value : size.Height) * TwipsPerPixel;
        if (goalWidth > MaxPictureWidthTwips)
        {
            goalHeight = Math.Max(1, goalHeight * MaxPictureWidthTwips / goalWidth);
            goalWidth = MaxPictureWidthTwips;
        }

        // RTF numbers are 16-bit in older readers: keep the goal within 32767 twips.
        if (goalHeight > short.MaxValue)
        {
            goalWidth = Math.Max(1, goalWidth * short.MaxValue / goalHeight);
            goalHeight = short.MaxValue;
        }

        string hex = Convert.ToHexString(bytes);
        var group = new StringBuilder(hex.Length + (hex.Length / 128) + 128);
        group.Append(CultureInfo.InvariantCulture, $"{{\\pict\\{size.Blip}\\picw{size.Width}\\pich{size.Height}\\picwgoal{goalWidth}\\pichgoal{goalHeight}\n");
        for (int at = 0; at < hex.Length; at += 128)
        {
            group.Append(hex, at, Math.Min(128, hex.Length - at)).Append('\n');
        }

        return group.Append('}').ToString();
    }

    private readonly record struct PictureSize(string Blip, int Width, int Height);

    private static PictureSize? ImageSize(ReadOnlySpan<byte> b)
    {
        // PNG: signature, then the IHDR chunk (length, "IHDR", width, height; big-endian).
        if (b.Length >= 24 && b[..8].SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) && b[12..16].SequenceEqual("IHDR"u8))
        {
            int w = (b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19];
            int h = (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23];
            return w > 0 && h > 0 ? new PictureSize("pngblip", w, h) : null;
        }

        // JPEG: walk the markers to the first start-of-frame (SOF0-SOF15 but DHT C4, JPG C8, DAC CC).
        if (b.Length >= 4 && b[0] == 0xFF && b[1] == 0xD8)
        {
            int at = 2;
            while (at + 9 < b.Length)
            {
                if (b[at] != 0xFF)
                {
                    return null;
                }

                byte marker = b[at + 1];
                if (marker == 0xFF)
                {
                    at++;
                    continue;
                }

                if (marker is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7))
                {
                    at += 2;
                    continue;
                }

                int segment = (b[at + 2] << 8) | b[at + 3];
                if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                {
                    int h = (b[at + 5] << 8) | b[at + 6];
                    int w = (b[at + 7] << 8) | b[at + 8];
                    return w > 0 && h > 0 ? new PictureSize("jpegblip", w, h) : null;
                }

                if (marker == 0xDA || segment < 2)
                {
                    return null;
                }

                at += 2 + segment;
            }
        }

        return null;
    }

    /// <summary>Escapes text for RTF: <c>\</c>, <c>{</c>, <c>}</c> escaped, non-ASCII as <c>\uN?</c>, control characters dropped.</summary>
    public static string EscapeRtf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c is '\\' or '{' or '}')
            {
                builder.Append('\\').Append(c);
            }
            else if (c < ' ' || c == '\x7f')
            {
                continue;
            }
            else if (c < 0x80)
            {
                builder.Append(c);
            }
            else
            {
                builder.Append(CultureInfo.InvariantCulture, $"\\u{(short)c}?");
            }
        }

        return builder.ToString();
    }

    private static bool IsRtfDocument(string? rtf) =>
        rtf is { Length: > 7 } && rtf.StartsWith("{\\rtf1", StringComparison.Ordinal) && rtf.TrimEnd().EndsWith('}');

    /// <summary>
    /// Puts each image's resolved URL in place of its token, or (null) replaces the whole <c>img</c> tag with its alt text in
    /// brackets. A token image not in <paramref name="replacements"/> (unlisted) is replaced the same way. A block picture
    /// token's whole <c>img</c> tag becomes its entry in <paramref name="blocks"/> (picture or source), or its alt text when unlisted.
    /// </summary>
    private static string ReplaceHtmlImages(string html, Dictionary<string, string?> replacements, Dictionary<string, string> blocks)
    {
        // The fragment is a DOM serialization: text escapes '<', attribute values are double-quoted with '"' escaped, so
        // every '<' outside a quoted value starts a tag or a comment.
        var builder = new StringBuilder(html.Length);
        int at = 0;
        int scan = 0;
        while (scan < html.Length)
        {
            int open = html.IndexOf('<', scan);
            if (open < 0)
            {
                break;
            }

            if (string.CompareOrdinal(html, open, "<!--", 0, 4) == 0)
            {
                int close = html.IndexOf("-->", open + 4, StringComparison.Ordinal);
                scan = close < 0 ? html.Length : close + 3;
                continue;
            }

            int tagEnd = TagEnd(html, open);
            if (tagEnd < 0)
            {
                break;
            }

            scan = tagEnd;
            string tag = html[open..tagEnd];
            if (!tag.StartsWith("<img", StringComparison.OrdinalIgnoreCase) || tag.Length < 5 || !(char.IsWhiteSpace(tag[4]) || tag[4] is '>' or '/'))
            {
                continue;
            }

            Dictionary<string, (int Start, int End)> attributes = Attributes(tag);
            if (!attributes.TryGetValue("src", out (int Start, int End) src))
            {
                continue;
            }

            bool isBlock = string.CompareOrdinal(tag, src.Start, BlockTokenPrefix, 0, BlockTokenPrefix.Length) == 0;
            if (!isBlock && string.CompareOrdinal(tag, src.Start, "folio-export-image-", 0, 19) != 0)
            {
                continue;
            }

            string token = tag[src.Start..src.End];
            builder.Append(html, at, open - at);
            if (isBlock && blocks.TryGetValue(token, out string? part))
            {
                builder.Append(part);
            }
            else if (!isBlock && replacements.TryGetValue(token, out string? url) && url is not null)
            {
                builder.Append(tag, 0, src.Start).Append(EscapeAttribute(url)).Append(tag, src.End, tag.Length - src.End);
            }
            else
            {
                builder.Append(attributes.TryGetValue("alt", out (int Start, int End) alt) ? AltText(tag[alt.Start..alt.End]) : string.Empty);
            }

            at = tagEnd;
        }

        builder.Append(html, at, html.Length - at);
        return builder.ToString();
    }

    /// <summary>The attributes of a serialized start tag: lowercase name to the span of its (quoted) value inside <paramref name="tag"/>.</summary>
    private static Dictionary<string, (int Start, int End)> Attributes(string tag)
    {
        var result = new Dictionary<string, (int Start, int End)>(StringComparer.OrdinalIgnoreCase);
        int i = 1;
        while (i < tag.Length && !char.IsWhiteSpace(tag[i]) && tag[i] is not ('>' or '/'))
        {
            i++; // the tag name
        }

        while (i < tag.Length)
        {
            while (i < tag.Length && (char.IsWhiteSpace(tag[i]) || tag[i] == '/'))
            {
                i++;
            }

            if (i >= tag.Length || tag[i] == '>')
            {
                break;
            }

            int nameStart = i;
            while (i < tag.Length && !char.IsWhiteSpace(tag[i]) && tag[i] is not ('=' or '>' or '/'))
            {
                i++;
            }

            string name = tag[nameStart..i];
            if (i < tag.Length && tag[i] == '=' && i + 1 < tag.Length && tag[i + 1] == '"')
            {
                int valueStart = i + 2;
                int valueEnd = tag.IndexOf('"', valueStart);
                if (valueEnd < 0)
                {
                    break;
                }

                result.TryAdd(name, (valueStart, valueEnd));
                i = valueEnd + 1;
            }
            else if (i < tag.Length && tag[i] == '=')
            {
                // Unquoted value (not produced by a DOM serializer): skip it.
                while (i < tag.Length && !char.IsWhiteSpace(tag[i]) && tag[i] != '>')
                {
                    i++;
                }
            }
        }

        return result;
    }

    /// <summary>The index just past the <c>&gt;</c> closing the tag that starts at <paramref name="start"/> (double-quoted values may hold <c>&gt;</c>).</summary>
    private static int TagEnd(string html, int start)
    {
        bool quoted = false;
        for (int i = start; i < html.Length; i++)
        {
            if (html[i] == '"')
            {
                quoted = !quoted;
            }
            else if (html[i] == '>' && !quoted)
            {
                return i + 1;
            }
        }

        return -1;
    }

    /// <summary>A serialized <c>alt</c> value (HTML-escaped as an attribute value) as bracketed text.</summary>
    private static string AltText(string value)
    {
        // An attribute value as serialized escapes & and " but not < and >: escape those for text.
        value = value.Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
        return value.Length == 0 ? string.Empty : $"[{value}]";
    }

    private static string EscapeAttribute(string value) =>
        value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);

    private static int Occurrences(string text, string value)
    {
        int count = 0;
        for (int i = text.IndexOf(value, StringComparison.Ordinal); i >= 0; i = text.IndexOf(value, i + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static string Shorten(string url) => url.Length > 300 ? url[..300] + "..." : url;
}
