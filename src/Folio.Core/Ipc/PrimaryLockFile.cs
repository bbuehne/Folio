namespace Folio.Core.Ipc;

/// <summary>
/// The primary's lock on macOS, where <see cref="PrimaryMutex"/> has no named mutex to rely on (ADR 0041, macOS amendment): an
/// exclusive lock on a file in Folio's data folder. The system releases it when the process ends, however it ends.
/// <para>The file is never deleted: a launch that had just opened the old file and one that created a new file would otherwise both
/// hold "the" lock. It is empty unless a primary runs or died, which is how a crash is noticed.</para>
/// </summary>
internal sealed class PrimaryLockFile : IDisposable
{
    private const int WouldBlock = 35; // EWOULDBLOCK, sys/errno.h: the file is locked

    private readonly FileStream _file;

    private PrimaryLockFile(FileStream file, bool wasAbandoned)
    {
        _file = file;
        WasAbandoned = wasAbandoned;
    }

    /// <summary>True when the previous holder ended without releasing the lock.</summary>
    public bool WasAbandoned { get; }

    /// <summary>Takes the lock without waiting; null when another holder has it.</summary>
    /// <exception cref="UnauthorizedAccessException">or <see cref="WaitHandleCannotBeOpenedException"/>: the file cannot be used.</exception>
    public static PrimaryLockFile? TryAcquire(string path)
    {
        // Exists() holds a shared lock for a moment. Look again, so a launch is not turned away by a mere look.
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                return Mark(new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, bufferSize: 0));
            }
            catch (IOException ex) when (ex.HResult == WouldBlock)
            {
                if (attempt == 3)
                {
                    return null;
                }

                Thread.Sleep(2);
            }
            catch (IOException ex)
            {
                throw new WaitHandleCannotBeOpenedException("Folio's lock file could not be opened or created.", ex);
            }
        }
    }

    /// <summary>True when a holder has the lock. Never takes it.</summary>
    public static bool IsHeld(string path)
    {
        try
        {
            // Any other sharing than None asks for a shared lock, so two looks do not see each other.
            using var look = new FileStream(path, FileMode.Open, FileAccess.Read, IO.SharedFile.Sharing, bufferSize: 0);
            return false;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true; // held, or not usable: then starting a primary would fail as well
        }
    }

    /// <summary>Releases the lock.</summary>
    public void Dispose()
    {
        try
        {
            _file.SetLength(0);
        }
        catch (IOException)
        {
            // The next primary then takes this one for crashed, which is only logged.
        }

        _file.Dispose();
    }

    private static PrimaryLockFile Mark(FileStream file)
    {
        try
        {
            bool wasAbandoned = file.Length > 0;
            if (!wasAbandoned)
            {
                file.WriteByte((byte)'1');
            }

            return new PrimaryLockFile(file, wasAbandoned);
        }
        catch (IOException)
        {
            return new PrimaryLockFile(file, wasAbandoned: false); // e.g. a full disk: the lock itself holds
        }
    }
}
