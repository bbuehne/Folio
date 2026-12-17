namespace Folio.Core.History;

/// <summary>
/// The history store's reader-writer lock, shared by every thread and every Folio process of the user (ADR 0833 addendum).
/// It is a file in Folio's own history folder, held by an open handle, so the OS releases it when a holder exits or crashes.
/// A <b>shared</b> holder (record, clear one file) opens it for reading and allows other readers only; an <b>exclusive</b>
/// holder (trim and garbage collection, clear all) opens it for writing and allows nobody. So garbage collection never runs
/// while a record is between writing its blob and appending its index line. Never used on a user file.
/// </summary>
internal sealed class HistoryStoreLock : IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(25);

    private readonly FileStream _handle;

    private HistoryStoreLock(FileStream handle) => _handle = handle;

    /// <summary>Takes the lock if it is free for <paramref name="exclusive"/> right now; null when it is not.</summary>
    /// <param name="path">The lock file; its folder must exist. The file is left in place after release.</param>
    /// <param name="exclusive">Exclusive (no other holder) or shared (other shared holders allowed).</param>
    public static HistoryStoreLock? TryAcquire(string path, bool exclusive)
    {
        try
        {
            // Shared: read access, sharing read only, so other shared holders get in and an exclusive one (write access) does
            // not. Exclusive: write access with no sharing refuses everyone.
            FileStream handle = exclusive
                ? new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, bufferSize: 1, FileOptions.None)
                : new FileStream(path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.Read, bufferSize: 1, FileOptions.None);
            return new HistoryStoreLock(handle);
        }
        catch (IOException)
        {
            return null; // sharing violation: held in the other mode
        }
        catch (UnauthorizedAccessException)
        {
            return null; // briefly pending (created or deleted by another holder); retry
        }
    }

    /// <summary>
    /// Waits until the lock is free and takes it, or returns null after <paramref name="timeout"/>. Polls (no busy loop) on the
    /// system clock: waiting is real time even when the store's clock is a test clock.
    /// </summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static async Task<HistoryStoreLock?> AcquireAsync(string path, bool exclusive, TimeSpan timeout, CancellationToken cancellationToken)
    {
        long started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (TryAcquire(path, exclusive) is { } held)
            {
                return held;
            }

            if (TimeProvider.System.GetElapsedTime(started) >= timeout)
            {
                return null;
            }

            await Task.Delay(PollInterval, TimeProvider.System, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Releases the lock.</summary>
    public void Dispose() => _handle.Dispose();
}
