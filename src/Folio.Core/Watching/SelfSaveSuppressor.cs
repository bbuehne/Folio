namespace Folio.Core.Watching;

/// <summary>
/// Where Folio's save path announces a write before making it, so the change monitor does not report Folio's own save as
/// an external change (SPEC 5.4, ADR 0341). <see cref="FileChangeMonitor"/> implements it.
/// </summary>
public interface ISelfSaveRegistry
{
    /// <summary>
    /// Registers that Folio is about to write <paramref name="sha256"/> to <paramref name="path"/>. Call before the first
    /// byte is written; call <see cref="SelfSaveRegistration.MarkWritten"/> after the write succeeded; always dispose the
    /// registration (a registration disposed without <see cref="SelfSaveRegistration.MarkWritten"/> means the save failed).
    /// </summary>
    /// <param name="path">The path being saved (the path the document is watched under).</param>
    /// <param name="sha256">SHA-256 of the exact bytes being written (<c>EncodedDocument.Sha256</c>).</param>
    SelfSaveRegistration Register(string path, string sha256);
}

/// <summary>One announced save. Thread-safe; dispose it in a <c>finally</c> or <c>using</c>.</summary>
public sealed class SelfSaveRegistration : IDisposable
{
    private readonly SelfSaveSuppressor _owner;
    private int _state; // 0 in flight, 1 written, 2 finished

    internal SelfSaveRegistration(SelfSaveSuppressor owner, long id, string path, string sha256)
    {
        _owner = owner;
        Id = id;
        Path = path;
        Sha256 = sha256;
    }

    /// <summary>The normalized full path.</summary>
    public string Path { get; }

    /// <summary>The hash being written.</summary>
    public string Sha256 { get; }

    internal long Id { get; }

    /// <summary>The bytes are on disk. The monitor takes <see cref="Sha256"/> as the file's known content from now on.</summary>
    public void MarkWritten()
    {
        if (Interlocked.CompareExchange(ref _state, 1, 0) == 0)
        {
            _owner.Complete(this, written: true);
        }
    }

    /// <summary>Ends the registration. Without a prior <see cref="MarkWritten"/> the save counts as failed.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _state, 2) == 0)
        {
            _owner.Complete(this, written: false);
        }
    }
}

/// <summary>The outcome of a registration, handed to the monitor's processing loop.</summary>
internal readonly record struct SelfSaveCompletion(long Id, string Key, string Sha256, bool Written);

internal enum SelfSaveVerdict
{
    /// <summary>No registration concerns this path: the observation is judged on its own.</summary>
    None = 0,

    /// <summary>The observed hash is one Folio is writing or wrote: drop it and take it as the known content.</summary>
    Match,

    /// <summary>
    /// A save of this path is in flight (or finished but not yet processed) and the observed content is not its hash:
    /// it may be a partial state of the write. Report nothing now; the completion re-probes the path.
    /// </summary>
    Hold,
}

