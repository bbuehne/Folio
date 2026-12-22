using System.Text;
using System.Text.RegularExpressions;
using Folio.Core.Bridge.Protocol;
using Folio.Core.IO;
using Folio.Core.Net;
using Folio.Core.Preview;

namespace Folio.Core.Export;

/// <summary>Where the images of an export may come from: the same rules as the document's preview (ADR 0233, 0234, 0407).</summary>
/// <param name="Folder">The document's folder, or null (untitled, or a folder that cannot be served).</param>
/// <param name="Host">The folder's <c>doc-&lt;hash&gt;.folio.invalid</c> host, or null.</param>
/// <param name="RemoteAllowed">True when the preview may load remote images for this document.</param>
/// <param name="FetchRemote">The host's remote image fetcher (<see cref="RemoteResourceProxy.FetchAsync"/> with
/// <see cref="RemoteProxyOptions.Images"/>); null: no remote image is embedded.</param>
public sealed record HtmlExportImageSources(
    string? Folder,
    string? Host,
    bool RemoteAllowed,
    Func<RemoteFetchRequest, CancellationToken, Task<RemoteFetchResponse>>? FetchRemote);

/// <summary>The exported file with its images in place.</summary>
/// <param name="Html">The file's text: every token replaced, by a <c>data:</c> URL or (not embedded) by an empty <c>src</c>.</param>
/// <param name="Embedded">Images now in the file.</param>
/// <param name="Missing">Images the page listed that are not in the file (missing, refused, failed, too large); their alt text shows.</param>
/// <param name="Problems">One line per missing image (URL and reason), for the log and the message.</param>
public sealed record HtmlExportImagesResult(string Html, int Embedded, int Missing, IReadOnlyList<string> Problems);

/// <summary>
/// The host's half of the self-contained HTML export (folio-u6y.2, ADR 0601): the page never reads image bytes. Each image
/// the preview would load is a token in the page's file (<c>src="folio-export-image-&lt;nonce&gt;-&lt;n&gt;"</c>); here each
/// one is read again under the document's current rules and replaced with a <c>data:</c> URL:
/// <list type="bullet">
/// <item>an image of the document's folder only through <see cref="DocumentFolderFiles.Resolve"/> (the preview's own
/// containment, type and size rules);</item>
/// <item>a remote image only when remote content is allowed, only through the host's fetcher (public addresses only), only
/// a 200 answer with an <c>image/*</c> type;</item>
/// <item>nothing else: any other URL, a malformed or repeated token, or a token that is not exactly once in the file as an
/// <c>src</c> value is not embedded. Every token left over is removed, so the file never refers to one.</item>
/// </list>
/// The same URL is read once. The embedded total is capped at <see cref="MaxTotalBytes"/>, each use of an image counted (the
/// file holds its data each time); images past it are left out.
/// </summary>
public static partial class HtmlExportImages
{
    /// <summary>The most image bytes one export embeds (before base64; an image used twice counts twice).</summary>
    public const long MaxTotalBytes = 256L * 1024 * 1024;

    private const string LimitReached = "the export's image size limit was reached";

    /// <summary>The token shape the page writes (<c>src/export/assemble.ts</c>).</summary>
    [GeneratedRegex("^folio-export-image-[0-9a-f]{32}-[0-9]{1,6}$", RegexOptions.CultureInvariant)]
    private static partial Regex TokenShape();

    /// <summary>Any token in an <c>src</c> attribute, for the final sweep.</summary>
    [GeneratedRegex("src=\"folio-export-image-[^\"]*\"", RegexOptions.CultureInvariant)]
    private static partial Regex AnyTokenSource();

    /// <summary>Replaces the tokens of <paramref name="html"/> with the images of <paramref name="images"/>. Reads files and the network.</summary>
    public static Task<HtmlExportImagesResult> EmbedAsync(
        string html,
        IReadOnlyList<ExportImage> images,
        HtmlExportImageSources sources,
        CancellationToken cancellationToken = default) =>
        EmbedAsync(html, images, sources, MaxTotalBytes, cancellationToken);

