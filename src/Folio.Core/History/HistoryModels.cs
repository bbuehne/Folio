using Folio.Core.Documents;

namespace Folio.Core.History;

/// <summary>Why a version was recorded (ADR 0833). Written to the index in lowercase (<c>opened</c>, <c>external</c>, ...).</summary>
public enum HistoryVersionKind
{
    /// <summary>The bytes Folio read when it opened the file.</summary>
    Opened,

    /// <summary>Another program (typically an agent) wrote the file; the monitor reported the new bytes.</summary>
    External,

    /// <summary>Folio saved the file.</summary>
    Saved,

    /// <summary>A version from history was put back and saved.</summary>
    Restored,

    /// <summary>The file was deleted; there may be no content (the hash is then null).</summary>
    Deleted,

    /// <summary>The file was renamed to this path.</summary>
    Renamed,
}

/// <summary>
/// Limits and the on/off switch of local history (ADR 0833 owner decisions, q40). Settings can change every value; the store
/// reads <see cref="HistoryStore.Options"/> afresh for each operation.
/// </summary>
public sealed record HistoryOptions
{
    /// <summary>One gibibyte, the default total cap.</summary>
    public const long OneGiB = 1024L * 1024 * 1024;

    /// <summary>When false nothing new is recorded. Existing history stays readable and is still trimmed.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Versions older than this are removed by <see cref="HistoryStore.MaintainAsync"/>.</summary>
    public TimeSpan MaxAge { get; init; } = TimeSpan.FromDays(30);

    /// <summary>At most this many versions are kept per file (the newest).</summary>
    public int MaxVersionsPerFile { get; init; } = 200;

    /// <summary>
    /// At most this many bytes of version content in all (distinct blobs, each counted once); the oldest versions across all
    /// files go first. Index files are not counted (a few hundred bytes per version).
    /// </summary>
    public long MaxTotalBytes { get; init; } = OneGiB;

    /// <summary>
    /// Larger contents are refused (<see cref="HistoryRecordStatus.TooLarge"/>). Matches the monitor's
    /// <c>FileChangeMonitorOptions.MaxContentBytes</c> default: larger files arrive without bytes anyway.
    /// </summary>
    public long MaxVersionBytes { get; init; } = DocumentLoadOptions.DefaultMaxBytes;

    /// <summary>
    /// The user's extra file-name patterns (<c>history.exclude</c>) of files never recorded, in addition to
    /// <see cref="HistoryExclusions.BuiltIn"/>. Default none.
    /// </summary>
    public Settings.StringListSetting ExcludedPatterns { get; init; } = Settings.StringListSetting.Empty;

    /// <summary>How long an operation waits for the store's locks before it gives up with <see cref="HistoryRecordStatus.Busy"/>.</summary>
    public TimeSpan LockTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// <paramref name="basis"/> (the defaults when null) with the switch, the three caps and the user exclusion patterns of <paramref name="settings"/>
    /// (<c>history.*</c> in settings.json). The values the settings do not name (version size limit, lock timeout) are kept.
    /// </summary>
    public static HistoryOptions FromSettings(Settings.HistorySettings settings, HistoryOptions? basis = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return (basis ?? new HistoryOptions()) with
        {
            Enabled = settings.Enabled,
            MaxAge = TimeSpan.FromDays(settings.MaxAgeDays),
            MaxVersionsPerFile = settings.MaxVersionsPerFile,
            MaxTotalBytes = settings.MaxTotalBytes,
            ExcludedPatterns = settings.Exclude,
        };
    }
}

/// <summary>One version of one file, as one line of its index.</summary>
/// <param name="Time">When it was recorded (UTC).</param>
/// <param name="Kind">Why.</param>
/// <param name="Hash">SHA-256 of the exact bytes (64 lowercase hex), the blob's name; null only for a <see cref="HistoryVersionKind.Deleted"/> without content.</param>
/// <param name="Length">Length of the content in bytes (0 when <paramref name="Hash"/> is null).</param>
/// <param name="Path">The path as the caller wrote it (not normalized).</param>
/// <param name="PreviousHash">For <see cref="HistoryVersionKind.External"/>: the hash Folio knew before the change, when known.</param>
public sealed record HistoryEntry(DateTimeOffset Time, HistoryVersionKind Kind, string? Hash, long Length, string Path, string? PreviousHash);

