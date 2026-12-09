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
/// it over the target with a backup name, which keeps creation time, ACLs and other metadata.
/// If the replace fails, the original is put back if needed and an in-place write is tried.</item>
/// <item>In-place writes first copy the original to a flushed backup file, restore from memory if
/// the write fails, and keep the backup only if the restore fails too.</item>
/// </list>
/// Temp and backup files are named <c>.~&lt;name&gt;.&lt;random&gt;.folio-tmp|folio-bak</c> beside the target.
/// </remarks>
internal static class AtomicWriter
{
    private const int ErrorSharingViolation = 32;
    private const int ErrorLockViolation = 33;

    public static WriteResult Write(string fullPath, EncodedDocument encoded, bool overwrite, CancellationToken cancellationToken)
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

            if (File.GetAttributes(target).HasFlag(FileAttributes.ReadOnly))
            {
                throw new DocumentSaveException(
                    SaveFailureReason.TargetReadOnly, target, $"'{target}' is read-only. Clear the read-only attribute or use Save As.");
            }

            method = FileLinks.GetLinkCount(target) > 1
                ? WriteInPlace(target, bytes, leftovers, cancellationToken)
                : ReplaceOrFallBack(target, bytes, leftovers, cancellationToken);
        }

        var disk = new DiskState(fullPath, encoded.Sha256, bytes.Length, File.GetLastWriteTimeUtc(target));
        return new WriteResult(disk, method, leftovers);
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
            File.Move(temp, target, overwrite: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDelete(temp, leftovers);
            if (File.Exists(target))
            {
                throw new DocumentSaveException(SaveFailureReason.TargetExists, target, $"'{target}' appeared while saving; it was not overwritten.", ex);
            }

            throw Map(ex, target, "Could not create the file");
        }

        return SaveMethod.CreatedNew;
    }

    private static SaveMethod ReplaceOrFallBack(string target, ReadOnlySpan<byte> bytes, List<string> leftovers, CancellationToken cancellationToken)
    {
        string temp = WriteTempFile(target, bytes, leftovers, cancellationToken);
        if (cancellationToken.IsCancellationRequested)
        {
            TryDelete(temp, leftovers);
            cancellationToken.ThrowIfCancellationRequested();
        }

        string backup = SiblingName(target, "folio-bak");
        try
        {
            // ignoreMetadataErrors: false. If ACLs cannot be carried over, prefer the in-place write
            // (which keeps them by construction) over silently changing the file's security.
            File.Replace(temp, target, backup, ignoreMetadataErrors: false);
        }
        catch (Exception replaceError) when (replaceError is IOException or UnauthorizedAccessException)
        {
            RestoreAfterFailedReplace(target, backup, replaceError);
            TryDelete(temp, leftovers);
            try
            {
                return WriteInPlace(target, bytes, leftovers, CancellationToken.None);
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

        TryDelete(backup, leftovers);
        return SaveMethod.Replaced;
    }

    /// <summary>
    /// ReplaceFile can leave the original under the backup name (ERROR_UNABLE_TO_MOVE_REPLACEMENT_2).
    /// Put it back. If the original is still in place, any backup is a stray and is removed.
    /// </summary>
    private static void RestoreAfterFailedReplace(string target, string backup, Exception replaceError)
    {
        if (File.Exists(target))
        {
            TryDelete(backup, null);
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
            File.Move(backup, target, overwrite: false);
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

    private static SaveMethod WriteInPlace(string target, ReadOnlySpan<byte> bytes, List<string> leftovers, CancellationToken cancellationToken)
    {
        FileStream stream;
        try
        {
            stream = new FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw Map(ex, target, "Could not open the file for writing");
        }

        using (stream)
        {
            var original = new byte[stream.Length];
            stream.ReadExactly(original);
            string backup = WriteFlushed(target, "folio-bak", original, leftovers, "Could not create a backup copy before writing in place");
            if (cancellationToken.IsCancellationRequested)
            {
                TryDelete(backup, leftovers);
                cancellationToken.ThrowIfCancellationRequested();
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

                TryDelete(backup, leftovers);
                throw Map(writeError, target, "Writing failed; the original content was restored");
            }

            TryDelete(backup, leftovers);
        }

        return SaveMethod.InPlace;
    }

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
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 0);
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDelete(path, leftovers);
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

    private static void TryDelete(string path, List<string>? leftovers)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            leftovers?.Add(path);
        }
    }

    private static DocumentSaveException Map(Exception ex, string target, string what)
    {
        SaveFailureReason reason = ex switch
        {
            UnauthorizedAccessException => SaveFailureReason.AccessDenied,
            IOException io when (io.HResult & 0xFFFF) is ErrorSharingViolation or ErrorLockViolation => SaveFailureReason.SharingViolation,
            _ => SaveFailureReason.IoError,
        };
        return new DocumentSaveException(reason, target, $"{what}: '{target}'. {ex.Message}", ex);
    }
}
