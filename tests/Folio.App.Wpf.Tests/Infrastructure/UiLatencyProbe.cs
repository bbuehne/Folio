using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>
/// Measures how long the UI thread is unavailable. A background thread posts a Win32 message to a
/// message-only window owned by the UI thread, waits until the UI thread has handled it, sleeps ~1 ms
/// and repeats, alternating two kinds of sample; for each it records two delays:
/// <list type="bullet">
/// <item><b>Queue delay</b>: from posting to the UI thread starting the work, timed on the UI thread.</item>
/// <item><b>Round trip</b> (diagnostic): from posting to the probe thread seeing the result; it also
/// contains the probe thread's own wake-up.</item>
/// </list>
/// The two kinds answer different questions (ADR 0092 as amended by folio-72m.23, and ADR 0134):
/// <list type="bullet">
/// <item><b>Foreground</b> (asserted): the posted message itself. It waits behind the running handler
/// and every message already posted to the thread, as a keystroke or click does (Windows hands input to
/// a thread only after its posted messages). This is "the UI thread was blocked for X ms".</item>
/// <item><b>Input priority</b> (diagnostic): on receiving the message the UI thread queues an empty
/// <see cref="DispatcherPriority.Input"/> operation; the delay runs until that operation starts. WPF
/// runs operations below <c>Loaded</c> only when no input or posted message is pending and otherwise
/// defers them to a 1 ms <c>WM_TIMER</c>, delivered only once the posted queue is empty, so this delay
/// also counts time the thread was busy with a steady stream of short posted messages.</item>
/// </list>
/// The probe never calls into the dispatcher from its own thread (folio-72m.29, ADR 0134): a
/// cross-thread <c>Dispatcher.Invoke</c> takes the dispatcher's internal lock and readies the UI thread
/// while holding it, and on a CPU-starved machine the probe thread was caught preempted inside that
/// lock while the UI thread waited for it for 260 ms to 1.1 s. A measurement that causes the stall it
/// reports is wrong; <c>PostMessage</c> takes no lock the UI thread waits on.
/// </summary>
/// <remarks>Create on the dispatcher's thread.</remarks>
internal sealed class UiLatencyProbe : IDisposable
{
    private const int ProbeMessage = 0x8000 + 0x31; // WM_APP + n

    private readonly Dispatcher _dispatcher;
    private readonly Thread _thread;
    private readonly long _origin;
    private readonly ThreadCpuClock? _uiCpu;
    private readonly Stats _foreground = new("Foreground (posted message)");
    private readonly Stats _input = new("Input-priority");
    private readonly HwndSource _window;
    private readonly nint _handle;
    private readonly AutoResetEvent _handled = new(false);
    private volatile bool _stop;
    private int _foregroundOursSamples;
    private long _foregroundPendingSince;
    private long _started;
    private double _cpuAtStart;

    /// <param name="origin">Stopwatch timestamp that "at +N ms" in <see cref="ToString"/> counts from.</param>
    /// <param name="uiCpu">CPU clock of the UI thread, to report how much of the longest delay the UI thread spent running.</param>
    public UiLatencyProbe(Dispatcher dispatcher, long? origin = null, ThreadCpuClock? uiCpu = null)
    {
        dispatcher.VerifyAccess();
        _dispatcher = dispatcher;
        _uiCpu = uiCpu;
        _origin = origin ?? Stopwatch.GetTimestamp();
        _window = new HwndSource(new HwndSourceParameters("Folio UI latency probe") { ParentWindow = -3, WindowStyle = 0 });
        _window.AddHook(OnMessage);
        _handle = _window.Handle;
        _thread = new Thread(Run) { IsBackground = true, Name = "UI latency probe" };
        _thread.Start();
    }

    /// <summary>Stopwatch timestamp at which the foreground sample now waiting was posted; 0 if none is waiting.</summary>
    public long ForegroundPendingSince => Volatile.Read(ref _foregroundPendingSince);

    /// <summary>Longest wait of a posted message before the UI thread handled it (the asserted quantity).</summary>
    public double MaxMs => _foreground.MaxQueueMs;

    /// <summary>Longest wait until an Input-priority operation ran (diagnostic, see the class remarks).</summary>
    public double MaxInputPriorityMs => _input.MaxQueueMs;

