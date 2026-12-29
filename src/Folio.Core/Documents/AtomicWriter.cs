using Folio.Core.IO;
using Folio.Core.Text;

namespace Folio.Core.Documents;

/// <summary>
/// The save strategy of ADR 0031. Synchronous; callers run it on the thread pool.
/// </summary>
/// <remarks>
/// <list type="number">
/// <item>Symlinks are followed to their final target, which is written; the link stays a link.</item>
/// <item>A missing target is created from a flushed temp file with a non-overwriting rename.</item>
/// <item>A read-only target is refused; Folio never clears the attribute itself.</item>
/// <item>A target with several hard links is overwritten in place, so every name sees the new content.</item>
/// <item>Otherwise: write a temp file in the same folder, flush it to disk, then <c>File.Replace</c>
/// it over the target with a backup name, which keeps creation time, ACLs and other metadata (on macOS: copy the metadata,
/// then exchange the two files, ADR 0870).
/// If the replace fails, the original is put back if needed and an in-place write is tried.</item>
/// <item>In-place writes first copy the original to a flushed backup file, restore from memory if
/// the write fails, and keep the backup only if the restore fails too.</item>
/// <item>With a <see cref="SaveGuard"/> (ADR 0853) the content that is about to disappear is looked at: a version the caller did
/// not expect is never deleted. After a replace it is copied to the guard's store (the new content stays on disk) and reported;
/// an in-place write sees it beforehand and writes nothing (<see cref="SaveFailureReason.ChangedOnDisk"/>).</item>
/// </list>
/// Temp and backup files are named <c>.~&lt;name&gt;.&lt;random&gt;.folio-tmp|folio-bak</c> beside the target.
/// </remarks>
internal static class AtomicWriter
{
    public static WriteResult Write(string fullPath, EncodedDocument encoded, bool overwrite, CancellationToken cancellationToken) =>
        Write(fullPath, encoded, overwrite, guard: null, cancellationToken);

    public static WriteResult Write(string fullPath, EncodedDocument encoded, bool overwrite, SaveGuard? guard, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ReadOnlySpan<byte> bytes = encoded.Bytes.Span;
        string target = ResolveFinalTarget(fullPath);
        if (Directory.Exists(target))
        {
            throw new DocumentSaveException(SaveFailureReason.TargetIsDirectory, target, $"'{target}' is a folder.");
        }

        string? directory = Path.GetDirectoryName(target);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
        {
            throw new DocumentSaveException(SaveFailureReason.DirectoryNotFound, target, $"The folder of '{target}' does not exist.");
        }

        var leftovers = new List<string>();
        SaveMethod method;
        DisplacedVersion? displaced = null;
        if (!File.Exists(target))
        {
            method = CreateNew(target, bytes, leftovers, cancellationToken);
        }
        else
        {
            if (!overwrite)
            {
                throw new DocumentSaveException(SaveFailureReason.TargetExists, target, $"'{target}' already exists.");
            }

            if (FileProtections.Read(target) is not FileProtection.None and var protection)
            {
                string advice = protection == FileProtection.Locked ? "is locked. Clear Locked in Finder's Get Info"
                    : SystemWords.IsMac ? "is read-only. Allow writing in Finder's Get Info"
                    : "is read-only. Clear the read-only attribute";
                throw new DocumentSaveException(SaveFailureReason.TargetReadOnly, target, $"'{target}' {advice} or use Save As.");
            }

            method = FileLinks.GetLinkCount(target) > 1
                ? WriteInPlace(target, bytes, guard, leftovers, cancellationToken)
                : ReplaceOrFallBack(target, encoded, guard, leftovers, out displaced, cancellationToken);
        }

        var disk = new DiskState(fullPath, encoded.Sha256, bytes.Length, File.GetLastWriteTimeUtc(target));
        return new WriteResult(disk, method, leftovers) { Displaced = displaced };
    }

    private static string ResolveFinalTarget(string path)
    {
        var info = new FileInfo(path);
        if (info.LinkTarget is null)
        {
            return path;
        }

        FileSystemInfo? final = info.ResolveLinkTarget(returnFinalTarget: true);
        return final?.FullName ?? path;
    }

