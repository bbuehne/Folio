using Folio.Core.IO;

namespace Folio.Core.Preview;

/// <summary>
/// Which file of an HTML document's folder the isolated HTML view may load (SPEC 5.6 "the document's folder as its only local
/// file scope"; folio-7kw.6, ADR 0401). The view's request filter serves the folder at
/// <c>https://&lt;hash&gt;.folio-user.invalid/</c> (<see cref="UserContentHost"/>) itself; there is no virtual host mapping, because
/// a mapping would follow symbolic links and junctions out of the folder and would hand WebView2 open file handles.
/// </summary>
/// <remarks>
/// <para>The containment rules are <see cref="DocumentFolderFiles"/>'s (ADR 0233): https on the default port, the exact host, no
/// user name; no encoded separator or NUL; every decoded segment a plain name (no <c>.</c>/<c>..</c>, no drive or stream colon,
/// no device name); the result inside the folder; no symbolic link or junction on the way; at most <see cref="MaxFileBytes"/>.
/// Two rules are added for pages that can run script: a segment that starts with a dot (<c>.git</c>, <c>.env</c>) is refused
/// (the shared rules make sure that the segment is the name on disk), and only <c>GET</c>/<c>HEAD</c> are answered (the caller checks the method).</para>
/// <para>Every type is served, but with a content type from the extension and <c>nosniff</c>, so a file of an unknown
/// type is <c>application/octet-stream</c> and can never run as a script or render as a page.</para>
/// </remarks>
public static class UserContentFiles
{
    /// <summary>The largest file served.</summary>
    public const long MaxFileBytes = 64L * 1024 * 1024;

    /// <summary>The content type of a file whose extension is not in the table: never script, never a document.</summary>
    public const string UnknownContentType = "application/octet-stream";

    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8",
        [".htm"] = "text/html; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".mjs"] = "text/javascript; charset=utf-8",
        [".json"] = "application/json",
        [".map"] = "application/json",
        [".geojson"] = "application/geo+json",
        [".topojson"] = "application/json",
        [".csv"] = "text/csv; charset=utf-8",
        [".tsv"] = "text/tab-separated-values; charset=utf-8",
        [".txt"] = "text/plain; charset=utf-8",
        [".md"] = "text/plain; charset=utf-8",
        [".xml"] = "application/xml",
        [".svg"] = "image/svg+xml",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".avif"] = "image/avif",
        [".bmp"] = "image/bmp",
        [".ico"] = "image/x-icon",
        [".woff"] = "font/woff",
        [".woff2"] = "font/woff2",
        [".ttf"] = "font/ttf",
        [".otf"] = "font/otf",
        [".wasm"] = "application/wasm",
        [".mp4"] = "video/mp4",
        [".webm"] = "video/webm",
        [".mp3"] = "audio/mpeg",
        [".wav"] = "audio/wav",
        [".ogg"] = "audio/ogg",
        [".pdf"] = "application/pdf",
        [".jfif"] = "image/jpeg",
        [".apng"] = "image/apng",
        [".cur"] = "image/x-icon",
        [".m4v"] = "video/mp4",
        [".mov"] = "video/quicktime",
        [".ogv"] = "video/ogg",
        [".m4a"] = "audio/mp4",
        [".aac"] = "audio/aac",
        [".flac"] = "audio/flac",
        [".oga"] = "audio/ogg",
        [".opus"] = "audio/ogg",
        [".vtt"] = "text/vtt; charset=utf-8",
    };

    /// <summary>
    /// Resolves <paramref name="requestUri"/> against <paramref name="folder"/> served at <paramref name="host"/>. Reads the
    /// file system (existence, size, reparse points); never opens the file.
    /// </summary>
    public static DocumentFileResult Resolve(string folder, string host, string requestUri)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentException.ThrowIfNullOrEmpty(host);
        if (DocumentFolderHost.Normalize(folder) is not { } root)
        {
            return DocumentFileResult.Refuse("the folder cannot be served");
        }

        if (!Uri.TryCreate(requestUri, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase) || !uri.IsDefaultPort || uri.UserInfo.Length != 0)
        {
            return DocumentFileResult.Refuse("not a request to this document's folder");
        }

        string encoded = uri.AbsolutePath.TrimStart('/');
        foreach (string segment in encoded.Split('/'))
        {
            if (segment.StartsWith('.') || segment.StartsWith("%2e", StringComparison.OrdinalIgnoreCase))
            {
                return DocumentFileResult.Refuse("a name that starts with a dot");
            }
        }

        DocumentFileResult result = DocumentFolderFiles.ResolveEncodedPath(root, encoded, AnyType.Instance, MaxFileBytes, "unreachable");
        return result.IsServed ? result with { ContentType = ContentTypeOf(result.Path!) } : result;
    }

    /// <summary>The content type served for <paramref name="path"/>: from its extension, else <see cref="UnknownContentType"/>.</summary>
    public static string ContentTypeOf(string path) =>
        Types.TryGetValue(Path.GetExtension(path), out string? type) ? type : UnknownContentType;

    /// <summary>
    /// Reads a file <see cref="Resolve"/> accepted: opened once with sharing for writers and deleters, read whole, and closed before
    /// returning, so an agent's replace-rename over it is blocked only for the read itself (ADR 0375). Null when it is now longer
    /// than <see cref="MaxFileBytes"/>.
    /// </summary>
    /// <exception cref="IOException">The file could not be read (missing, locked, a folder).</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be read.</exception>
    public static byte[]? Read(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        byte[] bytes = SharedFile.ReadUpTo(path, MaxFileBytes + 1);
        return bytes.Length > MaxFileBytes ? null : bytes;
    }

    /// <summary>Accepts every extension for <see cref="DocumentFolderFiles.ResolveEncodedPath"/>; the type is decided afterwards.</summary>
    private sealed class AnyType : IReadOnlyDictionary<string, string>
    {
        public static readonly AnyType Instance = new();

        public string this[string key] => UnknownContentType;

        public IEnumerable<string> Keys => [];

        public IEnumerable<string> Values => [];

        public int Count => 0;

        public bool ContainsKey(string key) => true;

        public bool TryGetValue(string key, out string value)
        {
            value = UnknownContentType;
            return true;
        }

        public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => Enumerable.Empty<KeyValuePair<string, string>>().GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
