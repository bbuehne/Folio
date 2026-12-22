using System.Globalization;
using System.Text;
using Folio.Core.Net;
using Folio.Core.Preview;

namespace Folio.Core.Export;

/// <summary>What a reference in an exported HTML document loads, which decides the types the file may have.</summary>
internal enum ExportResourceKind
{
    /// <summary>A picture (<c>img</c>, <c>picture</c>, <c>poster</c>, <c>background</c>, an icon, an SVG image): <c>image/*</c> only.</summary>
    Image,

    /// <summary>Sound or video (<c>audio</c>, <c>video</c>; each plays the other's files): <c>audio/*</c> or <c>video/*</c> only.</summary>
    Media,

    /// <summary>A text track (<c>track</c>): <c>text/vtt</c> only.</summary>
    TextTrack,

    /// <summary>A <c>url()</c> in CSS: an image or a font.</summary>
    ImageOrFont,

    /// <summary>A stylesheet: <c>text/css</c> only (the HTML view serves files with <c>nosniff</c>, so Chromium applies nothing else).</summary>
    Stylesheet,

    /// <summary>A script: a JavaScript type only (same rule).</summary>
    Script,
}

/// <summary>A file an export embeds: where it came from, its bytes and its content type (no parameters).</summary>
internal sealed record ExportResource(Uri Url, byte[] Bytes, string ContentType, string? Charset);

/// <summary>
/// Reads the files an exported HTML document refers to under the rules of the isolated HTML view (folio-u6y.5, ADR 0630):
/// <list type="bullet">
/// <item>a file of the document's folder only through <see cref="UserContentFiles.Resolve"/> (the view's own resolver: no dot
/// names, no traversal, no links or junctions, 64 MiB) and <see cref="UserContentFiles.Read"/>;</item>
/// <item>a remote file only when the document's remote content is allowed, only for a public web address
/// (<see cref="UserContentPolicy.IsRemoteWebUri"/>), only through the host's fetcher (ADR 0407), only a 200 answer;</item>
/// <item>nothing else (<c>file:</c>, other Folio hosts, other schemes);</item>
/// <item>only a file whose type fits the element that names it (<see cref="ExportResourceKind"/>): the type of a local file is its
/// extension's, as in the view.</item>
/// </list>
/// Every refusal or failure is recorded once per URL in <see cref="Problems"/>; references to remote files while remote content
/// is blocked are counted in <see cref="RemoteBlocked"/> instead (the document's policy, not an omission). The bytes written
/// into the file are charged against <see cref="HtmlDocumentExport.MaxTotalBytes"/> each time they are used.
/// </summary>
internal sealed class ExportResources
{
    private static readonly HashSet<string> ScriptTypes = new(StringComparer.Ordinal)
    {
        "text/javascript", "application/javascript", "application/x-javascript", "text/ecmascript", "application/ecmascript",
    };

    /// <summary>Font types servers send besides <c>font/*</c>.</summary>
    private static readonly HashSet<string> OtherFontTypes = new(StringComparer.Ordinal)
    {
        "application/font-woff", "application/font-woff2", "application/font-sfnt", "application/x-font-woff", "application/x-font-woff2",
        "application/x-font-ttf", "application/x-font-truetype", "application/x-font-opentype", "application/x-font-otf", "application/vnd.ms-opentype",
    };

