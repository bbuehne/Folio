using System.Diagnostics;

namespace Folio.Perf;

/// <summary>
/// Measures how long Folio's UI thread stays away from its message loop, from outside the process: a background thread
/// sends <c>WM_NULL</c> to one of Folio's top-level windows with <c>SendMessageTimeout</c> about every 10 ms and records
/// how long each round trip took. A round trip longer than a frame means the UI thread was busy that long (the classic
/// "not responding" probe Windows itself uses). All Folio windows share one UI thread.
/// </summary>
internal sealed class UiPinger : IDisposable
{
    private readonly int _pid;
    private readonly Thread _thread;
    private readonly Lock _gate = new();
    private volatile bool _stop;
    private double _maxMs;
    private int _over50;
    private int _over250;
    private int _samples;

    public UiPinger(int pid)
    {
        _pid = pid;
        _thread = new Thread(Run) { IsBackground = true, Name = "Folio.Perf UI ping" };
        _thread.Start();
    }

    /// <summary>Starts a new measurement window.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _maxMs = 0;
            _over50 = 0;
            _over250 = 0;
            _samples = 0;
        }
    }

    public UiBlocking Read()
    {
        lock (_gate)
        {
            return new UiBlocking(_maxMs, _over50, _over250, _samples);
        }
    }

    public void Dispose()
    {
        _stop = true;
        _thread.Join(TimeSpan.FromSeconds(15));
    }

    private void Run()
    {
        nint hwnd = 0;
        while (!_stop)
        {
            if (hwnd == 0)
            {
                List<nint> windows = Native.VisibleTopLevelWindows(_pid);
                hwnd = windows.Count > 0 ? windows[0] : 0;
                if (hwnd == 0)
                {
                    Thread.Sleep(10);
                    continue;
                }
            }

            long t0 = Stopwatch.GetTimestamp();
            bool answered = Native.Ping(hwnd, 10_000);
            double ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
            if (!answered)
            {
                // The window closed (or the thread hung for 10 s, which still counts below).
                hwnd = 0;
                if (ms < 9_000)
                {
                    continue;
                }
            }

            lock (_gate)
            {
                _samples++;
                _maxMs = Math.Max(_maxMs, ms);
                if (ms > 50)
                {
                    _over50++;
                }

                if (ms > 250)
                {
                    _over250++;
                }
            }

            Thread.Sleep(10);
        }
    }
}

/// <summary>Longest UI-thread round trip in the window, how many exceeded 50 and 250 ms, and how many were taken.</summary>
internal sealed record UiBlocking(double MaxMs, int Over50, int Over250, int Samples)
{
    public override string ToString() => $"max {MaxMs:0} ms, >50 ms x{Over50}, >250 ms x{Over250} ({Samples} pings)";
}
