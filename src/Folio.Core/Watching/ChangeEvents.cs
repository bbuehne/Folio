namespace Folio.Core.Watching;

/// <summary>
/// Something the <see cref="FileChangeMonitor"/> observed. Delivered in order on <see cref="FileChangeMonitor.Events"/>
/// (ADR 0340): a <see cref="FileChange"/> for a watched file, a <see cref="FolderEntryChange"/> for an entry under a
/// watched folder, a <see cref="WatchingStateChanged"/> when the monitor itself stops or resumes watching.
/// </summary>
/// <param name="ObservedAtUtc">When the monitor confirmed the change (its <see cref="TimeProvider"/>).</param>
public abstract record ChangeEvent(DateTimeOffset ObservedAtUtc);

/// <summary>
/// The monitor stopped watching, or watches again (folio-yzu.4, ADR 0340 amendment). It restarts by itself after an unexpected
/// failure; this is sent only when restarting did not help, so changes may go unseen until <paramref name="IsWatching"/> is true
/// again. What changed meanwhile is reported then.
/// </summary>
/// <param name="IsWatching">False: nothing is watched for now. True: everything is watched again.</param>
/// <param name="Error">When it stopped: the message of the failure.</param>
public sealed record WatchingStateChanged(DateTimeOffset ObservedAtUtc, bool IsWatching, string? Error) : ChangeEvent(ObservedAtUtc);

/// <summary>
/// Some watched files cannot be watched for now, or are watched again (folio-5xd.3, ADR 0858): the drive or share they are on does
/// not answer. Nothing is known about the files themselves; in particular they are not reported as deleted. The monitor keeps
/// trying, and what changed meanwhile is reported after the event that says they are watched again. Sent again for a file that
/// starts to be watched while its place does not answer.
/// </summary>
/// <param name="Files">The watched files concerned (full paths, as in <see cref="FileChange.Path"/>).</param>
/// <param name="IsWatching">False: changes of these files are not seen for now. True: they are again.</param>
public sealed record FilesWatchingChanged(DateTimeOffset ObservedAtUtc, IReadOnlyList<string> Files, bool IsWatching) : ChangeEvent(ObservedAtUtc);

/// <summary>What happened to a watched file.</summary>
public enum FileChangeKind
{
    /// <summary>
    /// The file exists and its content hash differs from the last known hash. <see cref="FileChange.Content"/> holds
    /// the new content. Atomic save patterns (temp + rename, <c>File.Replace</c>, delete + create, git checkout, vim's
    /// backup rename) whose gap is shorter than <see cref="FileChangeMonitorOptions.DeleteConfirmDelay"/> arrive as one
    /// <see cref="Changed"/>.
    /// </summary>
    Changed = 0,

    /// <summary>
    /// The file has been missing for at least <see cref="FileChangeMonitorOptions.DeleteConfirmDelay"/>.
    /// <see cref="FileChange.RenamedTo"/> names the new path when the watcher saw a rename away and that path exists.
    /// The monitor keeps watching the path, so a later <see cref="Reappeared"/> follows if it comes back.
    /// </summary>
    Deleted,

    /// <summary>
    /// The file exists again after a <see cref="Deleted"/>. <see cref="FileChange.Content"/> holds its content;
    /// <see cref="FileChange.ContentDiffers"/> says whether it differs from the content known before the deletion.
    /// The "treat as a modification if it reappears within a few seconds" window (SPEC 5.4) is the state machine's
    /// (folio-e33.3): this event carries what it needs.
    /// </summary>
    Reappeared,

    /// <summary>
    /// The file exists but could not be read for longer than the retry budget (sharing violation held by another
    /// process, access denied). <see cref="FileChange.Error"/> says why. The monitor keeps retrying at the poll
    /// interval and reports <see cref="Changed"/> when it can read different content. Reported once per episode.
    /// </summary>
    Unreadable,
}