    private readonly string? _folder;
    private readonly string _host;
    private readonly HtmlDocumentExportOptions _options;
    private readonly Dictionary<string, ExportResource?> _cache = new(StringComparer.Ordinal);
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);
    private readonly HashSet<string> _blocked = new(StringComparer.Ordinal);
    private readonly List<string> _problems = [];
    private long _budget = HtmlDocumentExport.MaxTotalBytes;

    public ExportResources(string? folder, string host, HtmlDocumentExportOptions options)
    {
        _folder = folder;
        _host = host;
        _options = options;
    }

    /// <summary>One line per reference that is not in the file: URL and reason.</summary>
    public IReadOnlyList<string> Problems => _problems;

    /// <summary>References not embedded because of a problem (each use counts).</summary>
    public int Missing { get; private set; }

    /// <summary>References embedded (each use counts).</summary>
    public int Embedded { get; private set; }

    /// <summary>Distinct remote URLs left out because remote content is blocked for the document.</summary>
    public int RemoteBlocked => _blocked.Count;

    /// <summary>Records a reference that is left out for a reason other than loading (a frame, an external SVG use).</summary>
    public void Omit(string what, string reason)
    {
        Missing++;
        Report(what, reason);
    }

    /// <summary>
    /// The <c>data:</c> URL for <paramref name="reference"/> resolved against <paramref name="baseUri"/>, the reference itself
    /// when it needs no loading (<c>data:</c>, a fragment), or null when it is left out (recorded).
    /// </summary>
    public async Task<string?> EmbedAsync(string reference, Uri baseUri, ExportResourceKind kind, CancellationToken cancellationToken)
    {
        string trimmed = reference.Trim();
        if (IsInline(trimmed, out string? kept))
        {
            return kept;
        }

        ExportResource? resource = await LoadAsync(trimmed, baseUri, kind, cancellationToken).ConfigureAwait(false);
        if (resource is null)
        {
            return null;
        }

        string type = resource.Charset is { } charset ? $"{resource.ContentType};charset={charset}" : resource.ContentType;
        string fragment = Uri.TryCreate(baseUri, trimmed, out Uri? full) ? full.Fragment : string.Empty;
        return Charge(resource, $"data:{type};base64,{Convert.ToBase64String(resource.Bytes)}{fragment}");
    }

    /// <summary>
    /// The text of the stylesheet <paramref name="reference"/> names (decoded as the view decodes it: a byte order mark, else
    /// the server's charset for a remote file, else UTF-8) and its URL, or null when it is left out (recorded).
    /// </summary>
    public async Task<(string Css, Uri Url)?> LoadStylesheetAsync(string reference, Uri baseUri, CancellationToken cancellationToken)
    {
        string trimmed = reference.Trim();
        if (trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || trimmed.Length == 0 || trimmed.StartsWith('#'))
        {
            Omit(trimmed.Length == 0 ? "(empty stylesheet reference)" : Shorten(trimmed), "not a stylesheet file");
            return null;
        }

        ExportResource? resource = await LoadAsync(trimmed, baseUri, ExportResourceKind.Stylesheet, cancellationToken).ConfigureAwait(false);
        return resource is null ? null : (Decode(resource.Bytes, resource.Charset), resource.Url);
    }

    /// <summary>Charges <paramref name="text"/>'s UTF-8 size (stylesheet text written into the file) and counts it as embedded, or records the limit.</summary>
    public bool ChargeText(string what, string text)
    {
        long size = Encoding.UTF8.GetByteCount(text);
        if (size > _budget)
        {
            Missing++;
            Report(what, "the export's size limit was reached");
            return false;
        }

        _budget -= size;
        Embedded++;
        return true;
    }

    private string? Charge(ExportResource resource, string dataUrl)
    {
        if (dataUrl.Length > _budget)
        {
            Missing++;
            Report(Shorten(resource.Url.AbsoluteUri), "the export's size limit was reached");
            return null;
        }

        _budget -= dataUrl.Length;
        Embedded++;
        return dataUrl;
    }

    private static bool IsInline(string reference, out string? kept)
    {
        // Nothing to load: an empty reference loads nothing in the view either, a fragment refers to the document itself.
        if (reference.Length == 0 || reference.StartsWith('#') || reference.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            kept = reference;
            return true;
        }

        kept = null;
        return false;
    }

    private async Task<ExportResource?> LoadAsync(string reference, Uri baseUri, ExportResourceKind kind, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (reference.Length == 0 || !Uri.TryCreate(baseUri, reference, out Uri? url))
        {
            Omit(reference.Length == 0 ? "(empty reference)" : Shorten(reference), "not a valid URL");
            return null;
        }

        string key = url.GetLeftPart(UriPartial.Query) + "\n" + kind.ToString();
        if (_cache.TryGetValue(key, out ExportResource? cached))
        {
            if (cached is null && !_blocked.Contains(url.GetLeftPart(UriPartial.Query)))
            {
                Missing++;
            }

            return cached;
        }

        ExportResource? loaded = await ReadAsync(url, kind, cancellationToken).ConfigureAwait(false);
        _cache[key] = loaded;
        return loaded;
    }

    private async Task<ExportResource?> ReadAsync(Uri url, ExportResourceKind kind, CancellationToken cancellationToken)
    {
        string shown = Shorten(url.GetLeftPart(UriPartial.Query));
        if (url.Scheme == Uri.UriSchemeHttps && string.Equals(url.Host, _host, StringComparison.OrdinalIgnoreCase))
        {
            return ReadLocal(url, kind, shown);
        }

        if (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps)
        {
            Omit(shown, "not a file the HTML view may load");
            return null;
        }

        if (!UserContentPolicy.IsRemoteWebUri(url))
        {
            Omit(shown, "not a public web address");
            return null;
        }

        if (!_options.RemoteAllowed)
        {
            _blocked.Add(url.GetLeftPart(UriPartial.Query));
            return null;
        }

        if (_options.FetchRemote is not { } fetch)
        {
            Omit(shown, "remote files are not available");
            return null;
        }

        string accept = kind switch
        {
            ExportResourceKind.Stylesheet => "text/css,*/*;q=0.1",
            ExportResourceKind.Script => "*/*",
            _ => "*/*",
        };
        RemoteFetchResponse answer = await fetch(new RemoteFetchRequest("GET", url.GetLeftPart(UriPartial.Query), [new("Accept", accept)]), cancellationToken)
            .ConfigureAwait(false);
        if (answer.Outcome != RemoteFetchOutcome.Fetched || answer.StatusCode != 200 || answer.Body is null)
        {
            Omit(shown, answer.Problem ?? $"the server answered {answer.StatusCode.ToString(CultureInfo.InvariantCulture)}");
            return null;
        }

        (string? type, string? charset) = ParseContentType(answer.Header("Content-Type"));
        if (type is null or UserContentFiles.UnknownContentType or "binary/octet-stream")
        {
            type = ParseContentType(UserContentFiles.ContentTypeOf(url.AbsolutePath)).Type!; // the server does not say: its name does
        }

        if (!Accepts(kind, type))
        {
            Omit(shown, $"the server sent {type}, which is not {Describe(kind)}");
            return null;
        }

        return new ExportResource(url, answer.Body, type, kind is ExportResourceKind.Stylesheet or ExportResourceKind.Script ? charset : null);
    }

    private ExportResource? ReadLocal(Uri url, ExportResourceKind kind, string shown)
    {
        if (_folder is null)
        {
            Omit(shown, "the document is not saved in a folder");
            return null;
        }

        DocumentFileResult file = UserContentFiles.Resolve(_folder, _host, url.GetLeftPart(UriPartial.Path));
        if (!file.IsServed)
        {
            Omit(shown, file.Problem switch
            {
                DocumentFileProblem.NotFound => "file not found",
                DocumentFileProblem.TooLarge => "file too large",
                _ => "refused: " + (file.Reason ?? "not in the document's folder"),
            });
            return null;
        }

        (string? type, string? charset) = ParseContentType(file.ContentType);
        type ??= UserContentFiles.UnknownContentType;
        if (!Accepts(kind, type))
        {
            Omit(shown, $"not {Describe(kind)} file");
            return null;
        }

        byte[]? bytes;
        try
        {
            bytes = UserContentFiles.Read(file.Path!);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Omit(shown, $"could not be read ({e.GetType().Name})");
            return null;
        }

        if (bytes is null)
        {
            Omit(shown, "file too large");
            return null;
        }

        return new ExportResource(url, bytes, type, kind is ExportResourceKind.Stylesheet or ExportResourceKind.Script ? charset : null);
    }

    private static bool Accepts(ExportResourceKind kind, string type) => kind switch
    {
        ExportResourceKind.Stylesheet => type == "text/css",
        ExportResourceKind.Script => ScriptTypes.Contains(type),
        ExportResourceKind.Image => IsImage(type),
        ExportResourceKind.Media => type.StartsWith("audio/", StringComparison.Ordinal) || type.StartsWith("video/", StringComparison.Ordinal),
        ExportResourceKind.TextTrack => type == "text/vtt",
        ExportResourceKind.ImageOrFont => IsImage(type) || type.StartsWith("font/", StringComparison.Ordinal) || OtherFontTypes.Contains(type),
        _ => false,
    };

    private static bool IsImage(string type) => type.StartsWith("image/", StringComparison.Ordinal);

    private static string Describe(ExportResourceKind kind) => kind switch
    {
        ExportResourceKind.Stylesheet => "a stylesheet",
        ExportResourceKind.Script => "a script",
        ExportResourceKind.Image => "an image",
        ExportResourceKind.Media => "an audio or video",
        ExportResourceKind.TextTrack => "a text track (.vtt)",
        _ => "an image or font",
    };

    /// <summary>The media type (lower case, checked characters only) and the charset parameter of a Content-Type value.</summary>
    internal static (string? Type, string? Charset) ParseContentType(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return (null, null);
        }

        string[] parts = value.Split(';');
        string type = parts[0].Trim().ToLowerInvariant();
        if (type.Length is 0 or > 100 || type.Count(c => c == '/') != 1
            || type.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '/' or '.' or '+' or '-')))
        {
            return (null, null);
        }

        string? charset = null;
        foreach (string parameter in parts.Skip(1))
        {
            string[] pair = parameter.Split('=', 2);
            if (pair.Length == 2 && pair[0].Trim().Equals("charset", StringComparison.OrdinalIgnoreCase))
            {
                string name = pair[1].Trim().Trim('"').ToLowerInvariant();
                if (name.Length is > 0 and <= 40 && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or ':'))
                {
                    charset = name;
                }
            }
        }

        return (type, charset);
    }

    /// <summary>Stylesheet bytes as text: a byte order mark wins, then the charset (UTF-8 when unknown or absent).</summary>
    internal static string Decode(byte[] bytes, string? charset)
    {
        if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
        {
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }

        if (bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xFE }))
        {
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }

        if (bytes.AsSpan().StartsWith(new byte[] { 0xFE, 0xFF }))
        {
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }

        Encoding encoding = Encoding.UTF8;
        if (charset is not null && charset != "utf-8")
        {
            try
            {
                encoding = Encoding.GetEncoding(charset);
            }
            catch (ArgumentException)
            {
                encoding = Encoding.UTF8;
            }
        }

        return encoding.GetString(bytes);
    }

    private void Report(string what, string reason)
    {
        string line = $"{what}: {reason}";
        if (_reported.Add(line))
        {
            _problems.Add(line);
        }
    }

    internal static string Shorten(string url) => url.Length > 300 ? url[..300] + "..." : url;
}
