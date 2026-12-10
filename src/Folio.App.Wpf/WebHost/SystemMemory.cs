using System.Runtime.InteropServices;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// The memory-pressure test for the pre-warmed spare editor (ADR 0018 amendment): the spare's renderer costs about
/// 60 MiB, so it is not created, and is disposed, while physical memory is short. Uses <c>GlobalMemoryStatusEx</c>.
/// </summary>
internal static partial class SystemMemory
{
    /// <summary>Memory load (percent of physical memory in use) at or above which memory counts as low.</summary>
    public const uint LowMemoryLoadPercent = 90;

    /// <summary>Available physical memory below which memory counts as low.</summary>
    public const ulong LowAvailableBytes = 1UL << 30;

    /// <summary>
    /// True when physical memory in use is at or above <see cref="LowMemoryLoadPercent"/>, or less than
    /// <see cref="LowAvailableBytes"/> is available. False if the query fails (the spare is an optimisation; a failed
    /// query should not decide for it either way, and it is still bounded by the live-editor cap).
    /// </summary>
    public static bool IsLow()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref status)) return false;
        return status.MemoryLoad >= LowMemoryLoadPercent || status.AvailablePhysical < LowAvailableBytes;
    }

    /// <summary>MEMORYSTATUSEX (sysinfoapi.h).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
