using Folio.Core.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Core.History;

/// <summary>
/// <see cref="HistoryStore"/> as the recorder, the History panel and Settings use it: a seam so capture and the panel can be
/// tested with a failing or slow store.
/// </summary>
public interface IHistoryStore
{
    /// <summary>The limits and the on/off switch, read afresh by every operation.</summary>
    HistoryOptions Options { get; set; }

    /// <summary>The history folder (<see cref="HistoryStore.RootDirectory"/>), shown in Settings.</summary>
    string RootDirectory { get; }

    /// <summary>See <see cref="HistoryStore.RecordAsync"/>.</summary>
    Task<HistoryRecordResult> RecordAsync(HistoryRecordRequest request, CancellationToken cancellationToken = default);

    /// <summary>See <see cref="HistoryStore.MaintainAsync"/>.</summary>
    Task<HistoryMaintenanceResult> MaintainAsync(CancellationToken cancellationToken = default);

    /// <summary>See <see cref="HistoryStore.ListAsync"/>.</summary>
    Task<HistoryListResult> ListAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>See <see cref="HistoryStore.ReadAsync"/>.</summary>
    Task<HistoryReadResult> ReadAsync(string hash, CancellationToken cancellationToken = default);

    /// <summary>See <see cref="HistoryStore.ClearFileAsync"/>.</summary>
    Task<HistoryMaintenanceResult> ClearFileAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>See <see cref="HistoryStore.ClearAllAsync"/>.</summary>
    Task<HistoryMaintenanceResult> ClearAllAsync(CancellationToken cancellationToken = default);

    /// <summary>See <see cref="HistoryStore.GetSpaceUsedAsync"/>.</summary>
    Task<HistorySpaceUsed> GetSpaceUsedAsync(CancellationToken cancellationToken = default);
}

/// <summary>A queued version reached the store (<see cref="HistoryRecorder.Recorded"/>).</summary>
/// <param name="Request">What was queued (its path as the capture gave it).</param>
/// <param name="Status">How the record ended; null when it threw (logged).</param>
public sealed record HistoryRecordedEventArgs(HistoryRecordRequest Request, HistoryRecordStatus? Status);

/// <summary>Bounds and cadence of <see cref="HistoryRecorder"/> (ADR 0833 capture addendum).</summary>
public sealed record HistoryRecorderOptions
{
    /// <summary>Captures waiting to be written, at most. Default 256.</summary>
    public int MaxPendingCaptures { get; init; } = 256;

    /// <summary>
    /// Bytes of content waiting to be written, at most. Default 64 MiB. A single capture larger than this is still accepted when
    /// it is the only one waiting (it is what the file is now).
    /// </summary>
    public long MaxPendingBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>A maintenance pass is requested after this many stored versions. Default 100.</summary>
    public int MaintenanceEveryRecords { get; init; } = 100;

    /// <summary>A maintenance pass is requested this long after the previous request while Folio runs. Default one hour.</summary>
    public TimeSpan MaintenanceInterval { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Throws for values that cannot work.</summary>
    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxPendingCaptures, 1, nameof(MaxPendingCaptures));
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxPendingBytes, 1, nameof(MaxPendingBytes));
        ArgumentOutOfRangeException.ThrowIfLessThan(MaintenanceEveryRecords, 1, nameof(MaintenanceEveryRecords));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(MaintenanceInterval, TimeSpan.Zero, nameof(MaintenanceInterval));
    }
}

/// <summary>What the recorder has done so far.</summary>
/// <param name="Accepted">Captures queued.</param>
/// <param name="Stored">Versions the store added.</param>
/// <param name="AlreadyCurrent">Opened versions equal to the newest one (nothing added).</param>
/// <param name="NotStored">Records the store refused or could not write (too large, busy, failed, ...); logged.</param>
/// <param name="Dropped">Pending captures dropped, oldest first, because the queue was full; logged.</param>
/// <param name="Discarded">Pending captures discarded because history was turned off, or abandoned at exit.</param>
/// <param name="Faulted">Records that threw an unexpected exception; logged.</param>
/// <param name="MaintenanceRuns">Maintenance passes that ran (whatever their result).</param>
public sealed record HistoryRecorderCounts(
    long Accepted, long Stored, long AlreadyCurrent, long NotStored, long Dropped, long Discarded, long Faulted, long MaintenanceRuns)
{
    /// <summary>Captures refused because the file usually holds secrets (<see cref="HistoryExclusions"/>); nothing was queued.</summary>
    public long Excluded { get; init; }
}

