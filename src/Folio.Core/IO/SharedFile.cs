using Microsoft.Win32.SafeHandles;

namespace Folio.Core.IO;

/// <summary>
/// Reads files without getting in the way of other programs more than unavoidable. Folio never holds a file open between
/// operations: a handle without <see cref="FileShare.Delete"/> would break other tools' delete and rename-away (ADR 0031, 0051).
/// </summary>
/// <remarks>
/// <b>Even with <see cref="Sharing"/>, any open handle blocks a rename that replaces the file.</b> On Windows (NTFS), the usual
/// atomic save (write a temp file, then rename it over the target: .NET <c>File.Move(overwrite: true)</c>, Node
/// <c>fs.rename</c>, Python <c>os.replace</c>) fails with "access denied" while any process has the target open, whatever the
/// sharing mode; only renamers that ask for POSIX rename semantics are not blocked (folio-53e, ADR 0375). A stat by path
/// (<see cref="FileInfo"/>, <c>GetFileAttributesEx</c>) opens the file too, for a few microseconds. So every read here opens
/// the file once, reads it in as few calls as the OS allows into a buffer sized from its length, and closes it before any
/// copying, hashing or decoding. Reads are synchronous on a handle opened without <see cref="FileOptions.Asynchronous"/>, run
/// off the caller's thread when it must not block: an awaited read keeps the file open until a pool thread is free to run its
/// completion, which under load is far longer than the read (folio-s67, folio-jj3, ADR 0832).
/// </remarks>
internal static class SharedFile
{
    /// <summary>The sharing every Folio read of a user-visible file uses.</summary>
    public const FileShare Sharing = FileShare.ReadWrite | FileShare.Delete;

    /// <summary>
    /// Reads the whole file with <see cref="Sharing"/> and closes it before returning.
    /// </summary>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    /// <exception cref="IOException">Another I/O error, for example a sharing violation, or a file of 2 GB or more.</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be read.</exception>
    public static byte[] ReadAllBytes(string path)
    {
        byte[] buffer = ReadUpTo(path, (long)Array.MaxLength + 1, out int count);
        if (count > Array.MaxLength - 1)
        {
            throw new IOException($"The file is too large to read into memory: {path}");
        }

        return Exact(buffer, count);
    }

    /// <summary>
    /// <see cref="ReadAllBytes(string)"/>, retried (<see cref="AtomicFile.RetryTransient"/>, about 0.15 s in all) while another
    /// program briefly holds the file without sharing it. For the small files Folio reads once at start.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="pause">Waits between attempts; <see cref="Thread.Sleep(TimeSpan)"/> when null (tests pass their own).</param>
    public static byte[] ReadAllBytesRetrying(string path, Action<TimeSpan>? pause)
    {
        byte[] bytes = [];
        AtomicFile.RetryTransient(() => bytes = ReadAllBytes(path), pause);
        return bytes;
    }

    /// <summary><see cref="ReadUpTo(string, long)"/>, retried as <see cref="ReadAllBytesRetrying"/> is.</summary>
    public static byte[] ReadUpToRetrying(string path, long limit, Action<TimeSpan>? pause = null)
    {
        byte[] bytes = [];
        AtomicFile.RetryTransient(() => bytes = ReadUpTo(path, limit), pause);
        return bytes;
    }

    /// <summary>
    /// Reads at most <paramref name="limit"/> bytes from the start of the file with <see cref="Sharing"/> and closes it before
    /// returning. Callers that refuse files above a size ask for one byte more than that size to see that it is exceeded.
    /// </summary>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    /// <exception cref="IOException">Another I/O error, for example a sharing violation.</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be read.</exception>
    public static byte[] ReadUpTo(string path, long limit)
    {
        byte[] buffer = ReadUpTo(path, limit, out int count);
        return Exact(buffer, count);
    }

