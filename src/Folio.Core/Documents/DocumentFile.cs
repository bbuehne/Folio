using Folio.Core.IO;
using Folio.Core.Text;
using Folio.Core.Watching;
using Microsoft.Win32.SafeHandles;

namespace Folio.Core.Documents;

/// <summary>
/// Reads and writes documents on disk with exact preservation (SPEC 5.3) and without getting in
/// the way of agents that rewrite the same files (SPEC 5.4).
/// </summary>
/// <remarks>
/// Reads open the file with <c>FileShare.ReadWrite | FileShare.Delete</c> (<c>SharedFile.Sharing</c>) and close it before
/// returning, so another process can write, delete or rename the file away (the agent simulator showed that holding a handle
/// without <c>FileShare.Delete</c> breaks atomic saves). While a read is in progress, another program's rename over the file
/// (the usual atomic save) still fails on Windows, so reads hold the file only for the read itself (folio-53e, ADR 0375), and
/// never across a wait for the thread pool (folio-jj3, ADR 0832). Writes follow ADR 0031. All work runs off the caller's
/// thread (loads on a thread of their own, writes on the thread pool); nothing here blocks the caller.
/// </remarks>
public static class DocumentFile
{
    /// <summary>
    /// Reads a file and decodes it. The returned document's <see cref="TextDocument.Disk"/> holds
    /// the hash of exactly the bytes read.
    /// </summary>
    /// <remarks>
    /// Open, read and close run in one stretch on a thread of their own, then the bytes are hashed and decoded on it after the
    /// close. An asynchronous read kept the file open until a thread-pool thread was free to run each completion, up to 1.3 s
    /// under load, refusing an agent's rename-over all that time (folio-jj3, ADR 0832). A dedicated thread rather than a pool
    /// thread: the load neither waits behind a busy pool before it starts nor takes a pool thread for a read that can be
    /// 512 MB or come from a slow share. The token is checked before the open and again after the close, before decoding; a
    /// read once started runs to its end.
    /// </remarks>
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
        return await Task.Factory.StartNew(
            () => Load(fullPath, options, cancellationToken),
            cancellationToken,
            TaskCreationOptions.LongRunning | TaskCreationOptions.DenyChildAttach,
            TaskScheduler.Default).ConfigureAwait(false);
    }

    /// <summary>Saves a document to the path it was loaded from or last saved to.</summary>
    /// <exception cref="InvalidOperationException">The document has never been saved, or is read-only.</exception>
    /// <exception cref="DocumentEncodingException">The text cannot be represented in its encoding; nothing was written.</exception>
    /// <exception cref="DocumentSaveException">The write failed; see <see cref="DocumentSaveException.Reason"/>.</exception>
    public static Task<SaveResult> SaveAsync(TextDocument document, CancellationToken cancellationToken = default) =>
        SaveAsync(document, selfSave: null, cancellationToken);

    /// <summary>
    /// Saves a document to the path it was loaded from or last saved to, announcing the write to
    /// <paramref name="selfSave"/> (the change monitor) before the first byte is written (SPEC 5.4, ADR 0341).
    /// </summary>
    /// <exception cref="InvalidOperationException">The document has never been saved, or is read-only.</exception>
    /// <exception cref="DocumentEncodingException">The text cannot be represented in its encoding; nothing was written.</exception>
    /// <exception cref="DocumentSaveException">The write failed; see <see cref="DocumentSaveException.Reason"/>.</exception>
    public static Task<SaveResult> SaveAsync(TextDocument document, ISelfSaveRegistry? selfSave, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        DiskState disk = document.Disk
            ?? throw new InvalidOperationException("The document has no file yet; use SaveAsAsync.");
        return SaveToAsync(document, disk.Path, overwrite: true, selfSave, guard: null, cancellationToken);
    }

    /// <summary>
    /// Like <see cref="SaveAsync(TextDocument, ISelfSaveRegistry?, CancellationToken)"/>; a version <paramref name="guard"/> does not
    /// expect is never destroyed (ADR 0853): see <see cref="SaveResult.Displaced"/> and <see cref="SaveFailureReason.ChangedOnDisk"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The document has never been saved, or is read-only.</exception>
    /// <exception cref="DocumentEncodingException">The text cannot be represented in its encoding; nothing was written.</exception>
    /// <exception cref="DocumentSaveException">The write failed; see <see cref="DocumentSaveException.Reason"/>.</exception>
    public static Task<SaveResult> SaveAsync(TextDocument document, ISelfSaveRegistry? selfSave, SaveGuard? guard, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        DiskState disk = document.Disk
            ?? throw new InvalidOperationException("The document has no file yet; use SaveAsAsync.");
        return SaveToAsync(document, disk.Path, overwrite: true, selfSave, guard, cancellationToken);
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
        CancellationToken cancellationToken = default) =>
        SaveAsAsync(document, path, overwrite, selfSave: null, cancellationToken);

    /// <summary>
    /// <see cref="SaveAsAsync(TextDocument, string, bool, CancellationToken)"/>, announcing the write to
    /// <paramref name="selfSave"/> before the first byte is written.
    /// </summary>
    /// <exception cref="InvalidOperationException">The document is read-only (use <see cref="TextDocument.ConvertEncoding"/> first).</exception>
    /// <exception cref="DocumentEncodingException">The text cannot be represented in its encoding; nothing was written.</exception>
    /// <exception cref="DocumentSaveException">The write failed.</exception>
    public static Task<SaveResult> SaveAsAsync(
        TextDocument document,
        string path,
        bool overwrite,
        ISelfSaveRegistry? selfSave,
        CancellationToken cancellationToken = default) =>
        SaveAsAsync(document, path, overwrite, selfSave, guard: null, cancellationToken);

    /// <summary>
    /// <see cref="SaveAsAsync(TextDocument, string, bool, ISelfSaveRegistry?, CancellationToken)"/>; a version
    /// <paramref name="guard"/> does not expect is never destroyed (ADR 0853).
    /// </summary>
    /// <exception cref="InvalidOperationException">The document is read-only (use <see cref="TextDocument.ConvertEncoding"/> first).</exception>
    /// <exception cref="DocumentEncodingException">The text cannot be represented in its encoding; nothing was written.</exception>
    /// <exception cref="DocumentSaveException">The write failed.</exception>
    public static Task<SaveResult> SaveAsAsync(
        TextDocument document,
        string path,
        bool overwrite,
        ISelfSaveRegistry? selfSave,
        SaveGuard? guard,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return SaveToAsync(document, Path.GetFullPath(path), overwrite, selfSave, guard, cancellationToken);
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
        CancellationToken cancellationToken = default) =>
        WriteAsync(path, encoded, overwrite, selfSave: null, cancellationToken);

    /// <summary>
    /// <see cref="WriteAsync(string, EncodedDocument, bool, CancellationToken)"/> with self-save suppression (ADR 0341):
    /// <see cref="EncodedDocument.Sha256"/> is registered with <paramref name="selfSave"/> for the full path before the
    /// first byte is written, marked written when the write succeeded, and released as failed when it threw. The bytes
    /// written and the strategy are exactly those of the overload without a registry.
    /// </summary>
    /// <exception cref="DocumentSaveException">The write failed.</exception>
    public static Task<WriteResult> WriteAsync(
        string path,
        EncodedDocument encoded,
        bool overwrite,
        ISelfSaveRegistry? selfSave,
        CancellationToken cancellationToken = default) =>
        WriteAsync(path, encoded, overwrite, selfSave, guard: null, cancellationToken);

    /// <summary>
    /// <see cref="WriteAsync(string, EncodedDocument, bool, ISelfSaveRegistry?, CancellationToken)"/>; a version
    /// <paramref name="guard"/> does not expect is never destroyed (ADR 0853).
    /// </summary>
    /// <exception cref="DocumentSaveException">The write failed.</exception>
    public static Task<WriteResult> WriteAsync(
        string path,
        EncodedDocument encoded,
        bool overwrite,
        ISelfSaveRegistry? selfSave,
        SaveGuard? guard,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(encoded);
        string fullPath = Path.GetFullPath(path);
        if (selfSave is null)
        {
            return Task.Run(() => AtomicWriter.Write(fullPath, encoded, overwrite, guard, cancellationToken), cancellationToken);
        }

        return Task.Run(
            () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                using SelfSaveRegistration registration = selfSave.Register(fullPath, encoded.Sha256);
                WriteResult result = AtomicWriter.Write(fullPath, encoded, overwrite, guard, cancellationToken);
                registration.MarkWritten();
                return result;
            },
            cancellationToken);
    }

    private static async Task<SaveResult> SaveToAsync(
        TextDocument document,
        string path,
        bool overwrite,
        ISelfSaveRegistry? selfSave,
        SaveGuard? guard,
        CancellationToken cancellationToken)
    {
        EncodedDocument encoded = await Task.Run(() => DocumentCodec.Encode(document), cancellationToken).ConfigureAwait(false);
        WriteResult written = await WriteAsync(path, encoded, overwrite, selfSave, guard, cancellationToken).ConfigureAwait(false);
        return new SaveResult(document.WithDisk(written.Disk), written.Disk, written.Method, written.LeftoverFiles)
        {
            Bytes = encoded.Bytes,
            Displaced = written.Displaced,
        };
    }

    private static DocumentLoadResult Load(string fullPath, DocumentLoadOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // The file is open only while it is read: one call for the whole length plus one that confirms the end. Any open
        // handle makes another program's replace-rename of the file fail on Windows (folio-53e, ADR 0375).
        byte[] buffer;
        int count;
        DateTime lastWrite;
        using (SafeFileHandle handle = File.OpenHandle(fullPath, FileMode.Open, FileAccess.Read, SharedFile.Sharing))
        {
            long length = RandomAccess.GetLength(handle);
            if (length > options.MaxBytes)
            {
                return new DocumentLoadResult(DocumentLoadStatus.TooLarge, null, null);
            }

            // The file may change size while it is read (an agent appending); read until EOF either way, up to one byte past the limit.
            buffer = SharedFile.ReadFromStart(handle, length, options.MaxBytes < long.MaxValue ? options.MaxBytes + 1 : long.MaxValue, out count);
            lastWrite = File.GetLastWriteTimeUtc(handle);
        }

        if (count > options.MaxBytes)
        {
            return new DocumentLoadResult(DocumentLoadStatus.TooLarge, null, null);
        }

        cancellationToken.ThrowIfCancellationRequested();
        byte[] bytes = SharedFile.Exact(buffer, count);
        var disk = new DiskState(fullPath, ContentHash.Compute(bytes), bytes.LongLength, lastWrite);
        DocumentLoadResult result = DocumentCodec.Decode(bytes, disk, options, cancellationToken);
        result.Bytes = bytes; // the bytes just hashed, for local history (ADR 0833): no second read
        return result;
    }

    /// <summary>
    /// Hash of a file's current bytes, read with full sharing. The file is read into memory and closed before it is hashed,
    /// so it is open only for the read (ADR 0375).
    /// </summary>
    public static async Task<string> ComputeDiskHashAsync(string path, CancellationToken cancellationToken = default)
    {
        byte[] bytes = await SharedFile.ReadUpToAsync(path, Array.MaxLength, cancellationToken).ConfigureAwait(false);
        return ContentHash.Compute(bytes);
    }

    /// <summary>
    /// What the file holds right now, for the check before a save and for judging a late change event (ADR 0853). Read off the
    /// caller's thread with full sharing, closed before it is hashed; a brief hold by another process (antivirus, a rename under
    /// way) is retried for about 0.15 s. I/O problems are an answer (<see cref="DiskVersionStatus"/>), never an exception.
    /// </summary>
    public static Task<DiskVersion> ReadDiskVersionAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Task.Run(
            () =>
            {
                try
                {
                    byte[] bytes = [];
                    AtomicFile.RetryTransient(() => bytes = SharedFile.ReadAllBytes(path));
                    return new DiskVersion(DiskVersionStatus.Present, ContentHash.Compute(bytes), bytes);
                }
                catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
                {
                    return new DiskVersion(DiskVersionStatus.Missing);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    return new DiskVersion(DiskVersionStatus.Unreadable, Error: e.Message);
                }
            },
            cancellationToken);
    }
}
