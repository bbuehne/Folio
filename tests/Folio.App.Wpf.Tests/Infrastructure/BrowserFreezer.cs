using System.Runtime.InteropServices;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>
/// Simulates a WebView2 browser process starved of CPU (folio-6oh, ADR 0135): suspends it (<c>NtSuspendProcess</c>)
/// for <paramref name="frozen"/>, lets it run for <paramref name="running"/>, and repeats until disposed, which
/// resumes it. Only for a browser process this test process started.
/// </summary>
internal sealed class BrowserFreezer : IDisposable
{
    private const uint ProcessSuspendResume = 0x0800;

    private readonly IntPtr _process;
    private readonly Thread _thread;
    private readonly CancellationTokenSource _stop = new();
    private readonly TimeSpan _frozen;
    private readonly TimeSpan _running;
    private int _cycles;

    public BrowserFreezer(int browserProcessId, TimeSpan frozen, TimeSpan running)
    {
        _frozen = frozen;
        _running = running;
        _process = OpenProcess(ProcessSuspendResume, false, browserProcessId);
        if (_process == IntPtr.Zero) throw new InvalidOperationException($"Cannot open the browser process {browserProcessId} (error {Marshal.GetLastPInvokeError()}).");
        _thread = new Thread(Run) { IsBackground = true, Name = "Browser freezer", Priority = ThreadPriority.Highest };
        _thread.Start();
    }

    /// <summary>Completed suspend/resume cycles.</summary>
    public int Cycles => Volatile.Read(ref _cycles);

    private void Run()
    {
        while (!_stop.IsCancellationRequested)
        {
            _ = NtSuspendProcess(_process);
            try
            {
                _stop.Token.WaitHandle.WaitOne(_frozen);
            }
            finally
            {
                _ = NtResumeProcess(_process);
            }

            Interlocked.Increment(ref _cycles);
            _stop.Token.WaitHandle.WaitOne(_running);
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        bool stopped = _thread.Join(TestTimeouts.ThreadStartStop); // bounded (folio-04g); the browser is resumed either way
        _ = NtResumeProcess(_process); // balanced already; harmless if not suspended
        CloseHandle(_process);
        if (!stopped)
        {
            throw new TimeoutException($"The browser freezer thread did not stop within {TestTimeouts.ThreadStartStop.TotalSeconds:0} s.");
        }

        _stop.Dispose();
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int processId);

    [DllImport("ntdll.dll")]
    private static extern int NtSuspendProcess(IntPtr process);

    [DllImport("ntdll.dll")]
    private static extern int NtResumeProcess(IntPtr process);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
