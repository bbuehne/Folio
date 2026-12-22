using Folio.Core.Documents;

namespace Folio.Core.Session;

// ---- input: what the shell hands to SessionStore.Update / ExitAsync ----

/// <summary>
/// The live state of every window, captured by the shell on the UI thread. Capturing is cheap: documents are
/// immutable snapshots and are not copied. All encoding, hashing and disk work happens later on the thread pool.
/// </summary>
/// <param name="Windows">Windows in creation order.</param>
/// <param name="ActiveWindowIndex">Index of the most recently active window.</param>
public sealed record SessionSnapshot(IReadOnlyList<WindowSnapshot> Windows, int ActiveWindowIndex = 0)
{
    /// <summary>No windows.</summary>
    public static SessionSnapshot Empty { get; } = new([]);
}

/// <summary>One window of a <see cref="SessionSnapshot"/>.</summary>
public sealed record WindowSnapshot(WindowPlacement? Placement, IReadOnlyList<TabSnapshot> Tabs, int ActiveTabIndex)
{
    /// <summary>The window's workspace folder (<c>WindowViewModel.WorkspaceRoot</c>, ADR 0525 addendum), or null when none is open.</summary>
    public string? WorkspaceRoot { get; init; }
}

/// <summary>One tab of a <see cref="SessionSnapshot"/>.</summary>
/// <param name="TabId">A stable id for the tab (for example its view model id). Must be non-empty.</param>
/// <param name="Document">The tab's current document snapshot. Its <see cref="TextDocument.Disk"/> is stored as the last known disk state.</param>
/// <param name="IsDirty">
/// True when the tab has unsaved changes (ADR 0063: text or encoding differs from the baseline). Dirty tabs get a
/// hot-exit buffer when hot exit is on. An untitled tab that is not dirty (empty) is not persisted.
/// </param>
public sealed record TabSnapshot(string TabId, TextDocument Document, bool IsDirty)
{
    /// <summary>Full path of the file, or null for an untitled tab.</summary>
    public string? Path { get; init; }

    /// <summary>The number in "Untitled-N" for untitled tabs.</summary>
    public int? UntitledNumber { get; init; }

    /// <summary>The view mode name to restore (the shell's own vocabulary, for example <c>raw</c>).</summary>
    public string? ViewMode { get; init; }

    /// <summary>Caret, scroll and opaque per-view state.</summary>
    public TabViewState ViewState { get; init; } = TabViewState.Empty;

    /// <summary>The tab's own color id (for example <c>blue</c>, ADR 0823), or null for none.</summary>
    public string? Color { get; init; }

    /// <summary>The tab's watch mode (ADR 0838, owner decision q50), or null to restore with the default for new tabs.</summary>
    public Changes.WatchMode? WatchMode { get; init; }

    /// <summary>
    /// The per-document "Disable scripts" choice of an HTML tab (ADR 0405 addendum): true or false, or null to follow
    /// <c>html.scriptsEnabledByDefault</c>. The shell sets it only for HTML tabs.
    /// </summary>
    public bool? HtmlScriptsOverride { get; init; }

    /// <summary>Undo took the unsaved text back past another program's change (ADR 0853): saving asks first, also after a restore.</summary>
    public bool UndidOutsideChange { get; init; }
}

// ---- restore results ----

/// <summary>Everything <see cref="SessionStore.RestoreAsync"/> found. Never null; empty when there was nothing to restore.</summary>
/// <param name="Session">The session file as read (after skipping invalid entries), or null when there was none or it was unusable.</param>
/// <param name="Windows">Windows to recreate, with a restore outcome per tab.</param>
/// <param name="ActiveWindowIndex">Index into <paramref name="Windows"/> of the window to activate last.</param>
/// <param name="RecoveredBuffers">
/// Valid hot-exit buffers the session does not reference but that may hold work the session missed: all of them
/// when the session file is missing or unusable. For a session written by an older Folio (buffers committed before the
/// session, ADR 0080), also those written after the session. A session written by this build never has such buffers:
/// a buffer gets its final name only after the session that references it is on disk (ADR 0800 amendment,
/// folio-8gx.12), so an unreferenced buffer is always older than the session and is not offered. The shell should open
/// each as a dirty tab.
/// </param>
/// <param name="Diagnostics">Problems found; empty when all is well.</param>
public sealed record SessionRestoreResult(
    SessionModel? Session,
    IReadOnlyList<WindowRestore> Windows,
    int ActiveWindowIndex,
    IReadOnlyList<RecoveredBuffer> RecoveredBuffers,
    IReadOnlyList<SessionDiagnostic> Diagnostics)
{
    /// <summary>
    /// Where buffers are kept that no session names and that could not be loaded (ADR 0855): each may hold unsaved text. Buffers of
    /// session tabs are in <see cref="TabRestoreOutcome.BufferUnavailable.KeptAt"/>.
    /// </summary>
    public IReadOnlyList<string> UnreadableBuffers { get; init; } = [];
}

