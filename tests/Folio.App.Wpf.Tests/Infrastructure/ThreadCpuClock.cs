using System.Runtime.InteropServices;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>
/// CPU time (user + kernel) consumed by one native thread, readable from any thread. Used to tell a
/// UI thread that is busy (CPU time grows with the stall) from one that is waiting or not scheduled
/// (CPU time does not grow). Windows updates these counters at clock-tick granularity (~15.6 ms).
/// </summary>
internal sealed class ThreadCpuClock : IDisposable
{
    private const uint ThreadQueryLimitedInformation = 0x0800;
    private readonly IntPtr _handle;

    private ThreadCpuClock(IntPtr handle) => _handle = handle;

    /// <summary>A clock for the calling thread.</summary>
    public static ThreadCpuClock ForCurrentThread()
    {
        IntPtr handle = OpenThread(ThreadQueryLimitedInformation, false, GetCurrentThreadId());
        if (handle == IntPtr.Zero) throw new InvalidOperationException($"OpenThread failed: {Marshal.GetLastPInvokeError()}");
        return new ThreadCpuClock(handle);
    }

    /// <summary>CPU time used so far, in milliseconds; NaN if it cannot be read.</summary>
    public double ReadMs() =>
        GetThreadTimes(_handle, out _, out _, out long kernel, out long user) ? (kernel + user) / 10_000.0 : double.NaN;

    public void Dispose() => CloseHandle(_handle);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenThread(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint threadId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetThreadTimes(IntPtr thread, out long creation, out long exit, out long kernel, out long user);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
