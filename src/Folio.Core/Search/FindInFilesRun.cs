using System.Threading.Channels;

namespace Folio.Core.Search;

/// <summary>
/// One running search. <see cref="Results"/> streams one <see cref="FileSearchResult"/> per file with matches, as soon as the
/// file is searched; it ends when the search ends, however it ends. <see cref="Completion"/> never faults or cancels: the way
/// the search ended is in <see cref="FindInFilesSummary.Status"/>.
/// </summary>
public sealed class FindInFilesRun : IDisposable
{
    private readonly Channel<FileSearchResult> _results =
        Channel.CreateUnbounded<FileSearchResult>(new UnboundedChannelOptions { SingleReader = false, SingleWriter = false });

    private readonly TaskCompletionSource<FindInFilesSummary> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _internal = new();
    private readonly CancellationTokenSource _linked;
    private readonly CancellationToken _callerToken;
    private readonly Lock _lock = new();
    private bool _cancelRequested;
    private bool _finished;

    internal FindInFilesRun(FindInFilesQuery query, CancellationToken callerToken)
    {
        Query = query;
        _callerToken = callerToken;
        _linked = CancellationTokenSource.CreateLinkedTokenSource(callerToken, _internal.Token);
        Token = _linked.Token;
    }

    /// <summary>The query this run searches for.</summary>
    public FindInFilesQuery Query { get; }

    /// <summary>
    /// Matches per file, in the order files finish (not path order). Each result is delivered once, to whichever reader takes it;
    /// read it from one place.
    /// </summary>
    public IAsyncEnumerable<FileSearchResult> Results => _results.Reader.ReadAllAsync();

    /// <summary>The totals; completes after the last result has been written to <see cref="Results"/>.</summary>
    public Task<FindInFilesSummary> Completion => _completion.Task;

    internal CancellationToken Token { get; }

    internal bool CancelledByCaller
    {
        get
        {
            lock (_lock)
            {
                return _cancelRequested || _callerToken.IsCancellationRequested;
            }
        }
    }

    /// <summary>Stops the search as soon as possible. Results already delivered stay valid. Safe to call any time, repeatedly.</summary>
    public void Cancel()
    {
        lock (_lock)
        {
            _cancelRequested = true;
            if (!_finished)
            {
                _internal.Cancel();
            }
        }
    }

    /// <summary>Cancels the search (<see cref="Cancel"/>).</summary>
    public void Dispose() => Cancel();

    internal void Publish(FileSearchResult result) => _results.Writer.TryWrite(result);

    /// <summary>Stops the workers without marking the run as cancelled by the caller (the match cap was reached).</summary>
    internal void StopInternally()
    {
        lock (_lock)
        {
            if (!_finished)
            {
                _internal.Cancel();
            }
        }
    }

    internal void CompleteInvalid(string error) => Complete(new FindInFilesSummary { Status = FindInFilesStatus.InvalidQuery, ErrorMessage = error });

    internal void Complete(FindInFilesSummary summary)
    {
        lock (_lock)
        {
            if (_finished)
            {
                return;
            }

            _finished = true;
            _linked.Dispose();
            _internal.Dispose();
        }

        _results.Writer.TryComplete();
        _completion.TrySetResult(summary);
    }
}

/// <summary>
/// The search of one Find in Files panel: starting a search cancels the one before it, so only the newest run delivers results
/// (SPEC 5.7 "stays responsive"). Thread-safe.
/// </summary>
public sealed class FindInFilesSession : IDisposable
{
    private readonly FindInFilesEngine _engine;
    private readonly Lock _lock = new();
    private FindInFilesRun? _current;
    private bool _disposed;

    /// <param name="engine">Null for an engine on the real file system with the default limits.</param>
    public FindInFilesSession(FindInFilesEngine? engine = null) => _engine = engine ?? new FindInFilesEngine();

    /// <summary>The newest run, or null before the first search.</summary>
    public FindInFilesRun? Current
    {
        get
        {
            lock (_lock)
            {
                return _current;
            }
        }
    }

    /// <summary>Cancels the current run (if any) and starts <paramref name="query"/>.</summary>
    /// <exception cref="ObjectDisposedException">The session was disposed.</exception>
    public FindInFilesRun Start(FindInFilesQuery query)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _current?.Cancel();
            _current = _engine.Start(query);
            return _current;
        }
    }

    /// <summary>Cancels the current run, if any.</summary>
    public void Cancel()
    {
        lock (_lock)
        {
            _current?.Cancel();
        }
    }

    /// <summary>Cancels the current run; later <see cref="Start"/> calls throw.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            _current?.Cancel();
        }
    }
}