/// <summary>One window to recreate.</summary>
public sealed record WindowRestore(WindowPlacement? Placement, IReadOnlyList<TabRestore> Tabs, int ActiveTabIndex)
{
    /// <summary>The window's workspace folder from the session (ADR 0525 addendum), or null when it had none.</summary>
    public string? WorkspaceRoot { get; init; }

    /// <summary>
    /// True when <see cref="WorkspaceRoot"/> is set but the folder is not there (<see cref="Directory.Exists(string?)"/> is false,
    /// which includes a drive that is not connected, as for a missing tab file). The shell says so, as it does for a missing file,
    /// and opens the window without a workspace.
    /// </summary>
    public bool WorkspaceMissing { get; init; }
}

/// <summary>One tab to recreate: what the session said, and what restore found.</summary>
public sealed record TabRestore(SessionTab Tab, TabRestoreOutcome Outcome);

/// <summary>Whether a file changed on disk while Folio was closed, compared with the tab's last known <see cref="DiskState"/>.</summary>
public enum DiskChange
{
    /// <summary>The tab has no file (untitled or never saved).</summary>
    NotApplicable = 0,

    /// <summary>The file has exactly the bytes Folio last read or wrote (same length and SHA-256).</summary>
    Unchanged,

    /// <summary>The file's content differs. The restored buffer is still the user's text; M3 surfaces the conflict.</summary>
    Changed,

    /// <summary>The file no longer exists.</summary>
    Missing,

    /// <summary>The file could not be read (sharing violation, permissions); treat as possibly changed.</summary>
    Unknown,
}

/// <summary>What the shell should do with one restored tab.</summary>
public abstract record TabRestoreOutcome
{
    private protected TabRestoreOutcome()
    {
    }

    /// <summary>A clean file tab: reopen <paramref name="Path"/> from disk as usual.</summary>
    public sealed record Clean(string Path) : TabRestoreOutcome;

    /// <summary>
    /// A tab with unsaved work, rebuilt exactly (text, encoding, BOM, every line ending) from its hot-exit buffer.
    /// Open it dirty with <paramref name="Buffer"/> as the document.
    /// </summary>
    /// <param name="Buffer">The document as it was in memory; its <see cref="TextDocument.Disk"/> is the original disk state.</param>
    /// <param name="OriginalDisk">The disk state the edits were based on (null for untitled or never-saved tabs).</param>
    /// <param name="DiskChange">Whether the file changed while Folio was closed.</param>
    public sealed record DirtyRestored(TextDocument Buffer, DiskState? OriginalDisk, DiskChange DiskChange) : TabRestoreOutcome;

    /// <summary>A clean file tab whose file is gone. The shell should say so rather than open an empty tab.</summary>
    public sealed record Missing(string Path) : TabRestoreOutcome;

    /// <summary>
    /// The tab had unsaved work but its buffer file is missing, corrupt or unreadable. If <paramref name="Path"/> is set
    /// the shell can fall back to opening the file from disk; it must tell the user the unsaved changes did not come back.
    /// </summary>
    public sealed record BufferUnavailable(string? Path, string Reason) : TabRestoreOutcome
    {
        /// <summary>Where the buffer file that could not be loaded is kept (ADR 0855), or null when there is no file. The user is told.</summary>
        public string? KeptAt { get; init; }
    }
}

/// <summary>A valid hot-exit buffer that no session tab references (see <see cref="SessionRestoreResult.RecoveredBuffers"/>).</summary>
/// <param name="FileName">The buffer file's name in the hot-exit folder.</param>
/// <param name="TabId">The id of the tab that wrote it.</param>
/// <param name="Document">The document, rebuilt exactly; <see cref="TextDocument.Disk"/> names its file, if any.</param>
/// <param name="WrittenAtUtc">The buffer file's last write time.</param>
public sealed record RecoveredBuffer(string FileName, string TabId, TextDocument Document, DateTime WrittenAtUtc);

// ---- writing ----

