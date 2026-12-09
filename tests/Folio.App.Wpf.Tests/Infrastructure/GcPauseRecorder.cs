using System.Diagnostics;
using System.Diagnostics.Tracing;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>
/// Records garbage-collection pauses during a measurement window, so a UI stall can be attributed
/// to (or ruled out as) a GC pause: the total from <see cref="GC.GetTotalPauseDuration"/>, collection
/// counts per generation, and each pause (runtime events GCSuspendEEBegin to GCRestartEEEnd) with the
/// generation and type of the collection in it.
/// </summary>
internal sealed class GcPauseRecorder : EventListener
{
    private const int GcStart = 1;
    private const int GcRestartEeEnd = 3;
    private const int GcSuspendEeBegin = 9;
    private const EventKeywords GcKeyword = (EventKeywords)0x1;

    private readonly object _gate = new();
    private readonly List<(DateTime Start, double Ms, string Kind)> _pauses = [];
    private readonly TimeSpan _pauseAtStart;
    private readonly int[] _countsAtStart;
    private readonly DateTime _originUtc;
    private DateTime? _suspendStart;
    private string _lastGc = "";
    private TimeSpan _pauseTotal;
    private int[] _countsTotal = [];
    private bool _stopped;

    public GcPauseRecorder(long origin)
    {
        // Map the Stopwatch origin onto the UTC clock the events carry.
        _originUtc = DateTime.UtcNow - Stopwatch.GetElapsedTime(origin);
        _pauseAtStart = GC.GetTotalPauseDuration();
        _countsAtStart = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
    }

    public double MaxPauseMs
    {
        get
        {
            lock (_gate) return _pauses.Count == 0 ? 0 : _pauses.Max(p => p.Ms);
        }
    }

    protected override void OnEventSourceCreated(EventSource eventSource)
    {
        if (eventSource.Name == "Microsoft-Windows-DotNETRuntime")
        {
            EnableEvents(eventSource, EventLevel.Informational, GcKeyword);
        }
    }

    protected override void OnEventWritten(EventWrittenEventArgs e)
    {
        lock (_gate)
        {
            if (_stopped) return;
            switch (e.EventId)
            {
                case GcSuspendEeBegin:
                    _suspendStart = e.TimeStamp;
                    break;
                case GcStart:
                    _lastGc = $"gen{Payload(e, "Depth")} {Type(Payload(e, "Type"))} {Payload(e, "Reason")}";
                    break;
                case GcRestartEeEnd when _suspendStart is { } start:
                    _pauses.Add((start, (e.TimeStamp - start).TotalMilliseconds, _lastGc));
                    _suspendStart = null;
                    _lastGc = "";
                    break;
            }
        }
    }

    /// <summary>Ends the window. Runtime events arrive with a short delay, so wait briefly for stragglers.</summary>
    public async Task StopAsync()
    {
        _pauseTotal = GC.GetTotalPauseDuration() - _pauseAtStart;
        _countsTotal = [GC.CollectionCount(0) - _countsAtStart[0], GC.CollectionCount(1) - _countsAtStart[1], GC.CollectionCount(2) - _countsAtStart[2]];
        await Task.Delay(TimeSpan.FromSeconds(1.5));
        lock (_gate) _stopped = true;
    }

    private static string Payload(EventWrittenEventArgs e, string name)
    {
        int i = e.PayloadNames?.IndexOf(name) ?? -1;
        return i >= 0 && e.Payload is { } p ? Convert.ToString(p[i], System.Globalization.CultureInfo.InvariantCulture) ?? "" : "?";
    }

    // GCType: 0 non-concurrent (blocking), 1 background, 2 foreground (blocking, during a background GC).
    private static string Type(string type) => type switch
    {
        "0" => "blocking",
        "1" => "background",
        "2" => "foreground",
        _ => type,
    };

    public override string ToString()
    {
        lock (_gate)
        {
            IEnumerable<string> longest = _pauses.OrderByDescending(p => p.Ms).Take(5)
                .Select(p => $"{p.Ms:0.0} ms at +{(p.Start - _originUtc).TotalMilliseconds:0} ({p.Kind})");
            return $"GC: {_pauses.Count} pauses, total {_pauseTotal.TotalMilliseconds:0} ms (GetTotalPauseDuration), " +
                   $"collections gen0/1/2 {string.Join("/", _countsTotal)}, longest: {string.Join(", ", longest)}";
        }
    }
}
