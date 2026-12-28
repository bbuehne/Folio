using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Folio.Core.IO;
using Folio.Core.Paths;

namespace Folio.Core.Recent;

/// <summary>
/// Most-recently-used files and folders (SPEC 5.1, ADR 0058 to 0061), persisted to
/// <see cref="AppPaths.RecentFile"/>.
/// <para>
/// Two independent lists. <see cref="Add"/> promotes to the front; identity is the case-insensitive normalized path
/// (<see cref="RecentPath.Normalize"/>). Each list keeps at most <see cref="RecentStoreOptions.MaxFiles"/> /
/// <see cref="RecentStoreOptions.MaxFolders"/> unpinned entries; pinned entries are listed first and never trimmed.
/// </para>
/// <para>
/// Persistence: mutations update memory at once and schedule a coalesced background write; <see cref="Flush"/>
/// (also run by <see cref="Dispose"/>) writes synchronously. A write goes to a temp file in the same folder and then
/// <c>File.Replace</c> / <c>File.Move</c>, so readers see the old or the new file, never a partial one. The file is
/// opened with <c>FileShare.ReadWrite | FileShare.Delete</c> and no handle is kept. A missing file is an empty list
/// and is not created until the first change. A corrupt file loads as empty with a diagnostic and is left alone until
/// the next successful write, which replaces it (a copy is kept as <c>recent.json.corrupt</c>). A file another program holds
/// is read again for a moment; when it still cannot be read, nothing is written until it was read and merged into the lists
/// (<see cref="MergeUnreadFile"/>). Another process using
/// the same data directory is not coordinated with: the last writer wins (ADR 0060).
/// </para>
/// <para>
/// Threading: all members are thread safe. <see cref="Changed"/> is raised synchronously on the thread that changed the
/// list (a thread-pool thread for <see cref="PruneAsync"/> and for the merge of a file that was unreadable at start), outside any lock; the shell must marshal to the UI thread.
/// </para>
/// </summary>
public sealed class RecentStore : IDisposable
{
    private const int SchemaVersion = 1;
    private const string CorruptSuffix = ".corrupt";

    private readonly string _filePath;
    private readonly string _directory;
    private readonly string _fileName;
    private readonly RecentStoreOptions _options;
    private readonly int _maxFiles;
    private readonly int _maxFolders;
    private readonly TimeProvider _time;
    private readonly RecentExistenceCheck _check;
    private readonly object _gate = new();
    private readonly object _ioGate = new();

    private readonly List<RecentEntry> _files = [];
    private readonly List<RecentEntry> _folders = [];
    private IReadOnlyList<RecentDiagnostic> _diagnostics = [];
    private long _version;
    private long _savedVersion;
    private bool _corruptOnDisk;
    private bool _unread; // the file exists and has never been read (guarded by _ioGate after construction)
    private int _flushQueued;
    private bool _disposed;
    private bool _closed; // the last write was tried: a queued one that comes later must not write (guarded by _ioGate)

    /// <summary>Loads <see cref="AppPaths.RecentFile"/> once, synchronously. Never throws for file problems; see <see cref="Diagnostics"/>.</summary>
    public RecentStore(AppPaths paths, RecentStoreOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _options = options ?? new RecentStoreOptions();
        _maxFiles = Math.Max(1, _options.MaxFiles);
        _maxFolders = Math.Max(1, _options.MaxFolders);
        _time = _options.TimeProvider ?? TimeProvider.System;
        _check = _options.ExistenceCheck ?? DefaultExistenceCheck;
        _filePath = paths.RecentFile;
        _directory = Path.GetDirectoryName(_filePath)!;
        _fileName = Path.GetFileName(_filePath);
        Load();
    }

    /// <summary>Path of the persisted file.</summary>
    public string FilePath => _filePath;

    /// <summary>Recent files: pinned first, then newest to oldest. A fresh snapshot each call.</summary>
    public IReadOnlyList<RecentEntry> Files => Snapshot(_files);

    /// <summary>Recent folders: pinned first, then newest to oldest. A fresh snapshot each call.</summary>
    public IReadOnlyList<RecentEntry> Folders => Snapshot(_folders);

    /// <summary>Problems found while loading or writing. Empty when all is well.</summary>
    public IReadOnlyList<RecentDiagnostic> Diagnostics => Volatile.Read(ref _diagnostics);

