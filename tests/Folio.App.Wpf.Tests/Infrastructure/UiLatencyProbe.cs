using System.Diagnostics;
using System.Windows.Threading;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>
/// Measures how long the UI thread is unavailable. A background thread queues an empty dispatcher
/// operation, waits for it, sleeps ~1 ms and repeats, alternating two priorities; for each sample it
/// records two delays:
/// <list type="bullet">
/// <item><b>Queue delay</b>: from queuing the operation to it starting, timed on the UI thread.</item>
/// <item><b>Round trip</b> (diagnostic): from queuing to the probe thread seeing the result; it also
/// contains the probe thread's own wake-up after the operation ran.</item>
/// </list>
/// The two priorities answer different questions (see ADR 0092, amended by folio-72m.23):
/// <list type="bullet">
/// <item><see cref="DispatcherPriority.Send"/> (foreground, asserted): the dispatcher's next
/// processing pass, which waits behind the running handler and the posted messages already in the
/// queue, as a keystroke or click does. This is "the UI thread was blocked for X ms".</item>
/// <item><see cref="DispatcherPriority.Input"/> (diagnostic): WPF runs operations below
/// <c>Loaded</c> only when no input or posted message is pending (<c>Dispatcher.IsInputPending</c>
/// tests <c>QS_POSTMESSAGE</c>) and otherwise defers them to a 1 ms <c>WM_TIMER</c>, which Windows
/// delivers only once the posted queue is empty. So this delay also counts time the thread was busy
/// with a steady stream of short posted messages (a 50 MB transfer posts hundreds), and timer
/// granularity.</item>
/// </list>
/// </summary>
internal sealed class UiLatencyProbe : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly Thread _thread;
    private readonly long _origin;
    private readonly ThreadCpuClock? _uiCpu;
    private readonly Stats _foreground = new(DispatcherPriority.Send);
    private readonly Stats _input = new(DispatcherPriority.Input);
    private volatile bool _stop;
    private int _foregroundOursSamples;

    /// <param name="origin">Stopwatch timestamp that "at +N ms" in <see cref="ToString"/> counts from.</param>
    /// <param name="uiCpu">CPU clock of the UI thread, to report how much of the longest delay the UI thread spent running.</param>
    public UiLatencyProbe(Dispatcher dispatcher, long? origin = null, ThreadCpuClock? uiCpu = null)
    {
        _dispatcher = dispatcher;
        _uiCpu = uiCpu;
        _origin = origin ?? Stopwatch.GetTimestamp();
        _thread = new Thread(Run) { IsBackground = true, Name = "UI latency probe" };
        _thread.Start();
    }

    /// <summary>Longest wait of a foreground (Send-priority) operation before it started on the UI thread.</summary>
    public double MaxMs => _foreground.MaxQueueMs;

    /// <summary>Longest wait of an Input-priority operation (diagnostic, see the class remarks).</summary>
    public double MaxInputPriorityMs => _input.MaxQueueMs;

    public int Samples => _foreground.Samples + _input.Samples;

    private void Run()
    {
        bool foreground = true;
        while (!_stop)
        {
            Stats stats = foreground ? _foreground : _input;
            foreground = !foreground;
            long t0 = Stopwatch.GetTimestamp();
            long started = 0;
            double cpuAtPost = _uiCpu?.ReadMs() ?? double.NaN;
            double cpuAtStart = double.NaN;
            try
            {
                _dispatcher.Invoke(
                    () =>
                    {
                        started = Stopwatch.GetTimestamp();
                        cpuAtStart = _uiCpu?.ReadMs() ?? double.NaN;
                    },
                    stats.Priority);
            }
            catch (TaskCanceledException)
            {
                return; // dispatcher shut down
            }

            long t1 = Stopwatch.GetTimestamp();
            stats.Add(
                Stopwatch.GetElapsedTime(t0, started).TotalMilliseconds,
                Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds,
                Stopwatch.GetElapsedTime(_origin, t0).TotalMilliseconds,
                cpuAtStart - cpuAtPost);
            if (TestWindows.ForegroundIsOurs()) _foregroundOursSamples++;
            Thread.Sleep(1); // probe cadence, not a synchronization wait
        }
    }

    /// <summary>Stops the probe. Awaitable from the UI thread (a blocking join there would deadlock).</summary>
    public async Task StopAsync()
    {
        _stop = true;
        await Task.Run(() => _thread.Join());
    }

    public void Dispose() => _stop = true;

    /// <summary>Samples in which a window of the test process was the foreground window (focus taken from the user).</summary>
    public int ForegroundOursSamples => Volatile.Read(ref _foregroundOursSamples);

    public override string ToString() => $"{_foreground}; {_input}; test process had the foreground window in {ForegroundOursSamples} samples";

    private sealed class Stats(DispatcherPriority priority)
    {
        private double _maxQueueMs;
        private double _maxQueueAtMs;
        private double _maxQueueUiCpuMs = double.NaN;
        private double _totalQueueMs;
        private double _maxRoundTripMs;
        private double _totalRoundTripMs;
        private int _samples;

        public DispatcherPriority Priority { get; } = priority;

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
            return $"{Priority}-priority UI delay max {MaxQueueMs:0.0} ms (at +{_maxQueueAtMs:0} ms, UI thread CPU in it {_maxQueueUiCpuMs:0} ms), " +
                   $"mean {(n == 0 ? 0 : _totalQueueMs / n):0.00} ms, round trip max {_maxRoundTripMs:0.0} ms mean {(n == 0 ? 0 : _totalRoundTripMs / n):0.00} ms, {n} samples";
        }
    }
}
