using Folio.Core.Documents;
using Folio.Core.Paths;

namespace Folio.Core.Watching;

/// <summary>Timing and limits of the <see cref="FileChangeMonitor"/> (ADR 0340, 0341, 0342). The defaults are the product values.</summary>
public sealed record FileChangeMonitorOptions
{
    /// <summary>
    /// Whether two paths that differ only in letter case are the same file or folder for the monitor (its keys, watches and
    /// rescans). The platform's rule (<see cref="PathIdentity.PlatformCase"/>) unless a test or a port names another (folio-ltg.4).
    /// </summary>
    public PathCase PathCase { get; init; } = PathIdentity.PlatformCase;

    /// <summary>
    /// Quiet period after the last watcher event for a path before it is probed (trailing debounce). A burst of events
    /// shorter than this, such as one atomic save, costs one probe. Events on other names in the same folder (an agent's
    /// temp file) push a pending probe back by this much too, within <see cref="MaxDelay"/> (ADR 0375).
    /// </summary>
    public TimeSpan QuietPeriod { get; init; } = TimeSpan.FromMilliseconds(75);

    /// <summary>
    /// Longest a path waits after its first event while events keep arriving, so an agent streaming edits still gets a
    /// probe at least this often (the state machine rate-limits reloads on top, folio-e33.3).
    /// </summary>
    public TimeSpan MaxDelay { get; init; } = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// How long a watched file must stay missing before <see cref="FileChangeKind.Deleted"/> is reported. Delete + create
    /// saves (git checkout, temp + delete + rename, vim's backup rename) whose gap is shorter arrive as one
    /// <see cref="FileChangeKind.Changed"/>.
    /// </summary>
    public TimeSpan DeleteConfirmDelay { get; init; } = TimeSpan.FromMilliseconds(300);

    /// <summary>First retry delay after a sharing violation; doubles per attempt up to <see cref="MaxReadRetryDelay"/>.</summary>
    public TimeSpan InitialReadRetryDelay { get; init; } = TimeSpan.FromMilliseconds(25);

