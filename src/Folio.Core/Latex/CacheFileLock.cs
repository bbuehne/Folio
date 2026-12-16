namespace Folio.Core.Latex;

/// <summary>
/// An exclusive lock on a file in Folio's own cache folder, shared by every window and every Folio process of the user
/// (ADR 0202). Holding it means holding an open handle with no sharing; the OS releases it when the handle is closed or the
/// process dies, so a crashed holder never leaves a stale lock behind. Never used on a user file.
/// </summary>
internal sealed class CacheFileLock : IDisposable
{
    private readonly FileStream _handle;

    private CacheFileLock(FileStream handle) => _handle = handle;

    /// <summary>
    /// Waits until the lock is free and takes it. Polls at <paramref name="pollInterval"/> (no busy loop) while another
    /// holder has it.
    /// </summary>
    /// <param name="path">The lock file; its folder is created when missing. The file is left in place after release.</param>
    /// <param name="pollInterval">How long to wait between attempts.</param>
    /// <param name="timeProvider">Clock for the waits.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <exception cref="OperationCanceledException">Cancelled while waiting.</exception>
    public static async Task<CacheFileLock> AcquireAsync(string path, TimeSpan pollInterval, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(timeProvider);
        string folder = Path.GetDirectoryName(path)!;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Every attempt: the build-folder pruner (ADR 0829) removes a free build folder, lock file included, and a waiter
            // must then recreate it rather than poll a folder that no longer exists.
            Directory.CreateDirectory(folder);
            if (TryAcquire(path) is { } acquired)
            {
                return acquired;
            }

            await Task.Delay(pollInterval, timeProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Takes the lock if it is free right now; null when another holder has it.</summary>
    public static CacheFileLock? TryAcquire(string path)
    {
        try
        {
            // FileShare.None is the lock itself: any second open of the file, in this or another process, fails.
            var handle = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, bufferSize: 1, FileOptions.None);
            return new CacheFileLock(handle);
        }
        catch (IOException)
        {
            return null; // sharing violation: held elsewhere
        }
        catch (UnauthorizedAccessException)
        {
            return null; // a holder is deleting or the file is briefly in a pending state; retry
        }
    }

    /// <summary>Releases the lock.</summary>
    public void Dispose() => _handle.Dispose();
}