/// <summary>Outcome of one session write (<see cref="SessionStore.FlushAsync"/>, <see cref="SessionStore.ExitAsync"/>, background writes).</summary>
/// <param name="Written">True when a session file was written; false when there was nothing new to write or the write failed.</param>
/// <param name="Succeeded">False only when the session file could not be written; see <paramref name="Diagnostics"/>.</param>
/// <param name="UnprotectedTabIds">
/// Dirty tabs whose current text is NOT safely on disk: hot exit is off, the buffer was over a size limit, or its
/// write failed. On exit the shell must ask the user about these tabs (save / don't save) instead of relying on hot exit.
/// </param>
/// <param name="BuffersWritten">Buffer files written by this flush.</param>
/// <param name="BuffersReused">Buffer files that already held the right content and were not rewritten.</param>
/// <param name="OrphansDeleted">Buffer and temp files removed because no session references them any more.</param>
/// <param name="Diagnostics">Problems found; empty when all is well.</param>
public sealed record SessionFlushResult(
    bool Written,
    bool Succeeded,
    IReadOnlyList<string> UnprotectedTabIds,
    int BuffersWritten,
    int BuffersReused,
    int OrphansDeleted,
    IReadOnlyList<SessionDiagnostic> Diagnostics)
{
    /// <summary>
    /// Dirty tabs whose current text is not on disk although hot exit is on, because this write failed (their buffer, or
    /// session.json for all of them). The store tries again by itself (ADR 0855). Unlike <see cref="UnprotectedTabIds"/> it leaves out
    /// tabs that hot exit does not cover at all (over a limit, or hot exit off).
    /// </summary>
    public IReadOnlyList<string> AtRiskTabIds { get; init; } = [];

    /// <summary>How many writes in a row, this one included, failed to put something on disk that belongs there; 0 after one that worked.</summary>
    public int ConsecutiveFailures { get; init; }

    /// <summary>Nothing changed since the last successful write.</summary>
    public static SessionFlushResult NothingToWrite { get; } = new(false, true, [], 0, 0, 0, []);
}

public enum SessionDiagnosticCode
{
    /// <summary>session.json could not be read (sharing violation, permissions). Nothing was restored from it.</summary>
    UnreadableSessionFile,

    /// <summary>session.json is not valid JSON, not an object, or too large. Nothing was restored from it.</summary>
    CorruptSessionFile,

    /// <summary>session.json was written by a newer Folio; it was read best-effort and unknown fields were ignored.</summary>
    NewerSchema,

    /// <summary>One window or tab entry was malformed and skipped, or one field was ignored.</summary>
    InvalidEntry,

    /// <summary>A referenced hot-exit buffer file does not exist.</summary>
    BufferMissing,

    /// <summary>A hot-exit buffer file failed its hash, length or format checks, or could not be read.</summary>
    BufferCorrupt,

    /// <summary>A dirty tab's buffer is larger than <see cref="SessionStoreOptions.MaxBufferBytes"/>; it is not protected by hot exit.</summary>
    BufferTooLarge,

    /// <summary>All buffers together would exceed <see cref="SessionStoreOptions.MaxTotalBufferBytes"/>; the rest are not protected.</summary>
    TotalBufferLimit,

    /// <summary>A buffer file could not be written; the tab is not protected (an older buffer may still be referenced).</summary>
    BufferWriteFailed,

    /// <summary>session.json could not be written; the previous session stays in place and the next update retries.</summary>
    SessionWriteFailed,

    /// <summary>An unreferenced buffer or temp file could not be deleted; the next write retries.</summary>
    CleanupFailed,

    /// <summary>A view-state blob was over the size or count limit and was not stored.</summary>
    ViewStateDropped,
}

/// <param name="Code">What went wrong.</param>
/// <param name="Message">A sentence for logs; never contains document text.</param>
/// <param name="TabId">The tab concerned, when there is one.</param>
public sealed record SessionDiagnostic(SessionDiagnosticCode Code, string Message, string? TabId = null);

/// <summary>Tuning and test seams for <see cref="SessionStore"/>. Defaults are decided in ADR 0080.</summary>
public sealed class SessionStoreOptions
{
    public const long DefaultMaxBufferBytes = 256L * 1024 * 1024;
    public const long DefaultMaxTotalBufferBytes = 1024L * 1024 * 1024;
    public const int DefaultMaxViewStateBlobChars = 64 * 1024;
    public const int DefaultMaxViewStateBlobs = 8;
    public const long DefaultMaxSessionFileBytes = 16L * 1024 * 1024;

    /// <summary>Whether hot exit is on at start (the <c>hotExit</c> setting). Change it later with <see cref="SessionStore.HotExitEnabled"/>.</summary>
    public bool HotExitEnabled { get; init; } = true;

