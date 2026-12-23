using System.Text;
using Folio.Core.Text;
using Folio.Core.Watching;
using Microsoft.Extensions.Time.Testing;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Watching;

/// <summary>
/// An in-memory file system for the monitor. Every operation is explicit, so tests decide exactly which watcher
/// notifications are sent and in which order. Thread-safe (the host tests touch it from the processing loop).
/// </summary>
/// <param name="fileNames">How file paths are compared: case-insensitive (Windows) unless a test of another platform's rule names
/// another (folio-ltg.4). Folders are always compared without case.</param>
internal sealed class FakeFileSystem(StringComparer? fileNames = null) : IFileSystemAccess
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, FakeFile> _files = new(fileNames ?? StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _directories = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _pollOnlyPrefixes = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _opened = [];
    private long _clock = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks;

    public int ReadCount { get; private set; }

    /// <summary>Reads of a path so far.</summary>
    public int ReadsOf(string path)
    {
        lock (_gate)
        {
            return _reads.TryGetValue(path, out int n) ? n : 0;
        }
    }

    private readonly Dictionary<string, int> _reads = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Called inside <see cref="Read"/> after the bytes were taken (to simulate a write racing the read).</summary>
    public Action<string>? AfterRead { get; set; }

    public void AddDirectory(string path)
    {
        lock (_gate)
        {
            for (string? dir = path; !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
            {
                _directories.Add(dir);
            }
        }
    }

    public void MarkPollOnly(string prefix)
    {
        lock (_gate)
        {
            _pollOnlyPrefixes.Add(prefix);
        }
    }

    private readonly Dictionary<string, Func<Exception>> _faults = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Until <see cref="Heal"/>, every read, stat and listing of the path throws what <paramref name="exception"/> makes: a fault
    /// the file system contract does not foresee (out of memory, a bug), not a failed read (folio-yzu.4).
    /// </summary>
    public void Break(string path, Func<Exception> exception)
    {
        lock (_gate)
        {
            _faults[path] = exception;
        }
    }

    /// <summary>Ends <see cref="Break"/>.</summary>
    public void Heal(string path)
    {
        lock (_gate)
        {
            _faults.Remove(path);
        }
    }

    private void ThrowIfBroken(string path)
    {
        if (_faults.TryGetValue(path, out Func<Exception>? exception))
        {
            throw exception();
        }
    }

    /// <summary>Writes the file with a new last-write time.</summary>
    public void Write(string path, string text) => Write(path, Encoding.UTF8.GetBytes(text));

    public void Write(string path, byte[] bytes)
    {
        lock (_gate)
        {
            AddDirectory(Path.GetDirectoryName(path)!);
            _files[path] = new FakeFile(bytes, NextTime());
        }
    }

    /// <summary>Changes the content but keeps size and last write time (a write the stat poll cannot see).</summary>
    public void WriteKeepingStat(string path, string text)
    {
        lock (_gate)
        {
            FakeFile old = _files[path];
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            Assert.Equal(old.Bytes.Length, bytes.Length);
            _files[path] = old with { Bytes = bytes };
        }
    }

    /// <summary>Same bytes, new last write time.</summary>
    public void Touch(string path)
    {
        lock (_gate)
        {
            _files[path] = _files[path] with { LastWrite = NextTime() };
        }
    }

    public void Delete(string path)
    {
        lock (_gate)
        {
            _files.Remove(path);
            foreach (string key in _files.Keys.Where(k => k.StartsWith(path + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                _files.Remove(key);
            }

            foreach (string dir in _directories.Where(d => d.Equals(path, StringComparison.OrdinalIgnoreCase) || d.StartsWith(path + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                _directories.Remove(dir);
            }
        }
    }

    /// <summary>Moves a file or folder (like MoveFileEx with replace for files).</summary>
    public void Rename(string from, string to)
    {
        lock (_gate)
        {
            if (_files.Remove(from, out FakeFile? file))
            {
                _files[to] = file;
                return;
            }

            foreach (string key in _files.Keys.Where(k => k.StartsWith(from + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                _files.Remove(key, out FakeFile? child);
                _files[to + key[from.Length..]] = child!;
            }

            foreach (string dir in _directories.Where(d => d.Equals(from, StringComparison.OrdinalIgnoreCase) || d.StartsWith(from + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                _directories.Remove(dir);
                _directories.Add(to + dir[from.Length..]);
            }
        }
    }

    /// <summary>The next <paramref name="count"/> reads of the path fail with a sharing violation.</summary>
    public void LockFor(string path, int count)
    {
        lock (_gate)
        {
            _files[path] = _files[path] with { LockedReads = count };
        }
    }

    private readonly Dictionary<string, int> _failingReads = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _failingStats = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The next <paramref name="reads"/> reads of the path fail with "access denied" and the next <paramref name="stats"/>
    /// stats fail too (<see cref="FileStat.Unknown"/>), whether or not the file is there: what Windows reports for a
    /// delete-pending name while another program renames over it (folio-dhs).
    /// </summary>
    public void FailTransiently(string path, int reads, int stats)
    {
        lock (_gate)
        {
            _failingReads[path] = reads;
            _failingStats[path] = stats;
        }
    }

    private static bool TakeFailure(Dictionary<string, int> failing, string path)
    {
        if (!failing.TryGetValue(path, out int left) || left <= 0)
        {
            return false;
        }

        failing[path] = left - 1;
        return true;
    }

    public string Text(string path)
    {
        lock (_gate)
        {
            return Encoding.UTF8.GetString(_files[path].Bytes);
        }
    }

    /// <summary>Stats of a path so far (a stat by path opens the file too, ADR 0375).</summary>
    public int StatsOf(string path)
    {
        lock (_gate)
        {
            return _stats.TryGetValue(path, out int n) ? n : 0;
        }
    }

    private readonly Dictionary<string, int> _stats = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Calls for a path on this place wait until the test lets them go (an unreachable share, folio-5xd.3).</summary>
    public HeldPlace? Held { get; set; }

    private readonly Dictionary<string, string> _links = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Makes <paramref name="path"/> (a folder) lead to <paramref name="target"/>: looking below it looks there.</summary>
    public void Link(string path, string target)
    {
        lock (_gate)
        {
            _links[path] = target;
        }
    }

    public string? LeavesPlace(string path)
    {
        lock (_gate)
        {
            return Follow(path) is { } real && real != path ? real : null;
        }
    }

    // Where a path really is; the calling thread waits here while that place is held.
    private string Reach(string path)
    {
        string real;
        lock (_gate)
        {
            real = Follow(path);
        }

        Held?.WaitIfHeld(real);
        return real;
    }

    private string Follow(string path)
    {
        foreach ((string link, string target) in _links)
        {
            if (Under(path, link))
            {
                return target + path[link.Length..];
            }
        }

        return path;
    }

    public FileStat Stat(string path)
    {
        path = Reach(path);
        lock (_gate)
        {
            _stats[path] = (_stats.TryGetValue(path, out int n) ? n : 0) + 1;
            ThrowIfBroken(path);
            if (TakeFailure(_failingStats, path))
            {
                return FileStat.Unknown;
            }

            if (_files.TryGetValue(path, out FakeFile? file))
            {
                return new FileStat(true, false, file.Bytes.Length, file.LastWrite);
            }

            return _directories.Contains(path) ? new FileStat(true, true, 0, default) : FileStat.Missing;
        }
    }

    public FileReadResult Read(string path, long maxContentBytes, long sizeHint, CancellationToken cancellationToken)
    {
        FileReadResult result;
        FakeFile taken;
        path = Reach(path);
        lock (_gate)
        {
            ReadCount++;
            _reads[path] = (_reads.TryGetValue(path, out int n) ? n : 0) + 1;
            ThrowIfBroken(path);
            if (TakeFailure(_failingReads, path))
            {
                return new FileReadResult(ReadStatus.Failed, null, "access denied (fake)");
            }

            if (!_files.TryGetValue(path, out FakeFile? file))
            {
                return FileReadResult.NotFound;
            }

            if (file.LockedReads > 0)
            {
                _files[path] = file with { LockedReads = file.LockedReads - 1 };
                return new FileReadResult(ReadStatus.SharingViolation, null, "sharing violation (fake)");
            }

            // Like the real read: bytes up to the limit (the engine hashes them), a streamed hash above it.
            bool kept = file.Bytes.Length <= maxContentBytes;
            result = new FileReadResult(
                ReadStatus.Ok,
                new ReadContent(file.Bytes.Length, file.LastWrite, kept ? (ReadOnlyMemory<byte>?)file.Bytes : null, kept ? null : ContentHash.Compute(file.Bytes)),
                null);
            taken = file;
        }

        // Like the real read, which compares size and time through its own handle before closing it: a write that races the
        // read (and leaves the file in place) marks the result as changing.
        AfterRead?.Invoke(path);
        lock (_gate)
        {
            if (_files.TryGetValue(path, out FakeFile? now)
                && (now.Bytes.Length != taken.Bytes.Length || now.LastWrite != taken.LastWrite))
            {
                result = result with { Changing = true };
            }
        }

        return result;
    }

    private readonly Dictionary<string, int> _failingListings = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The next <paramref name="count"/> listings of the folder fail ("access denied", a sharing error): the folder is
    /// reported in <see cref="TreeListing.Unlisted"/> and nothing below it is listed (folio-pfn). 0 ends the failures.
    /// </summary>
    public void FailListing(string directory, int count)
    {
        lock (_gate)
        {
            _failingListings[directory] = count;
        }
    }

    /// <summary>Tree enumerations so far.</summary>
    public int ListingCount { get; private set; }

    /// <summary>Children-only listings so far (<c>recursive: false</c>, folio-y2u.10).</summary>
    public int ChildListingCount { get; private set; }

    /// <summary>
    /// Folders a listing opened (read the entries of) at or below <paramref name="folder"/>, counting each listing: a skipped
    /// folder is an entry of its parent's listing but is never opened (folio-844).
    /// </summary>
    public int OpensAtOrBelow(string folder)
    {
        lock (_gate)
        {
            return _opened.Count(d => d.Equals(folder, StringComparison.OrdinalIgnoreCase) || Under(d, folder));
        }
    }

    public TreeListing EnumerateTree(string root, Func<string, bool> exclude, Func<string, bool> doNotDescend, bool recursive, CancellationToken cancellationToken)
    {
        _ = Reach(root);
        lock (_gate)
        {
            ListingCount++;
            if (!recursive)
            {
                ChildListingCount++;
            }

            ThrowIfBroken(root);

            // Like the real one: a root that is not there lists as empty, with nothing unknown.
            if (!_directories.Contains(root))
            {
                return TreeListing.Empty;
            }

            // Folders that fail to list this time, outermost first; a folder below one of them is never reached.
            var unlisted = new List<string>();
            foreach (string dir in _failingListings.Where(f => f.Value > 0).Select(f => f.Key).OrderBy(d => d.Length).ToList())
            {
                bool reached = _directories.Contains(dir)
                    && (dir.Equals(root, StringComparison.OrdinalIgnoreCase) || (recursive && Under(dir, root) && !ExcludedOnTheWay(root, dir, exclude) && !doNotDescend(dir) && !InsideNotDescended(root, dir, doNotDescend)))
                    && !unlisted.Any(u => Under(dir, u));
                if (reached)
                {
                    _failingListings[dir]--;
                    unlisted.Add(dir);
                }
            }

            bool Listed(string path) => Under(path, root) && !ExcludedOnTheWay(root, path, exclude) && !unlisted.Any(u => Under(path, u))
                && (recursive ? !InsideNotDescended(root, path, doNotDescend) : string.Equals(Path.GetDirectoryName(path), root, StringComparison.OrdinalIgnoreCase));

            if (!unlisted.Contains(root, StringComparer.OrdinalIgnoreCase))
            {
                _opened.Add(root);
            }

            if (recursive)
            {
                _opened.AddRange(_directories.Where(d => Listed(d) && !doNotDescend(d) && !unlisted.Contains(d, StringComparer.OrdinalIgnoreCase)));
            }

            var entries = new List<TreeEntry>();
            foreach (string dir in _directories)
            {
                if (Listed(dir))
                {
                    entries.Add(new TreeEntry(dir, new FileStat(true, true, 0, default)));
                }
            }

            foreach ((string path, FakeFile file) in _files)
            {
                if (Listed(path))
                {
                    entries.Add(new TreeEntry(path, new FileStat(true, false, file.Bytes.Length, file.LastWrite)));
                }
            }

            return new TreeListing(entries, unlisted);
        }
    }

    private static bool Under(string path, string folder) => path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    public bool IsPollOnly(string path)
    {
        lock (_gate)
        {
            return _pollOnlyPrefixes.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase));
        }
    }

    public string? LinkTargetDirectory(string path) => null;

    // Like the real listing: a folder doNotDescend matches is an entry, but nothing below it is (folio-844).
    private static bool InsideNotDescended(string root, string path, Func<string, bool> doNotDescend)
    {
        for (string? current = Path.GetDirectoryName(path); current is not null && current.Length > root.Length; current = Path.GetDirectoryName(current))
        {
            if (doNotDescend(current))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ExcludedOnTheWay(string root, string path, Func<string, bool> exclude)
    {
        for (string? current = path; current is not null && current.Length > root.Length; current = Path.GetDirectoryName(current))
        {
            if (exclude(current))
            {
                return true;
            }
        }

        return false;
    }

    private DateTime NextTime()
    {
        _clock += TimeSpan.TicksPerSecond;
        return new DateTime(_clock, DateTimeKind.Utc);
    }

    private sealed record FakeFile(byte[] Bytes, DateTime LastWrite, int LockedReads = 0);
}

/// <summary>A place whose file system calls do not return until the test says so (folio-5xd.3).</summary>
internal sealed class HeldPlace(string prefix)
{
    private readonly ManualResetEventSlim _released = new();
    private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _waiting;
    private int _most;

    /// <summary>Completes when the first call waits.</summary>
    public Task Entered => _entered.Task;

    /// <summary>The most calls that ever waited at the same time.</summary>
    public int MostWaiting => Volatile.Read(ref _most);

    public void Release() => _released.Set();

    public void WaitIfHeld(string path)
    {
        if (_released.IsSet || !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        int now = Interlocked.Increment(ref _waiting);
        InterlockedMax(ref _most, now);
        _entered.TrySetResult();
        _released.Wait();
        Interlocked.Decrement(ref _waiting);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int seen = Volatile.Read(ref target);
        while (seen < value)
        {
            int before = Interlocked.CompareExchange(ref target, value, seen);
            if (before == seen)
            {
                return;
            }

            seen = before;
        }
    }
}

/// <summary>Directory watchers that tests fire by hand.</summary>
internal sealed class FakeWatcherFactory : IDirectoryWatcherFactory
{
    private readonly Lock _gate = new();
    private readonly List<FakeWatcher> _watchers = [];

    /// <summary>Directories where starting a watcher throws (as for a missing folder).</summary>
    public HashSet<string> Failing { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Directories where starting a watcher throws something no watcher is expected to throw (folio-yzu.4).</summary>
    public HashSet<string> Broken { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Starting a watcher on this place waits until the test lets it go.</summary>
    public HeldPlace? Held { get; set; }

    public int StartCount { get; private set; }

    public IReadOnlyList<FakeWatcher> Active
    {
        get
        {
            lock (_gate)
            {
                return _watchers.Where(w => !w.Disposed).ToList();
            }
        }
    }

    public IDisposable Start(long watcherId, string directory, bool includeSubdirectories, int bufferBytes, IDirectoryWatcherSink sink)
    {
        Held?.WaitIfHeld(directory);
        lock (_gate)
        {
            StartCount++;
            if (Broken.Contains(directory))
            {
                throw new InvalidOperationException("watcher bug (fake)");
            }

            if (Failing.Contains(directory))
            {
                throw new FileNotFoundException("no such folder (fake)", directory);
            }

            var watcher = new FakeWatcher(watcherId, directory, includeSubdirectories, sink);
            _watchers.Add(watcher);
            return watcher;
        }
    }

    /// <summary>Delivers a notification to every live watcher that covers the path (as Windows would).</summary>
    public void Fire(RawEvent rawEvent)
    {
        foreach (FakeWatcher watcher in Active)
        {
            if (watcher.Covers(rawEvent.Path) || (rawEvent.OldPath is not null && watcher.Covers(rawEvent.OldPath)))
            {
                watcher.Sink.OnEvent(watcher.Id, rawEvent);
            }
        }
    }

    public void Created(string path) => Fire(new RawEvent(RawEventKind.Created, path));

    public void Changed(string path) => Fire(new RawEvent(RawEventKind.Changed, path));

    public void Deleted(string path) => Fire(new RawEvent(RawEventKind.Deleted, path));

    public void Renamed(string from, string to) => Fire(new RawEvent(RawEventKind.Renamed, to, from));

    /// <summary>Reports an error on every live watcher of the directory.</summary>
    public void Error(string directory, bool overflow)
    {
        foreach (FakeWatcher watcher in Active.Where(w => string.Equals(w.Directory, directory, StringComparison.OrdinalIgnoreCase)))
        {
            watcher.Sink.OnError(watcher.Id, overflow, overflow ? new InternalBufferOverflowException() : new IOException("watcher died (fake)"));
        }
    }

    internal sealed class FakeWatcher(long id, string directory, bool recursive, IDirectoryWatcherSink sink) : IDisposable
    {
        public long Id { get; } = id;

        public string Directory { get; } = directory;

        public bool Recursive { get; } = recursive;

        public IDirectoryWatcherSink Sink { get; } = sink;

        public bool Disposed { get; private set; }

        public bool Covers(string path)
        {
            string? parent = Path.GetDirectoryName(path);
            return Recursive
                ? path.StartsWith(Directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                : string.Equals(parent, Directory, StringComparison.OrdinalIgnoreCase);
        }

        public void Dispose() => Disposed = true;
    }
}

/// <summary>
/// Drives a <see cref="ChangeMonitorEngine"/> the way <see cref="FileChangeMonitor"/> does (notifications and completions
/// are queued, then processed in a batch), but synchronously and on a fake clock.
/// </summary>
internal sealed class EngineHarness : IDirectoryWatcherSink, IDisposable
{
    public static readonly string Dir = Here(@"C:\work");

    private readonly Queue<Action> _queued = new();

    /// <param name="options">Monitor options (defaults when null).</param>
    /// <param name="fileSystem">The file system the engine uses; the fake <see cref="Fs"/> when null (real temp files otherwise).</param>
    public EngineHarness(FileChangeMonitorOptions? options = null, IFileSystemAccess? fileSystem = null)
    {
        Options = options ?? new FileChangeMonitorOptions();
        Fs.AddDirectory(Dir);
        SelfSaves = new SelfSaveSuppressor(Time, c => _queued.Enqueue(() => Engine!.OnSelfSaveCompleted(c)));
        Engine = new ChangeMonitorEngine(Options, Time, fileSystem ?? Fs, Watchers, this, SelfSaves, Events.Add);
    }

    public FileChangeMonitorOptions Options { get; }

    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));

    public FakeFileSystem Fs { get; } = new();

    public FakeWatcherFactory Watchers { get; } = new();

    public SelfSaveSuppressor SelfSaves { get; }

    public ChangeMonitorEngine Engine { get; }

    public List<ChangeEvent> Events { get; } = [];

    public IEnumerable<FileChange> FileChanges => Events.OfType<FileChange>();

    public static string P(string name) => Path.Combine(Dir, Here(name));

    public static string Hash(string text) => ContentHash.Compute(Encoding.UTF8.GetBytes(text));

    /// <summary>Creates the file and watches it with its current hash known (as after a document load).</summary>
    public string OpenWatched(string name, string text)
    {
        string path = P(name);
        Fs.Write(path, text);
        Engine.AddFile(path, Hash(text));
        Pump();
        Events.Clear();
        return path;
    }

    /// <summary>Delivers queued notifications and completions, then runs what is due now.</summary>
    public void Pump()
    {
        while (_queued.TryDequeue(out Action? action))
        {
            action();
        }

        Engine.ProcessDue();
        while (_queued.TryDequeue(out Action? action))
        {
            action();
            Engine.ProcessDue();
        }
    }

    /// <summary>Moves the clock forward by <paramref name="span"/>, stopping at every due time on the way.</summary>
    public void RunFor(TimeSpan span)
    {
        DateTimeOffset target = Time.GetUtcNow() + span;
        Pump();
        for (int steps = 0; ; steps++)
        {
            // A due time that never moves forward would spin here forever: that is an engine bug, fail loudly.
            Assert.True(steps < 100_000, "The engine kept reporting work due without making progress.");
            DateTimeOffset? next = Engine.NextDue;
            if (next is null || next > target)
            {
                Time.SetUtcNow(target);
                Pump();
                return;
            }

            if (next > Time.GetUtcNow())
            {
                Time.SetUtcNow(next.Value);
            }

            Pump();
        }
    }

    public void RunMs(int milliseconds) => RunFor(TimeSpan.FromMilliseconds(milliseconds));

    void IDirectoryWatcherSink.OnEvent(long watcherId, RawEvent rawEvent) => _queued.Enqueue(() => Engine.OnRawEvent(watcherId, rawEvent));

    void IDirectoryWatcherSink.OnError(long watcherId, bool overflow, Exception error) => _queued.Enqueue(() => Engine.OnWatcherError(watcherId, overflow));

    public void Dispose() => Engine.Dispose();
}