    /// <summary>Raised after the lists change. See the class remarks for threading.</summary>
    public event EventHandler<RecentChangedEventArgs>? Changed;

    /// <summary>Raised when <see cref="Diagnostics"/> changes (for example a background write failed).</summary>
    public event EventHandler? DiagnosticsChanged;

    public IReadOnlyList<RecentEntry> Get(RecentKind kind) => kind == RecentKind.File ? Files : Folders;

    public void AddFile(string path) => Add(RecentKind.File, path);

    public void AddFolder(string path) => Add(RecentKind.Folder, path);

    /// <summary>Adds the path at the front, or promotes it (keeping its pin). Trims the oldest unpinned entries over the limit.</summary>
    /// <exception cref="ArgumentException">The path is empty or not fully qualified.</exception>
    public void Add(RecentKind kind, string path)
    {
        string normalized = RecentPath.Normalize(path);
        lock (_gate)
        {
            ThrowIfDisposed();
            List<RecentEntry> list = ListFor(kind);
            int index = IndexOf(list, normalized);
            bool pinned = index >= 0 && list[index].Pinned;
            if (index >= 0)
            {
                list.RemoveAt(index);
            }

            list.Insert(0, new RecentEntry(normalized, _time.GetUtcNow(), pinned));
            Trim(list, MaxFor(kind));
            _version++;
        }

        Notify(kind);
    }

    /// <summary>Removes one entry (pinned or not). Returns false when it was not in the list or the path is invalid.</summary>
    public bool Remove(RecentKind kind, string path)
    {
        string? normalized = RecentPath.TryNormalize(path);
        if (normalized is null)
        {
            return false;
        }

        lock (_gate)
        {
            ThrowIfDisposed();
            List<RecentEntry> list = ListFor(kind);
            int index = IndexOf(list, normalized);
            if (index < 0)
            {
                return false;
            }

            list.RemoveAt(index);
            _version++;
        }

        Notify(kind);
        return true;
    }

    /// <summary>Clears one list. Pinned entries survive unless <paramref name="includePinned"/> is true. Returns how many were removed.</summary>
    public int Clear(RecentKind kind, bool includePinned = false)
    {
        int removed;
        lock (_gate)
        {
            ThrowIfDisposed();
            removed = ListFor(kind).RemoveAll(e => includePinned || !e.Pinned);
            if (removed > 0)
            {
                _version++;
            }
        }

        if (removed > 0)
        {
            Notify(kind);
        }

        return removed;
    }

    /// <summary>Pins or unpins an entry in place (its recency is unchanged). Returns false when the entry is not in the list.</summary>
    public bool SetPinned(RecentKind kind, string path, bool pinned)
    {
        string? normalized = RecentPath.TryNormalize(path);
        if (normalized is null)
        {
            return false;
        }

        bool changed;
        lock (_gate)
        {
            ThrowIfDisposed();
            List<RecentEntry> list = ListFor(kind);
            int index = IndexOf(list, normalized);
            if (index < 0)
            {
                return false;
            }

            changed = list[index].Pinned != pinned;
            if (changed)
            {
                list[index] = list[index] with { Pinned = pinned };
                Trim(list, MaxFor(kind));
                _version++;
            }
        }

        if (changed)
        {
            Notify(kind);
        }

        return true;
    }

    /// <summary>True when the path is in the list (normalization and case rules apply).</summary>
    public bool Contains(RecentKind kind, string path)
    {
        string? normalized = RecentPath.TryNormalize(path);
        if (normalized is null)
        {
            return false;
        }

        lock (_gate)
        {
            return IndexOf(ListFor(kind), normalized) >= 0;
        }
    }