/// <summary>
/// Writes captured versions to the history store off the caller's thread, in the order they were captured (ADR 0833 capture
/// addendum). One queue and one worker for all files: versions of one file are recorded in the order they happened, and
/// maintenance runs on the same worker between records, so it never waits on Folio's own records.
/// </summary>
/// <remarks>
/// <para><b>Never in the way.</b> <see cref="Capture"/> only queues (a lock and a list add); the store's work runs on the thread
/// pool. Failures are counted and logged, never thrown to the caller, so history is never a reason a save or a reload fails.</para>
/// <para><b>Backpressure.</b> The queue holds at most <see cref="HistoryRecorderOptions.MaxPendingCaptures"/> captures and
/// <see cref="HistoryRecorderOptions.MaxPendingBytes"/> bytes. When a new capture would exceed either, the oldest pending
/// captures are dropped (counted in <see cref="HistoryRecorderCounts.Dropped"/> and logged): the newest version is what the
/// user is most likely to want back, and a burst that outruns the disk is bounded in memory.</para>
/// <para><b>Maintenance.</b> <see cref="RequestMaintenance"/> (startup idle), after every
/// <see cref="HistoryRecorderOptions.MaintenanceEveryRecords"/> stored versions, every
/// <see cref="HistoryRecorderOptions.MaintenanceInterval"/>, and once an eighth of the size cap
/// (<see cref="HistoryOptions.MaxTotalBytes"/>) was stored since the last pass, so frequent large rewrites cannot exceed the cap many
/// times over (folio-yzu.4). It runs when the queue is empty; past a quarter of the cap it runs before the next record, so writes
/// that never stop cannot put it off. Cancelled at <see cref="ShutdownAsync"/>.</para>
/// </remarks>
public sealed class HistoryRecorder : IAsyncDisposable
{
    private readonly IHistoryStore _store;
    private readonly HistoryRecorderOptions _options;
    private readonly ILogger _log;
    private readonly object _gate = new();
    private readonly Queue<Pending> _queue = new();
    private readonly List<TaskCompletionSource> _idleWaiters = [];
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _stop = new();
    private readonly CancellationTokenSource _maintenanceStop = new();
    private readonly TimeProvider _clock;
    private readonly ITimer _timer;
    private readonly Task _worker;
    private long _pendingBytes;
    private bool _inFlight;
    private bool _maintenanceRequested;
    private int _storedSinceMaintenance;
    private long _bytesSinceMaintenance;
    private bool _closing;
    private long _accepted;
    private long _stored;
    private long _alreadyCurrent;
    private long _notStored;
    private long _dropped;
    private long _discarded;
    private long _excluded;
    private long _faulted;
    private long _maintenanceRuns;

    /// <summary>Starts the worker and the maintenance timer.</summary>
    /// <param name="store">Where versions go.</param>
    /// <param name="options">Bounds and cadence; null for the defaults.</param>
    /// <param name="clock">Capture times and the maintenance timer; null for the system clock.</param>
    /// <param name="log">Diagnostics; null for none. Paths are logged hashed (<see cref="LogPrivacy"/>).</param>
    public HistoryRecorder(IHistoryStore store, HistoryRecorderOptions? options = null, TimeProvider? clock = null, ILogger? log = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _options = options ?? new HistoryRecorderOptions();
        _options.Validate();
        _clock = clock ?? TimeProvider.System;
        _log = log ?? NullLogger.Instance;
        _timer = _clock.CreateTimer(_ => OnTimer(), null, _options.MaintenanceInterval, Timeout.InfiniteTimeSpan);
        _worker = Task.Run(RunAsync);
    }

