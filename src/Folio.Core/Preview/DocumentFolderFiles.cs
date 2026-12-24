using Folio.Core.IO;
using Folio.Core.Paths;

namespace Folio.Core.Preview;

/// <summary>The answer to a request for a file of a document's folder (<see cref="DocumentFolderFiles.Resolve"/>).</summary>
/// <param name="Path">The full path of the file to serve; null when refused.</param>
/// <param name="ContentType">The image MIME type to answer with.</param>
/// <param name="Reason">Why the request was refused, for the log.</param>
public sealed record DocumentFileResult(string? Path, string? ContentType, string? Reason)
{
    public bool IsServed => Path is not null;

    /// <summary>Why the file is not served: refused by a rule, missing, or over the size cap.</summary>
    public DocumentFileProblem Problem { get; init; }

    /// <summary>
    /// The full path of a file that is missing or too large now but passed every other rule, so that a caller may follow it until
    /// it can be read (ADR 0310 addendum). Null for a file refused by a rule, and for a served one (<see cref="Path"/>).
    /// </summary>
    public string? WatchPath { get; init; }

    public static DocumentFileResult Refuse(string reason, DocumentFileProblem problem = DocumentFileProblem.Refused) => new(null, null, reason) { Problem = problem };
}

/// <summary>
/// A document-folder image read into memory (<see cref="DocumentFolderFiles.Load"/>): the file is already closed, so the
/// response handed to the web view never holds it open (folio-64r).
/// </summary>
/// <param name="Bytes">The whole file; null when refused or unreadable.</param>
/// <param name="ContentType">The image MIME type to answer with.</param>
/// <param name="Path">The full path that was read (or resolved, when the read failed); null when refused before that.</param>
/// <param name="Reason">Why it is not served, for the log.</param>
public sealed record DocumentFileContent(byte[]? Bytes, string? ContentType, string? Path, string? Reason)
{
    public bool IsServed => Bytes is not null;

    /// <summary>Why the file is not served; <see cref="DocumentFileProblem.None"/> when it is.</summary>
    public DocumentFileProblem Problem { get; init; }
}

/// <summary>Why <see cref="DocumentFileResult"/> refused a file.</summary>
public enum DocumentFileProblem
{
    /// <summary>Served.</summary>
    None,

    /// <summary>A containment, name or type rule refused it.</summary>
    Refused,

    /// <summary>No such file.</summary>
    NotFound,

    /// <summary>Larger than the cap.</summary>
    TooLarge,
}

/// <summary>
/// Which file of a document's folder a preview image request may read (folio-7aq.5, ADR 0233). The web host serves the
/// folder at <c>https://doc-&lt;hash&gt;.folio.invalid/</c> (<see cref="DocumentFolderHost"/>) through its request filter,
/// read-only, images only. Everything that could leave the folder is refused here, whatever the page sent:
/// <list type="bullet">
/// <item>another host, a port, a user name, a scheme other than https;</item>
/// <item>an encoded slash, backslash, NUL or colon (<c>..%2f</c>, <c>%5c</c>, <c>C%3a</c>), a <c>..</c> or <c>.</c>
/// segment left after the URL parser's own normalization, an empty segment, a segment ending in a dot or space, a
/// reserved device name (<c>CON</c>, <c>NUL</c>, <c>COM1</c>...), characters a file name cannot have;</item>
/// <item>a result outside the folder (checked again on the full path), a missing file, a file or folder on the way that
/// is a reparse point (symbolic link, junction: it could point outside), a file larger than
/// <see cref="MaxFileBytes"/>, any extension that is not an image, and a name that is not the one on disk (a short 8.3 name).</item>
/// </list>
/// </summary>
public static class DocumentFolderFiles
{
    /// <summary>The largest image served (a preview image, not a download).</summary>
    public const long MaxFileBytes = 64L * 1024 * 1024;