    /// <summary>
    /// Removes entries whose file or folder no longer exists (pinned ones too: a missing target cannot be opened).
    /// Existence checks run off the calling thread, a few at a time, and each is given
    /// <see cref="RecentStoreOptions.PruneTimeout"/>. A check that times out, throws or hits an access error means
    /// "unknown", and the entry is kept, so a dead network share never costs a user their list and never blocks for
    /// longer than the timeout per batch. Returns the number removed. Cancelling applies nothing.
    /// </summary>
    public async Task<int> PruneAsync(CancellationToken cancellationToken = default)
    {
        List<(RecentKind Kind, string Path)> items = [];
        lock (_gate)
        {
            ThrowIfDisposed();
            items.AddRange(_files.Select(e => (RecentKind.File, e.Path)));
            items.AddRange(_folders.Select(e => (RecentKind.Folder, e.Path)));
        }

        if (items.Count == 0)
        {
            return 0;
        }

        using var limiter = new SemaphoreSlim(Math.Max(1, _options.PruneParallelism));
        bool?[] exists = await Task.WhenAll(items.Select(async item =>
        {
            await limiter.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await CheckOneAsync(item.Path, item.Kind, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                limiter.Release();
            }
        })).ConfigureAwait(false);

        int removedFiles = 0;
        int removedFolders = 0;
        lock (_gate)
        {
            if (_disposed)
            {
                return 0;
            }

            for (int i = 0; i < items.Count; i++)
            {
                if (exists[i] is not false)
                {
                    continue;
                }

                List<RecentEntry> list = ListFor(items[i].Kind);
                int index = IndexOf(list, items[i].Path);
                if (index < 0)
                {
                    continue;
                }

                list.RemoveAt(index);
                if (items[i].Kind == RecentKind.File)
                {
                    removedFiles++;
                }
                else
                {
                    removedFolders++;
                }
            }

            if (removedFiles + removedFolders > 0)
            {
                _version++;
            }
        }

        if (removedFiles + removedFolders > 0)
        {
            Notify(removedFiles > 0, removedFolders > 0);
        }

        return removedFiles + removedFolders;
    }

    /// <summary>Writes pending changes now. Returns true when nothing is pending or the write succeeded; failures are in <see cref="Diagnostics"/>.</summary>
    public bool Flush()
    {
        (bool Files, bool Folders) merged = default;
        bool written;
        lock (_ioGate)
        {
            written = FlushLocked(ref merged);
        }

        if ((merged.Files || merged.Folders) && !Volatile.Read(ref _disposed))
        {
            Changed?.Invoke(this, new RecentChangedEventArgs(merged.Files, merged.Folders));
        }

        return written;
    }

    private bool FlushLocked(ref (bool Files, bool Folders) merged)
    {
        lock (_gate)
        {
            if (_version == _savedVersion)
            {
                return true;
            }
        }

        if (_closed)
        {
            return false;
        }

        long version;
        try
        {
            if (_unread)
            {
                merged = MergeUnreadFile();
            }

            RecentEntry[] files;
            RecentEntry[] folders;
            lock (_gate)
            {
                version = _version;
                files = [.. _files];
                folders = [.. _folders];
            }

            WriteFile(files, folders);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetDiagnostics(WithoutWriteFailure(Diagnostics).Append(
                new RecentDiagnostic(RecentDiagnosticCode.WriteFailed, $"The recent list could not be saved: {ex.Message}")));
            return false;
        }

        _savedVersion = version;
        _corruptOnDisk = false;
        if (Diagnostics.Any(d => d.Code == RecentDiagnosticCode.WriteFailed))
        {
            SetDiagnostics(WithoutWriteFailure(Diagnostics));
        }

        return true;
    }

    public Task<bool> FlushAsync() => Task.Run(Flush);

