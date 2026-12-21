using Folio.Core.Paths;

namespace Folio.Core.Watching;

/// <summary>
/// The change monitor's logic (ADR 0340): watcher bookkeeping, per-path coalescing, probing, self-save suppression,
/// polling and rescans. Single-threaded and synchronous: <see cref="FileChangeMonitor"/> calls it only from its processing
/// loop, and tests call it directly with a fake clock, file system and watchers, so every ordering is reproducible.
/// </summary>
internal sealed class ChangeMonitorEngine : IDisposable
{
    private readonly FileChangeMonitorOptions _options;
    private readonly TimeProvider _time;
    private readonly IFileSystemAccess _fs;
    private readonly IDirectoryWatcherFactory _watcherFactory;
    private readonly IDirectoryWatcherSink _sink;
    private readonly SelfSaveSuppressor _selfSaves;
    private readonly ProbeHasher _hasher = new();
    private readonly Action<ChangeEvent> _emit;
    private readonly CancellationToken _cancellation;

    private readonly StringComparer _paths;
    private readonly StringComparison _pathComparison;
    private readonly Dictionary<string, FileEntry> _files;
    private readonly Dictionary<(string Directory, bool Recursive), FolderEntry> _folders;
    private readonly Dictionary<(string Directory, bool Recursive), WatcherSlot> _slots;
    private readonly Dictionary<long, WatcherSlot> _slotsById = [];
    private long _nextWatcherId;
    private bool _disposed;

    /// <summary>
    /// Raised on the processing loop (path of the folder watch, recursive) when a folder watch has taken its first listing, its
    /// baseline (folio-r78). Observation only: nothing is listed or read for it.
    /// </summary>
    internal Action<string, bool>? FolderBaselined { get; set; }

    /// <summary>Raised on the processing loop (path of the folder watch, recursive) when the last user of a folder watch let go of it.</summary>
    internal Action<string, bool>? FolderReleased { get; set; }

    public ChangeMonitorEngine(
        FileChangeMonitorOptions options,
        TimeProvider time,
        IFileSystemAccess fs,
        IDirectoryWatcherFactory watcherFactory,
        IDirectoryWatcherSink sink,
        SelfSaveSuppressor selfSaves,
        Action<ChangeEvent> emit,
        CancellationToken cancellation = default)
    {
        _options = options;
        _time = time;
        _fs = fs;
        _watcherFactory = watcherFactory;
        _sink = sink;
        _selfSaves = selfSaves;
        _emit = emit;
        _cancellation = cancellation;

        // Every path key of the monitor uses one case rule: the platform's unless the options name another (tests, ports).
        _pathComparison = PathIdentity.ComparisonFor(options.PathCase);
        _paths = PathIdentity.ComparerFor(options.PathCase);
        _files = new(_paths);
        var slotKeys = new SlotKeyComparer(_paths);
        _folders = new(slotKeys);
        _slots = new(slotKeys);
    }

    private DateTimeOffset Now => _time.GetUtcNow();

    /// <summary>Number of live directory watchers (for tests: nothing leaks after unwatch or dispose).</summary>
    internal int ActiveWatcherCount => _slots.Values.Count(s => s.Handle is not null);

    /// <summary>Bytes fed to SHA-256 by probes so far (test seam, folio-a0n.5).</summary>
    internal long HashedBytes => _hasher.HashedBytes;

    /// <summary>Bytes held for growth hashing across all watched files (test seam, folio-a0n.5).</summary>
    internal long RetainedHashBytes => _files.Values.Sum(f => (long)(f.Cursor?.Bytes.Length ?? 0));

    // ---------------------------------------------------------------- commands

    public void AddFile(string path, string? knownSha256)
    {
        string key = PathPolicy.Normalize(path);
        DateTimeOffset now = Now;
        if (_files.TryGetValue(key, out FileEntry? existing))
        {
            existing.Users++;
            if (knownSha256 is not null)
            {
                SetKnown(existing, knownSha256);
            }

            return;
        }

        string directory = Path.GetDirectoryName(key) ?? key;
        var entry = new FileEntry(key, directory)
        {
            Users = 1,
            PollOnly = _fs.IsPollOnly(key),
            NextHashAt = now + _options.HashSweepInterval,
        };
        if (knownSha256 is not null)
        {
            entry.HasBaseline = true;
            entry.KnownHash = knownSha256;
            entry.KnownLength = -1;
        }

        _files[key] = entry;
        entry.DirectorySlot = Acquire(directory, recursive: false, entry.PollOnly);
        string? linkDirectory = _fs.LinkTargetDirectory(key);
        if (linkDirectory is not null && !_paths.Equals(linkDirectory, directory))
        {
            entry.LinkSlot = Acquire(PathPolicy.Normalize(linkDirectory), recursive: false, _fs.IsPollOnly(linkDirectory));
        }

        entry.NextPollAt = now + PollInterval(entry);
        ScheduleAt(entry, now); // Baseline, or compare against the known hash right away.
    }

    public void RemoveFile(string path)
    {
        string key = PathPolicy.Normalize(path);
        if (!_files.TryGetValue(key, out FileEntry? entry) || --entry.Users > 0)
        {
            return;
        }

        _files.Remove(key);
        DropCursor(entry);
        Release(entry.DirectorySlot);
        Release(entry.LinkSlot);
    }

