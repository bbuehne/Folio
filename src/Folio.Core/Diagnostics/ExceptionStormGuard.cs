namespace Folio.Core.Diagnostics;

/// <summary>
/// Decides when unhandled exceptions on the UI thread stop being survivable (ADR 0800). One exception from a failed
/// action is logged and Folio keeps running; <see cref="Threshold"/> of them within <see cref="Window"/> means the UI
/// is failing in a loop (every layout pass or timer tick throws), so the shell flushes the unsaved buffers, writes a
/// crash report and ends the process instead of showing error after error. Thread safe.
/// </summary>
public sealed class ExceptionStormGuard
{
    private readonly Queue<long> _recent = new();
    private readonly TimeProvider _time;
    private readonly object _gate = new();

    /// <param name="threshold">How many exceptions within <paramref name="window"/> are a storm (at least 2).</param>
    /// <param name="window">The sliding window.</param>
    /// <param name="time">The clock; tests pass a fake one.</param>
    public ExceptionStormGuard(int threshold = 5, TimeSpan? window = null, TimeProvider? time = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(threshold, 2);
        Threshold = threshold;
        Window = window ?? TimeSpan.FromSeconds(30);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(Window, TimeSpan.Zero);
        _time = time ?? TimeProvider.System;
    }

    /// <summary>Exceptions within <see cref="Window"/> that make a storm.</summary>
    public int Threshold { get; }

    /// <summary>The sliding window.</summary>
    public TimeSpan Window { get; }

    /// <summary>Records one exception; true when it completes a storm.</summary>
    public bool Record()
    {
        long now = _time.GetTimestamp();
        lock (_gate)
        {
            _recent.Enqueue(now);
            while (_recent.Count > 0 && _time.GetElapsedTime(_recent.Peek(), now) > Window)
            {
                _recent.Dequeue();
            }

            return _recent.Count >= Threshold;
        }
    }
}
