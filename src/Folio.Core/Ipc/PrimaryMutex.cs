namespace Folio.Core.Ipc;

/// <summary>
/// Ownership of the primary's named mutex. A Windows mutex is owned by a thread and must be released
/// by that thread, which async code cannot guarantee, so a dedicated thread acquires it, holds it and
/// releases it on <see cref="Dispose"/>. If the process dies, Windows abandons the mutex and the next
/// launch acquires it (<see cref="AbandonedMutexException"/> counts as acquired).
/// <para>On macOS the name is a path and the lock is a <see cref="PrimaryLockFile"/>.</para>
/// </summary>
internal sealed class PrimaryMutex : IDisposable
{
    private readonly ManualResetEventSlim _release = new(false);
    private readonly Thread? _thread;
    private readonly PrimaryLockFile? _file;
    private int _disposed;

    private PrimaryMutex(Thread thread)
    {
        _thread = thread;
    }

    private PrimaryMutex(PrimaryLockFile file)
    {
        _file = file;
        WasAbandoned = file.WasAbandoned;
    }

    /// <summary>True when the previous owner died without releasing it (a crashed primary).</summary>
    public bool WasAbandoned { get; private set; }

    /// <summary>Tries to take the mutex without waiting.</summary>
    /// <returns>The owner handle, or null when another thread or process owns the mutex.</returns>
    /// <exception cref="UnauthorizedAccessException">or <see cref="WaitHandleCannotBeOpenedException"/>:
    /// an object with that name exists but is not accessible to this user.</exception>
    public static PrimaryMutex? TryAcquire(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (CurrentUserPipe.IsMac)
        {
            return PrimaryLockFile.TryAcquire(name) is { } file ? new PrimaryMutex(file) : null;
        }

        var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        PrimaryMutex? owner = null;
        var thread = new Thread(() => Run(name, result, () => owner!))
        {
            IsBackground = true,
            Name = "Folio primary mutex",
        };
        owner = new PrimaryMutex(thread);
        thread.Start();

        // The thread only creates and tries the mutex before answering, so this wait is short.
        bool acquired = result.Task.GetAwaiter().GetResult();
        if (!acquired)
        {
            thread.Join();
            owner._release.Dispose();
            return null;
        }

        return owner;
    }

    /// <summary>
    /// True when the named mutex exists: a primary runs, or a launch is in the middle of its election. Opening it only
    /// looks; it never takes ownership, so it cannot disturb an election or consume an abandoned state (ADR 0150).
    /// </summary>
    public static bool Exists(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (CurrentUserPipe.IsMac)
        {
            return PrimaryLockFile.IsHeld(name);
        }

        try
        {
            if (Mutex.TryOpenExisting(name, Options, out Mutex? existing))
            {
                existing.Dispose();
                return true;
            }

            return false;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
        {
            // Something holds the name but this user cannot open it: not ours to replace. Starting a primary would
            // fail the same way, so report it as present and let the connection attempts time out (exit 3).
            return true;
        }
    }

    private static NamedWaitHandleOptions Options => new() { CurrentUserOnly = true, CurrentSessionOnly = true };

    /// <summary>Releases the mutex and waits for the owning thread to finish.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _file?.Dispose();
        _release.Set();
        _thread?.Join();
        _release.Dispose();
    }

    private static void Run(string name, TaskCompletionSource<bool> result, Func<PrimaryMutex> owner)
    {
        Mutex mutex;
        try
        {
            mutex = new Mutex(initiallyOwned: false, name, Options);
        }
        catch (Exception ex)
        {
            result.SetException(ex);
            return;
        }

        using (mutex)
        {
            bool acquired;
            try
            {
                acquired = mutex.WaitOne(0);
            }
            catch (AbandonedMutexException)
            {
                acquired = true;
                owner().WasAbandoned = true;
            }

            result.SetResult(acquired);
            if (!acquired)
            {
                return;
            }

            owner()._release.Wait();
            mutex.ReleaseMutex();
        }
    }
}