    /// <summary>The caller now knows the file holds <paramref name="sha256"/> (for example after a reload); the path is re-checked against it.</summary>
    public void SetKnown(string path, string sha256)
    {
        if (_files.TryGetValue(PathPolicy.Normalize(path), out FileEntry? entry))
        {
            SetKnown(entry, sha256);
        }
    }

    /// <param name="root">The folder.</param>
    /// <param name="exclude">
    /// Optional filter on full paths (recursive watches only): a folder it matches is not descended into. The folder itself is
    /// still an entry, so its appearing, disappearing and renaming are reported (folio-844); nothing inside it is.
    /// </param>
    /// <param name="recursive">
    /// False for a watch of the folder's direct children only (folio-y2u.10, ADR 0523 addendum): one non-recursive watcher, a
    /// listing of that one folder, and events only for entries whose parent is the folder. Events say so
    /// (<see cref="FolderEntryChange.ChildrenOnly"/>).
    /// </param>
    public void AddFolder(string root, Func<string, bool>? exclude, bool recursive = true)
    {
        string key = PathPolicy.Normalize(root);
        if (_folders.TryGetValue((key, recursive), out FolderEntry? existing))
        {
            existing.Users++;
            return;
        }

        var folder = new FolderEntry(key, recursive ? exclude ?? (_ => false) : _ => false, recursive, _paths)
        {
            Users = 1,
            PollOnly = _fs.IsPollOnly(key),
            RescanDue = true,
        };
        _folders[(key, recursive)] = folder;
        folder.Slot = Acquire(key, recursive, folder.PollOnly);
        folder.NextPollAt = Now + FolderPollInterval(folder);
    }

    public void RemoveFolder(string root, bool recursive = true)
    {
        string key = PathPolicy.Normalize(root);
        if (!_folders.TryGetValue((key, recursive), out FolderEntry? folder) || --folder.Users > 0)
        {
            return;
        }

        _folders.Remove((key, recursive));
        Release(folder.Slot);
        FolderReleased?.Invoke(key, recursive);
    }

    /// <summary>Number of folder watches (for tests: a collapsed folder's watch is gone).</summary>
    internal int FolderWatchCount => _folders.Count;

    /// <summary>Marks every watched path for a full re-check (files probed, folders rescanned).</summary>
    public void RescanAll()
    {
        DateTimeOffset now = Now;
        foreach (FileEntry entry in _files.Values)
        {
            ScheduleAt(entry, now);
        }

        foreach (FolderEntry folder in _folders.Values)
        {
            folder.RescanDue = true;
        }
    }

    // ---------------------------------------------------------------- watcher input

    public void OnRawEvent(long watcherId, RawEvent rawEvent)
    {
        if (!_slotsById.ContainsKey(watcherId))
        {
            return; // A watcher that was released or replaced; its late callbacks are ignored.
        }

        Touch(rawEvent.Path, renamedTo: null);
        if (rawEvent.OldPath is not null)
        {
            Touch(rawEvent.OldPath, renamedTo: rawEvent.Path);
        }

        if (rawEvent.Kind == RawEventKind.Renamed && rawEvent.OldPath is not null)
        {
            string oldKey = PathPolicy.Normalize(rawEvent.OldPath);
            string newKey = PathPolicy.Normalize(rawEvent.Path);
            foreach (FolderEntry folder in FoldersContaining(newKey))
            {
                if (!folder.Overflowed && Contains(folder, oldKey))
                {
                    folder.Renames.Add((oldKey, newKey));
                }
            }
        }
    }

    public void OnWatcherError(long watcherId, bool overflow)
    {
        if (!_slotsById.TryGetValue(watcherId, out WatcherSlot? slot))
        {
            return;
        }

        if (!overflow)
        {
            // The watcher may be dead (folder deleted, share dropped). Replace it; if that fails, poll until it works again.
            StopWatcher(slot);
            StartWatcher(slot);
        }

        RescanSlot(slot);
    }

    public void OnSelfSaveCompleted(SelfSaveCompletion completion)
    {
        _selfSaves.Acknowledge(completion.Key, completion.Id);
        if (!_files.TryGetValue(completion.Key, out FileEntry? entry))
        {
            return;
        }

        if (completion.Written)
        {
            entry.HasBaseline = true;
            entry.KnownHash = completion.Sha256;
            entry.KnownMissing = false;
            entry.KnownLength = -1; // Unknown until the re-probe reads it.
            entry.MissingSince = null;
        }

        // Re-probe either way: content that arrived after the save, or what a failed save left, is reported now.
        ScheduleAt(entry, Now);
    }

    // ---------------------------------------------------------------- time

    /// <summary>When <see cref="ProcessDue"/> next has work, or null when idle.</summary>
    public DateTimeOffset? NextDue
    {
        get
        {
            DateTimeOffset? next = null;
            void Consider(DateTimeOffset? t)
            {
                if (t is not null && (next is null || t < next))
                {
                    next = t;
                }
            }

            foreach (FileEntry entry in _files.Values)
            {
                Consider(entry.DueAt);
                Consider(entry.NextPollAt);
            }

            foreach (FolderEntry folder in _folders.Values)
            {
                Consider(folder.RescanDue ? Now : folder.DueAt);
                Consider(folder.NextPollAt);
                Consider(folder.RelistAt);
            }

            foreach (WatcherSlot slot in _slots.Values)
            {
                if (slot.Handle is null && !slot.PollOnly)
                {
                    Consider(slot.NextRetryAt);
                }
            }

            DateTimeOffset? oldest = _selfSaves.OldestInFlight();
            if (oldest is not null)
            {
                Consider(oldest.Value + _options.SelfSaveInFlightTimeout);
            }

            return next;
        }
    }

