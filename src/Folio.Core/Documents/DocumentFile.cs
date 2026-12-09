using Folio.Core.IO;
using Folio.Core.Text;
using Microsoft.Win32.SafeHandles;

namespace Folio.Core.Documents;

/// <summary>
/// Reads and writes documents on disk with exact preservation (SPEC 5.3) and without getting in
/// the way of agents that rewrite the same files (SPEC 5.4).
/// </summary>
/// <remarks>
/// Reads open the file with <c>FileShare.ReadWrite | FileShare.Delete</c> (<c>SharedFile.Sharing</c>) and close it before
/// returning, so another process can write, rename or delete the file at any time (the agent
/// simulator showed that holding a handle without <c>FileShare.Delete</c> breaks atomic saves).
/// Writes follow ADR 0031. All work runs on the thread pool; nothing here blocks the caller.
/// </remarks>
public static class DocumentFile
{
    private const int ReadChunkBytes = 1024 * 1024;

    /// <summary>
    /// Reads a file and decodes it. The returned document's <see cref="TextDocument.Disk"/> holds
    /// the hash of exactly the bytes read.
    /// </summary>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be read.</exception>
    /// <exception cref="IOException">Another I/O error, for example a sharing violation from a process that denies reading.</exception>
    public static async Task<DocumentLoadResult> LoadAsync(
        string path,
        DocumentLoadOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        options ??= new DocumentLoadOptions();
        string fullPath = Path.GetFullPath(path);

        byte[] bytes;
        DateTime lastWrite;
        using (SafeFileHandle handle = File.OpenHandle(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            SharedFile.Sharing,
            FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            long length = RandomAccess.GetLength(handle);
            if (length > options.MaxBytes)
            {
                return new DocumentLoadResult(DocumentLoadStatus.TooLarge, null, null);
            }

            bytes = await ReadAllAsync(handle, length, options.MaxBytes, cancellationToken).ConfigureAwait(false);
            if (bytes.LongLength > options.MaxBytes)
            {
                return new DocumentLoadResult(DocumentLoadStatus.TooLarge, null, null);
            }

            lastWrite = File.GetLastWriteTimeUtc(handle);
        }

        return await Task.Run(
            () =>
            {
                var disk = new DiskState(fullPath, ContentHash.Compute(bytes), bytes.LongLength, lastWrite);
                return DocumentCodec.Decode(bytes, disk, options, cancellationToken);
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Saves a document to the path it was loaded from or last saved to.</summary>
    /// <exception cref="InvalidOperationException">The document has never been saved, or is read-only.</exception>
    /// <exception cref="DocumentEncodingException">The text cannot be represented in its encoding; nothing was written.</exception>
    /// <exception cref="DocumentSaveException">The write failed; see <see cref="DocumentSaveException.Reason"/>.</exception>
    public static Task<SaveResult> SaveAsync(TextDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        DiskState disk = document.Disk
            ?? throw new InvalidOperationException("The document has no file yet; use SaveAsAsync.");
        return SaveToAsync(document, disk.Path, overwrite: true, cancellationToken);
    }

    /// <summary>
    /// Writes the document to a new path and returns a snapshot bound to it. With
    /// <paramref name="overwrite"/> false an existing file is never replaced.
    /// </summary>
    /// <exception cref="InvalidOperationException">The document is read-only (use <see cref="TextDocument.ConvertEncoding"/> first).</exception>
    /// <exception cref="DocumentEncodingException">The text cannot be represented in its encoding; nothing was written.</exception>
    /// <exception cref="DocumentSaveException">The write failed.</exception>
    public static Task<SaveResult> SaveAsAsync(
        TextDocument document,
        string path,
        bool overwrite,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return SaveToAsync(document, Path.GetFullPath(path), overwrite, cancellationToken);
    }

    /// <summary>
    /// Writes already-encoded bytes (from <see cref="DocumentCodec.Encode"/>) to <paramref name="path"/>
    /// with the ADR 0031 strategy. Split from encoding so the caller can register
    /// <see cref="EncodedDocument.Sha256"/> with the self-save suppressor before the first byte is written.
    /// Cancellation is honoured until the replace or in-place write begins; after that the save completes.
    /// </summary>
    /// <exception cref="DocumentSaveException">The write failed.</exception>
    public static Task<WriteResult> WriteAsync(
        string path,
        EncodedDocument encoded,
        bool overwrite = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(encoded);
        string fullPath = Path.GetFullPath(path);
        return Task.Run(() => AtomicWriter.Write(fullPath, encoded, overwrite, cancellationToken), cancellationToken);
    }

    private static async Task<SaveResult> SaveToAsync(
        TextDocument document,
        string path,
        bool overwrite,
        CancellationToken cancellationToken)
    {
        EncodedDocument encoded = await Task.Run(() => DocumentCodec.Encode(document), cancellationToken).ConfigureAwait(false);
        WriteResult written = await WriteAsync(path, encoded, overwrite, cancellationToken).ConfigureAwait(false);
        return new SaveResult(document.WithDisk(written.Disk), written.Disk, written.Method, written.LeftoverFiles);
    }

    private static async Task<byte[]> ReadAllAsync(SafeFileHandle handle, long expectedLength, long maxBytes, CancellationToken cancellationToken)
    {
        // The file may change size while it is read (an agent appending); read until EOF either way.
        var buffer = new byte[(int)Math.Min(expectedLength, Array.MaxLength)];
        long offset = 0;
        while (true)
        {
            if (offset == buffer.Length)
            {
                if (buffer.LongLength > maxBytes)
                {
                    return buffer;
                }

                var probe = new byte[1];
                int extra = await RandomAccess.ReadAsync(handle, probe, offset, cancellationToken).ConfigureAwait(false);
                if (extra == 0)
                {
                    return buffer;
                }

                Array.Resize(ref buffer, (int)Math.Min(Math.Max(buffer.LongLength * 2, buffer.LongLength + ReadChunkBytes), Math.Min(Array.MaxLength, maxBytes + 1)));
                buffer[offset] = probe[0];
                offset++;
                continue;
            }

            int toRead = (int)Math.Min(buffer.Length - offset, ReadChunkBytes);
            int read = await RandomAccess.ReadAsync(handle, buffer.AsMemory((int)offset, toRead), offset, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                Array.Resize(ref buffer, (int)offset);
                return buffer;
            }

            offset += read;
        }
    }

    /// <summary>Hash of a file's current bytes, read with full sharing. Used by tests and the change monitor.</summary>
    public static async Task<string> ComputeDiskHashAsync(string path, CancellationToken cancellationToken = default)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            SharedFile.Sharing,
            bufferSize: 0,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        return await ContentHash.ComputeAsync(stream, cancellationToken).ConfigureAwait(false);
    }
}
