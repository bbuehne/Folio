using System.Text;
using System.Text.RegularExpressions;
using Folio.Core.IO;
using Folio.Core.Latex;
using Folio.Core.Logging;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.Core.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32.SafeHandles;

namespace Folio.Core.History;

/// <summary>
/// Local history (ADR 0833): every version of a document Folio saw, kept in <c>&lt;LocalRoot&gt;\History</c>.
/// <list type="bullet">
/// <item><c>blobs\&lt;sha256&gt;</c>: each distinct content once, exact bytes, written with <see cref="AtomicFile"/>.</item>
/// <item><c>files\&lt;sha256 of the normalized path&gt;.jsonl</c>: one line per version of that file (<see cref="HistoryIndex"/>),
/// appended under the file's lock (<c>files\&lt;key&gt;.lock</c>, a <see cref="CacheFileLock"/>).</item>
/// <item><c>store.lock</c>: the store's reader-writer lock (<see cref="HistoryStoreLock"/>).</item>
/// </list>
/// <para><b>Ordering (ADR 0833 addendum).</b> A record writes its blob, then appends its index line, both while holding the
/// store lock shared; trimming and garbage collection (<see cref="MaintainAsync"/>), <see cref="ClearFileAsync"/> and
/// <see cref="ClearAllAsync"/> hold it exclusively. So an index line is written only after its blob exists (a crash at any
/// point leaves at worst an unreferenced blob or a torn last line, both harmless), and a blob is never collected while a record
/// is about to reference it.</para>
/// <para><b>Failures</b> (disk full, access denied, a link where a history folder should be) are logged and returned as a
/// status; nothing here throws except <see cref="OperationCanceledException"/> for the caller's token. Deletion follows ADR 0829:
/// only files with Folio's own names directly in <c>blobs</c> and <c>files</c>, never through a junction or symbolic link.</para>
/// <para>Thread-safe; every method runs its file work on the thread pool. Several Folio processes may share one store.</para>
/// </summary>
public sealed partial class HistoryStore : IHistoryStore
{
    /// <summary>Folder of the content blobs.</summary>
    public const string BlobsFolderName = "blobs";

    /// <summary>Folder of the per-file indexes and their locks.</summary>
    public const string FilesFolderName = "files";

    /// <summary>The store's reader-writer lock file, directly in the history folder.</summary>
    public const string StoreLockFileName = "store.lock";

    private const string IndexExtension = ".jsonl";
    private const string FileLockExtension = ".lock";
    private static readonly TimeSpan FileLockPoll = TimeSpan.FromMilliseconds(10);

    private static readonly EnumerationOptions Everything = new()
    {
        AttributesToSkip = 0, // hidden and system files are ours too
        IgnoreInaccessible = false,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false,
    };

    /// <summary>Read size of the compare of an existing blob with new content.</summary>
    private const int CompareChunk = 1024 * 1024;

    /// <summary>Blobs remembered as verified (about 100 bytes each); the set is emptied when full.</summary>
    private const int MaxVerifiedBlobs = 4096;

    private readonly TimeProvider _clock;
    private readonly ILogger _log;
    private readonly Dictionary<string, (long Length, DateTime WrittenUtc)> _verified = new(StringComparer.Ordinal);
    private readonly Lock[] _blobGates = [.. Enumerable.Range(0, 32).Select(_ => new Lock())];
    private readonly Lock _verifiedGate = new();
    private long _blobComparisons;
    private HistoryOptions _options;