/// <summary>What to record. Use <see cref="WithBytes"/>, <see cref="WithStoredHash"/> or <see cref="DeletedWithoutContent"/>.</summary>
public sealed record HistoryRecordRequest
{
    private HistoryRecordRequest(string path, HistoryVersionKind kind)
    {
        Path = path;
        Kind = kind;
    }

    /// <summary>The file's full path.</summary>
    public string Path { get; }

    /// <summary>Why.</summary>
    public HistoryVersionKind Kind { get; }

    /// <summary>The exact bytes, or null when <see cref="Hash"/> names content already in the store (or there is none).</summary>
    public ReadOnlyMemory<byte>? Bytes { get; private init; }

    /// <summary>
    /// With <see cref="Bytes"/>: the hash the caller already computed (the monitor's), checked against the bytes. Without: the
    /// blob that must already be in the store.
    /// </summary>
    public string? Hash { get; private init; }

    /// <summary>For external changes: the hash before the change.</summary>
    public string? PreviousHash { get; init; }

    /// <summary>The time to record; the store's clock when null.</summary>
    public DateTimeOffset? Time { get; init; }

    /// <summary>A version given by its bytes (the usual case).</summary>
    /// <param name="path">The file's full path.</param>
    /// <param name="kind">Why.</param>
    /// <param name="bytes">The exact bytes.</param>
    /// <param name="knownHash">The SHA-256 the caller already has, or null; a mismatch refuses the record.</param>
    public static HistoryRecordRequest WithBytes(string path, HistoryVersionKind kind, ReadOnlyMemory<byte> bytes, string? knownHash = null) =>
        new(path, kind) { Bytes = bytes, Hash = knownHash };

    /// <summary>A version whose content is already stored under <paramref name="hash"/> (for example a restore).</summary>
    public static HistoryRecordRequest WithStoredHash(string path, HistoryVersionKind kind, string hash) =>
        new(path, kind) { Hash = hash };

    /// <summary>A deletion with no content (the last content, when known, is <see cref="PreviousHash"/>).</summary>
    public static HistoryRecordRequest DeletedWithoutContent(string path) => new(path, HistoryVersionKind.Deleted);
}

/// <summary>How a record ended.</summary>
public enum HistoryRecordStatus
{
    /// <summary>A line was added (and the blob written when it was new).</summary>
    Stored,

    /// <summary>An <see cref="HistoryVersionKind.Opened"/> version equal to the newest version: nothing added.</summary>
    AlreadyCurrent,

    /// <summary>History is turned off.</summary>
    Disabled,

    /// <summary>The file's name is one local history never records because it usually holds secrets (<see cref="HistoryExclusions"/>).</summary>
    Excluded,

    /// <summary>The content is larger than <see cref="HistoryOptions.MaxVersionBytes"/>.</summary>
    TooLarge,

    /// <summary>The request is not valid (relative path, bad hash, no content for a kind that needs it).</summary>
    Invalid,

    /// <summary>The given hash does not match the bytes.</summary>
    HashMismatch,

    /// <summary>The request names a stored hash whose blob is not in the store.</summary>
    MissingBlob,

    /// <summary>The store's locks were not free within <see cref="HistoryOptions.LockTimeout"/>.</summary>
    Busy,

    /// <summary>A file system error (disk full, access denied, the history folder is a link). Logged; nothing half-written is referenced.</summary>
    Failed,
}

/// <summary>The outcome of <see cref="HistoryStore.RecordAsync"/>.</summary>
/// <param name="Status">How it ended.</param>
/// <param name="Entry">The line added (<see cref="HistoryRecordStatus.Stored"/>) or the newest one (<see cref="HistoryRecordStatus.AlreadyCurrent"/>).</param>
/// <param name="BlobWritten">True when this record wrote a new blob (false when the content was already stored).</param>
/// <param name="Reason">A short English reason for anything but <see cref="HistoryRecordStatus.Stored"/>.</param>
public sealed record HistoryRecordResult(HistoryRecordStatus Status, HistoryEntry? Entry, bool BlobWritten, string? Reason)
{
    /// <summary>True for <see cref="HistoryRecordStatus.Stored"/>.</summary>
    public bool IsStored => Status == HistoryRecordStatus.Stored;
}