    /// <summary>As the public overload, with the limit given (tests).</summary>
    internal static async Task<HtmlExportImagesResult> EmbedAsync(
        string html,
        IReadOnlyList<ExportImage> images,
        HtmlExportImageSources sources,
        long maxTotalBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(sources);

        var problems = new List<string>();
        var replacements = new Dictionary<string, string>(StringComparer.Ordinal);
        var cache = new Dictionary<string, (string? DataUrl, string? Problem, long Bytes)>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        long total = 0;
        int embedded = 0;
        int missing = 0;

        foreach (ExportImage image in images)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string token = image.Token ?? string.Empty;
            string url = image.Url ?? string.Empty;
            if (!TokenShape().IsMatch(token) || !seen.Add(token) || Occurrences(html, $"src=\"{token}\"") != 1)
            {
                missing++;
                problems.Add($"{Shorten(url)}: the page's image reference was not valid");
                continue;
            }

            if (!cache.TryGetValue(url, out (string? DataUrl, string? Problem, long Bytes) entry))
            {
                entry = await ReadAsync(url, sources, maxTotalBytes - total, cancellationToken).ConfigureAwait(false);
                cache[url] = entry;
            }
            else if (entry.DataUrl is not null && entry.Bytes > maxTotalBytes - total)
            {
                entry = (null, LimitReached, 0); // it fitted before; the file would hold it once more
            }

            if (entry.DataUrl is { } value)
            {
                total += entry.Bytes; // every use: the file has the picture's data each time
                replacements[token] = value;
                embedded++;
            }
            else
            {
                missing++;
                problems.Add($"{Shorten(url)}: {entry.Problem}");
            }
        }

        var builder = new StringBuilder(html.Length + replacements.Values.Sum(v => v.Length));
        int at = 0;
        foreach (Match match in AnyTokenSource().Matches(html))
        {
            builder.Append(html, at, match.Index - at);
            string token = match.Value["src=\"".Length..^1];
            builder.Append("src=\"").Append(replacements.TryGetValue(token, out string? value) ? value : string.Empty).Append('"');
            at = match.Index + match.Length;
        }

        builder.Append(html, at, html.Length - at);
        return new HtmlExportImagesResult(builder.ToString(), embedded, missing, problems);
    }

    private static async Task<(string? DataUrl, string? Problem, long Bytes)> ReadAsync(
        string url, HtmlExportImageSources sources, long budget, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            return (null, "not an absolute URL", 0);
        }

        byte[] bytes;
        string type;
        if (sources is { Folder: { } folder, Host: { } host } && uri.Scheme == Uri.UriSchemeHttps && string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase))
        {
            DocumentFileResult file = DocumentFolderFiles.Resolve(folder, host, url);
            if (!file.IsServed)
            {
                return (null, file.Problem == DocumentFileProblem.NotFound ? "file not found" : file.Reason ?? "refused", 0);
            }

            try
            {
                // Shared with writers and deleters and closed before it returns (ADR 0813, 0375): an agent's replace-rename or delete
                // of the image is never refused while the export reads it. One byte past the cap shows that it grew past it.
                bytes = await SharedFile.ReadUpToAsync(file.Path!, DocumentFolderFiles.MaxFileBytes + 1, cancellationToken).ConfigureAwait(false);
                if (bytes.LongLength > DocumentFolderFiles.MaxFileBytes)
                {
                    return (null, LimitReached, 0);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return (null, $"could not be read ({ex.GetType().Name})", 0);
            }

            type = file.ContentType!;
        }
        else if (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        {
            if (!sources.RemoteAllowed)
            {
                return (null, "remote content is blocked for this document", 0);
            }

            if (sources.FetchRemote is not { } fetch)
            {
                return (null, "remote images are not available", 0);
            }

            RemoteFetchResponse answer = await fetch(new RemoteFetchRequest("GET", url, [new("Accept", "image/*")]), cancellationToken).ConfigureAwait(false);
            if (answer.Outcome != RemoteFetchOutcome.Fetched || answer.StatusCode != 200 || answer.Body is null)
            {
                return (null, answer.Problem ?? $"the server answered {answer.StatusCode.ToString(System.Globalization.CultureInfo.InvariantCulture)}", 0);
            }

            string? contentType = answer.Header("Content-Type")?.Split(';')[0].Trim().ToLowerInvariant();
            if (contentType is null || !contentType.StartsWith("image/", StringComparison.Ordinal) || contentType.Length > 100
                || contentType.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '/' or '.' or '+' or '-')))
            {
                return (null, "the answer is not an image", 0);
            }

            bytes = answer.Body;
            type = contentType;
        }
        else
        {
            return (null, "not a URL the preview loads", 0);
        }

        if (bytes.LongLength > budget)
        {
            return (null, LimitReached, 0);
        }

        return ($"data:{type};base64,{Convert.ToBase64String(bytes)}", null, bytes.LongLength);
    }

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