    /// <summary>
    /// The store's limits and switch. Setting it applies to the next record at once; turning history off also discards the
    /// captures still waiting, so nothing more is recorded.
    /// </summary>
    public HistoryOptions Options
    {
        get => _store.Options;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _store.Options = value;
            if (!value.Enabled)
            {
                int discarded = DiscardPending();
                if (discarded > 0)
                {
                    _log.LogInformation("History turned off: {Count} pending versions were not recorded", discarded);
                }
            }
        }
    }

    /// <summary>True while history is on.</summary>
    public bool IsEnabled => _store.Options.Enabled;

    /// <summary>The clock that times versions captured without a time of their own.</summary>
    public TimeProvider Clock => _clock;

    /// <summary>The store the versions go to (the History panel lists and reads through it).</summary>
    public IHistoryStore Store => _store;

    /// <summary>
    /// Raised on the recorder's worker thread after each queued version reached the store (stored, already current, refused or
    /// failed), so a History panel can list it. Handlers must be quick and must not throw (an exception is logged and ignored).
    /// </summary>
    public event EventHandler<HistoryRecordedEventArgs>? Recorded;

    /// <summary>Captures waiting to be written.</summary>
    public int PendingCount
    {
        get
        {
            lock (_gate)
            {
                return _queue.Count;
            }
        }
    }

    /// <summary>A snapshot of the counters.</summary>
    public HistoryRecorderCounts Counts
    {
        get
        {
            lock (_gate)
            {
                return new HistoryRecorderCounts(_accepted, _stored, _alreadyCurrent, _notStored, _dropped, _discarded, _faulted, _maintenanceRuns)
                {
                    Excluded = _excluded,
                };
            }
        }
    }

    /// <summary>
    /// Queues a version. Returns false (and queues nothing) when history is off, the file is one history never records because it
    /// usually holds secrets (<see cref="HistoryExclusions"/>; its bytes are not kept even in memory), or the recorder is shutting
    /// down. Never throws
    /// for the store's problems; never blocks on I/O. A request without a time gets the capture time, so the version carries
    /// when it happened, not when it was written.
    /// </summary>
    public bool Capture(HistoryRecordRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!_store.Options.Enabled)
        {
            return false;
        }

        if (HistoryExclusions.IsExcluded(request.Path, _store.Options.ExcludedPatterns))
        {
            Count(ref _excluded);
            return false;
        }

        if (request.Time is null)
        {
            request = request with { Time = _clock.GetUtcNow() };
        }

        long size = request.Bytes?.Length ?? 0;
        List<Pending>? dropped = null;
        lock (_gate)
        {
            if (_closing)
            {
                return false;
            }

            _queue.Enqueue(new Pending(request, size));
            _pendingBytes += size;
            _accepted++;
            while (_queue.Count > 1 && (_queue.Count > _options.MaxPendingCaptures || _pendingBytes > _options.MaxPendingBytes))
            {
                Pending old = _queue.Dequeue();
                _pendingBytes -= old.Size;
                _dropped++;
                (dropped ??= []).Add(old);
            }
        }

        _signal.Release();
        if (dropped is not null)
        {
            foreach (Pending old in dropped)
            {
                _log.LogWarning(
                    "History: the queue is full; dropped the oldest pending version ({Kind}, {Bytes} bytes) of {File}",
                    old.Request.Kind, old.Size, LogPrivacy.HashPath(old.Request.Path));
            }
        }

        return true;
    }

    /// <summary>Asks for a maintenance pass (trim and collect) once the queue is empty. Ignored while shutting down.</summary>
    public void RequestMaintenance()
    {
        lock (_gate)
        {
            if (_closing)
            {
                return;
            }

            _maintenanceRequested = true;
        }

        _signal.Release();
    }

    /// <summary>Completes when nothing is queued, in flight or requested (tests, and the drain at exit).</summary>
    public Task WhenIdleAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (IsIdleLocked())
            {
                return Task.CompletedTask;
            }

            var waiter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _idleWaiters.Add(waiter);
            return waiter.Task.WaitAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Stops accepting captures, cancels a maintenance pass (now, and any requested), lets the queued captures finish for up to
    /// <paramref name="drainTimeout"/>, then cancels the rest and waits at most two more seconds for the worker. Never throws.
    /// </summary>
    public async Task ShutdownAsync(TimeSpan drainTimeout)
    {
        lock (_gate)
        {
            if (_closing)
            {
                return;
            }

            _closing = true;
            _maintenanceRequested = false;
        }

        _timer.Dispose();
        _maintenanceStop.Cancel();
        _signal.Release();
        try
        {
            await WhenIdleAsync().WaitAsync(drainTimeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            _log.LogWarning("History: {Count} pending versions were not written before exit", PendingCount);
        }

        _stop.Cancel();
        try
        {
            await _worker.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            _log.LogWarning("History: the recorder did not stop within two seconds of exit");
        }

        int abandoned = DiscardPending();
        if (abandoned > 0)
        {
            _log.LogInformation("History: {Count} pending versions abandoned at exit", abandoned);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await ShutdownAsync(TimeSpan.Zero).ConfigureAwait(false);

    private bool IsIdleLocked() => _queue.Count == 0 && !_inFlight && (!_maintenanceRequested || _closing);

    private void CompleteIdleWaitersLocked()
    {
        foreach (TaskCompletionSource waiter in _idleWaiters)
        {
            waiter.TrySetResult();
        }

        _idleWaiters.Clear();
    }

    private int DiscardPending()
    {
        lock (_gate)
        {
            int count = _queue.Count;
            _queue.Clear();
            _pendingBytes = 0;
            _discarded += count;
            if (IsIdleLocked())
            {
                CompleteIdleWaitersLocked();
            }

            return count;
        }
    }

    private void OnTimer()
    {
        RequestMaintenance();
        lock (_gate)
        {
            if (_closing)
            {
                return;
            }
        }

        try
        {
            _timer.Change(_options.MaintenanceInterval, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // Shut down meanwhile.
        }
    }

    private async Task RunAsync()
    {
        CancellationToken stop = _stop.Token;
        try
        {
            while (true)
            {
                await _signal.WaitAsync(stop).ConfigureAwait(false);
                while (true)
                {
                    Pending? next = null;
                    long cap = _store.Options.MaxTotalBytes;
                    lock (_gate)
                    {
                        bool overdue = _maintenanceRequested && !_closing && _bytesSinceMaintenance >= Share(cap, OverdueShare);
                        if (!overdue && _queue.TryDequeue(out Pending? item))
                        {
                            _pendingBytes -= item.Size;
                            _inFlight = true;
                            next = item;
                        }
                        else if (_maintenanceRequested && !_closing)
                        {
                            _maintenanceRequested = false;
                            _storedSinceMaintenance = 0;
                            _bytesSinceMaintenance = 0;
                            _inFlight = true;
                        }
                        else
                        {
                            _inFlight = false;
                            CompleteIdleWaitersLocked();
                            break;
                        }
                    }

                    if (next is not null)
                    {
                        await RecordAsync(next, stop).ConfigureAwait(false);
                    }
                    else
                    {
                        await MaintainAsync().ConfigureAwait(false);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Shut down.
        }
        finally
        {
            lock (_gate)
            {
                _inFlight = false;
                CompleteIdleWaitersLocked();
            }
        }
    }

    private async Task RecordAsync(Pending item, CancellationToken stop)
    {
        HistoryRecordRequest request = item.Request;
        HistoryRecordStatus? status = null;
        try
        {
            if (!_store.Options.Enabled)
            {
                Count(ref _discarded);
                return;
            }

            HistoryRecordResult result = await _store.RecordAsync(request, stop).ConfigureAwait(false);
            status = result.Status;
            switch (result.Status)
            {
                case HistoryRecordStatus.Stored:
                    long cap = _store.Options.MaxTotalBytes;
                    lock (_gate)
                    {
                        _stored++;
                        _storedSinceMaintenance++;
                        _bytesSinceMaintenance += result.BlobWritten ? item.Size : 0; // content already stored takes no space
                        if (!_closing && (_storedSinceMaintenance >= _options.MaintenanceEveryRecords || _bytesSinceMaintenance >= Share(cap, RequestShare)))
                        {
                            _maintenanceRequested = true;
                        }
                    }

                    break;
                case HistoryRecordStatus.AlreadyCurrent:
                    Count(ref _alreadyCurrent);
                    break;
                case HistoryRecordStatus.Disabled:
                    Count(ref _discarded);
                    break;
                case HistoryRecordStatus.Excluded:
                    Count(ref _excluded); // the store's own check; Capture refuses these first, so this is defence in depth
                    break;
                case HistoryRecordStatus.TooLarge:
                    Count(ref _notStored);
                    _log.LogInformation("History: a version of {File} is too large to keep ({Bytes} bytes)", LogPrivacy.HashPath(request.Path), item.Size);
                    break;
                default:
                    Count(ref _notStored);
                    _log.LogWarning(
                        "History: a {Kind} version of {File} was not recorded: {Status} ({Reason})",
                        request.Kind, LogPrivacy.HashPath(request.Path), result.Status, result.Reason);
                    break;
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Count(ref _faulted);
            _log.LogWarning(ex, "History: recording a {Kind} version of {File} failed", request.Kind, LogPrivacy.HashPath(request.Path));
        }

        RaiseRecorded(request, status);
    }

    private void RaiseRecorded(HistoryRecordRequest request, HistoryRecordStatus? status)
    {
        if (Recorded is not { } handler)
        {
            return;
        }

        try
        {
            handler(this, new HistoryRecordedEventArgs(request, status));
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "History: a Recorded handler threw for {File}", LogPrivacy.HashPath(request.Path));
        }
    }

    private async Task MaintainAsync()
    {
        try
        {
            HistoryMaintenanceResult result = await _store.MaintainAsync(_maintenanceStop.Token).ConfigureAwait(false);
            _log.LogInformation(
                "History maintenance: {Status}, {Lines} versions and {Blobs} blobs ({Bytes} bytes) removed, {Failures} failures",
                result.Status, result.LinesRemoved, result.BlobsRemoved, result.BytesFreed, result.Failures);
        }
        catch (OperationCanceledException) when (_maintenanceStop.IsCancellationRequested)
        {
            _log.LogInformation("History maintenance cancelled at exit");
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "History maintenance failed");
        }
        finally
        {
            Count(ref _maintenanceRuns);
        }
    }

    // The parts of the size cap that, stored since the last pass, ask for one and make one overdue.
    private const int RequestShare = 8;
    private const int OverdueShare = 4;

    private static long Share(long cap, int part) => Math.Max(1, cap / part);

    private void Count(ref long counter)
    {
        lock (_gate)
        {
            counter++;
        }
    }

    private sealed record Pending(HistoryRecordRequest Request, long Size);
}
