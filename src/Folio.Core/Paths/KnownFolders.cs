using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Folio.Core.Paths;

/// <summary>
/// Windows known folders that <see cref="Environment.GetFolderPath(Environment.SpecialFolder)"/> does not cover. Today only
/// <c>FOLDERID_LocalAppDataLow</c> (<c>%USERPROFILE%\AppData\LocalLow</c>), the one per-user folder a Low-integrity process
/// may write (folio-4x5.18, ADR 0736 amendment).
/// </summary>
internal static partial class KnownFolders
{
    /// <summary>FOLDERID_LocalAppDataLow (KNOWNFOLDERID documentation).</summary>
    private static readonly Guid LocalAppDataLowId = new("A520A1A4-1780-4FF6-BD18-167343C5AF16");

    /// <summary>The LocalLow folder, or null when it cannot be resolved (non-Windows, or the shell call fails).</summary>
    public static string? LocalAppDataLow()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        return GetKnownFolder(LocalAppDataLowId);
    }

    [SupportedOSPlatform("windows")]
    private static unsafe string? GetKnownFolder(Guid id)
    {
        char* path = null;
        try
        {
            // KF_FLAG_DEFAULT: the folder's current path; it is not created here (it exists in every profile).
            int hr = SHGetKnownFolderPath(&id, 0, 0, &path);
            return hr >= 0 && path is not null ? new string(path) : null;
        }
        finally
        {
            // The caller frees the buffer with CoTaskMemFree even when the call fails.
            Marshal.FreeCoTaskMem((nint)path);
        }
    }

    [LibraryImport("shell32.dll")]
    private static unsafe partial int SHGetKnownFolderPath(Guid* folderId, uint flags, nint token, char** path);
}
