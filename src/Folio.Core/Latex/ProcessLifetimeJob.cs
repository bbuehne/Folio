using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Folio.Core.Latex;

/// <summary>
/// Ties a program Folio started, and everything that program starts, to Folio's own life. Windows ends the programs in a
/// job when the last handle to the job closes, and it closes Folio's handle however Folio ends, also when it is ended by
/// force. The handle is not inherited, so no other program can keep the job open.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class ProcessLifetimeJob : IDisposable
{
    private const int ExtendedLimitInformation = 9;
    private const uint KillOnJobClose = 0x2000;

    private readonly SafeFileHandle _job;

    private ProcessLifetimeJob(SafeFileHandle job) => _job = job;

    /// <summary>
    /// Puts <paramref name="process"/> in a new job. Null when Windows refuses, for example because the program has already
    /// ended; the caller's own time limit and cancellation work without the job.
    /// </summary>
    public static ProcessLifetimeJob? TryAttach(Process process)
    {
        SafeFileHandle job = CreateJobObject(IntPtr.Zero, IntPtr.Zero);
        var limits = new ExtendedLimits { Basic = { LimitFlags = KillOnJobClose } };
        try
        {
            if (!job.IsInvalid
                && SetInformationJobObject(job, ExtendedLimitInformation, in limits, Marshal.SizeOf<ExtendedLimits>())
                && AssignProcessToJobObject(job, process.SafeHandle))
            {
                return new ProcessLifetimeJob(job);
            }
        }
        catch (InvalidOperationException)
        {
            // The process has ended and its handle is gone.
        }

        job.Dispose();
        return null;
    }

    /// <summary>Closes the job, which ends whatever is still running in it.</summary>
    public void Dispose() => _job.Dispose();

    [LibraryImport("kernel32.dll", EntryPoint = "CreateJobObjectW", SetLastError = true)]
    private static partial SafeFileHandle CreateJobObject(IntPtr securityAttributes, IntPtr name);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetInformationJobObject(SafeFileHandle job, int informationClass, in ExtendedLimits information, int length);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public BasicLimits Basic;
        public IoCounters Io;
        public nuint ProcessMemoryLimit;
        public nuint JobMemoryLimit;
        public nuint PeakProcessMemoryUsed;
        public nuint PeakJobMemoryUsed;
    }
}
