using System.Runtime.InteropServices;

namespace Folio.PreviewHandler.Interop;

/// <summary>
/// The mandatory integrity level of this process's token (folio-4x5.18). Explorer's preview host runs at Low integrity and
/// COM starts this local server with that token, so it is written to the log at start: it explains why the handler keeps
/// its writable state in LocalLow. The paths do not depend on it (ADR 0736 amendment).
/// </summary>
internal static partial class ProcessIntegrity
{
    private const uint TOKEN_QUERY = 0x0008;
    private const int TokenIntegrityLevel = 25;

    /// <summary>The integrity RID (0x1000 Low, 0x2000 Medium, 0x3000 High, 0x4000 System), or null when it cannot be read.</summary>
    public static unsafe uint? CurrentRid()
    {
        if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, out nint token))
        {
            return null;
        }

        try
        {
            // TOKEN_MANDATORY_LABEL: a SID_AND_ATTRIBUTES whose SID is S-1-16-<rid>.
            byte* buffer = stackalloc byte[128];
            if (!GetTokenInformation(token, TokenIntegrityLevel, buffer, 128, out _))
            {
                return null;
            }

            nint sid = *(nint*)buffer;
            byte count = *GetSidSubAuthorityCount(sid);
            return count == 0 ? null : *GetSidSubAuthority(sid, (uint)(count - 1));
        }
        finally
        {
            CloseHandle(token);
        }
    }

    /// <summary>A name for the log: Low, Medium, High, System, or the RID in hex.</summary>
    public static string Describe(uint? rid) => rid switch
    {
        null => "unknown",
        0x0000 => "Untrusted",
        0x1000 => "Low",
        0x2000 => "Medium",
        0x2100 => "Medium+",
        0x3000 => "High",
        0x4000 => "System",
        _ => $"0x{rid:X4}",
    };

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(nint process, uint access, out nint token);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool GetTokenInformation(nint token, int infoClass, void* info, uint length, out uint returned);

    [LibraryImport("advapi32.dll")]
    private static unsafe partial byte* GetSidSubAuthorityCount(nint sid);

    [LibraryImport("advapi32.dll")]
    private static unsafe partial uint* GetSidSubAuthority(nint sid, uint index);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
