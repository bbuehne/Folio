namespace Folio.Core.Documents;

/// <summary>How a save reached the disk (ADR 0031).</summary>
public enum SaveMethod
{
    /// <summary>Temp file in the same folder, flushed, then <c>File.Replace</c> over the target (the normal path).</summary>
    Replaced = 0,

    /// <summary>The target did not exist: temp file flushed, then renamed into place without overwriting.</summary>
    CreatedNew,

    /// <summary>
    /// The target's existing file was overwritten in place (after a flushed backup copy), because it
    /// has more than one hard link, or because <c>File.Replace</c> failed (for example another
    /// process holds the file open without <c>FileShare.Delete</c>, or the share does not support it).
    /// </summary>
    InPlace,
}

/// <summary>Why a save failed. In every case the original file is intact unless <see cref="DocumentSaveException.BackupPath"/> is set.</summary>
public enum SaveFailureReason
{
    /// <summary>An I/O error not covered below.</summary>
    IoError = 0,

    /// <summary>The target has the read-only attribute. Folio never clears it on its own.</summary>
    TargetReadOnly,

    /// <summary>Access denied writing the file (ACL, or another process holds it without write sharing).</summary>
    AccessDenied,

    /// <summary>Another process holds the file open in a way that blocks both replace and in-place writes.</summary>
    SharingViolation,

    /// <summary>The path names a directory.</summary>
    TargetIsDirectory,

    /// <summary>Save As: the target folder does not exist.</summary>
    DirectoryNotFound,

    /// <summary>Save As without overwrite, and a file appeared at the path.</summary>
    TargetExists,

    /// <summary>
    /// The in-place write failed and restoring the original also failed. The original bytes are in
    /// <see cref="DocumentSaveException.BackupPath"/>.
    /// </summary>
    OriginalInBackup,

    /// <summary>
    /// The file does not hold what the caller expected (<see cref="SaveGuard"/>): another program wrote it. Nothing was written; its
    /// version is still on disk. Only for in-place writes, which see the content before they overwrite it (ADR 0853).
    /// </summary>
    ChangedOnDisk,
}

/// <summary>
/// What a save may replace (ADR 0853): the hashes of the content the caller loaded, saved or was told to overwrite. Anything else
/// found in the file was written by another program after the caller looked, and is not destroyed.
/// </summary>
/// <param name="ExpectedSha256">Acceptable content hashes (64 lowercase hex characters).</param>
/// <param name="Keep">Where a displaced version is copied; null leaves it in the backup file beside the target.</param>
public sealed record SaveGuard(IReadOnlyList<string> ExpectedSha256, KeptVersionStore? Keep)
{
    /// <summary>
    /// Test seam: runs right before the replace, and right before an in-place write looks at the file for the last time.
    /// Production code never sets it.
    /// </summary>
    internal Action? BeforeCommit { get; init; }

    internal bool Expects(string sha256) => ExpectedSha256.Contains(sha256, StringComparer.OrdinalIgnoreCase);
}

/// <summary>A version another program wrote that a save displaced (<see cref="SaveGuard"/>). It was not deleted.</summary>
/// <param name="Path">Where the bytes are now.</param>
/// <param name="Sha256">Their hash; null when they could not be read back, so Folio does not know whether they were new.</param>
/// <param name="Bytes">The bytes; null when they could not be read back.</param>
public sealed record DisplacedVersion(string Path, string? Sha256, ReadOnlyMemory<byte>? Bytes);

/// <summary>What a look at a file found (<see cref="DocumentFile.ReadDiskVersionAsync"/>).</summary>
public enum DiskVersionStatus
{
    /// <summary>The file was read.</summary>
    Present = 0,

    /// <summary>There is no file at the path.</summary>
    Missing,

    /// <summary>The file is there, or may be, but could not be read.</summary>
    Unreadable,
}

/// <summary>The content of a file at one moment.</summary>
/// <param name="Status">Whether it could be read.</param>
/// <param name="Sha256">Hash of the content when <see cref="DiskVersionStatus.Present"/>.</param>
/// <param name="Bytes">The content when it was read into memory.</param>
/// <param name="Error">Why it could not be read.</param>
public sealed record DiskVersion(DiskVersionStatus Status, string? Sha256 = null, ReadOnlyMemory<byte>? Bytes = null, string? Error = null)
{
    /// <summary>True when the file was read and holds exactly <paramref name="sha256"/>.</summary>
    public bool Is(string? sha256) =>
        Status == DiskVersionStatus.Present && sha256 is not null && string.Equals(Sha256, sha256, StringComparison.OrdinalIgnoreCase);
}

/// <summary>A save did not happen. Unless <see cref="BackupPath"/> is set, the target file is unchanged.</summary>
public sealed class DocumentSaveException : IOException
{
    public DocumentSaveException()
    {
    }

    public DocumentSaveException(string message)
        : base(message)
    {
    }

    public DocumentSaveException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    internal DocumentSaveException(SaveFailureReason reason, string path, string message, Exception? innerException = null, string? backupPath = null)
        : base(message, innerException)
    {
        Reason = reason;
        Path = path;
        BackupPath = backupPath;
    }

    public SaveFailureReason Reason { get; }

    /// <summary>The file that was being written.</summary>
    public string? Path { get; }

    /// <summary>Only for <see cref="SaveFailureReason.OriginalInBackup"/>: where the original bytes were kept.</summary>
    public string? BackupPath { get; }
}

/// <summary>Result of a successful save.</summary>
/// <param name="Document">The saved snapshot with updated <see cref="TextDocument.Disk"/>.</param>
/// <param name="Disk">New disk state (hash, size, last write time).</param>
/// <param name="Method">Which strategy wrote the bytes.</param>
/// <param name="LeftoverFiles">
/// Temp or backup files Folio created but could not delete afterwards (for example because another
/// process opened them). Normally empty; the UI may mention them.
/// </param>
public sealed record SaveResult(TextDocument Document, DiskState Disk, SaveMethod Method, IReadOnlyList<string> LeftoverFiles)
{
    /// <summary>
    /// The exact bytes written (hash <see cref="DiskState.Sha256"/> of <see cref="Disk"/>), for local history's saved version
    /// (ADR 0833) without reading the file back. Set by <see cref="DocumentFile"/>; null when a caller built the result itself.
    /// </summary>
    public ReadOnlyMemory<byte>? Bytes { get; init; }

    /// <summary>A newer version of another program that this save displaced, or null (the usual case).</summary>
    public DisplacedVersion? Displaced { get; init; }
}

/// <summary>Result of writing encoded bytes.</summary>
public sealed record WriteResult(DiskState Disk, SaveMethod Method, IReadOnlyList<string> LeftoverFiles)
{
    /// <summary>A newer version of another program that this write displaced, or null (the usual case).</summary>
    public DisplacedVersion? Displaced { get; init; }
}