    private static readonly Dictionary<string, string> ImageTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".avif"] = "image/avif",
        [".bmp"] = "image/bmp",
        [".ico"] = "image/x-icon",
        // As an <img> an SVG never runs script or loads anything (the browser's image mode).
        [".svg"] = "image/svg+xml",
    };

    private static readonly HashSet<string> DeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        // Windows reads the superscript digits 1 to 3 as digits here.
        "COM\u00B9", "COM\u00B2", "COM\u00B3", "LPT\u00B9", "LPT\u00B2", "LPT\u00B3",
    };

    /// <summary>
    /// Resolves <paramref name="requestUri"/> against <paramref name="folder"/> served at <paramref name="host"/>.
    /// Reads the file system (existence, size, reparse points); never opens the file.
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

        // AbsolutePath is still percent-encoded, with the parser's dot segments already resolved inside the host.
        return ResolveEncodedPath(root, uri.AbsolutePath.TrimStart('/'), ImageTypes, MaxFileBytes, "not an image file");
    }

    /// <summary>
    /// The response headers of a served image (ADR 0233): the extension's type, <c>no-store</c> (the preview is a live view of
    /// files agents rewrite) and <c>nosniff</c> (the type is the extension's image type, never guessed from the bytes).
    /// </summary>
    public static string ResponseHeaders(string contentType)
    {
        ArgumentException.ThrowIfNullOrEmpty(contentType);
        return $"Content-Type: {contentType}\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff";
    }

    /// <summary>
    /// <see cref="Resolve"/>, then reads the whole file into memory and closes it before returning (folio-64r). For the web
    /// hosts' request filters: WebView2 reads a response stream later, on its own schedule, and never disposes it, so a file
    /// stream handed to it stays open for an unknown time; on Windows any open handle makes another program's rename over the
    /// file (the usual atomic save) fail (ADR 0375). The read opens the file once with <see cref="SharedFile.Sharing"/>
    /// (writers and deleters are never refused while it runs) and asks for one byte more than <see cref="MaxFileBytes"/>: a
    /// file that grew past the cap after <see cref="Resolve"/> measured it is refused as <see cref="DocumentFileProblem.TooLarge"/>.
    /// Blocking; call it off the UI thread.
    /// </summary>
    public static DocumentFileContent Load(string folder, string host, string requestUri)
    {
        DocumentFileResult file = Resolve(folder, host, requestUri);
        if (!file.IsServed)
        {
            return new DocumentFileContent(null, null, null, file.Reason) { Problem = file.Problem };
        }

        byte[] bytes;
        try
        {
            bytes = SharedFile.ReadUpTo(file.Path!, MaxFileBytes + 1);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return new DocumentFileContent(null, file.ContentType, file.Path, "no such file") { Problem = DocumentFileProblem.NotFound };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new DocumentFileContent(null, file.ContentType, file.Path, e.Message) { Problem = DocumentFileProblem.Refused };
        }

        if (bytes.LongLength > MaxFileBytes)
        {
            return new DocumentFileContent(null, file.ContentType, file.Path, "file too large") { Problem = DocumentFileProblem.TooLarge };
        }

        return new DocumentFileContent(bytes, file.ContentType, file.Path, null);
    }

    /// <summary>
    /// The shared containment rules (images here, chart and map data in <see cref="DocumentDataFiles"/>): resolves the
    /// percent-encoded, <c>/</c>-separated <paramref name="encoded"/> path below the normalized folder <paramref name="root"/>.
    /// Every segment must decode to a plain name; the result must stay inside the folder, exist, have one of the
    /// extensions of <paramref name="types"/>, be at most <paramref name="maxBytes"/> long and have no reparse point
    /// (symbolic link, junction) on the way, and every segment must be the name on disk, whatever its case (not a short 8.3 name).
    /// Reads the file system; never opens the file.
    /// </summary>
    /// <param name="nameOnDisk">Test seam for <see cref="NameOnDisk.Of"/>; null uses the file system.</param>
    internal static DocumentFileResult ResolveEncodedPath(
        string root, string encoded, IReadOnlyDictionary<string, string> types, long maxBytes, string wrongTypeReason,
        Func<string, string?>? nameOnDisk = null)
    {
        if (encoded.Contains("%2f", StringComparison.OrdinalIgnoreCase) || encoded.Contains("%5c", StringComparison.OrdinalIgnoreCase)
            || encoded.Contains("%00", StringComparison.Ordinal) || encoded.Contains('\\'))
        {
            return DocumentFileResult.Refuse("encoded separator or NUL in the path");
        }

        string[] segments = encoded.Split('/');
        var parts = new List<string>(segments.Length);
        foreach (string segment in segments)
        {
            string name;
            try
            {
                name = Uri.UnescapeDataString(segment);
            }
            catch (UriFormatException)
            {
                return DocumentFileResult.Refuse("malformed percent-encoding");
            }

            if (!IsPlainName(name))
            {
                return DocumentFileResult.Refuse($"'{name}' is not a plain file or folder name");
            }

            parts.Add(name);
        }

        string full;
        try
        {
            full = Path.GetFullPath(Path.Combine([root, .. parts]));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return DocumentFileResult.Refuse("invalid path");
        }

        string prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        if (PathIdentity.Below(full, root) is null)
        {
            return DocumentFileResult.Refuse("outside the document folder");
        }

        if (!types.TryGetValue(Path.GetExtension(full), out string? contentType))
        {
            return DocumentFileResult.Refuse(wrongTypeReason);
        }

        try
        {
            var file = new FileInfo(full);
            string? wrongPlace = WrongPlace(file, prefix, root, parts, nameOnDisk ?? NameOnDisk.Of);
            if (!file.Exists)
            {
                return DocumentFileResult.Refuse("no such file", DocumentFileProblem.NotFound) with { WatchPath = wrongPlace is null ? full : null };
            }

            if (file.Length > maxBytes)
            {
                return DocumentFileResult.Refuse("file too large", DocumentFileProblem.TooLarge) with { WatchPath = wrongPlace is null ? full : null };
            }

            if (wrongPlace is not null)
            {
                return DocumentFileResult.Refuse(wrongPlace);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return DocumentFileResult.Refuse(e.Message);
        }

        return new DocumentFileResult(full, contentType, null);
    }

    /// <summary>
    /// The rules about what is on disk on the way to <paramref name="file"/>, below the root; null when they hold. What does not exist
    /// (the file, or folders on the way) breaks none of them.
    /// </summary>
    private static string? WrongPlace(FileInfo file, string prefix, string root, List<string> parts, Func<string, string?> nameOnDisk)
    {
        for (FileSystemInfo? item = file; item is not null && item.FullName.Length >= prefix.Length; item = Parent(item))
        {
            if (item.Exists && item.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return "a symbolic link or junction on the way";
            }
        }

        // Every rule before this one looked at the names in the request. Windows also opens an entry under its short (8.3) name, so
        // each name must be the one on disk; only what the platform takes for the same name may differ (its case, and on a Mac the
        // spelling of an accented letter).
        string at = root;
        for (int i = 0; i < parts.Count; i++)
        {
            at = Path.Combine(at, parts[i]);
            if (!(i == parts.Count - 1 ? file.Exists : Directory.Exists(at)))
            {
                break;
            }

            if (!PathIdentity.Equals(nameOnDisk(at), parts[i]))
            {
                return "not the name the file or folder has on disk";
            }
        }

        return null;
    }

    private static DirectoryInfo? Parent(FileSystemInfo item) => item switch
    {
        FileInfo f => f.Directory,
        DirectoryInfo d => d.Parent,
        _ => null,
    };

    private static bool IsPlainName(string name)
    {
        if (name.Length == 0 || name is "." or ".." || name.EndsWith('.') || name.EndsWith(' ')
            || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Contains(':') || name.Any(char.IsControl))
        {
            return false;
        }

        string stem = name.Split('.')[0].TrimEnd(' ');
        return !DeviceNames.Contains(stem);
    }
}