/// <summary>
/// Pending self-saves per path (ADR 0341). Registration and completion run on any thread (the save path);
/// <see cref="Classify"/>, <see cref="Acknowledge"/> and <see cref="ExpireInFlight"/> run on the monitor's processing loop.
/// </summary>
/// <remarks>
/// Lifecycle of an entry: registered (in flight) -> written or failed (by the save path) -> acknowledged and removed (by the
/// processing loop, which then sets the known hash for a written save and re-probes the path either way). There is no
/// time window after a save: once the processing loop takes the written hash as the file's known content, later events
/// with that content are unchanged content and are ignored by the ordinary hash comparison, however late they arrive,
/// while any other content is reported. An entry still in flight after <see cref="FileChangeMonitorOptions.SelfSaveInFlightTimeout"/>
/// is treated as failed.
/// </remarks>
internal sealed class SelfSaveSuppressor
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, List<Entry>> _byKey = new(PathPolicy.Comparer);
    private readonly TimeProvider _time;
    private readonly Action<SelfSaveCompletion> _completed;
    private long _nextId;

    public SelfSaveSuppressor(TimeProvider time, Action<SelfSaveCompletion> completed)
    {
        _time = time;
        _completed = completed;
    }

    private enum State
    {
        InFlight = 0,
        Written,
        Failed,
    }

    public SelfSaveRegistration Register(string path, string sha256)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sha256);
        string key = PathPolicy.Normalize(path);
        lock (_gate)
        {
            long id = ++_nextId;
            var registration = new SelfSaveRegistration(this, id, key, sha256);
            if (!_byKey.TryGetValue(key, out List<Entry>? list))
            {
                list = [];
                _byKey[key] = list;
            }

            list.Add(new Entry(id, sha256, _time.GetUtcNow()));
            return registration;
        }
    }

    internal void Complete(SelfSaveRegistration registration, bool written)
    {
        lock (_gate)
        {
            Entry? entry = Find(registration.Path, registration.Id);
            if (entry is null || entry.State != State.InFlight)
            {
                return; // Expired already; the processing loop has handled it as failed.
            }

            entry.State = written ? State.Written : State.Failed;
        }

        _completed(new SelfSaveCompletion(registration.Id, registration.Path, registration.Sha256, written));
    }

    /// <summary>Judges an observed hash of <paramref name="key"/>. A match consumes that entry and every older one.</summary>
    public SelfSaveVerdict Classify(string key, string sha256)
    {
        lock (_gate)
        {
            if (!_byKey.TryGetValue(key, out List<Entry>? list) || list.Count == 0)
            {
                return SelfSaveVerdict.None;
            }

            for (int i = list.Count - 1; i >= 0; i--)
            {
                Entry entry = list[i];
                if (entry.State != State.Failed && !entry.Consumed && string.Equals(entry.Sha256, sha256, StringComparison.Ordinal))
                {
                    for (int j = 0; j <= i; j++)
                    {
                        list[j].Consumed = true;
                    }

                    return SelfSaveVerdict.Match;
                }
            }

            return SelfSaveVerdict.Hold;
        }
    }

    /// <summary>True while any entry for the path is not yet acknowledged.</summary>
    public bool HasPending(string key)
    {
        lock (_gate)
        {
            return _byKey.TryGetValue(key, out List<Entry>? list) && list.Count > 0;
        }
    }

    /// <summary>Removes an entry once the processing loop has handled its completion.</summary>
    public void Acknowledge(string key, long id)
    {
        lock (_gate)
        {
            if (_byKey.TryGetValue(key, out List<Entry>? list))
            {
                list.RemoveAll(e => e.Id == id);
                if (list.Count == 0)
                {
                    _byKey.Remove(key);
                }
            }
        }
    }

    /// <summary>Removes in-flight entries registered before <paramref name="cutoff"/> and returns them as failed completions.</summary>
    public IReadOnlyList<SelfSaveCompletion> ExpireInFlight(DateTimeOffset cutoff)
    {
        List<SelfSaveCompletion>? expired = null;
        lock (_gate)
        {
            foreach ((string key, List<Entry> list) in _byKey)
            {
                foreach (Entry entry in list)
                {
                    if (entry.State == State.InFlight && entry.RegisteredAt <= cutoff)
                    {
                        entry.State = State.Failed;
                        (expired ??= []).Add(new SelfSaveCompletion(entry.Id, key, entry.Sha256, Written: false));
                    }
                }
            }
        }

        return expired ?? (IReadOnlyList<SelfSaveCompletion>)[];
    }

    /// <summary>Registration time of the oldest in-flight entry, for scheduling its expiry.</summary>
    public DateTimeOffset? OldestInFlight()
    {
        lock (_gate)
        {
            DateTimeOffset? oldest = null;
            foreach (List<Entry> list in _byKey.Values)
            {
                foreach (Entry entry in list)
                {
                    if (entry.State == State.InFlight && (oldest is null || entry.RegisteredAt < oldest))
                    {
                        oldest = entry.RegisteredAt;
                    }
                }
            }

            return oldest;
        }
    }

    private Entry? Find(string key, long id) =>
        _byKey.TryGetValue(key, out List<Entry>? list) ? list.Find(e => e.Id == id) : null;

    private sealed class Entry(long id, string sha256, DateTimeOffset registeredAt)
    {
        public long Id { get; } = id;

        public string Sha256 { get; } = sha256;

        public DateTimeOffset RegisteredAt { get; } = registeredAt;

        public State State { get; set; }

        public bool Consumed { get; set; }
    }
}