    /// <summary>Flushes pending changes. The store rejects further changes afterwards and writes nothing more.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        Flush();
        lock (_ioGate)
        {
            _closed = true;
        }
    }

    // ---- helpers ----

    private static Task<bool> DefaultExistenceCheck(string path, RecentKind kind, CancellationToken cancellationToken) =>
        Task.Run(() => kind == RecentKind.File ? File.Exists(path) : Directory.Exists(path), cancellationToken);

    private async Task<bool?> CheckOneAsync(string path, RecentKind kind, CancellationToken cancellationToken)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task<bool>? task = null;
        try
        {
            task = _check(path, kind, cts.Token);
            return await task.WaitAsync(_options.PruneTimeout, _time, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // Timeout, I/O or permission trouble, or a faulty check: existence is unknown, so keep the entry.
            return null;
        }
        finally
        {
            if (task is { IsCompleted: false })
            {
                // A timed-out check may still be running; ask it to stop and swallow its eventual outcome.
                cts.Cancel();
                _ = task.ContinueWith(
                    t =>
                    {
                        _ = t.Exception;
                        cts.Dispose();
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
            else
            {
                cts.Dispose();
            }
        }
    }

    private List<RecentEntry> ListFor(RecentKind kind) => kind == RecentKind.File ? _files : _folders;

    private int MaxFor(RecentKind kind) => kind == RecentKind.File ? _maxFiles : _maxFolders;

    private static int IndexOf(List<RecentEntry> list, string normalizedPath) =>
        list.FindIndex(e => PathIdentity.Equals(e.Path, normalizedPath));

    private static void Trim(List<RecentEntry> list, int maxUnpinned)
    {
        int unpinned = list.Count(e => !e.Pinned);
        for (int i = list.Count - 1; i >= 0 && unpinned > maxUnpinned; i--)
        {
            if (!list[i].Pinned)
            {
                list.RemoveAt(i);
                unpinned--;
            }
        }
    }

    private RecentEntry[] Snapshot(List<RecentEntry> list)
    {
        lock (_gate)
        {
            return [.. list.Where(e => e.Pinned), .. list.Where(e => !e.Pinned)];
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    private void Notify(RecentKind kind) => Notify(kind == RecentKind.File, kind == RecentKind.Folder);

    private void Notify(bool files, bool folders)
    {
        ScheduleFlush();
        Changed?.Invoke(this, new RecentChangedEventArgs(files, folders));
    }

    private void ScheduleFlush()
    {
        if (Interlocked.Exchange(ref _flushQueued, 1) != 0)
        {
            return;
        }

        ThreadPool.QueueUserWorkItem(_ =>
        {
            Interlocked.Exchange(ref _flushQueued, 0);
            try
            {
                Flush();
            }
            catch (Exception ex) when (_options.BackgroundFailure is not null)
            {
                _options.BackgroundFailure(ex);
            }
        });
    }

    private static IEnumerable<RecentDiagnostic> WithoutWriteFailure(IEnumerable<RecentDiagnostic> diagnostics) =>
        diagnostics.Where(d => d.Code != RecentDiagnosticCode.WriteFailed);

    private void SetDiagnostics(IEnumerable<RecentDiagnostic> diagnostics)
    {
        RecentDiagnostic[] next = [.. diagnostics];
        if (Diagnostics.SequenceEqual(next))
        {
            return;
        }

        Volatile.Write(ref _diagnostics, next);
        DiagnosticsChanged?.Invoke(this, EventArgs.Empty);
    }

    // ---- load ----

    private void Load()
    {
        byte[] bytes;
        try
        {
            bytes = SharedFile.ReadAllBytesRetrying(_filePath, _options.TransientPause);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Unreadable is not the same as corrupt: do not plan to replace it with a backup copy.
            _unread = true;
            Volatile.Write(ref _diagnostics, new[]
            {
                new RecentDiagnostic(RecentDiagnosticCode.UnreadableFile, $"The recent list could not be read: {ex.Message}"),
            });
            return;
        }

        RecentDiagnostic[] problems = Parse(bytes, _files, _folders);
        Volatile.Write(ref _diagnostics, problems);
    }

    /// <summary>
    /// The file could not be read at start and is about to be written: reads it now and adds what it holds behind what was opened
    /// since, so a healthy list is never replaced by a shorter one. An entry in both keeps its new place and a pin from either.
    /// Something removed while the file was unreadable comes back if the file had it. Returns which lists changed.
    /// </summary>
    /// <exception cref="IOException">Still unreadable: nothing may be written.</exception>
    /// <exception cref="UnauthorizedAccessException">Still unreadable: nothing may be written.</exception>
    private (bool Files, bool Folders) MergeUnreadFile()
    {
        List<RecentEntry> files = [];
        List<RecentEntry> folders = [];
        RecentDiagnostic[] problems = [];
        try
        {
            problems = Parse(SharedFile.ReadAllBytesRetrying(_filePath, _options.TransientPause), files, folders);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // Deleted since: there is nothing left to keep.
        }

        (bool, bool) changed;
        lock (_gate)
        {
            changed = (Merge(_files, files, _maxFiles), Merge(_folders, folders, _maxFolders));
        }

        _unread = false;
        SetDiagnostics(problems);
        return changed;
    }

    private static bool Merge(List<RecentEntry> list, List<RecentEntry> older, int maxUnpinned)
    {
        RecentEntry[] before = [.. list];
        foreach (RecentEntry entry in older)
        {
            int index = IndexOf(list, entry.Path);
            if (index < 0)
            {
                list.Add(entry);
            }
            else if (entry.Pinned)
            {
                list[index] = list[index] with { Pinned = true };
            }
        }

        Trim(list, maxUnpinned);
        return !list.SequenceEqual(before);
    }

    /// <summary>Reads the file's content into the two (empty) lists and says what was wrong with it. Sets <see cref="_corruptOnDisk"/>.</summary>
    private RecentDiagnostic[] Parse(byte[] bytes, List<RecentEntry> files, List<RecentEntry> folders)
    {
        List<RecentDiagnostic> problems = [];
        JsonNode? root;
        try
        {
            root = TolerantJson.Parse(bytes);
        }
        catch (JsonException ex)
        {
            root = null;
            problems.Add(new RecentDiagnostic(RecentDiagnosticCode.CorruptFile, $"The recent list is not valid JSON and was ignored: {ex.Message}"));
        }

        if (root is JsonObject obj)
        {
            if (obj["schemaVersion"] is JsonValue v && v.TryGetValue(out int version) && version > SchemaVersion)
            {
                problems.Add(new RecentDiagnostic(RecentDiagnosticCode.NewerSchema,
                    $"The recent list was written by a newer Folio (schema {version}); it was read best-effort."));
            }

            LoadList(obj, "files", files, _maxFiles, problems);
            LoadList(obj, "folders", folders, _maxFolders, problems);
        }
        else if (problems.Count == 0)
        {
            problems.Add(new RecentDiagnostic(RecentDiagnosticCode.CorruptFile, "The recent list is not a JSON object and was ignored."));
        }

        _corruptOnDisk = problems.Any(p => p.Code == RecentDiagnosticCode.CorruptFile);
        return [.. problems];
    }

    private static void LoadList(JsonObject root, string key, List<RecentEntry> list, int maxUnpinned, List<RecentDiagnostic> problems)
    {
        if (root[key] is null)
        {
            return;
        }

        if (root[key] is not JsonArray array)
        {
            problems.Add(new RecentDiagnostic(RecentDiagnosticCode.InvalidEntry, $"'{key}' is not an array and was ignored."));
            return;
        }

        foreach (JsonNode? node in array)
        {
            string? path = null;
            DateTimeOffset opened = DateTimeOffset.UnixEpoch;
            bool pinned = false;
            if (node is JsonObject item)
            {
                path = RecentPath.TryNormalize(item["path"] is JsonValue p && p.TryGetValue(out string? s) ? s : null);
                if (item["lastOpened"] is JsonValue o && o.TryGetValue(out string? text)
                    && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset parsed))
                {
                    opened = parsed;
                }

                pinned = item["pinned"] is JsonValue b && b.TryGetValue(out bool flag) && flag;
            }

            if (path is null)
            {
                problems.Add(new RecentDiagnostic(RecentDiagnosticCode.InvalidEntry, $"An entry in '{key}' has no usable absolute path and was skipped."));
                continue;
            }

            if (IndexOf(list, path) < 0)
            {
                list.Add(new RecentEntry(path, opened, pinned));
            }
        }

        Trim(list, maxUnpinned);
    }

    // ---- write ----

    private void WriteFile(RecentEntry[] files, RecentEntry[] folders)
    {
        var root = new JsonObject
        {
            ["schemaVersion"] = SchemaVersion,
            ["files"] = ToJson(files),
            ["folders"] = ToJson(folders),
        };
        byte[] data = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
            .GetBytes(root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine);

        Directory.CreateDirectory(_directory);
        if (_corruptOnDisk)
        {
            try
            {
                File.Copy(_filePath, _filePath + CorruptSuffix, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The backup is a courtesy; the recent list is rebuilt data.
            }
        }

        AtomicFile.WriteAllBytes(_filePath, data);
    }

    private static JsonArray ToJson(RecentEntry[] entries)
    {
        var array = new JsonArray();
        foreach (RecentEntry e in entries)
        {
            array.Add(new JsonObject
            {
                ["path"] = e.Path,
                ["lastOpened"] = e.LastOpenedUtc.ToString("O", CultureInfo.InvariantCulture),
                ["pinned"] = e.Pinned,
            });
        }

        return array;
    }
}