    /// <summary>Runs everything that is due at the current time.</summary>
    public void ProcessDue()
    {
        if (_disposed)
        {
            return;
        }

        DateTimeOffset now = Now;
        foreach (SelfSaveCompletion expired in _selfSaves.ExpireInFlight(now - _options.SelfSaveInFlightTimeout))
        {
            OnSelfSaveCompleted(expired);
        }

        foreach (WatcherSlot slot in _slots.Values.ToList())
        {
            if (slot.Handle is null && !slot.PollOnly && slot.NextRetryAt <= now && StartWatcher(slot))
            {
                RescanSlot(slot);
            }
        }

        foreach (FileEntry entry in _files.Values.ToList())
        {
            if (entry.NextPollAt <= now)
            {
                Poll(entry, now);
            }
        }

        foreach (FileEntry entry in _files.Values.Where(e => e.DueAt <= now).OrderBy(e => e.Key, StringComparer.Ordinal).ToList())
        {
            _cancellation.ThrowIfCancellationRequested();
            if (_files.ContainsKey(entry.Key))
            {
                Probe(entry);
            }
        }

        foreach (FolderEntry folder in _folders.Values.ToList())
        {
            _cancellation.ThrowIfCancellationRequested();
            if (folder.NextPollAt <= now)
            {
                folder.RescanDue = true;
                folder.NextPollAt = now + FolderPollInterval(folder);
            }

            if (folder.RelistAt <= now)
            {
                folder.RelistAt = null; // A folder could not be listed (folio-pfn): list again.
                folder.RescanDue = true;
            }

            if (folder.RescanDue || folder.DueAt <= now)
            {
                ProcessFolder(folder);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (WatcherSlot slot in _slots.Values)
        {
            StopWatcher(slot);
        }

        _slots.Clear();
        _slotsById.Clear();
        foreach (FileEntry entry in _files.Values)
        {
            DropCursor(entry);
        }

        _files.Clear();
        _folders.Clear();
    }

    // ---------------------------------------------------------------- files

    private void Touch(string path, string? renamedTo)
    {
        if (PathPolicy.IsFolioScratchFile(path))
        {
            return;
        }

        string key = PathPolicy.Normalize(path);
        DateTimeOffset now = Now;
        if (_files.TryGetValue(key, out FileEntry? entry))
        {
            if (renamedTo is not null)
            {
                entry.RenamedTo = PathPolicy.Normalize(renamedTo);
            }

            entry.FirstEventAt ??= now;
            DateTimeOffset due = now + _options.QuietPeriod;
            DateTimeOffset cap = entry.FirstEventAt.Value + _options.MaxDelay;
            entry.DueAt = due < cap ? due : cap;
        }

        DeferProbesNear(key, now);

        foreach (FolderEntry folder in FoldersContaining(key))
        {
            if (folder.Recursive && IsInsideSkipped(folder, key))
            {
                continue; // Inside a skipped folder (node_modules, .git): never looked at, so not even remembered (folio-y2u.10).
            }

            if (!folder.Overflowed)
            {
                folder.Pending.Add(key);
                if (!folder.Recursive && folder.Pending.Count + folder.Renames.Count > _options.MaxPendingChildChanges)
                {
                    // A storm in a children-only watch (npm install in an expanded node_modules): stop remembering names and list
                    // the one folder once the storm is quiet (or MaxDelay after it began) instead of a stat per name.
                    folder.Overflowed = true;
                    folder.Pending.Clear();
                    folder.Renames.Clear();
                }
            }

            folder.FirstEventAt ??= now;
            DateTimeOffset due = now + _options.QuietPeriod;
            DateTimeOffset cap = folder.FirstEventAt.Value + _options.MaxDelay;
            folder.DueAt = due < cap ? due : cap;
        }
    }

    /// <summary>
    /// Activity on another name in a watched file's folder (typically an agent writing the temp file it is about to rename
    /// over the watched file) pushes that file's pending probe back by the quiet period, never past
    /// <see cref="FileChangeMonitorOptions.MaxDelay"/> after it was first due. Reading the file while a save is under way next
    /// to it is what makes the save's rename fail (ADR 0375); after the rename the file's own event schedules the probe.
    /// </summary>
    private void DeferProbesNear(string key, DateTimeOffset now)
    {
        string? directory = Path.GetDirectoryName(key);
        if (directory is null)
        {
            return;
        }

        foreach (FileEntry other in _files.Values)
        {
            if (other.DueAt is not { } due || _paths.Equals(other.Key, key) || !_paths.Equals(other.Directory, directory))
            {
                continue;
            }

            other.FirstEventAt ??= now;
            DateTimeOffset quiet = now + _options.QuietPeriod;
            DateTimeOffset cap = other.FirstEventAt.Value + _options.MaxDelay;
            DateTimeOffset deferred = quiet < cap ? quiet : cap;
            if (deferred > due)
            {
                other.DueAt = deferred;
            }
        }
    }

    private void SetKnown(FileEntry entry, string sha256)
    {
        entry.HasBaseline = true;
        entry.KnownHash = sha256;
        entry.KnownMissing = false;
        entry.KnownLength = -1;
        entry.MissingSince = null;
        ScheduleAt(entry, Now);
    }

    private void Poll(FileEntry entry, DateTimeOffset now)
    {
        entry.NextPollAt = now + PollInterval(entry);
        if (entry.Cursor is { } cursor && now - cursor.GrewAt >= _options.GrowthHashRetention)
        {
            DropCursor(entry); // It stopped growing: do not hold its bytes (the next change hashes everything again).
        }

        FileStat stat = _fs.Stat(entry.Key);
        bool exists = stat.Exists && !stat.IsDirectory;

        // A stat that failed (stat.Indeterminate) says nothing either way: let a probe look, which treats it like an
        // unreadable file and never as a deletion (folio-dhs).
        bool differs = stat.Indeterminate
            || exists == entry.KnownMissing
            || !entry.HasBaseline
            || (exists && (stat.Length != entry.KnownLength || stat.LastWriteTimeUtc != entry.KnownWriteTimeUtc));
        if (exists && entry.NextHashAt <= now)
        {
            entry.NextHashAt = now + _options.HashSweepInterval;
            differs |= stat.Length <= _options.HashSweepMaxBytes;
        }

        // A probe already scheduled (debounce, delete confirmation, read backoff) is left alone: the poll must not
        // speed up retries against a file another process holds.
        if (differs && entry.DueAt is null)
        {
            ScheduleAt(entry, now);
        }
    }

    private void Probe(FileEntry entry)
    {
        DateTimeOffset now = Now;
        entry.DueAt = null;
        entry.FirstEventAt = null;

        // One open of the file per probe: no stat by path before or after (each would open it too, ADR 0375). The read reports
        // a missing file, and whether size or time moved while it was read, through its own handle.
        FileReadResult read = _fs.Read(entry.Key, _options.MaxContentBytes, entry.KnownLength, _cancellation);
        if (read.Status == ReadStatus.NotFound)
        {
            HandleMissing(entry, now);
            return;
        }

        if (read.Status != ReadStatus.Ok || read.Content is null)
        {
            // A folder now has the name, or the file vanished between the open and the error: that is a missing file.
            FileStat stat = _fs.Stat(entry.Key);
            if (stat.IsMissing || (stat.Exists && stat.IsDirectory))
            {
                HandleMissing(entry, now);
                return;
            }

            // The file is there but unreadable, or the stat failed too (access denied or delete-pending while another program
            // renames over it, folio-dhs) so whether it exists is unknown. Neither starts nor confirms a deletion: a pending
            // deletion starts over, and the read backoff probes again (then Unreadable, as for a locked file).
            entry.MissingSince = null;
            HandleUnreadable(entry, now, read.Error ?? read.Status.ToString());
            return;
        }

        entry.MissingSince = null;
        if (read.Changing && entry.UnstableReads < 5)
        {
            // Still being written while it was read: look again once it is quiet, rather than report a torn state. Not hashed.
            entry.UnstableReads++;
            ScheduleAt(entry, now + _options.QuietPeriod);
            return;
        }

        // The hash is of exactly these bytes; while the file only grows, only the added bytes are hashed (folio-a0n.5).
        HashCursor? cursor = entry.Cursor;
        entry.Cursor = null;
        FileContentSnapshot content = _hasher.Hash(ref cursor, read.Content, entry.KnownLength, now);
        entry.Cursor = cursor;

        entry.NextHashAt = now + _options.HashSweepInterval; // The sweep is only for files nothing made us read (ADR 0342 amendment).
        entry.UnstableReads = 0;
        entry.ReadAttempts = 0;
        entry.UnreadableReported = false;

        switch (_selfSaves.Classify(entry.Key, content.Sha256))
        {
            case SelfSaveVerdict.Hold:
                return; // The save's completion re-probes this path.
            case SelfSaveVerdict.Match:
                Accept(entry, content);
                return;
        }

        if (!entry.HasBaseline)
        {
            Accept(entry, content);
            return;
        }

        string? previous = entry.KnownHash;
        if (entry.KnownMissing)
        {
            Accept(entry, content);
            _emit(new FileChange(now, entry.Key, FileChangeKind.Reappeared, previous, content));
            return;
        }

        if (string.Equals(previous, content.Sha256, StringComparison.Ordinal))
        {
            Accept(entry, content); // Same content: only the size/time bookkeeping moves.
            return;
        }

        Accept(entry, content);
        _emit(new FileChange(now, entry.Key, FileChangeKind.Changed, previous, content));
    }

    private void Accept(FileEntry entry, FileContentSnapshot content)
    {
        entry.HasBaseline = true;
        entry.KnownHash = content.Sha256;
        entry.KnownLength = content.Length;
        entry.KnownWriteTimeUtc = content.LastWriteTimeUtc;
        entry.KnownMissing = false;
        entry.MissingSince = null;
        entry.RenamedTo = null;
    }

    private static void DropCursor(FileEntry entry)
    {
        entry.Cursor?.Dispose();
        entry.Cursor = null;
    }

    private void HandleMissing(FileEntry entry, DateTimeOffset now)
    {
        entry.ReadAttempts = 0;
        entry.UnstableReads = 0;
        if (!entry.HasBaseline)
        {
            entry.HasBaseline = true; // Watching a path that does not exist (yet): its appearance is reported.
            entry.KnownMissing = true;
            return;
        }

        if (entry.KnownMissing)
        {
            return;
        }

        entry.MissingSince ??= now;
        DateTimeOffset confirmAt = entry.MissingSince.Value + _options.DeleteConfirmDelay;
        if (now < confirmAt)
        {
            ScheduleAt(entry, confirmAt);
            return;
        }

        if (_selfSaves.HasPending(entry.Key))
        {
            return; // A save of this path is in flight; its completion re-probes.
        }

        string? renamedTo = entry.RenamedTo;
        if (renamedTo is not null)
        {
            FileStat target = _fs.Stat(renamedTo);
            if (!target.Exists || target.IsDirectory)
            {
                renamedTo = null;
            }
        }

        entry.KnownMissing = true;
        entry.MissingSince = null;
        entry.RenamedTo = null;
        DropCursor(entry);
        _emit(new FileChange(now, entry.Key, FileChangeKind.Deleted, entry.KnownHash, null, renamedTo));
    }

    private void HandleUnreadable(FileEntry entry, DateTimeOffset now, string error)
    {
        entry.ReadAttempts++;
        if (entry.ReadAttempts >= _options.MaxReadAttempts)
        {
            if (!entry.UnreadableReported && entry.HasBaseline)
            {
                entry.UnreadableReported = true;
                _emit(new FileChange(now, entry.Key, FileChangeKind.Unreadable, entry.KnownHash, null, Error: error));
            }

            ScheduleAt(entry, now + PollInterval(entry));
            return;
        }

        ScheduleAt(entry, now + RetryDelay(entry.ReadAttempts));
    }

    // The read backoff (InitialReadRetryDelay doubling up to MaxReadRetryDelay), also used to list again a folder that could
    // not be listed (folio-pfn). attempts starts at 1.
    private TimeSpan RetryDelay(int attempts)
    {
        double factor = Math.Pow(2, Math.Min(attempts - 1, 30));
        return TimeSpan.FromTicks((long)Math.Min(_options.InitialReadRetryDelay.Ticks * factor, _options.MaxReadRetryDelay.Ticks));
    }

    private static void ScheduleAt(FileEntry entry, DateTimeOffset at)
    {
        if (entry.DueAt is null || at < entry.DueAt)
        {
            entry.DueAt = at;
        }
    }

    private TimeSpan PollInterval(FileEntry entry) =>
        entry.PollOnly || entry.DirectorySlot is not { Handle: not null } || entry.LinkSlot is { Handle: null }
            ? _options.PollOnlyInterval
            : _options.LocalPollInterval;

    // ---------------------------------------------------------------- folders

    private IEnumerable<FolderEntry> FoldersContaining(string path)
    {
        string key = PathPolicy.Normalize(path);
        return _folders.Values.Where(f => Contains(f, key));
    }

    private bool IsUnder(string path, string root) => PathPolicy.IsUnder(path, root, _pathComparison);

    // A recursive watch covers everything below its folder; a children-only watch only the folder's direct children.
    private bool Contains(FolderEntry folder, string key) =>
        folder.Recursive
            ? !_paths.Equals(folder.Key, key) && IsUnder(key, folder.Key)
            : Path.GetDirectoryName(key) is { } parent && _paths.Equals(parent, folder.Key);

    private TimeSpan FolderPollInterval(FolderEntry folder) =>
        folder.PollOnly || folder.Slot is not { Handle: not null } ? _options.PollOnlyFolderInterval : _options.LocalFolderPollInterval;

    private void ProcessFolder(FolderEntry folder)
    {
        DateTimeOffset now = Now;
        folder.DueAt = null;
        folder.FirstEventAt = null;
        if (folder.RescanDue || folder.Overflowed)
        {
            folder.RescanDue = false;
            folder.Overflowed = false;
            folder.Pending.Clear();
            folder.Renames.Clear();
            bool firstListing = !folder.Baselined;
            Rescan(folder, now, emit: folder.Baselined);
            folder.Baselined = true;
            if (firstListing)
            {
                FolderBaselined?.Invoke(folder.Key, folder.Recursive);
            }

            return;
        }

        if (!folder.Baselined)
        {
            folder.RescanDue = true;
            return;
        }

        var changes = new List<FolderEntryChange>();
        foreach ((string oldKey, string newKey) in folder.Renames)
        {
            if (IsInsideSkipped(folder, oldKey) || IsInsideSkipped(folder, newKey)
                || !folder.Snapshot.TryGetValue(oldKey, out FileStat before) || folder.Snapshot.ContainsKey(newKey))
            {
                continue;
            }

            FileStat oldNow = _fs.Stat(oldKey);
            FileStat newNow = _fs.Stat(newKey);
            if (!oldNow.IsMissing || !newNow.Exists || newNow.IsDirectory != before.IsDirectory)
            {
                continue; // Not a clean rename any more; the per-path diff below reports what is there.
            }

            MoveSubtree(folder, oldKey, newKey, newNow);
            folder.Pending.Remove(oldKey);
            folder.Pending.Remove(newKey);
            changes.Add(new FolderEntryChange(now, folder.Key, newKey, FolderEntryChangeKind.Renamed, newNow.IsDirectory, oldKey, FileLength(newNow)));
        }

        folder.Renames.Clear();
        foreach (string path in folder.Pending.Order(StringComparer.Ordinal))
        {
            if (IsInsideSkipped(folder, path))
            {
                continue;
            }

            FileStat current = _fs.Stat(path);
            bool had = folder.Snapshot.TryGetValue(path, out FileStat previous);
            if (current.Indeterminate)
            {
                // Not known whether it is there (folio-dhs): no event from a failed stat. A rescan lists the folder, which
                // does not open the entry, and reports whatever really changed.
                folder.RescanDue = true;
                continue;
            }

            if (!current.Exists)
            {
                if (had)
                {
                    RemoveSubtree(folder, path);
                    changes.Add(new FolderEntryChange(now, folder.Key, path, FolderEntryChangeKind.Deleted, previous.IsDirectory));
                }
            }
            else if (!had)
            {
                _ = AddSubtree(folder, path, current);
                changes.Add(new FolderEntryChange(now, folder.Key, path, FolderEntryChangeKind.Created, current.IsDirectory, Length: FileLength(current)));
            }
            else if (current.IsDirectory != previous.IsDirectory)
            {
                RemoveSubtree(folder, path);
                _ = AddSubtree(folder, path, current);
                changes.Add(new FolderEntryChange(now, folder.Key, path, FolderEntryChangeKind.Deleted, previous.IsDirectory));
                changes.Add(new FolderEntryChange(now, folder.Key, path, FolderEntryChangeKind.Created, current.IsDirectory, Length: FileLength(current)));
            }
            else if (!current.IsDirectory && (current.Length != previous.Length || current.LastWriteTimeUtc != previous.LastWriteTimeUtc))
            {
                folder.Snapshot[path] = current;
                changes.Add(new FolderEntryChange(now, folder.Key, path, FolderEntryChangeKind.Changed, false, Length: current.Length));
            }
            else
            {
                folder.Snapshot[path] = current;
            }
        }

        folder.Pending.Clear();
        foreach (FolderEntryChange change in changes)
        {
            _emit(folder.Recursive ? change : change with { ChildrenOnly = true });
        }
    }

    private void Rescan(FolderEntry folder, DateTimeOffset now, bool emit)
    {
        var fresh = new Dictionary<string, FileStat>(_paths);
        TreeListing listing = _fs.EnumerateTree(folder.Key, PathPolicy.IsFolioScratchFile, folder.Exclude, folder.Recursive, _cancellation);
        foreach (TreeEntry entry in listing.Entries)
        {
            fresh[PathPolicy.Normalize(entry.FullPath)] = entry.Stat;
        }

        // A folder that could not be listed (the root included) is unknown, not empty (folio-pfn): keep what was known below
        // it, so the diff reports nothing there, and list it again with the read backoff.
        Dictionary<string, FileStat> old = folder.Snapshot;
        HashSet<string> unlisted = NormalizedSet(listing.Unlisted);
        KeepUnder(fresh, old, unlisted);
        ScheduleRelist(folder, now, unlisted.Count > 0);

        // Folders never listed since the baseline: their first listing is a baseline too, not a burst of Created events for
        // files that were there all along.
        List<string> firstListed = folder.NeverListed.Where(p => !unlisted.Contains(p)).ToList();
        folder.NeverListed = unlisted.Where(u => !emit || folder.NeverListed.Contains(u)).ToHashSet(_paths);

        folder.Snapshot = fresh;
        if (!emit)
        {
            return;
        }

        var changes = new List<FolderEntryChange>();
        var deleted = old.Keys.Where(k => !fresh.ContainsKey(k)).ToHashSet(_paths);
        foreach (string path in deleted.Order(StringComparer.Ordinal))
        {
            if (!deleted.Contains(Path.GetDirectoryName(path) ?? string.Empty))
            {
                changes.Add(new FolderEntryChange(now, folder.Key, path, FolderEntryChangeKind.Deleted, old[path].IsDirectory));
            }
        }

        var created = fresh.Keys.Where(k => !old.ContainsKey(k)).ToHashSet(_paths);
        foreach (string path in created.Order(StringComparer.Ordinal))
        {
            if (!created.Contains(Path.GetDirectoryName(path) ?? string.Empty)
                && !firstListed.Any(p => !_paths.Equals(p, path) && IsUnder(path, p)))
            {
                changes.Add(new FolderEntryChange(now, folder.Key, path, FolderEntryChangeKind.Created, fresh[path].IsDirectory, Length: FileLength(fresh[path])));
            }
        }

        foreach ((string path, FileStat stat) in fresh.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (old.TryGetValue(path, out FileStat before) && !stat.IsDirectory && !before.IsDirectory
                && (stat.Length != before.Length || stat.LastWriteTimeUtc != before.LastWriteTimeUtc))
            {
                changes.Add(new FolderEntryChange(now, folder.Key, path, FolderEntryChangeKind.Changed, false, Length: stat.Length));
            }
        }

        foreach (FolderEntryChange change in changes)
        {
            _emit(folder.Recursive ? change : change with { ChildrenOnly = true });
        }
    }

    // The size a folder event carries (the activity feed shows it, ADR 0835): files only, from the stat already taken.
    private static long? FileLength(FileStat stat) => stat.IsDirectory ? null : stat.Length;

    // Adds the entry and, for a folder, what is below it. Returns the folders below it that could not be listed (their contents
    // are unknown; a re-list is scheduled).
    private HashSet<string> AddSubtree(FolderEntry folder, string path, FileStat stat)
    {
        folder.Snapshot[path] = stat;
        if (!stat.IsDirectory || !folder.Recursive || folder.Exclude(path))
        {
            // A children-only watch never looks inside a child folder; the workspace watch never looks inside a skipped one
            // (node_modules appearing is one entry, folio-844).
            return [];
        }

        TreeListing listing = _fs.EnumerateTree(path, PathPolicy.IsFolioScratchFile, folder.Exclude, recursive: true, _cancellation);
        foreach (TreeEntry entry in listing.Entries)
        {
            folder.Snapshot[PathPolicy.Normalize(entry.FullPath)] = entry.Stat;
        }

        HashSet<string> unlisted = NormalizedSet(listing.Unlisted);
        folder.NeverListed.RemoveWhere(p => IsUnder(p, path) && !unlisted.Contains(p));
        if (unlisted.Count > 0)
        {
            ScheduleRelist(folder, Now, failed: true);
        }

        return unlisted;
    }

    private void RemoveSubtree(FolderEntry folder, string path)
    {
        foreach (string key in folder.Snapshot.Keys.Where(k => IsUnder(k, path)).ToList())
        {
            folder.Snapshot.Remove(key);
        }

        folder.NeverListed.RemoveWhere(p => IsUnder(p, path));
    }

    private void MoveSubtree(FolderEntry folder, string oldKey, string newKey, FileStat newStat)
    {
        // What was known below the old name, under the new name: kept for any folder the new listing cannot read (folio-pfn).
        var moved = new Dictionary<string, FileStat>(_paths);
        foreach ((string key, FileStat value) in folder.Snapshot)
        {
            if (key.Length > oldKey.Length && IsUnder(key, oldKey))
            {
                moved[newKey + key[oldKey.Length..]] = value;
            }
        }

        RemoveSubtree(folder, oldKey);
        HashSet<string> unlisted = AddSubtree(folder, newKey, newStat);
        KeepUnder(folder.Snapshot, moved, unlisted);
    }

    // Copies into `target` every entry of `previous` strictly below a folder of `unlisted` that `target` does not have: the
    // contents of a folder that could not be listed stay as they were last known (folio-pfn).
    private static void KeepUnder(Dictionary<string, FileStat> target, Dictionary<string, FileStat> previous, HashSet<string> unlisted)
    {
        if (unlisted.Count == 0)
        {
            return;
        }

        foreach ((string key, FileStat value) in previous)
        {
            for (string? parent = Path.GetDirectoryName(key); parent is not null; parent = Path.GetDirectoryName(parent))
            {
                if (unlisted.Contains(parent))
                {
                    target.TryAdd(key, value);
                    break;
                }
            }
        }
    }

    // After a listing: when a folder could not be listed, list again with the read backoff (InitialReadRetryDelay doubling to
    // MaxReadRetryDelay) for MaxReadAttempts tries, then only at the folder's poll interval, so a folder that stays
    // unreadable is not listed in a loop. A clean listing resets it.
    private void ScheduleRelist(FolderEntry folder, DateTimeOffset now, bool failed)
    {
        if (!failed)
        {
            folder.ListAttempts = 0;
            folder.RelistAt = null;
            return;
        }

        folder.ListAttempts++;
        DateTimeOffset? at = folder.ListAttempts < _options.MaxReadAttempts ? now + RetryDelay(folder.ListAttempts) : null;
        if (at is not null && (folder.RelistAt is null || at < folder.RelistAt))
        {
            folder.RelistAt = at;
        }
    }

    private HashSet<string> NormalizedSet(IEnumerable<string> paths) => paths.Select(PathPolicy.Normalize).ToHashSet(_paths);

    // True for Folio's scratch files and for anything inside a skipped folder (below the root). The skipped folder itself is not:
    // it is an entry like any other, only never looked into (folio-844), so the tree hears of node_modules appearing or going.
    private static bool IsInsideSkipped(FolderEntry folder, string path)
    {
        if (PathPolicy.IsFolioScratchFile(path))
        {
            return true;
        }

        // Any folder between the path and the root may be skipped.
        for (string? current = Path.GetDirectoryName(path); current is not null && current.Length > folder.Key.Length; current = Path.GetDirectoryName(current))
        {
            if (folder.Exclude(current))
            {
                return true;
            }
        }

        return false;
    }

    // ---------------------------------------------------------------- watchers

    private WatcherSlot Acquire(string directory, bool recursive, bool pollOnly)
    {
        if (!_slots.TryGetValue((directory, recursive), out WatcherSlot? slot))
        {
            slot = new WatcherSlot(directory, recursive) { PollOnly = pollOnly };
            _slots[(directory, recursive)] = slot;
            if (!pollOnly)
            {
                StartWatcher(slot);
            }
        }

        slot.Users++;
        return slot;
    }

    private void Release(WatcherSlot? slot)
    {
        if (slot is null || --slot.Users > 0)
        {
            return;
        }

        StopWatcher(slot);
        _slots.Remove((slot.Directory, slot.Recursive));
    }

    private bool StartWatcher(WatcherSlot slot)
    {
        long id = ++_nextWatcherId;
        try
        {
            slot.Handle = _watcherFactory.Start(id, slot.Directory, slot.Recursive, _options.WatcherBufferBytes, _sink);
            slot.Id = id;
            _slotsById[id] = slot;
            return true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            // No watcher (folder missing, share without notifications, handle quota): poll until a retry works.
            slot.Handle = null;
            slot.NextRetryAt = Now + _options.WatcherRetryInterval;
            return false;
        }
    }

    private void StopWatcher(WatcherSlot slot)
    {
        _slotsById.Remove(slot.Id);
        IDisposable? handle = slot.Handle;
        slot.Handle = null;
        handle?.Dispose();
    }

    private void RescanSlot(WatcherSlot slot)
    {
        DateTimeOffset now = Now;
        foreach (FileEntry entry in _files.Values)
        {
            if (entry.DirectorySlot == slot || entry.LinkSlot == slot)
            {
                ScheduleAt(entry, now);
                entry.NextPollAt = now + PollInterval(entry);
            }
        }

        foreach (FolderEntry folder in _folders.Values)
        {
            if (folder.Slot == slot)
            {
                folder.RescanDue = true;
            }
        }
    }

    // ---------------------------------------------------------------- state

    private sealed class FileEntry(string key, string directory)
    {
        public string Key { get; } = key;

        public string Directory { get; } = directory;

        public int Users { get; set; }

        public bool PollOnly { get; set; }

        public WatcherSlot? DirectorySlot { get; set; }

        public WatcherSlot? LinkSlot { get; set; }

        /// <summary>False until the first successful probe (or a known hash) establishes what "unchanged" means.</summary>
        public bool HasBaseline { get; set; }

        public string? KnownHash { get; set; }

        /// <summary>-1 when unknown (a stat poll then always looks closer).</summary>
        public long KnownLength { get; set; }

        public DateTime KnownWriteTimeUtc { get; set; }

        /// <summary>The last state reported (or the baseline) is "missing".</summary>
        public bool KnownMissing { get; set; }

        public DateTimeOffset? DueAt { get; set; }

        public DateTimeOffset? FirstEventAt { get; set; }

        public DateTimeOffset? MissingSince { get; set; }

        public string? RenamedTo { get; set; }

        public int ReadAttempts { get; set; }

        public int UnstableReads { get; set; }

        public bool UnreadableReported { get; set; }

        public DateTimeOffset NextPollAt { get; set; }

        public DateTimeOffset NextHashAt { get; set; }

        /// <summary>The SHA-256 state of the bytes last hashed, while the file grows (<see cref="ProbeHasher"/>), or null.</summary>
        public HashCursor? Cursor { get; set; }
    }

    private sealed class FolderEntry(string key, Func<string, bool> exclude, bool recursive, StringComparer paths)
    {
        public string Key { get; } = key;

        public Func<string, bool> Exclude { get; } = exclude;

        /// <summary>False for a watch of the folder's direct children only (folio-y2u.10).</summary>
        public bool Recursive { get; } = recursive;

        /// <summary>
        /// Too many names changed since the last processing (children-only watches,
        /// <see cref="FileChangeMonitorOptions.MaxPendingChildChanges"/>): names are no longer remembered and the folder is listed
        /// once it is due.
        /// </summary>
        public bool Overflowed { get; set; }

        public int Users { get; set; }

        public bool PollOnly { get; set; }

        public WatcherSlot? Slot { get; set; }

        public bool Baselined { get; set; }

        public bool RescanDue { get; set; }

        public Dictionary<string, FileStat> Snapshot { get; set; } = new(paths);

        /// <summary>Folders that could not be listed in any rescan since the baseline: their contents were never known.</summary>
        public HashSet<string> NeverListed { get; set; } = new(paths);

        /// <summary>Listings in a row that left a folder unlisted (the backoff step).</summary>
        public int ListAttempts { get; set; }

        /// <summary>When to rescan because a folder could not be listed, or null.</summary>
        public DateTimeOffset? RelistAt { get; set; }

        public HashSet<string> Pending { get; } = new(paths);

        public List<(string Old, string New)> Renames { get; } = [];

        public DateTimeOffset? DueAt { get; set; }

        public DateTimeOffset? FirstEventAt { get; set; }

        public DateTimeOffset NextPollAt { get; set; }
    }

    private sealed class WatcherSlot(string directory, bool recursive)
    {
        public string Directory { get; } = directory;

        public bool Recursive { get; } = recursive;

        public bool PollOnly { get; set; }

        public long Id { get; set; }

        public IDisposable? Handle { get; set; }

        public int Users { get; set; }

        public DateTimeOffset NextRetryAt { get; set; }
    }

    private sealed class SlotKeyComparer(StringComparer paths) : IEqualityComparer<(string Directory, bool Recursive)>
    {

        public bool Equals((string Directory, bool Recursive) x, (string Directory, bool Recursive) y) =>
            x.Recursive == y.Recursive && paths.Equals(x.Directory, y.Directory);

        public int GetHashCode((string Directory, bool Recursive) obj) =>
            HashCode.Combine(paths.GetHashCode(obj.Directory), obj.Recursive);
    }
}
