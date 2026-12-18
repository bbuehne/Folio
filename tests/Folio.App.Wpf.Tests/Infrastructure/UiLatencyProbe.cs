using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>
/// Measures how long the UI thread is unavailable. Two background threads, one per kind of sample, each
/// post a Win32 message to a message-only window owned by the UI thread, wait until the UI thread has
/// handled it, sleep ~1 ms and repeat; for each sample they record two delays:
/// <list type="bullet">
/// <item><b>Queue delay</b>: from posting to the UI thread starting the work, timed on the UI thread.</item>
/// <item><b>Round trip</b> (diagnostic): from posting to the probe thread seeing the result; it also
/// contains the probe thread's own wake-up.</item>
/// </list>
/// The two kinds answer different questions (ADR 0092 as amended by folio-72m.23, ADR 0134 and ADR 0831):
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
/// The kinds run on separate threads so that a foreground sample is always in flight (ADR 0831, folio-8t9).
/// One thread used to alternate them; while it waited on an Input-priority sample, which is deferred for as
/// long as posted messages keep arriving, no foreground message was posted, so a stall that fell in that
/// wait was missed by the asserted maximum (10 of 10 local runs of FindInFilesPanelTests, 320 to 370 ms)
/// and <see cref="UiStallSampler"/>, which watches the pending foreground sample, recorded no stack for it.
/// The probe never calls into the dispatcher from its own threads (folio-72m.29, ADR 0134): a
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
    private readonly long _origin;
    private readonly ThreadCpuClock? _uiCpu;
    private readonly Sampler _foreground;
    private readonly Sampler _input;
    private readonly Action _recordInput;
    private readonly HwndSource _window;
    private readonly nint _handle;
    private volatile bool _stop;
    private int _foregroundOursSamples;
    private long _foregroundPendingSince;

    /// <param name="origin">Stopwatch timestamp that "at +N ms" in <see cref="ToString"/> counts from.</param>
    /// <param name="uiCpu">CPU clock of the UI thread, to report how much of the longest delay the UI thread spent running.</param>
    public UiLatencyProbe(Dispatcher dispatcher, long? origin = null, ThreadCpuClock? uiCpu = null)
    {
        dispatcher.VerifyAccess();
        _dispatcher = dispatcher;
        _uiCpu = uiCpu;
        _origin = origin ?? Stopwatch.GetTimestamp();
        _foreground = new Sampler(new Stats("Foreground (posted message)"), 0);
        _input = new Sampler(new Stats("Input-priority"), 1);
        _recordInput = () => Record(_input);
        _window = new HwndSource(new HwndSourceParameters("Folio UI latency probe") { ParentWindow = -3, WindowStyle = 0 });
        _window.AddHook(OnMessage);
        _handle = _window.Handle;
        _foreground.Thread = new Thread(() => Run(_foreground)) { IsBackground = true, Name = "UI latency probe (foreground)" };
        _input.Thread = new Thread(() => Run(_input)) { IsBackground = true, Name = "UI latency probe (Input priority)" };
        _foreground.Thread.Start();
        _input.Thread.Start();
    }

    /// <summary>Stopwatch timestamp at which the foreground sample now waiting was posted; 0 if none is waiting.</summary>
    public long ForegroundPendingSince => Volatile.Read(ref _foregroundPendingSince);

    /// <summary>Longest wait of a posted message before the UI thread handled it (the asserted quantity).</summary>
    public double MaxMs => _foreground.Stats.MaxQueueMs;

    /// <summary>Longest wait until an Input-priority operation ran (diagnostic, see the class remarks).</summary>
    public double MaxInputPriorityMs => _input.Stats.MaxQueueMs;

    public int Samples => _foreground.Stats.Samples + _input.Stats.Samples;

    /// <summary>Samples in which a window of the test process was the foreground window (focus taken from the user).</summary>
    public int ForegroundOursSamples => Volatile.Read(ref _foregroundOursSamples);

    // On the UI thread.
    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != ProbeMessage) return 0;
        handled = true;
        if (wParam == _foreground.Kind)
        {
            Volatile.Write(ref _foregroundPendingSince, 0);
            Record(_foreground);
        }
        else
        {
            _dispatcher.BeginInvoke(DispatcherPriority.Input, _recordInput);
        }

        return 0;
    }

    private void Record(Sampler sampler)
    {
        sampler.Started = Stopwatch.GetTimestamp();
        sampler.CpuAtStart = _uiCpu?.ReadMs() ?? double.NaN;
        sampler.Handled.Set();
    }

    private void Run(Sampler sampler)
    {
        bool foreground = ReferenceEquals(sampler, _foreground);
        while (!_stop)
        {
            long t0 = Stopwatch.GetTimestamp();
            double cpuAtPost = _uiCpu?.ReadMs() ?? double.NaN;
            if (foreground) Volatile.Write(ref _foregroundPendingSince, t0);
            if (!PostMessage(_handle, ProbeMessage, sampler.Kind, 0))
            {
                if (foreground) Volatile.Write(ref _foregroundPendingSince, 0);
                return; // window destroyed: the UI thread is shutting down
            }

            // The AutoResetEvent orders the UI thread's writes of Started/CpuAtStart before these reads.
            bool done;
            while (!(done = sampler.Handled.WaitOne(100)))
            {
                if (_stop && !foreground) break; // an Input-priority sample may not run before shutdown
            }

            if (!done) return;

            long t1 = Stopwatch.GetTimestamp();
            sampler.Stats.Add(
                Stopwatch.GetElapsedTime(t0, sampler.Started).TotalMilliseconds,
                Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds,
                Stopwatch.GetElapsedTime(_origin, t0).TotalMilliseconds,
                sampler.CpuAtStart - cpuAtPost);
            if (TestWindows.ForegroundIsOurs()) Interlocked.Increment(ref _foregroundOursSamples);
            Thread.Sleep(1); // probe cadence, not a synchronization wait
        }
    }

    /// <summary>Stops the probe. Awaitable from the UI thread (a blocking join there would deadlock).</summary>
    public async Task StopAsync()
    {
        _stop = true;
        // Bounded (folio-04g): the foreground sampler waits for its last posted sample, which a blocked UI thread never handles.
        await Task.Run(() =>
        {
            if (!_foreground.Thread!.Join(TestTimeouts.ThreadStartStop) || !_input.Thread!.Join(TestTimeouts.ThreadStartStop))
            {
                throw new TimeoutException(
                    $"The UI latency probe did not stop within {TestTimeouts.ThreadStartStop.TotalSeconds:0} s: its last sample was never handled by the UI thread.");
            }
        });
        _window.RemoveHook(OnMessage);
        _window.Dispose();
        // The Handled events are not disposed: an Input-priority operation queued before the stop may still set one.
    }

    public void Dispose() => _stop = true;

    public override string ToString() => $"{_foreground.Stats}; {_input.Stats}; test process had the foreground window in {ForegroundOursSamples} samples";

    [DllImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(nint hwnd, int message, nint wParam, nint lParam);

    /// <summary>One kind of sample: its thread, its handshake with the UI thread, and its statistics.</summary>
    private sealed class Sampler(Stats stats, nint kind)
    {
        public Stats Stats { get; } = stats;

        public nint Kind { get; } = kind;

        public AutoResetEvent Handled { get; } = new(false);

        public Thread? Thread { get; set; }

        // Written by the UI thread before Handled.Set, read by the sampler's thread after WaitOne.
        public long Started { get; set; }

        public double CpuAtStart { get; set; }
    }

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
