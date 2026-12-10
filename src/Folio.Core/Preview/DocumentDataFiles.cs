using System.Text;
using Folio.Core.IO;

namespace Folio.Core.Preview;

/// <summary>The outcome of reading chart or map data (<see cref="DocumentDataFiles"/>, <see cref="RemoteDataFetcher"/>).</summary>
/// <param name="Text">The decoded text; null when not read.</param>
/// <param name="Problem"><see cref="DocumentFileProblem.None"/> when read.</param>
/// <param name="Reason">Why it was not read, worded for the reader of the document (shown in the chart's error box).</param>
public sealed record DataReadResult(string? Text, DocumentFileProblem Problem, string? Reason)
{
    public bool IsRead => Text is not null;

    public static DataReadResult Fail(DocumentFileProblem problem, string reason) => new(null, problem, reason);
}

/// <summary>
/// Reads a data file next to a document for a chart or map of its preview (folio-7aq.20, ADR 0310; SPEC 4.1: "data may be
/// inline or a relative file path next to the document"). The path rules are the image rules of ADR 0233
/// (<see cref="DocumentFolderFiles.ResolveEncodedPath"/>): no traversal out of the folder, no absolute, drive or UNC path,
/// no alternate data stream, no device name, no symbolic link or junction on the way. Only data extensions
/// (<see cref="Extensions"/>), at most <see cref="MaxFileBytes"/>. The file is opened read-only and shared with writers
/// and deleters and closed before decoding; while it is read an agent's rename over it fails on Windows (ADR 0375). Decoded by
/// its byte order mark, else as UTF-8 (invalid bytes become U+FFFD).
/// </summary>
public static class DocumentDataFiles
{
    /// <summary>The largest data file read (20 MiB): far beyond a chart's useful size, small enough for the bridge and Vega.</summary>
    public const long MaxFileBytes = 20L * 1024 * 1024;

    private static readonly Dictionary<string, string> DataTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".csv"] = "text/csv",
        [".tsv"] = "text/tab-separated-values",
        [".json"] = "application/json",
        [".geojson"] = "application/geo+json",
        [".topojson"] = "application/json",
    };

    /// <summary>The extensions a data file may have.</summary>
    public static IReadOnlyCollection<string> Extensions => DataTypes.Keys;

    /// <summary>
    /// Resolves <paramref name="relativePath"/>, a percent-encoded, <c>/</c>-separated path relative to
    /// <paramref name="folder"/> (as the page's URL parser produced it: <c>data/my%20cars.csv</c>), without opening it.
    /// A leading <c>/</c>, a query, a fragment, a backslash, an encoded separator and every rule of ADR 0233 refuse it.
    /// </summary>
    public static DocumentFileResult Resolve(string folder, string relativePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(relativePath);
        if (DocumentFolderHost.Normalize(folder) is not { } root)
        {
            return DocumentFileResult.Refuse("the document's folder cannot be read");
        }

        if (relativePath.Length == 0 || relativePath.Length > 2048 || relativePath[0] == '/' || relativePath.IndexOfAny(['?', '#']) >= 0)
        {
            return DocumentFileResult.Refuse("not a path relative to the document's folder");
        }

        return DocumentFolderFiles.ResolveEncodedPath(
            root, relativePath, DataTypes, MaxFileBytes, "only .csv, .tsv, .json, .geojson and .topojson files can be read");
    }

    /// <summary>Resolves <paramref name="relativePath"/> (<see cref="Resolve"/>) and reads it as text.</summary>
    public static async Task<DataReadResult> ReadTextAsync(string folder, string relativePath, CancellationToken cancellationToken = default)
    {
        DocumentFileResult file = Resolve(folder, relativePath);
        if (!file.IsServed)
        {
            return DataReadResult.Fail(file.Problem, Describe(file));
        }

        try
        {
            // Shared with writers and deleters, and open only for the read itself (decoded after it is closed): while the preview
            // holds the file, an agent's replace-rename of it fails on Windows (ADR 0375). One byte past the cap shows that the
            // file grew past it.
            byte[] bytes = await SharedFile.ReadUpToAsync(file.Path!, MaxFileBytes + 1L, cancellationToken).ConfigureAwait(false);
            return bytes.LongLength > MaxFileBytes
                ? DataReadResult.Fail(DocumentFileProblem.TooLarge, TooLargeReason)
                : new DataReadResult(Decode(bytes, null), DocumentFileProblem.None, null);
        }
        catch (FileNotFoundException)
        {
            return DataReadResult.Fail(DocumentFileProblem.NotFound, "no such file next to the document");
        }
        catch (DirectoryNotFoundException)
        {
            return DataReadResult.Fail(DocumentFileProblem.NotFound, "no such file next to the document");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return DataReadResult.Fail(DocumentFileProblem.Refused, $"the file could not be read ({e.Message})");
        }
    }

    internal static string TooLargeReason => $"the file is larger than {MaxFileBytes / (1024 * 1024)} MB";

    private static string Describe(DocumentFileResult file) => file.Problem switch
    {
        DocumentFileProblem.NotFound => "no such file next to the document",
        DocumentFileProblem.TooLarge => TooLargeReason,
        _ => file.Reason ?? "refused",
    };

    /// <summary>Reads at most <paramref name="max"/> bytes; null when the stream has more (the file grew past the cap).</summary>
    internal static async Task<byte[]?> ReadCappedAsync(Stream stream, long max, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[65536];
        while (true)
        {
            int read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return buffer.ToArray();
            }

            if (buffer.Length + read > max)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }
    }

    /// <summary>Decodes by byte order mark (UTF-8, UTF-16, UTF-32), else <paramref name="fallback"/>, else UTF-8; never throws.</summary>
    internal static string Decode(byte[] bytes, Encoding? fallback)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), fallback ?? new UTF8Encoding(false, false), detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }
}