    private static SaveMethod CreateNew(string target, ReadOnlySpan<byte> bytes, List<string> leftovers, CancellationToken cancellationToken)
    {
        string temp = WriteTempFile(target, bytes, leftovers, cancellationToken);
        try
        {
            ExclusiveMove.MoveFile(temp, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AtomicFile.TryDelete(temp, leftovers);
            if (File.Exists(target))
            {
                throw new DocumentSaveException(SaveFailureReason.TargetExists, target, $"'{target}' appeared while saving; it was not overwritten.", ex);
            }

            throw Map(ex, target, "Could not create the file");
        }

        return SaveMethod.CreatedNew;
    }

    private static SaveMethod ReplaceOrFallBack(
        string target, EncodedDocument encoded, SaveGuard? guard, List<string> leftovers, out DisplacedVersion? displaced, CancellationToken cancellationToken)
    {
        displaced = null;
        ReadOnlySpan<byte> bytes = encoded.Bytes.Span;
        string temp = WriteTempFile(target, bytes, leftovers, cancellationToken);
        if (cancellationToken.IsCancellationRequested)
        {
            AtomicFile.TryDelete(temp, leftovers);
            cancellationToken.ThrowIfCancellationRequested();
        }

        string backup = SiblingName(target, "folio-bak");
        try
        {
            guard?.BeforeCommit?.Invoke();

            // If ACLs cannot be carried over, prefer the in-place write (which keeps them by construction) over silently
            // changing the file's security.
            if (MacFileSystem.IsSupported)
            {
                backup = ExchangeOnMac(temp, target, backup);
            }
            else
            {
                File.Replace(temp, target, backup, ignoreMetadataErrors: false);
            }
        }
        catch (Exception replaceError) when (replaceError is IOException or UnauthorizedAccessException)
        {
            RestoreAfterFailedReplace(target, backup, replaceError, encoded.Sha256, guard, leftovers, out displaced);
            AtomicFile.TryDelete(temp, leftovers);
            try
            {
                return WriteInPlace(target, bytes, guard, leftovers, CancellationToken.None);
            }
            catch (DocumentSaveException inPlaceError)
            {
                throw new DocumentSaveException(
                    inPlaceError.Reason,
                    target,
                    $"{inPlaceError.Message} (File.Replace had failed first: {replaceError.Message})",
                    inPlaceError,
                    inPlaceError.BackupPath);
            }
        }

        displaced = RemoveBackup(target, backup, encoded.Sha256, guard, leftovers);
        return SaveMethod.Replaced;
    }

    /// <summary>
    /// The replace on macOS (ADR 0870). .NET's <c>File.Replace</c> links the backup and renames afterwards, which drops the file's
    /// metadata and loses a version renamed in between; an exchange hands back exactly what it displaced. Returns where that is.
    /// Once the files are exchanged this does not throw: the caller deletes <paramref name="temp"/> after a failure.
    /// </summary>
    private static string ExchangeOnMac(string temp, string target, string backup)
    {
        MacFileSystem.CarryMetadata(target, temp, requireSameOwner: true);
        MacFileSystem.Exchange(temp, target);
        try
        {
            ExclusiveMove.MoveFile(temp, backup);
            return backup;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return temp;
        }
    }

    /// <summary>
    /// Deletes the backup that holds what the replace displaced, unless the guard says another program wrote it after the caller
    /// looked: then the bytes are copied to the guard's store first (ADR 0853). A version that cannot be read back or copied stays
    /// in the backup file, which is reported, because losing it would be worse than a stray file.
    /// </summary>
    private static DisplacedVersion? RemoveBackup(string target, string backup, string writtenSha256, SaveGuard? guard, List<string> leftovers)
    {
        if (guard is null)
        {
            AtomicFile.TryDelete(backup, leftovers);
            return null;
        }

        byte[] content = [];
        try
        {
            AtomicFile.RetryTransient(() => content = SharedFile.ReadAllBytes(backup));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            leftovers.Add(backup);
            return new DisplacedVersion(backup, null, null);
        }

        string sha256 = ContentHash.Compute(content);
        if (guard.Expects(sha256) || string.Equals(sha256, writtenSha256, StringComparison.OrdinalIgnoreCase))
        {
            AtomicFile.TryDelete(backup, leftovers);
            return null;
        }

        if (guard.Keep is { } store)
        {
            try
            {
                string kept = store.Keep(target, content);
                AtomicFile.TryDelete(backup, leftovers);
                return new DisplacedVersion(kept, sha256, content);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // No room or no access: the backup file is the only copy, so it stays.
            }
        }

        leftovers.Add(backup);
        return new DisplacedVersion(backup, sha256, content);
    }

    /// <summary>
    /// ReplaceFile can leave the original under the backup name (ERROR_UNABLE_TO_MOVE_REPLACEMENT_2).
    /// Put it back. If the original is still in place, any backup is a stray and is removed.
    /// </summary>
    private static void RestoreAfterFailedReplace(
        string target, string backup, Exception replaceError, string writtenSha256, SaveGuard? guard, List<string> leftovers, out DisplacedVersion? displaced)
    {
        displaced = null;
        if (File.Exists(target))
        {
            if (File.Exists(backup))
            {
                displaced = RemoveBackup(target, backup, writtenSha256, guard, leftovers);
            }

            return;
        }

        if (!File.Exists(backup))
        {
            // Not expected from ReplaceFile's documented error states when a backup name is given.
            throw new DocumentSaveException(
                SaveFailureReason.IoError, target, $"Replacing '{target}' failed and the file is missing: {replaceError.Message}", replaceError);
        }

        try
        {
            ExclusiveMove.MoveFile(backup, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new DocumentSaveException(
                SaveFailureReason.OriginalInBackup,
                target,
                $"Replacing '{target}' failed and the original could not be moved back; it is at '{backup}'.",
                ex,
                backup);
        }
    }

    private static SaveMethod WriteInPlace(string target, ReadOnlySpan<byte> bytes, SaveGuard? guard, List<string> leftovers, CancellationToken cancellationToken)
    {
        FileStream stream;
        try
        {
            stream = new FileStream(target, FileMode.Open, FileAccess.ReadWrite, SharedFile.Sharing, bufferSize: 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw Map(ex, target, "Could not open the file for writing");
        }

        using (stream)
        {
            var original = new byte[stream.Length];
            stream.ReadExactly(original);
            if (guard is not null && !guard.Expects(ContentHash.Compute(original)) && !bytes.SequenceEqual(original))
            {
                throw ChangedOnDisk(target);
            }

            string backup = WriteFlushed(target, "folio-bak", original, leftovers, "Could not create a backup copy before writing in place");
            if (cancellationToken.IsCancellationRequested)
            {
                AtomicFile.TryDelete(backup, leftovers);
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (guard is not null)
            {
                // Writing the backup took a while (flushed, maybe on a share): look again right before overwriting.
                guard.BeforeCommit?.Invoke();
                if (!StillHolds(stream, original))
                {
                    AtomicFile.TryDelete(backup, leftovers);
                    throw ChangedOnDisk(target);
                }
            }

            try
            {
                OverwriteAndFlush(stream, bytes);
            }
            catch (Exception writeError) when (writeError is IOException or UnauthorizedAccessException)
            {
                try
                {
                    OverwriteAndFlush(stream, original);
                }
                catch (Exception restoreError) when (restoreError is IOException or UnauthorizedAccessException)
                {
                    throw new DocumentSaveException(
                        SaveFailureReason.OriginalInBackup,
                        target,
                        $"Writing '{target}' failed and restoring it also failed ({restoreError.Message}); the original is at '{backup}'.",
                        writeError,
                        backup);
                }

                AtomicFile.TryDelete(backup, leftovers);
                throw Map(writeError, target, "Writing failed; the original content was restored");
            }

            AtomicFile.TryDelete(backup, leftovers);
        }

        return SaveMethod.InPlace;
    }

    /// <summary>True when the open file still holds exactly <paramref name="content"/>. A read error counts as different.</summary>
    private static bool StillHolds(FileStream stream, byte[] content)
    {
        try
        {
            if (stream.Length != content.Length)
            {
                return false;
            }

            var now = new byte[content.Length];
            stream.Position = 0;
            return stream.ReadAtLeast(now, now.Length, throwOnEndOfStream: false) == now.Length && now.AsSpan().SequenceEqual(content);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static DocumentSaveException ChangedOnDisk(string target) => new(
        SaveFailureReason.ChangedOnDisk, target, $"Another program changed '{target}' while it was being saved. Its version is still there; nothing was overwritten.");

    private static void OverwriteAndFlush(FileStream stream, ReadOnlySpan<byte> bytes)
    {
        stream.Position = 0;
        stream.Write(bytes);
        stream.SetLength(bytes.Length);
        stream.Flush(flushToDisk: true);
    }

    private static string WriteTempFile(string target, ReadOnlySpan<byte> bytes, List<string> leftovers, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return WriteFlushed(target, "folio-tmp", bytes, leftovers, "Could not create a temporary file next to it");
    }

    private static string WriteFlushed(string target, string suffix, ReadOnlySpan<byte> bytes, List<string> leftovers, string failureMessage)
    {
        string path = SiblingName(target, suffix);
        try
        {
            // As private as the file itself: both hold its text beside it for a moment.
            AtomicFile.CreateFlushed(path, bytes, leftovers, permissionsOf: target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw Map(ex, target, failureMessage);
        }

        return path;
    }

    private static string SiblingName(string target, string suffix)
    {
        string directory = Path.GetDirectoryName(target)!;
        string random = Guid.NewGuid().ToString("N")[..12];
        return Path.Combine(directory, $".~{Path.GetFileName(target)}.{random}.{suffix}");
    }

    private static DocumentSaveException Map(Exception ex, string target, string what)
    {
        SaveFailureReason reason = ex switch
        {
            UnauthorizedAccessException => SaveFailureReason.AccessDenied,
            IOException io when FileErrors.IsHeldByAnother(io) => SaveFailureReason.SharingViolation,
            _ => SaveFailureReason.IoError,
        };
        return new DocumentSaveException(reason, target, $"{what}: '{target}'. {ex.Message}", ex);
    }
}