/// <summary>The bytes the monitor read and their hash. The hash is always of exactly these bytes.</summary>
/// <param name="Sha256">SHA-256, 64 lowercase hex characters (<see cref="Text.ContentHash"/>).</param>
/// <param name="Length">Size in bytes.</param>
/// <param name="LastWriteTimeUtc">Last write time reported by the file system around the read.</param>
/// <param name="Bytes">
/// The content, so a reload decodes exactly what was hashed without a second read. Null when the file was larger than
/// <see cref="FileChangeMonitorOptions.MaxContentBytes"/> (the hash is then computed while streaming).
/// </param>
public sealed record FileContentSnapshot(string Sha256, long Length, DateTime LastWriteTimeUtc, ReadOnlyMemory<byte>? Bytes)
{
    /// <summary>
    /// The SHA-256 of exactly the first <see cref="ContentPrefix.Length"/> bytes of <see cref="Bytes"/>, when the monitor got it
    /// without extra hashing (folio-a0n.5, ADR 0846 addendum): the length is the one the monitor knew before this read, so the
    /// append check (<see cref="Documents.DocumentAppend"/>) does not hash the old part a second time. Null when not known.
    /// </summary>
    public ContentPrefix? Prefix { get; init; }
}

/// <summary>The SHA-256 of the first <paramref name="Length"/> bytes of a snapshot (<see cref="FileContentSnapshot.Prefix"/>).</summary>
/// <param name="Length">How many bytes from the start.</param>
/// <param name="Sha256">Their SHA-256, 64 lowercase hex characters.</param>
public sealed record ContentPrefix(long Length, string Sha256);

/// <summary>A change to a watched file (<see cref="FileChangeMonitor.WatchFile"/>).</summary>
/// <param name="Path">The watched path, exactly as it was passed to <see cref="FileChangeMonitor.WatchFile"/> (full path).</param>
/// <param name="Kind">What happened.</param>
/// <param name="PreviousSha256">The last known hash before this event (null if none was known).</param>
/// <param name="Content">For <see cref="FileChangeKind.Changed"/> and <see cref="FileChangeKind.Reappeared"/>: the new content.</param>
/// <param name="RenamedTo">For <see cref="FileChangeKind.Deleted"/>: where it was renamed to, when the watcher saw it and that path exists.</param>
/// <param name="Error">For <see cref="FileChangeKind.Unreadable"/>: the last read error.</param>
public sealed record FileChange(
    DateTimeOffset ObservedAtUtc,
    string Path,
    FileChangeKind Kind,
    string? PreviousSha256,
    FileContentSnapshot? Content,
    string? RenamedTo = null,
    string? Error = null) : ChangeEvent(ObservedAtUtc)
{
    /// <summary>True when <see cref="Content"/> differs from <see cref="PreviousSha256"/>.</summary>
    public bool ContentDiffers => Content is not null && !string.Equals(Content.Sha256, PreviousSha256, StringComparison.Ordinal);
}

/// <summary>What happened to an entry under a watched folder.</summary>
public enum FolderEntryChangeKind
{
    Created = 0,

    /// <summary>A file's size or last write time changed. Folders never report this; content is not hashed.</summary>
    Changed,

    Deleted,

    /// <summary>Renamed or moved within the watched folder; <see cref="FolderEntryChange.OldPath"/> is the old path.</summary>
    Renamed,
}

/// <summary>
/// A change under a watched folder (<see cref="FileChangeMonitor.WatchFolder"/>), for the workspace tree (M5). These are
/// tree events, not document events: documents open from the folder are watched with <see cref="FileChangeMonitor.WatchFile"/>
/// as well, and only that reports content changes. When a folder is created, deleted or renamed, one event names the folder
/// itself; its children are not listed one by one.
/// </summary>
/// <param name="Root">The watched folder, as passed to <see cref="FileChangeMonitor.WatchFolder"/> (full path).</param>
/// <param name="Path">Full path of the entry.</param>
/// <param name="Kind">What happened.</param>
/// <param name="IsDirectory">Whether the entry is (or, for deletions, was) a folder.</param>
/// <param name="OldPath">For <see cref="FolderEntryChangeKind.Renamed"/>: the previous full path.</param>
/// <param name="Length">
/// For a file that exists after the change (created, changed, renamed): its size in bytes from the same directory metadata the
/// watch compares (no file is opened). Null for folders, deletions, and events built without it.
/// </param>
/// <param name="ChildrenOnly">
/// True when the event comes from a children-only watch (<see cref="FileChangeMonitor.WatchFolderChildren"/>, an expanded
/// always-skipped folder in the tree, folio-y2u.10): <paramref name="Root"/> is that folder, not a workspace root.
/// </param>
public sealed record FolderEntryChange(
    DateTimeOffset ObservedAtUtc,
    string Root,
    string Path,
    FolderEntryChangeKind Kind,
    bool IsDirectory,
    string? OldPath = null,
    long? Length = null,
    bool ChildrenOnly = false) : ChangeEvent(ObservedAtUtc);