    /// <summary>Cap of the sharing-violation backoff.</summary>
    public TimeSpan MaxReadRetryDelay { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Read attempts before <see cref="FileChangeKind.Unreadable"/> is reported (with the defaults about 4 s of retries).
    /// Retrying continues afterwards at the poll interval.
    /// </summary>
    public int MaxReadAttempts { get; init; } = 10;

    /// <summary>
    /// Stat poll (existence, size, last write time) of every watched file that has a working watcher. A stat does not read
    /// the file; it opens it for a few microseconds. Only a difference from the known size or time leads to a read.
    /// </summary>
    public TimeSpan LocalPollInterval { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Stat poll of files on network and WSL paths, and of files whose folder has no working watcher. Polling is the only
    /// mechanism there (ADR 0342).
    /// </summary>
    public TimeSpan PollOnlyInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// A watched file up to <see cref="HashSweepMaxBytes"/> that has not been read for this long is read and hashed even when
    /// its size and last write time look unchanged (a same-size rewrite within the file system's time resolution whose
    /// notification was lost). Any probe restarts the interval. Rare on purpose: every read can make another program's
    /// replace-rename of the file fail (ADR 0342 amendment, ADR 0375).
    /// </summary>
    public TimeSpan HashSweepInterval { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>Files larger than this are left out of the hash sweep; size and time polling still covers them.</summary>
    public long HashSweepMaxBytes { get; init; } = 16L * 1024 * 1024;

    /// <summary>
    /// How long after a file last grew the monitor keeps its bytes and SHA-256 state, so the next growth hashes only the added
    /// bytes (folio-a0n.5, ADR 0846 addendum). The bytes are the ones the last event carried (no copy); after this long without
    /// growth they are released and the next change hashes the whole file again.
    /// </summary>
    public TimeSpan GrowthHashRetention { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Snapshot rescan of each watched folder that has a working watcher.</summary>
    public TimeSpan LocalFolderPollInterval { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Snapshot rescan of each watched folder on a network or WSL path, or without a working watcher.</summary>
    public TimeSpan PollOnlyFolderInterval { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>How often a folder whose watcher failed (for example because it was deleted) tries to get one again.</summary>
    public TimeSpan WatcherRetryInterval { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Longest pause before a watcher that keeps failing right after it starts is started again (folio-yzu.4): the pause begins at
    /// <see cref="WatcherRetryInterval"/> and doubles. The paths are polled meanwhile.
    /// </summary>
    public TimeSpan MaxWatcherRetryInterval { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Pause before the monitor restarts after its processing loop failed with an unexpected exception (folio-yzu.4); doubles per
    /// failure in a row up to <see cref="MaxRestartDelay"/>.
    /// </summary>
    public TimeSpan InitialRestartDelay { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Longest pause between restarts: a fault that stays costs one attempt this often.</summary>
    public TimeSpan MaxRestartDelay { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Failures in a row after which <see cref="WatchingStateChanged"/> says that nothing is watched.</summary>
    public int RestartsBeforeReporting { get; init; } = 3;

    /// <summary>How long the monitor must run after a restart without failing before the failures count as over.</summary>
    public TimeSpan RestartStableAfter { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long one file system call may take before the files on its place are reported as not watched
    /// (<see cref="FilesWatchingChanged"/>, folio-5xd.3). An unreachable share usually takes 20 s or more to fail.
    /// </summary>
    public TimeSpan PlaceSilentAfter { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Longest that disposing the monitor waits for file system calls still running. A call on an unreachable share cannot be
    /// cancelled; it is left behind and its result is dropped (folio-5xd.3).
    /// </summary>
    public TimeSpan StopTimeout { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// A self-save registration that is neither completed nor disposed after this long is treated as failed (ADR 0341).
    /// It only matters if a caller forgets to dispose its registration.
    /// </summary>
    public TimeSpan SelfSaveInFlightTimeout { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Files larger than this are hashed while streaming and reported without <see cref="FileContentSnapshot.Bytes"/>.</summary>
    public long MaxContentBytes { get; init; } = DocumentLoadOptions.DefaultMaxBytes;

    /// <summary><see cref="FileSystemWatcher.InternalBufferSize"/> per watcher (64 KB is the documented maximum).</summary>
    public int WatcherBufferBytes { get; init; } = 64 * 1024;

    /// <summary>
    /// Changed names a children-only folder watch (an expanded skipped folder, folio-y2u.10) remembers between two processings.
    /// Past it the names are dropped and the folder is listed once when the burst is quiet: a storm in node_modules costs one
    /// listing, not a stat per name.
    /// </summary>
    public int MaxPendingChildChanges { get; init; } = 256;

    internal void Validate()
    {
        static void Positive(TimeSpan value, string name)
        {
            if (value <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(name, value, "Must be positive.");
            }
        }

        Positive(QuietPeriod, nameof(QuietPeriod));
        Positive(MaxDelay, nameof(MaxDelay));
        Positive(DeleteConfirmDelay, nameof(DeleteConfirmDelay));
        Positive(InitialReadRetryDelay, nameof(InitialReadRetryDelay));
        Positive(MaxReadRetryDelay, nameof(MaxReadRetryDelay));
        Positive(LocalPollInterval, nameof(LocalPollInterval));
        Positive(PollOnlyInterval, nameof(PollOnlyInterval));
        Positive(HashSweepInterval, nameof(HashSweepInterval));
        Positive(GrowthHashRetention, nameof(GrowthHashRetention));
        Positive(LocalFolderPollInterval, nameof(LocalFolderPollInterval));
        Positive(PollOnlyFolderInterval, nameof(PollOnlyFolderInterval));
        Positive(WatcherRetryInterval, nameof(WatcherRetryInterval));
        Positive(MaxWatcherRetryInterval, nameof(MaxWatcherRetryInterval));
        Positive(SelfSaveInFlightTimeout, nameof(SelfSaveInFlightTimeout));
        Positive(InitialRestartDelay, nameof(InitialRestartDelay));
        Positive(MaxRestartDelay, nameof(MaxRestartDelay));
        Positive(RestartStableAfter, nameof(RestartStableAfter));
        Positive(PlaceSilentAfter, nameof(PlaceSilentAfter));
        Positive(StopTimeout, nameof(StopTimeout));
        ArgumentOutOfRangeException.ThrowIfLessThan(RestartsBeforeReporting, 1, nameof(RestartsBeforeReporting));
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxReadAttempts, 1, nameof(MaxReadAttempts));
        ArgumentOutOfRangeException.ThrowIfNegative(MaxContentBytes, nameof(MaxContentBytes));
        ArgumentOutOfRangeException.ThrowIfNegative(HashSweepMaxBytes, nameof(HashSweepMaxBytes));
        ArgumentOutOfRangeException.ThrowIfLessThan(WatcherBufferBytes, 4096, nameof(WatcherBufferBytes));
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxPendingChildChanges, 1, nameof(MaxPendingChildChanges));
    }
}