    /// <param name="historyDirectory">The history folder (<see cref="AppPaths.HistoryDirectory"/>); created on the first record.</param>
    /// <param name="options">Limits; null for the defaults.</param>
    /// <param name="clock">Clock for version times and retention; null for the system clock. Lock waits always use real time.</param>
    /// <param name="loggerFactory">Logging; null for none.</param>
    public HistoryStore(string historyDirectory, HistoryOptions? options = null, TimeProvider? clock = null, ILoggerFactory? loggerFactory = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(historyDirectory);
        RootDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(historyDirectory));
        BlobsDirectory = Path.Combine(RootDirectory, BlobsFolderName);
        FilesDirectory = Path.Combine(RootDirectory, FilesFolderName);
        _options = options ?? new HistoryOptions();
        _clock = clock ?? TimeProvider.System;
        _log = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<HistoryStore>();
    }

    /// <summary>The history folder.</summary>
    public string RootDirectory { get; }

    /// <summary><c>History\blobs</c>.</summary>
    public string BlobsDirectory { get; }

    /// <summary><c>History\files</c>.</summary>
    public string FilesDirectory { get; }

    /// <summary>The limits; read afresh by each operation, so a settings change applies to the next one.</summary>
    public HistoryOptions Options
    {
        get => Volatile.Read(ref _options);
        set => Volatile.Write(ref _options, value ?? throw new ArgumentNullException(nameof(value)));
    }

    private string StoreLockPath => Path.Combine(RootDirectory, StoreLockFileName);

    /// <summary>The store for <paramref name="paths"/> (<see cref="AppPaths.HistoryDirectory"/>).</summary>
    public static HistoryStore For(AppPaths paths, HistoryOptions? options = null, TimeProvider? clock = null, ILoggerFactory? loggerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return new HistoryStore(paths.HistoryDirectory, options, clock, loggerFactory);
    }

    /// <summary>
    /// The index key of a file: SHA-256 (lowercase hex) of its normalized full path (<see cref="RecentPath.Normalize"/>, the
    /// identity Folio uses for recent files and tab colours) in upper case, so paths that differ only in case share a history,
    /// as Windows treats them as one file. Null for a path that is not fully qualified.
    /// </summary>
    public static string? FileKey(string? path)
    {
        if (RecentPath.TryNormalize(path) is not { } normalized)
        {
            return null;
        }

        return ContentHash.Compute(Encoding.UTF8.GetBytes(PathIdentity.CaseKey(normalized)));
    }

    /// <summary>
    /// Records a version. Writes the blob when the content is new, then appends the index line. Never throws for file system
    /// problems: they come back as <see cref="HistoryRecordStatus.Failed"/> and are logged, so a save or reload never fails
    /// because of history.
    /// </summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<HistoryRecordResult> RecordAsync(HistoryRecordRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.Run(() => RecordCoreAsync(request, Options, cancellationToken), cancellationToken);
    }

    /// <summary>A file's versions, newest first (equal times in reverse order of recording). Torn or unknown lines are skipped and logged.</summary>
    public Task<HistoryListResult> ListAsync(string path, CancellationToken cancellationToken = default) =>
        Task.Run(() => List(path), cancellationToken);

    /// <summary>The exact bytes of the version stored under <paramref name="hash"/>, checked against the hash.</summary>
    public Task<HistoryReadResult> ReadAsync(string hash, CancellationToken cancellationToken = default) =>
        Task.Run(() => Read(hash), cancellationToken);

    /// <summary>
    /// Trims every index to the retention limits (age, versions per file, then the total, oldest first across all files) and
    /// removes blobs no index refers to. Holds the store lock exclusively: no record runs meanwhile.
    /// </summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled (checked between files).</exception>
    public Task<HistoryMaintenanceResult> MaintainAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => ExclusiveAsync(Options, (o, ct) => Collect(o, trim: true, ct), cancellationToken), cancellationToken);

    /// <summary>Removes one file's history: its index, then every blob no other file refers to.</summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<HistoryMaintenanceResult> ClearFileAsync(string path, CancellationToken cancellationToken = default)
    {
        if (FileKey(path) is not { } key)
        {
            return Task.FromResult(HistoryMaintenanceResult.Of(HistoryMaintenanceStatus.Refused));
        }

        return Task.Run(
            () => ExclusiveAsync(Options, (o, ct) => ClearFileUnderLock(key, o, ct), cancellationToken),
            cancellationToken);
    }

    /// <summary>Removes all history: every index and every blob.</summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<HistoryMaintenanceResult> ClearAllAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => ExclusiveAsync(Options, (_, ct) => ClearAllUnderLock(ct), cancellationToken), cancellationToken);

    /// <summary>Space used by blobs and indexes. Unreadable folders count as empty (logged).</summary>
    public Task<HistorySpaceUsed> GetSpaceUsedAsync(CancellationToken cancellationToken = default) =>
        Task.Run(SpaceUsed, cancellationToken);

    // ---- record ------------------------------------------------------------------------------------------------------

    private async Task<HistoryRecordResult> RecordCoreAsync(HistoryRecordRequest request, HistoryOptions options, CancellationToken cancellationToken)
    {
        if (!options.Enabled)
        {
            return Refuse(HistoryRecordStatus.Disabled, "Local history is turned off.");
        }

        if (FileKey(request.Path) is not { } key)
        {
            return Refuse(HistoryRecordStatus.Invalid, "The path is not a full path.");
        }

        if (HistoryExclusions.Match(request.Path, options.ExcludedPatterns) is { } excluded)
        {
            return Refuse(HistoryRecordStatus.Excluded, excluded.Group == HistoryExclusionGroup.User
                ? $"Files named like {excluded.Pattern} are excluded in Settings; local history does not record them."
                : $"Files named like {excluded.Pattern} usually hold secrets; local history does not record them.");
        }

        string? previous = request.PreviousHash?.ToLowerInvariant();
        if (previous is not null && !HistoryIndex.IsHash(previous))
        {
            return Refuse(HistoryRecordStatus.Invalid, "The previous hash is not a SHA-256.");
        }

        string? hash;
        if (request.Bytes is { } bytes)
        {
            if (bytes.Length > options.MaxVersionBytes)
            {
                return Refuse(HistoryRecordStatus.TooLarge, $"The content is {bytes.Length:N0} bytes; history keeps versions up to {options.MaxVersionBytes:N0} bytes.");
            }

            hash = ContentHash.Compute(bytes.Span);
            if (request.Hash is not null && !string.Equals(request.Hash, hash, StringComparison.OrdinalIgnoreCase))
            {
                _log.LogWarning("History: the hash given for a version of {File} does not match its bytes; not recorded", LogPrivacy.HashPath(request.Path));
                return Refuse(HistoryRecordStatus.HashMismatch, "The given hash does not match the bytes.");
            }
        }
        else if (request.Hash is not null)
        {
            hash = request.Hash.ToLowerInvariant();
            if (!HistoryIndex.IsHash(hash))
            {
                return Refuse(HistoryRecordStatus.Invalid, "The hash is not a SHA-256.");
            }
        }
        else if (request.Kind == HistoryVersionKind.Deleted)
        {
            hash = null;
        }
        else
        {
            return Refuse(HistoryRecordStatus.Invalid, "Only a deletion can be recorded without content.");
        }

        DateTimeOffset time = (request.Time ?? _clock.GetUtcNow()).ToUniversalTime();
        try
        {
            if (!EnsureFolders(out string? why))
            {
                return Refuse(HistoryRecordStatus.Failed, why);
            }

            using HistoryStoreLock? store = await HistoryStoreLock.AcquireAsync(StoreLockPath, exclusive: false, options.LockTimeout, cancellationToken).ConfigureAwait(false);
            if (store is null)
            {
                _log.LogInformation("History: the store was busy (maintenance) for {Timeout}; a version of {File} was not recorded", options.LockTimeout, LogPrivacy.HashPath(request.Path));
                return Refuse(HistoryRecordStatus.Busy, "History is being cleaned up; try again.");
            }

            // 1. The blob (under the shared store lock: no collection can run until the line below is appended).
            long length = 0;
            bool written = false;
            if (request.Bytes is { } content)
            {
                written = EnsureBlob(hash!, content.Span);
                length = content.Length;
            }
            else if (hash is not null)
            {
                var info = new FileInfo(BlobPath(hash));
                if (!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    return Refuse(HistoryRecordStatus.MissingBlob, "That version is no longer in history.");
                }

                length = info.Length;
            }

            var entry = new HistoryEntry(time, request.Kind, hash, length, request.Path, previous);
            if (BlobDecidedForTest is { } paused)
            {
                await paused(cancellationToken).ConfigureAwait(false);
            }

            // 2. The index line, under the file's own lock (two records of one file never interleave their bytes).
            using CacheFileLock? fileLock = await AcquireFileLockAsync(key, options.LockTimeout, cancellationToken).ConfigureAwait(false);
            if (fileLock is null)
            {
                return Refuse(HistoryRecordStatus.Busy, "The file's history is busy; try again.");
            }

            string index = IndexPath(key);
            if (request.Kind == HistoryVersionKind.Opened && Newest(index) is { } newest && newest.Hash == hash)
            {
                return new HistoryRecordResult(HistoryRecordStatus.AlreadyCurrent, newest, written, "The newest version already has this content.");
            }

            Append(index, HistoryIndex.Serialize(entry));
            return new HistoryRecordResult(HistoryRecordStatus.Stored, entry, written, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "History: a version of {File} could not be recorded", LogPrivacy.HashPath(request.Path));
            return Refuse(HistoryRecordStatus.Failed, ex.Message);
        }
    }

    private static HistoryRecordResult Refuse(HistoryRecordStatus status, string? reason) => new(status, null, false, reason);

    /// <summary>
    /// Writes the blob unless a correct one is already there. Returns true when it wrote. An existing blob of the right length is
    /// trusted only when it was verified by this store since its last write (<see cref="IsVerified"/>); otherwise it is compared
    /// with <paramref name="bytes"/> (which hash to its name, so equal bytes mean a correct blob), and a blob that differs
    /// (damaged on disk, a partial copy put back) is written again (ADR 0833 addendum, folio-d64.1.6).
    /// </summary>
    private bool EnsureBlob(string hash, ReadOnlySpan<byte> bytes)
    {
        string path = BlobPath(hash);
        // One check-and-repair of a blob at a time in this process, so two records of the same content do not read the blob
        // while the other replaces it. Under the shared store lock: collection (exclusive) cannot run meanwhile.
        lock (BlobGate(hash))
        {
            var info = new FileInfo(path);
            if (info.Exists)
            {
                if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    throw new IOException("A link is in the history folder where a version should be; it is left alone.");
                }

                if (info.Length == bytes.Length)
                {
                    if (IsVerified(hash, info))
                    {
                        return false;
                    }

                    if (BlobEquals(path, bytes))
                    {
                        RememberVerified(hash, info);
                        return false;
                    }

                    _log.LogWarning("History: a stored version did not match its hash (damaged on disk) and is written again from a new copy of its content");
                }
                else
                {
                    _log.LogWarning("History: a stored version had the wrong length and is written again");
                }
            }

            // Another process may write the same new content now; AtomicFile turns the loser's move into a replace with equal bytes.
            AtomicFile.WriteAllBytes(path, bytes);
            info.Refresh();
            RememberVerified(hash, info);
            return true;
        }
    }

    /// <summary>Exact compare of the blob with <paramref name="bytes"/>, streamed in 1 MB reads (blobs can be hundreds of MB).</summary>
    private bool BlobEquals(string path, ReadOnlySpan<byte> bytes)
    {
        Interlocked.Increment(ref _blobComparisons);
        using SafeFileHandle handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, SharedFile.Sharing, FileOptions.SequentialScan);
        if (RandomAccess.GetLength(handle) != bytes.Length)
        {
            return false;
        }

        byte[] buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(CompareChunk);
        try
        {
            long offset = 0;
            while (offset < bytes.Length)
            {
                int want = (int)Math.Min(CompareChunk, bytes.Length - offset);
                int read = RandomAccess.Read(handle, buffer.AsSpan(0, want), offset);
                if (read == 0 || !buffer.AsSpan(0, read).SequenceEqual(bytes.Slice((int)offset, read)))
                {
                    return false;
                }

                offset += read;
            }

            return true;
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private Lock BlobGate(string hash) => _blobGates[Convert.ToInt32(hash[..2], 16) % _blobGates.Length];

    /// <summary>True when this store verified the blob and its length and last write time have not changed since.</summary>
    private bool IsVerified(string hash, FileInfo info)
    {
        lock (_verifiedGate)
        {
            return _verified.TryGetValue(hash, out (long Length, DateTime WrittenUtc) seen)
                && seen.Length == info.Length && seen.WrittenUtc == info.LastWriteTimeUtc;
        }
    }

    private void RememberVerified(string hash, FileInfo info)
    {
        if (!info.Exists)
        {
            return;
        }

        lock (_verifiedGate)
        {
            if (_verified.Count >= MaxVerifiedBlobs && !_verified.ContainsKey(hash))
            {
                _verified.Clear(); // bounded memory; the cost is one more compare per blob recorded again
            }

            _verified[hash] = (info.Length, info.LastWriteTimeUtc);
        }
    }

    private void ForgetVerified(string hash)
    {
        lock (_verifiedGate)
        {
            _verified.Remove(hash);
        }
    }

    /// <summary>
    /// Test seam (folio-304): awaited inside a record after its blob is settled (written, found equal, or found by hash) and
    /// before its index line is appended, with the shared store lock held. Tests pause a record here to prove that no collection
    /// runs in that window. Null in the product.
    /// </summary>
    internal Func<CancellationToken, Task>? BlobDecidedForTest { get; set; }

    /// <summary>How many times an existing blob was read to compare it (tests check the cost bound of ADR 0833's addendum).</summary>
    internal long BlobComparisons => Interlocked.Read(ref _blobComparisons);

    /// <summary>Waits between attempts while another program holds one of the store's files (a virus scanner on a file just written);
    /// null sleeps (<see cref="AtomicFile.RetryTransient"/>).</summary>
    internal Action<TimeSpan>? HeldPauseForTest { get; set; }

    /// <summary>
    /// Appends one line. A last line without its newline is the remains of an append that crashed or failed: it is cut off
    /// first (we hold the file's lock, so no append is in progress). A failing write is cut back too, best effort.
    /// </summary>
    private void Append(string index, byte[] line)
    {
        RefuseLink(index);
        FileStream? opened = null;
        AtomicFile.RetryTransient(
            () => opened = new FileStream(index, FileMode.OpenOrCreate, FileAccess.ReadWrite, SharedFile.Sharing, bufferSize: 0),
            HeldPauseForTest);
        using FileStream stream = opened!;
        long length = stream.Length;
        long keep = CompleteLinesLength(stream.SafeFileHandle, length);
        if (keep != length)
        {
            _log.LogInformation("History: an unfinished line ({Bytes} bytes) was removed from an index", length - keep);
            stream.SetLength(keep);
        }

        stream.Position = keep;
        try
        {
            stream.Write(line);
            stream.Flush(flushToDisk: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try
            {
                stream.SetLength(keep);
            }
            catch (Exception cut) when (cut is IOException or UnauthorizedAccessException)
            {
                // The torn line stays; reads skip it and the next append cuts it.
            }

            throw;
        }
    }

    /// <summary>The length of the file up to and including its last newline (0 when there is none).</summary>
    private static long CompleteLinesLength(SafeFileHandle handle, long length)
    {
        Span<byte> chunk = stackalloc byte[4096];
        long end = length;
        while (end > 0)
        {
            int size = (int)Math.Min(chunk.Length, end);
            long start = end - size;
            int read = RandomAccess.Read(handle, chunk[..size], start);
            int at = chunk[..read].LastIndexOf((byte)'\n');
            if (at >= 0)
            {
                return start + at + 1;
            }

            end = start;
        }

        return 0;
    }

    private HistoryEntry? Newest(string index)
    {
        List<HistoryEntry> entries = ReadIndex(index, out _);
        HistoryEntry? newest = null;
        foreach (HistoryEntry entry in entries)
        {
            if (newest is null || entry.Time >= newest.Time)
            {
                newest = entry;
            }
        }

        return newest;
    }

    private async Task<CacheFileLock?> AcquireFileLockAsync(string key, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            return await CacheFileLock.AcquireAsync(FileLockPath(key), FileLockPoll, TimeProvider.System, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null; // timed out
        }
    }

    // ---- list and read -----------------------------------------------------------------------------------------------

    private HistoryListResult List(string path)
    {
        if (FileKey(path) is not { } key)
        {
            return new HistoryListResult([], 0, "The path is not a full path.");
        }

        try
        {
            if (IsLinkOrMissingFolder(out bool missing) is { } refused)
            {
                return new HistoryListResult([], 0, refused);
            }

            if (missing)
            {
                return new HistoryListResult([], 0, null);
            }

            List<HistoryEntry> entries = ReadIndex(IndexPath(key), out int skipped);
            if (skipped > 0)
            {
                _log.LogInformation("History: {Skipped} torn or unknown lines skipped in the index of {File}", skipped, LogPrivacy.HashPath(path));
            }

            HistoryEntry[] newestFirst = [.. entries.Select((e, i) => (e, i)).OrderByDescending(x => x.e.Time).ThenByDescending(x => x.i).Select(x => x.e)];
            return new HistoryListResult(newestFirst, skipped, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "History: the index of {File} could not be read", LogPrivacy.HashPath(path));
            return new HistoryListResult([], 0, ex.Message);
        }
    }

    /// <summary>Reads and parses an index; a missing index is empty. Refuses a link.</summary>
    private List<HistoryEntry> ReadIndex(string index, out int skipped)
    {
        skipped = 0;
        byte[] bytes;
        try
        {
            RefuseLink(index);
            bytes = SharedFile.ReadAllBytesRetrying(index, HeldPauseForTest);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return [];
        }

        return HistoryIndex.Parse(bytes, out skipped);
    }

    private HistoryReadResult Read(string hash)
    {
        string? name = hash?.ToLowerInvariant();
        if (!HistoryIndex.IsHash(name))
        {
            return new HistoryReadResult(HistoryReadStatus.Invalid, null, "Not a version hash.");
        }

        string path = BlobPath(name!);
        try
        {
            if (IsLinkOrMissingFolder(out bool missing) is { } refused)
            {
                return new HistoryReadResult(HistoryReadStatus.Failed, null, refused);
            }

            var info = new FileInfo(path);
            if (missing || !info.Exists)
            {
                return new HistoryReadResult(HistoryReadStatus.Missing, null, "This version is no longer in history.");
            }

            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                _log.LogWarning("History: a link is in the history folder where a version should be; not read");
                return new HistoryReadResult(HistoryReadStatus.Corrupt, null, "The stored version is not a plain file.");
            }

            byte[] bytes = SharedFile.ReadAllBytesRetrying(path, HeldPauseForTest);
            if (!string.Equals(ContentHash.Compute(bytes), name, StringComparison.Ordinal))
            {
                _log.LogWarning("History: a stored version does not match its hash (damaged on disk)");
                ForgetVerified(name!); // the next record of this content compares and writes it again
                return new HistoryReadResult(HistoryReadStatus.Corrupt, null, "The stored version is damaged.");
            }

            RememberVerified(name!, info); // as it was before the read: a change since makes the next record compare again
            return new HistoryReadResult(HistoryReadStatus.Ok, bytes, null);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new HistoryReadResult(HistoryReadStatus.Missing, null, "This version is no longer in history.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "History: a stored version could not be read");
            return new HistoryReadResult(HistoryReadStatus.Failed, null, ex.Message);
        }
    }

    // ---- maintenance -------------------------------------------------------------------------------------------------

    private async Task<HistoryMaintenanceResult> ExclusiveAsync(
        HistoryOptions options, Func<HistoryOptions, CancellationToken, HistoryMaintenanceResult> work, CancellationToken cancellationToken)
    {
        try
        {
            if (IsLinkOrMissingFolder(out bool missing) is { } refused)
            {
                _log.LogWarning("History: {Reason}; nothing is cleaned up", refused);
                return HistoryMaintenanceResult.Of(HistoryMaintenanceStatus.Refused);
            }

            if (missing)
            {
                return HistoryMaintenanceResult.Of(HistoryMaintenanceStatus.Done);
            }

            using HistoryStoreLock? held = await HistoryStoreLock.AcquireAsync(StoreLockPath, exclusive: true, options.LockTimeout, cancellationToken).ConfigureAwait(false);
            if (held is null)
            {
                _log.LogInformation("History: the store stayed busy for {Timeout}; clean-up skipped", options.LockTimeout);
                return HistoryMaintenanceResult.Of(HistoryMaintenanceStatus.Busy);
            }

            // Again under the lock: the folders could have been swapped for links since the first look.
            if (IsLinkOrMissingFolder(out _) is { } refusedNow)
            {
                _log.LogWarning("History: {Reason}; nothing is cleaned up", refusedNow);
                return HistoryMaintenanceResult.Of(HistoryMaintenanceStatus.Refused);
            }

            HistoryMaintenanceResult result = work(options, cancellationToken);
            _log.LogInformation(
                "History cleaned up: {Lines} lines removed, {Indexes} indexes rewritten, {Blobs} blobs ({Bytes} bytes) removed, {Failures} failures, {Ignored} ignored",
                result.LinesRemoved, result.IndexesRewritten, result.BlobsRemoved, result.BytesFreed, result.Failures, result.Ignored);
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "History: clean-up failed; history is left as it is");
            return HistoryMaintenanceResult.Of(HistoryMaintenanceStatus.Refused);
        }
    }

    /// <summary>
    /// An index under maintenance. <see cref="Entries"/> are the versions this Folio understands (retention works on them by
    /// their position in that list: <see cref="Removed"/>); <see cref="Lines"/> are all the lines a rewrite keeps, unknown ones
    /// included (<see cref="RemovedUnknown"/> holds the line positions of unknown lines trimmed by age).
    /// </summary>
    private sealed class IndexState
    {
        public IndexState(string path, List<HistoryIndex.IndexLine> lines)
        {
            Path = path;
            Lines = lines;
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].Entry is { } entry)
                {
                    Entries.Add(entry);
                    EntryLines.Add(i);
                }
            }
        }

        public string Path { get; }
        public List<HistoryIndex.IndexLine> Lines { get; }
        public List<HistoryEntry> Entries { get; } = [];
        public List<int> EntryLines { get; } = [];
        public HashSet<int> Removed { get; } = [];
        public HashSet<int> RemovedUnknown { get; } = [];
        public bool OnDiskAsKept { get; set; }

        /// <summary>Positions in <see cref="Lines"/> of every removed line, known or unknown.</summary>
        public HashSet<int> RemovedLines()
        {
            var removed = new HashSet<int>(RemovedUnknown);
            foreach (int entry in Removed)
            {
                removed.Add(EntryLines[entry]);
            }

            return removed;
        }
    }

    /// <summary>Under the exclusive lock: optional retention trim, then removal of unreferenced blobs and leftovers.</summary>
    private HistoryMaintenanceResult Collect(HistoryOptions options, bool trim, CancellationToken cancellationToken)
    {
        int ignored = 0, failures = 0, linesRemoved = 0, rewritten = 0;
        bool referencesKnown = true;
        var indexes = new List<IndexState>();
        var lockFiles = new List<FileInfo>();
        foreach (FileSystemInfo item in EnumerateOwn(FilesDirectory, ref ignored))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string name = item.Name;
            if (IndexName().IsMatch(name))
            {
                try
                {
                    List<HistoryIndex.IndexLine> lines = HistoryIndex.ParseLines(SharedFile.ReadAllBytes(item.FullName), out _);
                    indexes.Add(new IndexState(item.FullName, lines));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _log.LogWarning(ex, "History: an index could not be read; no blob is collected this time");
                    referencesKnown = false; // its references are unknown: deleting any blob could lose a version
                    failures++;
                }
            }
            else if (FileLockName().IsMatch(name))
            {
                lockFiles.Add((FileInfo)item);
            }
            else if (IndexTempName().IsMatch(name))
            {
                failures += TryDeleteOwn(item, FilesDirectory) ? 0 : 1; // an index rewrite that never committed
            }
            else
            {
                ignored++;
            }
        }

        if (trim)
        {
            Trim(indexes, options);
        }

        var removedLines = new Dictionary<IndexState, HashSet<int>>();
        foreach (IndexState state in indexes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Only an index that loses lines is rewritten. The rewrite keeps every other line verbatim and in order, lines this
            // Folio does not understand included (a later Folio's: ADR 0833, folio-d64.1.6); it drops a torn last line and lines
            // that are not JSON objects with a time.
            HashSet<int> removed = removedLines[state] = state.RemovedLines();
            if (removed.Count == 0)
            {
                state.OnDiskAsKept = true;
                continue;
            }

            try
            {
                List<byte> kept = [];
                for (int i = 0; i < state.Lines.Count; i++)
                {
                    if (!removed.Contains(i))
                    {
                        kept.AddRange(state.Lines[i].Raw);
                    }
                }

                if (kept.Count == 0)
                {
                    File.Delete(state.Path);
                }
                else
                {
                    AtomicFile.WriteAllBytes(state.Path, kept.ToArray());
                }

                state.OnDiskAsKept = true;
                rewritten++;
                linesRemoved += removed.Count;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.LogDebug(ex, "History: an index could not be rewritten; retried next time");
                failures++; // the old index stays, and with it all its references
            }
        }

        var referenced = new HashSet<string>(StringComparer.Ordinal);
        foreach (IndexState state in indexes)
        {
            // Unknown lines count too: a later Folio's line that names a blob keeps it.
            HashSet<int> removed = removedLines[state];
            for (int i = 0; i < state.Lines.Count; i++)
            {
                if ((!state.OnDiskAsKept || !removed.Contains(i)) && state.Lines[i].Hash is { } hash)
                {
                    referenced.Add(hash);
                }
            }
        }

        // Lock files of indexes that are gone. Nobody holds one: every holder also holds the store lock shared.
        foreach (FileInfo lockFile in lockFiles)
        {
            string index = Path.Combine(FilesDirectory, Path.GetFileNameWithoutExtension(lockFile.Name) + IndexExtension);
            if (!File.Exists(index) && !TryDeleteOwn(lockFile, FilesDirectory))
            {
                failures++;
            }
        }

        int blobsRemoved = 0;
        long bytesFreed = 0;
        foreach (FileSystemInfo item in EnumerateOwn(BlobsDirectory, ref ignored))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (BlobName().IsMatch(item.Name))
            {
                if (!referencesKnown || referenced.Contains(item.Name))
                {
                    continue;
                }

                long size = ((FileInfo)item).Length;
                if (TryDeleteOwn(item, BlobsDirectory))
                {
                    blobsRemoved++;
                    bytesFreed += size;
                }
                else
                {
                    failures++;
                }
            }
            else if (BlobTempName().IsMatch(item.Name))
            {
                // A blob write that never committed (no write is in flight: we hold the store lock exclusively).
                failures += TryDeleteOwn(item, BlobsDirectory) ? 0 : 1;
            }
            else
            {
                ignored++;
            }
        }

        return new HistoryMaintenanceResult(HistoryMaintenanceStatus.Done, linesRemoved, rewritten, blobsRemoved, bytesFreed, failures, ignored);
    }

    /// <summary>Marks lines beyond the caps as removed: age, then versions per file, then the total (oldest first across files).</summary>
    private void Trim(List<IndexState> indexes, HistoryOptions options)
    {
        DateTimeOffset cutoff = _clock.GetUtcNow() - options.MaxAge;
        foreach (IndexState state in indexes)
        {
            var alive = new List<int>();
            for (int i = 0; i < state.Entries.Count; i++)
            {
                if (state.Entries[i].Time < cutoff)
                {
                    state.Removed.Add(i);
                }
                else
                {
                    alive.Add(i);
                }
            }

            // Unknown lines (a later Folio's) are trimmed by age only: they are not versions this Folio can count or size.
            for (int i = 0; i < state.Lines.Count; i++)
            {
                if (state.Lines[i].Entry is null && state.Lines[i].Time < cutoff)
                {
                    state.RemovedUnknown.Add(i);
                }
            }

            int excess = alive.Count - Math.Max(options.MaxVersionsPerFile, 0);
            if (excess > 0)
            {
                foreach (int i in alive.OrderBy(i => state.Entries[i].Time).ThenBy(i => i).Take(excess))
                {
                    state.Removed.Add(i);
                }
            }
        }

        // The total: each distinct blob counted once, at its size on disk.
        var references = new Dictionary<string, int>(StringComparer.Ordinal);
        var all = new List<(IndexState State, int Line)>();
        foreach (IndexState state in indexes)
        {
            for (int i = 0; i < state.Entries.Count; i++)
            {
                if (!state.Removed.Contains(i))
                {
                    all.Add((state, i));
                    if (state.Entries[i].Hash is { } hash)
                    {
                        references[hash] = references.GetValueOrDefault(hash) + 1;
                    }
                }
            }
        }

        var sizes = new Dictionary<string, long>(StringComparer.Ordinal);
        long total = 0;
        foreach (string hash in references.Keys)
        {
            var info = new FileInfo(BlobPath(hash));
            long size = info.Exists && !info.Attributes.HasFlag(FileAttributes.ReparsePoint) ? info.Length : 0;
            sizes[hash] = size;
            total += size;
        }

        if (total <= options.MaxTotalBytes)
        {
            return;
        }

        foreach ((IndexState state, int line) in all.OrderBy(x => x.State.Entries[x.Line].Time).ThenBy(x => x.Line))
        {
            if (total <= options.MaxTotalBytes)
            {
                break;
            }

            state.Removed.Add(line);
            if (state.Entries[line].Hash is { } hash && --references[hash] == 0)
            {
                total -= sizes[hash];
            }
        }
    }

    private HistoryMaintenanceResult ClearFileUnderLock(string key, HistoryOptions options, CancellationToken cancellationToken)
    {
        string index = IndexPath(key);
        int lines = 0, failures = 0, rewritten = 0;
        var info = new FileInfo(index);
        if (info.Exists && !info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            try
            {
                lines = HistoryIndex.Parse(SharedFile.ReadAllBytes(index), out _).Count;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.LogDebug(ex, "History: an index to clear could not be read first");
            }

            if (TryDeleteOwn(info, FilesDirectory))
            {
                rewritten = 1;
            }
            else
            {
                failures++;
                lines = 0;
            }
        }

        // The file's lock file goes with the index (Collect removes lock files without an index); then its blobs, unless
        // another file still refers to them.
        HistoryMaintenanceResult collected = Collect(options, trim: false, cancellationToken);
        return collected with
        {
            LinesRemoved = collected.LinesRemoved + lines,
            IndexesRewritten = collected.IndexesRewritten + rewritten,
            Failures = collected.Failures + failures,
        };
    }

    private HistoryMaintenanceResult ClearAllUnderLock(CancellationToken cancellationToken)
    {
        int ignored = 0, failures = 0, lines = 0, indexes = 0, blobs = 0;
        long bytes = 0;
        foreach (FileSystemInfo item in EnumerateOwn(FilesDirectory, ref ignored))
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool isIndex = IndexName().IsMatch(item.Name);
            if (!isIndex && !FileLockName().IsMatch(item.Name) && !IndexTempName().IsMatch(item.Name))
            {
                ignored++;
                continue;
            }

            int count = 0;
            if (isIndex)
            {
                try
                {
                    count = HistoryIndex.Parse(SharedFile.ReadAllBytes(item.FullName), out _).Count;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _log.LogDebug(ex, "History: an index to clear could not be read first");
                }
            }

            if (TryDeleteOwn(item, FilesDirectory))
            {
                lines += count;
                indexes += isIndex ? 1 : 0;
            }
            else
            {
                failures++;
            }
        }

        foreach (FileSystemInfo item in EnumerateOwn(BlobsDirectory, ref ignored))
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool isBlob = BlobName().IsMatch(item.Name);
            if (!isBlob && !BlobTempName().IsMatch(item.Name))
            {
                ignored++;
                continue;
            }

            long size = ((FileInfo)item).Length;
            if (TryDeleteOwn(item, BlobsDirectory))
            {
                blobs += isBlob ? 1 : 0;
                bytes += isBlob ? size : 0;
            }
            else
            {
                failures++;
            }
        }

        return new HistoryMaintenanceResult(HistoryMaintenanceStatus.Done, lines, indexes, blobs, bytes, failures, ignored);
    }

    private HistorySpaceUsed SpaceUsed()
    {
        long blobBytes = 0, indexBytes = 0;
        int blobCount = 0, fileCount = 0, ignored = 0;
        try
        {
            if (IsLinkOrMissingFolder(out bool missing) is not null || missing)
            {
                return new HistorySpaceUsed(0, 0, 0, 0);
            }

            foreach (FileSystemInfo item in EnumerateOwn(BlobsDirectory, ref ignored))
            {
                if (BlobName().IsMatch(item.Name))
                {
                    blobBytes += ((FileInfo)item).Length;
                    blobCount++;
                }
            }

            foreach (FileSystemInfo item in EnumerateOwn(FilesDirectory, ref ignored))
            {
                if (IndexName().IsMatch(item.Name))
                {
                    indexBytes += ((FileInfo)item).Length;
                    fileCount++;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "History: the space used could not be measured");
        }

        return new HistorySpaceUsed(blobBytes, blobCount, indexBytes, fileCount);
    }

    // ---- paths and safety --------------------------------------------------------------------------------------------

    private string BlobPath(string hash) => Path.Combine(BlobsDirectory, hash);

    private string IndexPath(string key) => Path.Combine(FilesDirectory, key + IndexExtension);

    private string FileLockPath(string key) => Path.Combine(FilesDirectory, key + FileLockExtension);

    /// <summary>Creates the folders when missing; false (with the reason) when one of them is a link to another place.</summary>
    private bool EnsureFolders(out string? reason)
    {
        reason = null;
        foreach (string folder in (string[])[RootDirectory, BlobsDirectory, FilesDirectory])
        {
            // Outermost first, each checked before anything is created inside it: a link must not receive our folders.
            if (IsLinkOrMissingFolder(out _) is { } refused)
            {
                reason = refused;
                break;
            }

            Directory.CreateDirectory(folder);
        }

        reason ??= IsLinkOrMissingFolder(out _);
        if (reason is not null)
        {
            _log.LogWarning("History: {Reason}; nothing is recorded", reason);
        }

        return reason is null;
    }

    /// <summary>
    /// Null when the history folders are plain folders (or missing: <paramref name="missing"/>); otherwise why they are refused.
    /// A link would send writes and deletions somewhere else, so it is never used.
    /// </summary>
    private string? IsLinkOrMissingFolder(out bool missing)
    {
        missing = false;
        foreach (string folder in (string[])[RootDirectory, BlobsDirectory, FilesDirectory])
        {
            var info = new DirectoryInfo(folder);
            if (!info.Exists)
            {
                if (File.Exists(folder))
                {
                    return "a history folder is a file";
                }

                missing = true;
                continue;
            }

            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return "a history folder is a link to another place";
            }
        }

        return null;
    }

    /// <summary>Files directly in <paramref name="folder"/> that are not links; links and subfolders are counted in <paramref name="ignored"/>.</summary>
    private static List<FileSystemInfo> EnumerateOwn(string folder, ref int ignored)
    {
        var own = new List<FileSystemInfo>();
        var info = new DirectoryInfo(folder);
        if (!info.Exists)
        {
            return own;
        }

        foreach (FileSystemInfo item in info.EnumerateFileSystemInfos("*", Everything))
        {
            if (item is FileInfo && !item.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                own.Add(item);
            }
            else
            {
                ignored++; // a folder or a link someone put here: never followed, never deleted
            }
        }

        return own;
    }

    /// <summary>Deletes one of Folio's own history files: a plain file directly in <paramref name="folder"/>. True when it is gone.</summary>
    private bool TryDeleteOwn(FileSystemInfo item, string folder)
    {
        if (item is not FileInfo
            || !PathIdentity.Equals(Path.GetDirectoryName(Path.GetFullPath(item.FullName)), folder))
        {
            return false;
        }

        try
        {
            item.Refresh();
            if (!item.Exists)
            {
                return true;
            }

            if (item.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return false;
            }

            if (item.Attributes.HasFlag(FileAttributes.ReadOnly))
            {
                item.Attributes &= ~FileAttributes.ReadOnly; // our folder: a read-only file in it is still ours (ADR 0829)
            }

            File.Delete(item.FullName);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogDebug(ex, "History: a file could not be deleted (open in another program?); retried next time");
            return false;
        }
    }

    private static void RefuseLink(string file)
    {
        var info = new FileInfo(file);
        if (info.Exists && info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            throw new IOException("A link is in the history folder where an index should be; it is left alone.");
        }
    }

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex BlobName();

    [GeneratedRegex(@"^[0-9a-f]{64}\.[0-9a-f]{32}\.tmp$", RegexOptions.CultureInvariant)]
    private static partial Regex BlobTempName();

    [GeneratedRegex(@"^[0-9a-f]{64}\.jsonl$", RegexOptions.CultureInvariant)]
    private static partial Regex IndexName();

    [GeneratedRegex(@"^[0-9a-f]{64}\.jsonl\.[0-9a-f]{32}\.tmp$", RegexOptions.CultureInvariant)]
    private static partial Regex IndexTempName();

    [GeneratedRegex(@"^[0-9a-f]{64}\.lock$", RegexOptions.CultureInvariant)]
    private static partial Regex FileLockName();
}
