using System.Diagnostics;
using System.Windows.Threading;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>
/// Measures how long the UI thread is unavailable: a background thread repeatedly queues an empty
/// operation at <see cref="DispatcherPriority.Input"/> (the priority of user input) and records how
/// long each one waits before it runs. The maximum is the longest freeze a user would feel.
/// </summary>
internal sealed class UiLatencyProbe : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly Thread _thread;
    private volatile bool _stop;
    private double _maxMs;
    private int _samples;
    private double _totalMs;

    public UiLatencyProbe(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _thread = new Thread(Run) { IsBackground = true, Name = "UI latency probe" };
        _thread.Start();
    }

    public double MaxMs => Volatile.Read(ref _maxMs);

    public int Samples => Volatile.Read(ref _samples);

    public double MeanMs => _samples == 0 ? 0 : _totalMs / _samples;

    private void Run()
    {
        while (!_stop)
        {
            long t0 = Stopwatch.GetTimestamp();
            try
            {
                _dispatcher.Invoke(static () => { }, DispatcherPriority.Input);
            }
            catch (TaskCanceledException)
            {
                return; // dispatcher shut down
            }

            double ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
            _totalMs += ms;
            Interlocked.Increment(ref _samples);
            if (ms > _maxMs) Volatile.Write(ref _maxMs, ms);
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

    public override string ToString() => $"UI max wait {MaxMs:0.0} ms, mean {MeanMs:0.00} ms over {Samples} samples";
}