    /// <summary>
    /// <see cref="ReadUpTo(string, long)"/> off the calling thread. Open, read and close run in one stretch on one thread-pool
    /// thread, so the file is open for the read only: an asynchronous read kept it open until a pool thread was free to run each
    /// completion, which under load held it for up to 1.35 s, refusing an agent's rename-over all that time (folio-s67, ADR 0832).
    /// The token is checked before the file is opened; a read once started runs to its end.
    /// </summary>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    /// <exception cref="IOException">Another I/O error, for example a sharing violation.</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be read.</exception>
    public static Task<byte[]> ReadUpToAsync(string path, long limit, CancellationToken cancellationToken = default) =>
        Task.Run(() => ReadUpTo(path, limit), cancellationToken);

    /// <summary>
    /// Reads from offset 0 until the end of the file or <paramref name="limit"/> bytes, whichever comes first. The buffer is sized
    /// from <paramref name="expectedLength"/> plus one byte, so a local file that did not change takes one read call that returns
    /// its whole content and one that confirms the end. A file that grew is read on (the buffer doubles), up to the limit.
    /// </summary>
    /// <returns>The buffer and the number of bytes read into it (never more than <paramref name="limit"/>).</returns>
    internal static byte[] ReadFromStart(SafeFileHandle handle, long expectedLength, long limit, out int count) =>
        ReadFromStart(handle, expectedLength, limit, null, out count);

    /// <summary>
    /// <see cref="ReadFromStart(SafeFileHandle, long, long, out int)"/> into <paramref name="prepared"/> when it holds the expected
    /// length plus one byte, so a caller that knows the likely size can allocate (and fault in) the buffer before it opens the file.
    /// </summary>
    internal static byte[] ReadFromStart(SafeFileHandle handle, long expectedLength, long limit, byte[]? prepared, out int count)
    {
        int first = FirstBufferLength(expectedLength, limit);
        byte[] buffer = prepared is not null && prepared.Length >= first ? prepared : new byte[first];
        count = 0;
        while (count < limit)
        {
            if (count == buffer.Length && !Grow(ref buffer, limit))
            {
                break;
            }

            int read = RandomAccess.Read(handle, buffer.AsSpan(count, (int)Math.Min(buffer.Length - count, limit - count)), count);
            if (read == 0)
            {
                break;
            }

            count += read;
        }

        return buffer;
    }

    /// <summary>
    /// A buffer for reading a file of about <paramref name="likelyLength"/> bytes (some headroom for growth, plus the byte that
    /// confirms the end), with every page already touched, so neither the allocation nor page faults happen while the file is open.
    /// </summary>
    internal static byte[] Prepare(long likelyLength, long limit)
    {
        long wanted = Math.Min(Math.Min(likelyLength + (likelyLength / 8) + 4096, limit), Array.MaxLength);
        var buffer = GC.AllocateUninitializedArray<byte>((int)Math.Max(wanted, 1));
        for (int i = 0; i < buffer.Length; i += 4096)
        {
            buffer[i] = 0;
        }

        return buffer;
    }

    /// <summary>The buffer trimmed to <paramref name="count"/> bytes (no copy when it already fits).</summary>
    internal static byte[] Exact(byte[] buffer, int count)
    {
        if (count != buffer.Length)
        {
            Array.Resize(ref buffer, count);
        }

        return buffer;
    }

    private static byte[] ReadUpTo(string path, long limit, out int count)
    {
        using SafeFileHandle handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, Sharing);
        return ReadFromStart(handle, RandomAccess.GetLength(handle), limit, out count);
    }

    private static int FirstBufferLength(long expectedLength, long limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        long wanted = Math.Min(Math.Max(expectedLength, 0) + 1, limit);
        return (int)Math.Min(wanted, Array.MaxLength);
    }

    private static bool Grow(ref byte[] buffer, long limit)
    {
        long next = Math.Min(Math.Min(Math.Max((long)buffer.Length * 2, buffer.Length + 4096L), limit), Array.MaxLength);
        if (next <= buffer.Length)
        {
            return false;
        }

        Array.Resize(ref buffer, (int)next);
        return true;
    }
}
