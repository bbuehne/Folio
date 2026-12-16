using System.Diagnostics;
using System.Windows.Threading;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>
/// One measurement window of UI responsiveness: the latency probe (foreground delay asserted,
/// Input-priority delay logged, each sampled continuously on its own thread, ADR 0831), the UI-thread
/// operation and message monitor, UI-thread CPU time
/// and GC pauses (attribution), all timed from the same origin so the log lines
/// can be lined up ("at +N ms").
/// </summary>
internal sealed class UiResponsiveness
{
    private readonly long _origin = Stopwatch.GetTimestamp();
    private readonly UiThreadMonitor _monitor;
    private readonly GcPauseRecorder _gc;
    private readonly ThreadCpuClock _uiCpu = ThreadCpuClock.ForCurrentThread();
    private readonly UiStallSampler _stalls;
    private readonly uint? _hardFaultsAtStart = UiStallSampler.QueryOwnHardFaults();
    private uint? _hardFaultsAtStop;

    /// <summary>Starts measuring. Call on the dispatcher's thread.</summary>
    public UiResponsiveness(Dispatcher dispatcher)
    {
        _gc = new GcPauseRecorder(_origin);
        _monitor = new UiThreadMonitor(dispatcher, _origin);
        Probe = new UiLatencyProbe(dispatcher, _origin, _uiCpu);
        _stalls = new UiStallSampler(UiStallSampler.CurrentThreadId(), _origin, () => Probe.ForegroundPendingSince, () => _monitor.Phase);
    }

    public UiLatencyProbe Probe { get; }

    /// <summary>Longest time the UI thread was unavailable to foreground work (see <see cref="UiLatencyProbe"/>).</summary>
    public double MaxBlockedMs => Probe.MaxMs;

    /// <summary>Stops measuring. Call on the dispatcher's thread.</summary>
    public async Task StopAsync()
    {
        await Probe.StopAsync();
        _hardFaultsAtStop = UiStallSampler.QueryOwnHardFaults();
        _monitor.Dispose();
        await _gc.StopAsync();
        _gc.Dispose();
        _uiCpu.Dispose();
    }

    public override string ToString() =>
        $"{Probe}; {_stalls}; {_monitor}; {_gc}; hard page faults of this process in the window " +
        $"{(_hardFaultsAtStart is uint a && _hardFaultsAtStop is uint b ? (b - a).ToString(System.Globalization.CultureInfo.InvariantCulture) : "?")}; {Environment.ProcessorCount} logical processors, server GC {System.Runtime.GCSettings.IsServerGC}, " +
        $"GC latency mode {System.Runtime.GCSettings.LatencyMode}";
}
