namespace Folio.Core.Recent;

/// <summary>Which of the two independent MRU lists an operation targets.</summary>
public enum RecentKind
{
    File,
    Folder,
}

/// <summary>One recent file or folder. <see cref="Path"/> is normalized (see <see cref="RecentPath.Normalize"/>).</summary>
/// <param name="Path">Normalized full path; casing is that of the most recent open.</param>
/// <param name="LastOpenedUtc">When the entry was last added or promoted.</param>
/// <param name="Pinned">Pinned entries are listed first and are never trimmed by the length limit.</param>
public sealed record RecentEntry(string Path, DateTimeOffset LastOpenedUtc, bool Pinned);

public enum RecentDiagnosticCode
{
    /// <summary>The file could not be read (sharing violation, permissions).</summary>
    UnreadableFile,

    /// <summary>The file is not valid JSON or not the expected shape; it is treated as empty.</summary>
    CorruptFile,

    /// <summary>One entry was skipped (missing or relative path, wrong type).</summary>
    InvalidEntry,

    /// <summary>The file was written by a newer schema; entries were read best-effort.</summary>
    NewerSchema,

    /// <summary>The last attempt to persist failed. The in-memory list is intact and the next change retries.</summary>
    WriteFailed,
}

public sealed record RecentDiagnostic(RecentDiagnosticCode Code, string Message);

/// <summary>Raised by <see cref="RecentStore.Changed"/>.</summary>
public sealed class RecentChangedEventArgs(bool filesChanged, bool foldersChanged) : EventArgs
{
    public bool FilesChanged { get; } = filesChanged;
    public bool FoldersChanged { get; } = foldersChanged;
}

/// <summary>Decides whether a path still exists. Must honour the token; it is cancelled when the per-path timeout elapses.</summary>
public delegate Task<bool> RecentExistenceCheck(string path, RecentKind kind, CancellationToken cancellationToken);

/// <summary>Tuning and test seams for <see cref="RecentStore"/>. Defaults are decided in ADR 0058.</summary>
public sealed class RecentStoreOptions
{
    public const int DefaultMaxFiles = 20;
    public const int DefaultMaxFolders = 10;

    /// <summary>Most unpinned recent files kept. Values below 1 are raised to 1.</summary>
    public int MaxFiles { get; init; } = DefaultMaxFiles;

    /// <summary>Most unpinned recent folders kept. Values below 1 are raised to 1.</summary>
    public int MaxFolders { get; init; } = DefaultMaxFolders;

    /// <summary>Longest <see cref="RecentStore.PruneAsync"/> waits for one path before keeping it as "unknown".</summary>
    public TimeSpan PruneTimeout { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>How many existence checks run at once during a prune.</summary>
    public int PruneParallelism { get; init; } = 8;

    /// <summary>Replaces the file system existence check (tests, or a future provider-aware check).</summary>
    public RecentExistenceCheck? ExistenceCheck { get; init; }

    public TimeProvider? TimeProvider { get; init; }

    /// <summary>Called when a background write throws something unexpected; never called on the UI thread.</summary>
    public Action<Exception>? BackgroundFailure { get; init; }

    /// <summary>Waits between attempts to read a file another program holds; <see cref="Thread.Sleep(TimeSpan)"/> when null (tests).</summary>
    internal Action<TimeSpan>? TransientPause { get; init; }
}
