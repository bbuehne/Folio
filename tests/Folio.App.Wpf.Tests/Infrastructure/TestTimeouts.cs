using System.Runtime.InteropServices;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>
/// Upper bounds on the waits that hold a whole test (folio-04g, ADR 0843). Every wait in the shell tests is bounded,
/// so a hang fails its own test with a message saying where, instead of holding the test host until CI's job timeout
/// (CI run 50186209225 sat 34 minutes with no output). Each bound is far above the slowest passing case and below the
/// 8-minute hang dump timeout of CI, so the bounded wait fails first and the dump is left for hangs outside these waits.
/// </summary>
internal static class TestTimeouts
{
    /// <summary>One test body on the shared UI thread (<see cref="WpfUiThread.RunAsync(Func{Task})"/>). The slowest takes about 70 s on CI.</summary>
    public static readonly TimeSpan UiThreadTest = TimeSpan.FromMinutes(5);

    /// <summary>One <see cref="Sta.Run"/> body. The slowest take about 2 s on CI.</summary>
    public static readonly TimeSpan StaThreadTest = TimeSpan.FromMinutes(2);

    /// <summary>Starting or stopping a helper thread (a dispatcher, a sampler, the browser freezer).</summary>
    public static readonly TimeSpan ThreadStartStop = TimeSpan.FromSeconds(30);

    /// <summary>How long a stuck UI thread gets to answer a <c>Send</c>-priority no-op before it is called blocked.</summary>
    public static readonly TimeSpan ResponsivenessProbe = TimeSpan.FromSeconds(10);
}

/// <summary>Describes a thread that did not finish in time, for the timeout message.</summary>
internal static class StuckThread
{
    /// <summary>The calling thread's id as the OS knows it (what <see cref="NativeStack"/> needs).</summary>
    public static uint CurrentNativeId() => GetCurrentThreadId();

    /// <summary>
    /// The thread's native stack (module+offset frames; JIT-compiled frames are named only with FOLIO_TEST_JIT_NAMES=1).
    /// Captured on a helper thread and given at most a few seconds, so a capture that cannot complete never becomes a
    /// second hang; on failure the reason is returned instead.
    /// </summary>
    public static string NativeStackOf(uint nativeThreadId)
    {
        if (nativeThreadId == 0) return "(thread id unknown)";
        string result = "(stack capture did not finish)";
        var capture = new Thread(() =>
        {
            try
            {
                using var stack = new NativeStack(nativeThreadId);
                result = stack.Capture();
            }
            catch (Exception ex)
            {
                result = $"(stack capture failed: {ex.GetType().Name}: {ex.Message})";
            }
        })
        {
            IsBackground = true,
            Name = "Stuck thread stack capture",
        };
        capture.Start();
        return capture.Join(TimeSpan.FromSeconds(5)) ? result : "(stack capture did not finish in 5 s)";
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
