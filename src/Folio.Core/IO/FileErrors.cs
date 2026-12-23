namespace Folio.Core.IO;

/// <summary>What the error number of a failed file call means; the numbers differ per platform.</summary>
internal static class FileErrors
{
    /// <summary>
    /// True when the call failed because another program holds or has locked the file, so trying again a little later can work.
    /// </summary>
    /// <remarks>
    /// On Windows a sharing or lock violation. Elsewhere .NET sets <c>HResult</c> to the errno: "would block" is what it throws when
    /// another program's advisory lock (<c>flock</c>) is in the way, "busy" comes from the file system. Most programs there take no
    /// lock at all.
    /// </remarks>
    public static bool IsHeldByAnother(IOException error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (OperatingSystem.IsWindows())
        {
            return (error.HResult & 0xFFFF) is 32 /* ERROR_SHARING_VIOLATION */ or 33 /* ERROR_LOCK_VIOLATION */;
        }

        int wouldBlock = MacFileSystem.IsSupported ? 35 : 11; // EWOULDBLOCK (the same as EAGAIN) on macOS and on Linux
        return error.HResult == wouldBlock || error.HResult == 16 /* EBUSY */;
    }
}