/// <summary>The outcome of <see cref="HistoryStore.ListAsync"/>.</summary>
/// <param name="Entries">Versions newest first (empty when there is no history or reading failed).</param>
/// <param name="SkippedLines">Lines that were torn or not understood and were left out.</param>
/// <param name="Error">Null when the index was read (or does not exist); otherwise why it could not be read.</param>
public sealed record HistoryListResult(IReadOnlyList<HistoryEntry> Entries, int SkippedLines, string? Error)
{
    /// <summary>True when the index was read or there is none.</summary>
    public bool Succeeded => Error is null;
}

/// <summary>How reading a version ended.</summary>
public enum HistoryReadStatus
{
    /// <summary>The bytes were read and match their hash.</summary>
    Ok,

    /// <summary>The blob is not in the store (cleared, collected, or removed by hand).</summary>
    Missing,

    /// <summary>The blob's bytes do not match its hash (or it is not a plain file).</summary>
    Corrupt,

    /// <summary>The hash is not a SHA-256 in lowercase hex.</summary>
    Invalid,

    /// <summary>A file system error while reading.</summary>
    Failed,
}

/// <summary>The outcome of <see cref="HistoryStore.ReadAsync"/>.</summary>
/// <param name="Status">How it ended.</param>
/// <param name="Bytes">The exact bytes when <see cref="HistoryReadStatus.Ok"/>.</param>
/// <param name="Reason">A short English reason otherwise.</param>
public sealed record HistoryReadResult(HistoryReadStatus Status, byte[]? Bytes, string? Reason);

/// <summary>How a clear or maintenance pass ended.</summary>
public enum HistoryMaintenanceStatus
{
    /// <summary>Done (individual entries may still have failed: see the counts).</summary>
    Done,

    /// <summary>The store's lock was not free within the timeout; nothing was changed.</summary>
    Busy,

    /// <summary>The history folder (or <c>blobs</c> or <c>files</c>) is a link to another place, or could not be listed; nothing was changed.</summary>
    Refused,
}

/// <summary>The outcome of <see cref="HistoryStore.MaintainAsync"/>, <see cref="HistoryStore.ClearFileAsync"/> or <see cref="HistoryStore.ClearAllAsync"/>.</summary>
/// <param name="Status">How it ended.</param>
/// <param name="LinesRemoved">Index lines removed (retention, or the cleared files' lines).</param>
/// <param name="IndexesRewritten">Index files rewritten or deleted.</param>
/// <param name="BlobsRemoved">Blobs deleted.</param>
/// <param name="BytesFreed">Bytes of the deleted blobs.</param>
/// <param name="Failures">Entries that could not be deleted or rewritten (left for the next pass).</param>
/// <param name="Ignored">Entries in the history folders that are not Folio's (other names, links): never touched.</param>
public sealed record HistoryMaintenanceResult(
    HistoryMaintenanceStatus Status, int LinesRemoved, int IndexesRewritten, int BlobsRemoved, long BytesFreed, int Failures, int Ignored)
{
    internal static HistoryMaintenanceResult Of(HistoryMaintenanceStatus status) => new(status, 0, 0, 0, 0, 0, 0);
}

/// <summary>Disk space used by history.</summary>
/// <param name="BlobBytes">Bytes of all blobs.</param>
/// <param name="BlobCount">Number of blobs.</param>
/// <param name="IndexBytes">Bytes of all index files.</param>
/// <param name="FileCount">Number of files with history (index files).</param>
public sealed record HistorySpaceUsed(long BlobBytes, int BlobCount, long IndexBytes, int FileCount)
{
    /// <summary>Everything together.</summary>
    public long TotalBytes => BlobBytes + IndexBytes;
}
