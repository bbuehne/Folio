using Folio.Core.Paths;

namespace Folio.Core.Latex;

/// <summary>What the PDF view's host answers for one request (folio-7kw.4, ADR 0203).</summary>
public enum PdfViewRequestKind
{
    /// <summary>Refused (403): another host, a scheme other than https, a method other than GET/HEAD, a file outside the page's folder.</summary>
    Refused = 0,

    /// <summary>A file of the PDF view page's folder (<c>web\pdfview</c>): the page, pdf.js, its worker and image decoders.</summary>
    PageFile,

    /// <summary>The compiled PDF of a revision (<c>/document/&lt;n&gt;.pdf</c>), from memory.</summary>
    Document,
}

/// <summary>The decision for one request.</summary>
/// <param name="Kind">What to answer.</param>
/// <param name="FilePath">For <see cref="PdfViewRequestKind.PageFile"/>: the full path of the file inside the page's folder.</param>
/// <param name="ContentType">The Content-Type to send.</param>
/// <param name="Revision">For <see cref="PdfViewRequestKind.Document"/>: the revision asked for.</param>
/// <param name="Reason">For <see cref="PdfViewRequestKind.Refused"/>: why (for the log).</param>
public sealed record PdfViewRequest(PdfViewRequestKind Kind, string? FilePath = null, string? ContentType = null, long Revision = 0, string? Reason = null)
{
    public static PdfViewRequest Refuse(string reason) => new(PdfViewRequestKind.Refused, Reason: reason);
}

/// <summary>
/// How the PDF view is hosted (folio-7kw.4, ADR 0203): its origin, the folder it is served from, the only requests answered and the
/// headers sent. Pure (the disk is touched only to resolve a path); the WPF view applies it in its request filter, which sees every
/// request of the page (the user-content environment's Chromium has no network of its own, ADR 0820).
/// </summary>
public static class PdfViewHosting
{
    /// <summary>The PDF view's host: an origin of its own, apart from the app pages (<c>app.folio.invalid</c>) and from user HTML folders.</summary>
    public const string Host = "pdf.folio.invalid";

    /// <summary>The page's address.</summary>
    public const string PageUrl = "https://" + Host + "/pdf-viewer.html";

    /// <summary>The page's folder inside the app's web folder.</summary>
    public const string FolderName = "pdfview";

    /// <summary>
    /// The page's policy: scripts only from its own folder, no eval, no inline script, nothing from another origin, no frames, no
    /// plugins, no forms. pdf.js sets styles through the DOM, so inline styles are allowed (as on the app pages).
    /// </summary>
    public const string PageContentSecurityPolicy =
        "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; font-src 'self' data:; "
        + "worker-src 'self'; connect-src 'self'; frame-src 'none'; object-src 'none'; base-uri 'none'; form-action 'none'; "
        + "media-src 'none'; manifest-src 'none'";

    /// <summary>
    /// The pdf.js worker's policy: its own scripts, WebAssembly compilation for the image decoders ('wasm-unsafe-eval' allows
    /// WebAssembly only, not JavaScript eval), fetches from its own origin only.
    /// </summary>
    public const string WorkerContentSecurityPolicy = "default-src 'none'; script-src 'self' 'wasm-unsafe-eval'; connect-src 'self'";

    /// <summary>The file types the page's folder serves; anything else in it (license texts) is not served.</summary>
    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".mjs"] = "text/javascript; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".svg"] = "image/svg+xml",
        [".wasm"] = "application/wasm",
    };

    /// <summary>The headers of every answer: no caching, no sniffing, no referrer.</summary>
    public const string CommonHeaders = "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer";

    /// <summary>The page's folder under the app's web root (<c>&lt;app&gt;\web</c>).</summary>
    public static string FolderIn(string webRoot) => Path.Combine(webRoot, FolderName);

    /// <summary>The decision for a request of the page.</summary>
    /// <param name="uri">The request URL.</param>
    /// <param name="method">The HTTP method.</param>
    /// <param name="pageFolder">The page's folder (<see cref="FolderIn"/>).</param>
    public static PdfViewRequest Classify(string uri, string method, string pageFolder)
    {
        ArgumentNullException.ThrowIfNull(pageFolder);
        if (method is not ("GET" or "HEAD"))
        {
            return PdfViewRequest.Refuse("method " + method);
        }

        if (!Uri.TryCreate(uri, UriKind.Absolute, out Uri? target) || target.Scheme != Uri.UriSchemeHttps
            || !string.Equals(target.Host, Host, StringComparison.OrdinalIgnoreCase) || !target.IsDefaultPort
            || target.UserInfo.Length > 0)
        {
            return PdfViewRequest.Refuse("not the PDF view's origin");
        }

        string path = target.AbsolutePath;
        if (PdfViewChannel.ParseDocumentPath(path) is { } revision)
        {
            return new PdfViewRequest(PdfViewRequestKind.Document, ContentType: "application/pdf", Revision: revision);
        }

        // A file of the page's folder: plain relative path segments only (no escapes, no dot segments, no backslashes, no
        // colons), a known type, and the full path must stay inside the folder.
        string relative = path.TrimStart('/');
        if (relative.Length == 0 || relative.Length > 200 || relative.Contains('%', StringComparison.Ordinal) || relative.Contains('\\', StringComparison.Ordinal)
            || relative.Contains(':', StringComparison.Ordinal) || relative.Split('/').Any(s => s is "" or "." or ".."))
        {
            return PdfViewRequest.Refuse("not a page file path");
        }

        if (!ContentTypes.TryGetValue(Path.GetExtension(relative), out string? type))
        {
            return PdfViewRequest.Refuse("not a page file type");
        }

        string root = Path.GetFullPath(pageFolder);
        string full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        string prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, PathIdentity.Comparison))
        {
            return PdfViewRequest.Refuse("outside the page's folder");
        }

        return new PdfViewRequest(PdfViewRequestKind.PageFile, FilePath: full, ContentType: type);
    }

    /// <summary>The largest page file served (pdf.js's worker is about 1.3 MB).</summary>
    public const long MaxPageFileBytes = 16 * 1024 * 1024;

    /// <summary>
    /// The bytes of a <see cref="PdfViewRequestKind.PageFile"/>, read whole and closed with the shared mode of every Folio read
    /// (ADR 0814); null when the file does not exist or is larger than <see cref="MaxPageFileBytes"/>.
    /// </summary>
    /// <exception cref="IOException">The file could not be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be read.</exception>
    public static byte[]? ReadPageFile(PdfViewRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Kind != PdfViewRequestKind.PageFile || request.FilePath is not { } path || !File.Exists(path))
        {
            return null;
        }

        byte[] bytes = IO.SharedFile.ReadUpTo(path, MaxPageFileBytes + 1);
        return bytes.Length > MaxPageFileBytes ? null : bytes;
    }

    /// <summary>The headers for an answer of <paramref name="request"/> (Content-Type, CSP for scripts and the page, common headers).</summary>
    public static string HeadersFor(PdfViewRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        bool worker = request.FilePath is { } f && Path.GetFileName(f).StartsWith("pdf.worker", StringComparison.OrdinalIgnoreCase);
        string csp = worker ? WorkerContentSecurityPolicy : PageContentSecurityPolicy;
        return $"Content-Type: {request.ContentType}\r\nContent-Security-Policy: {csp}\r\n{CommonHeaders}";
    }
}