    public int Samples => _foreground.Samples + _input.Samples;

    /// <summary>Samples in which a window of the test process was the foreground window (focus taken from the user).</summary>
    public int ForegroundOursSamples => Volatile.Read(ref _foregroundOursSamples);

    // On the UI thread.
    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != ProbeMessage) return 0;
        handled = true;
        if (wParam == 0)
        {
            Volatile.Write(ref _foregroundPendingSince, 0);
            Record();
        }
        else
        {
            _dispatcher.BeginInvoke(DispatcherPriority.Input, Record);
        }

        return 0;
    }

    private void Record()
    {
        _started = Stopwatch.GetTimestamp();
        _cpuAtStart = _uiCpu?.ReadMs() ?? double.NaN;
        _handled.Set();
    }

    private void Run()
    {
        bool foreground = true;
        while (!_stop)
        {
            Stats stats = foreground ? _foreground : _input;
            long t0 = Stopwatch.GetTimestamp();
            double cpuAtPost = _uiCpu?.ReadMs() ?? double.NaN;
            if (foreground) Volatile.Write(ref _foregroundPendingSince, t0);
            if (!PostMessage(_handle, ProbeMessage, foreground ? 0 : 1, 0))
            {
                Volatile.Write(ref _foregroundPendingSince, 0);
                return; // window destroyed: the UI thread is shutting down
            }

            // The AutoResetEvent orders the UI thread's writes of _started/_cpuAtStart before these reads.
            bool done;
            while (!(done = _handled.WaitOne(100)))
            {
                if (_stop && !foreground) break; // an Input-priority sample may not run before shutdown
            }

            if (!done) return;

            long t1 = Stopwatch.GetTimestamp();
            stats.Add(
                Stopwatch.GetElapsedTime(t0, _started).TotalMilliseconds,
                Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds,
                Stopwatch.GetElapsedTime(_origin, t0).TotalMilliseconds,
                _cpuAtStart - cpuAtPost);
            if (TestWindows.ForegroundIsOurs()) _foregroundOursSamples++;
            foreground = !foreground;
            Thread.Sleep(1); // probe cadence, not a synchronization wait
        }
    }

    /// <summary>Stops the probe. Awaitable from the UI thread (a blocking join there would deadlock).</summary>
    public async Task StopAsync()
    {
        _stop = true;
        await Task.Run(() => _thread.Join());
        _window.RemoveHook(OnMessage);
        _window.Dispose();
        // _handled is not disposed: an Input-priority operation queued before the stop may still set it.
    }

    public void Dispose() => _stop = true;

    public override string ToString() => $"{_foreground}; {_input}; test process had the foreground window in {ForegroundOursSamples} samples";

    [DllImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(nint hwnd, int message, nint wParam, nint lParam);

    private sealed class Stats(string name)
    {
        private double _maxQueueMs;
        private double _maxQueueAtMs;
        private double _maxQueueUiCpuMs = double.NaN;
        private double _totalQueueMs;
        private double _maxRoundTripMs;
        private double _totalRoundTripMs;
        private int _samples;

        public double MaxQueueMs => Volatile.Read(ref _maxQueueMs);

        public int Samples => Volatile.Read(ref _samples);

        public void Add(double queueMs, double roundTripMs, double atMs, double uiCpuMs)
        {
            _totalQueueMs += queueMs;
            _totalRoundTripMs += roundTripMs;
            Interlocked.Increment(ref _samples);
            if (queueMs > _maxQueueMs)
            {
                _maxQueueAtMs = atMs;
                _maxQueueUiCpuMs = uiCpuMs;
                Volatile.Write(ref _maxQueueMs, queueMs);
            }

            if (roundTripMs > _maxRoundTripMs) _maxRoundTripMs = roundTripMs;
        }

        public override string ToString()
        {
            int n = Samples;
            return $"{name} UI delay max {MaxQueueMs:0.0} ms (at +{_maxQueueAtMs:0} ms, UI thread CPU in it {_maxQueueUiCpuMs:0} ms), " +
                   $"mean {(n == 0 ? 0 : _totalQueueMs / n):0.00} ms, round trip max {_maxRoundTripMs:0.0} ms mean {(n == 0 ? 0 : _totalRoundTripMs / n):0.00} ms, {n} samples";
        }
    }
}
