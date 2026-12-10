namespace Folio.Core.Preview;

/// <summary>The answer to a request for a file of a document's folder (<see cref="DocumentFolderFiles.Resolve"/>).</summary>
/// <param name="Path">The full path of the file to serve; null when refused.</param>
/// <param name="ContentType">The image MIME type to answer with.</param>
/// <param name="Reason">Why the request was refused, for the log.</param>
public sealed record DocumentFileResult(string? Path, string? ContentType, string? Reason)
{
    public bool IsServed => Path is not null;

    public static DocumentFileResult Refuse(string reason) => new(null, null, reason);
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
/// <see cref="MaxFileBytes"/>, and any extension that is not an image.</item>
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
        string encoded = uri.AbsolutePath;
        if (encoded.Contains("%2f", StringComparison.OrdinalIgnoreCase) || encoded.Contains("%5c", StringComparison.OrdinalIgnoreCase)
            || encoded.Contains("%00", StringComparison.Ordinal) || encoded.Contains('\\'))
        {
            return DocumentFileResult.Refuse("encoded separator or NUL in the path");
        }

        string[] segments = encoded.TrimStart('/').Split('/');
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
        if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return DocumentFileResult.Refuse("outside the document folder");
        }

        if (!ImageTypes.TryGetValue(Path.GetExtension(full), out string? contentType))
        {
            return DocumentFileResult.Refuse("not an image file");
        }

        try
        {
            var file = new FileInfo(full);
            if (!file.Exists)
            {
                return DocumentFileResult.Refuse("no such file");
            }

            if (file.Length > MaxFileBytes)
            {
                return DocumentFileResult.Refuse("file too large");
            }

            for (FileSystemInfo? item = file; item is not null && item.FullName.Length >= prefix.Length; item = Parent(item))
            {
                if (item.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    return DocumentFileResult.Refuse("a symbolic link or junction on the way");
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return DocumentFileResult.Refuse(e.Message);
        }

        return new DocumentFileResult(full, contentType, null);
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
