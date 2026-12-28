using Microsoft.Extensions.Logging;
using ObjCRuntime;
using WebKit;

namespace Folio.App.Maui.WebHost;

/// <summary>
/// Laying a page out for paper makes the main thread wait for the page's process, without a limit. A page whose script never ends would hold
/// all of Folio for good. This ends that process, from a thread of its own, when the wait is too long; the wait is over then.
/// </summary>
internal sealed class PageWatchdog : IDisposable
{
    private static readonly Selector ProcessId = new("_webProcessIdentifier");

    private readonly Lock _gate = new();
    private readonly Timer _timer;
    private readonly int _process;
    private readonly TimeSpan _limit;
    private readonly ILogger _log;
    private bool _over;

    private PageWatchdog(int process, TimeSpan limit, ILogger log)
    {
        _process = process;
        _limit = limit;
        _log = log;
        _timer = new Timer(_ => Bite(), null, limit, Timeout.InfiniteTimeSpan);
    }

    /// <summary>The page took too long and was ended.</summary>
    public bool Ended { get; private set; }

    /// <summary>Watches <paramref name="web"/> until it is disposed. Null when this macOS does not name the process (not public API).</summary>
    public static PageWatchdog? Start(WKWebView web, TimeSpan limit, ILogger log)
    {
        int process = web.RespondsToSelector(ProcessId) ? Messages.SendInt32(web.Handle, ProcessId.Handle) : 0;
        return process > 1 ? new PageWatchdog(process, limit, log) : null;
    }

    /// <summary>A wait is over; the time starts again for the next one.</summary>
    public void Restart()
    {
        lock (_gate)
        {
            if (!_over && !Ended) _timer.Change(_limit, Timeout.InfiniteTimeSpan);
        }
    }

    public void Dispose()
    {
        lock (_gate) _over = true;
        _timer.Dispose();
    }

    private void Bite()
    {
        lock (_gate)
        {
            if (_over) return;
            Ended = Messages.EndPageProcess(_process);
            _log.LogWarning("A page did not let itself be laid out for paper in time; its process was ended: {Ended}", Ended);
        }
    }
}