    /// <summary>Quiet time after the last <see cref="SessionStore.Update"/> before a background write (ADR 0026: about 1 s).</summary>
    public TimeSpan Debounce { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Longest a pending update waits while updates keep arriving (continuous typing).</summary>
    public TimeSpan MaxDelay { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Wait before a failed write is tried again; it doubles with each failure up to <see cref="MaxRetryDelay"/> (ADR 0855).</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Longest wait between attempts of a failing write. A new change is written after <see cref="Debounce"/> as always.</summary>
    public TimeSpan MaxRetryDelay { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Largest single buffer file kept by hot exit. Bigger dirty tabs are reported as unprotected.</summary>
    public long MaxBufferBytes { get; init; } = DefaultMaxBufferBytes;

    /// <summary>Largest total of all buffer files referenced by one session.</summary>
    public long MaxTotalBufferBytes { get; init; } = DefaultMaxTotalBufferBytes;

    /// <summary>Longest view-state blob stored, in characters.</summary>
    public int MaxViewStateBlobChars { get; init; } = DefaultMaxViewStateBlobChars;

    /// <summary>Most view-state blobs stored per tab.</summary>
    public int MaxViewStateBlobs { get; init; } = DefaultMaxViewStateBlobs;

    /// <summary>A session file larger than this is treated as corrupt and not parsed.</summary>
    public long MaxSessionFileBytes { get; init; } = DefaultMaxSessionFileBytes;

    public TimeProvider? TimeProvider { get; init; }

    /// <summary>Called when a background write throws something unexpected; never called on the UI thread.</summary>
    public Action<Exception>? BackgroundFailure { get; init; }

    /// <summary>Test seam: called at each step of a write. Throwing simulates a crash at that point.</summary>
    internal Action<SessionWriteStep>? StepHook { get; init; }

    /// <summary>Test seam: called before each wait of a restore for a file another program holds, with the length of the wait.</summary>
    internal Action<TimeSpan>? RestoreWaitHook { get; init; }

    /// <summary>
    /// Test seam for process tests (folio-8gx.12): a pause at every step of every write, so a test can kill the process
    /// between any two steps. Null or zero (the default) means no pause. The shell sets it only from a <c>FOLIO_TEST_*</c>
    /// variable with an overridden data directory; never in normal use.
    /// </summary>
    public TimeSpan? TestStepPause { get; init; }
}

/// <summary>The points of a session write where <see cref="SessionStoreOptions.StepHook"/> is called.</summary>
internal enum SessionWriteStep
{
    /// <summary>
    /// One buffer is on disk: a new one as its <c>.pending</c> file (not yet under its final name), or one that was
    /// already present under its final name or as a pending file.
    /// </summary>
    BufferWritten,

    /// <summary>All buffers are on disk; session.json is about to be replaced.</summary>
    BeforeSessionCommit,

    /// <summary>session.json was replaced; no pending buffer has been moved to its final name yet.</summary>
    SessionCommitted,

    /// <summary>One pending buffer was just moved to its final <c>.fhx</c> name.</summary>
    BufferPromoted,

    /// <summary>Every pending buffer was moved; unreferenced buffers are about to be deleted.</summary>
    BeforeCleanup,
}

/// <summary>What <see cref="SessionStore.FlushForCrash"/> did (ADR 0800).</summary>
public enum CrashFlushOutcome
{
    /// <summary>The latest snapshot was written (buffers first, then session.json); see <see cref="CrashFlushResult.Write"/>.</summary>
    Written,

    /// <summary>The latest snapshot was already on disk, or there never was one.</summary>
    NothingToWrite,

    /// <summary>
    /// The latest snapshot has no tab at all; the session on disk is kept because it cannot be worse (a crash during
    /// shutdown or with every window gone must not replace a session that still holds unsaved text).
    /// </summary>
    SkippedEmpty,

    /// <summary>The write did not finish within the time box. Nothing is torn: every file is replaced atomically.</summary>
    TimedOut,

    /// <summary>The write failed (see <see cref="CrashFlushResult.Write"/> diagnostics or <see cref="CrashFlushResult.Error"/>).</summary>
    Failed,

    /// <summary>Another crash flush of this store is running (never re-entrant); this call did nothing.</summary>
    AlreadyRunning,
}

/// <param name="Outcome">What happened.</param>
/// <param name="Write">The write's result when one ran to completion; otherwise null.</param>
/// <param name="Elapsed">How long the call took.</param>
/// <param name="Error">The exception type and message when the write threw; never document text.</param>
public sealed record CrashFlushResult(CrashFlushOutcome Outcome, SessionFlushResult? Write, TimeSpan Elapsed, string? Error = null)
{
    /// <summary>True when the session on disk now holds the latest state the store had (written or already there).</summary>
    public bool IsCurrent => Outcome is CrashFlushOutcome.Written or CrashFlushOutcome.NothingToWrite;
}
