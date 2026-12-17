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
}

/// <summary>Result of writing encoded bytes.</summary>
public sealed record WriteResult(DiskState Disk, SaveMethod Method, IReadOnlyList<string> LeftoverFiles);
