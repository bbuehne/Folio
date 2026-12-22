using System.Security.Cryptography;
using Folio.Core.IO;
using Folio.Core.Text;
using Microsoft.Win32.SafeHandles;

namespace Folio.Core.Watching;

/// <summary>What a stat of a path found. Symbolic links are followed to their final target.</summary>
/// <param name="Exists">The path exists. False both for <see cref="Missing"/> and for <see cref="Unknown"/>.</param>
/// <param name="IsDirectory">The path is a folder.</param>
/// <param name="Length">The file's length (0 for a folder or when it does not exist).</param>
/// <param name="LastWriteTimeUtc">The last write time.</param>
/// <param name="Indeterminate">
/// The stat failed for a reason other than "not found" (access denied, a delete-pending name while another program renames
/// over it, a dropped share), so whether the path exists is not known. Callers must not treat this as missing: it neither
/// starts nor confirms a deletion; they look again later (ADR 0340, amendment folio-dhs).
/// </param>
/// <param name="LeadsElsewhere">The path is a link to another place that was not followed (<see cref="IFileSystemAccess.StatEntry"/>).</param>
internal readonly record struct FileStat(bool Exists, bool IsDirectory, long Length, DateTime LastWriteTimeUtc, bool Indeterminate = false, bool LeadsElsewhere = false)
{
    /// <summary>The path, or a folder on the way to it, was not found (or a link's final target was not found).</summary>
    public static readonly FileStat Missing = new(false, false, 0, default);

    /// <summary>The stat failed for another reason: whether the path exists is not known.</summary>
    public static readonly FileStat Unknown = new(false, false, 0, default, Indeterminate: true);

    /// <summary>Known to be absent: not found, as opposed to <see cref="Unknown"/>.</summary>
    public bool IsMissing => !Exists && !Indeterminate;
}

/// <summary>An entry found while enumerating a watched folder.</summary>
internal readonly record struct TreeEntry(string FullPath, FileStat Stat);

/// <summary>What enumerating a watched tree found (ADR 0340, amendment folio-pfn).</summary>
/// <param name="Entries">Every file and folder that was listed.</param>
/// <param name="Unlisted">
/// Folders (the root or below it) that could not be listed for a reason other than "not found": access denied, a sharing or
/// device error, a folder being replaced. Their contents are not known, so callers must keep what they knew of them, never
/// read the absence of entries as deletions, and list them again later. A folder that failed to list and is not found on its
/// own stat is gone: it is in neither list (for the root, the listing is empty).
/// </param>
internal sealed record TreeListing(IReadOnlyList<TreeEntry> Entries, IReadOnlyList<string> Unlisted)
{
    /// <summary>Nothing listed and nothing unknown: the root is not there.</summary>
    public static TreeListing Empty { get; } = new([], []);
}

internal enum ReadStatus
{
    Ok = 0,
    NotFound,

    /// <summary>Another process holds the file in a way that denies reading (ERROR_SHARING_VIOLATION / LOCK_VIOLATION).</summary>
    SharingViolation,

    /// <summary>Any other failure (access denied, device error). Retried like a sharing violation.</summary>
    Failed,
}

/// <summary>What a probe read found, before the engine hashes it (folio-a0n.5, ADR 0846 addendum).</summary>
/// <param name="Length">Size in bytes that was read.</param>
/// <param name="LastWriteTimeUtc">Last write time seen through the read's handle.</param>
/// <param name="Bytes">
/// The whole content, for files up to the content limit. The engine hashes exactly these bytes (<see cref="ProbeHasher"/>) and
/// hands the same memory to the event; nobody writes to it afterwards.
/// </param>
/// <param name="StreamedSha256">
/// For files above the content limit (no <paramref name="Bytes"/>): the SHA-256 computed while streaming them. Null otherwise.
/// </param>
internal sealed record ReadContent(long Length, DateTime LastWriteTimeUtc, ReadOnlyMemory<byte>? Bytes, string? StreamedSha256);

/// <summary>Result of reading a whole file for a probe.</summary>
/// <param name="Status">Whether the read worked.</param>
/// <param name="Content">The content when <see cref="ReadStatus.Ok"/> (not yet hashed unless it was streamed).</param>
/// <param name="Error">The error message otherwise.</param>
/// <param name="Changing">
/// The file's size or last write time moved while it was read (seen through the read's own handle, so no extra open is
/// needed): the content may be a torn mix of two versions and the probe looks again once the file is quiet.
/// </param>
internal sealed record FileReadResult(ReadStatus Status, ReadContent? Content, string? Error, bool Changing = false)
{
    public static FileReadResult NotFound { get; } = new(ReadStatus.NotFound, null, null);
}

/// <summary>
/// The file system as the monitor sees it. The real implementation reads with <see cref="SharedFile.Sharing"/> and never
/// holds a handle past the call (ADR 0031, 0051); tests substitute an in-memory one so every ordering is reproducible.
/// Every call that touches a file opens it (a stat by path for microseconds, a read for as long as the read takes), and while
/// it is open another program's replace-rename of that file fails on Windows; the monitor keeps these calls rare (ADR 0375).
/// </summary>
internal interface IFileSystemAccess
{
    /// <summary>
    /// Stats the path. Returns <see cref="FileStat.Missing"/> only when it is not found (the file, a folder on the way to it,
    /// or a link's final target); any other failure is <see cref="FileStat.Unknown"/>. Never throws for I/O conditions.
    /// </summary>
    FileStat Stat(string path);

    /// <summary>
    /// As <see cref="Stat"/>, for an entry of a watched folder: a link to another place (<see cref="PathPolicy.PlaceOf"/>) is stat'ed
    /// itself, as a listing of the folder does, and not followed. Following it could wait for a share that does not answer (folio-5xd.3).
    /// </summary>
    FileStat StatEntry(string path) => Stat(path);

    /// <summary>
    /// Reads the whole file, holding it open only for the read itself and reporting whether it changed meanwhile
    /// (<see cref="FileReadResult.Changing"/>). Files up to <paramref name="maxContentBytes"/> come back as bytes, not hashed:
    /// the engine hashes them (<see cref="ProbeHasher"/>, folio-a0n.5); larger ones are hashed while streaming and come back
    /// without bytes. Never throws for I/O conditions; reports them in the status.
    /// </summary>
    FileReadResult Read(string path, long maxContentBytes, long sizeHint, CancellationToken cancellationToken);

    /// <summary>
    /// Every file and folder below <paramref name="root"/>, skipping (and not descending into) excluded paths, plus the folders
    /// that could not be listed (<see cref="TreeListing.Unlisted"/>). Never throws for I/O conditions.
    /// </summary>
    TreeListing EnumerateTree(string root, Func<string, bool> exclude, CancellationToken cancellationToken) =>
        EnumerateTree(root, exclude, recursive: true, cancellationToken);

    /// <summary>
    /// As above; with <paramref name="recursive"/> false only the root itself is listed (its direct children, folders included,
    /// are entries; nothing inside them is opened): a children-only watch of a huge folder costs one listing (folio-y2u.10).
    /// </summary>
    TreeListing EnumerateTree(string root, Func<string, bool> exclude, bool recursive, CancellationToken cancellationToken) =>
        EnumerateTree(root, exclude, static _ => false, recursive, cancellationToken);

    /// <summary>
    /// As above, and a folder for which <paramref name="doNotDescend"/> is true is an entry of the listing but is not opened
    /// (folio-844): the workspace watch knows that node_modules, .git, bin and obj are there without listing what is inside.
    /// </summary>
    TreeListing EnumerateTree(string root, Func<string, bool> exclude, Func<string, bool> doNotDescend, bool recursive, CancellationToken cancellationToken);

    /// <summary>True for paths where change notifications are not trusted and polling is the only mechanism (ADR 0342).</summary>
    bool IsPollOnly(string path);

    /// <summary>The folder holding the file's final target when the path is a symbolic link, else null.</summary>
    string? LinkTargetDirectory(string path);

    /// <summary>
    /// Where <paramref name="path"/> leads when a link or junction on the way (the last name included) takes it to another place
    /// (<see cref="PathPolicy.PlaceOf"/>), else null. Only reads the links: it never opens anything on the other place (folio-5xd.3).
    /// </summary>
    string? LeavesPlace(string path) => null;
}

/// <summary>The real file system.</summary>
internal sealed class PhysicalFileSystemAccess : IFileSystemAccess
{
    private const int ErrorSharingViolation = 32;
    private const int ErrorLockViolation = 33;
    private const int ChunkBytes = 1024 * 1024;

    public static PhysicalFileSystemAccess Instance { get; } = new();

    public FileStat Stat(string path) => Stat(path, followElsewhere: true);

    public FileStat StatEntry(string path) => Stat(path, followElsewhere: false);

    public string? LeavesPlace(string path) => LinkPlaces.Leaves(path, LinkTarget);

    // Reads the link itself, never what it points to. Null when it is no link, not there, or cannot be read.
    private static string? LinkTarget(string path)
    {
        try
        {
            return new FileInfo(path).LinkTarget;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private FileStat Stat(string path, bool followElsewhere)
    {
        try
        {
            FileSystemInfo info = new FileInfo(path);
            if (!info.Exists)
            {
                var dir = new DirectoryInfo(path);
                if (!dir.Exists)
                {
                    return WhyAbsent(path);
                }

                info = dir;
            }

            if (info.LinkTarget is not null)
            {
                if (!followElsewhere && LeavesPlace(path) is not null)
                {
                    return new FileStat(true, info is DirectoryInfo, 0, info.LastWriteTimeUtc, LeadsElsewhere: true);
                }

                FileSystemInfo? final = info.ResolveLinkTarget(returnFinalTarget: true);
                if (final is null)
                {
                    return FileStat.Unknown; // The link changed between the two calls: look again.
                }

                if (!final.Exists)
                {
                    return WhyAbsent(final.FullName);
                }

                info = final;
            }

            return info is FileInfo file
                ? new FileStat(true, false, file.Length, file.LastWriteTimeUtc)
                : new FileStat(true, true, 0, info.LastWriteTimeUtc);
        }
        catch (Exception ex) when (IsNotFound(ex))
        {
            return FileStat.Missing; // For example a link whose chain breaks while it is resolved.
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            return FileStat.Missing; // A path that is not valid can never exist.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Access denied, a delete-pending name during another program's replace-rename, an unreachable share: not known
            // to be gone. The engine re-probes it like an unreadable file instead of starting a deletion (folio-dhs).
            return FileStat.Unknown;
        }
    }

    /// <summary>
    /// <see cref="FileSystemInfo.Exists"/> is false for any error, not only for "not found". Asks again in a way that tells
    /// the two apart: <see cref="File.GetAttributes(string)"/> throws a not-found exception only when the path or a folder on
    /// the way to it does not exist.
    /// </summary>
    private static FileStat WhyAbsent(string path)
    {
        try
        {
            _ = File.GetAttributes(path);
            return FileStat.Unknown; // It is there now: it changed while it was stat'ed. Look again.
        }
        catch (Exception ex) when (IsNotFound(ex))
        {
            return FileStat.Missing;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return FileStat.Unknown;
        }
    }

    // DriveNotFoundException derives from IOException: a drive letter that does not exist is a folder on the way that is not found.
    private static bool IsNotFound(Exception ex) => ex is FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException;

    public FileReadResult Read(string path, long maxContentBytes, long sizeHint, CancellationToken cancellationToken)
    {
        try
        {
            // The handle is open only for the read itself: one open, length and time, the read (one call for the content and
            // one that confirms the end on a local file), length and time again, close. Hashing happens after the close (in the
            // engine, which hashes only what it cannot prove it hashed before, folio-a0n.5),
            // because any open handle makes another program's replace-rename of this file fail (folio-53e, ADR 0375).
            // The buffer is allocated and faulted in before the open when the size is likely the last known one (for 10 MB that
            // is milliseconds that would otherwise be spent with the file open).
            long limit = maxContentBytes < long.MaxValue ? maxContentBytes + 1 : long.MaxValue;
            byte[]? prepared = sizeHint > 0 && sizeHint <= maxContentBytes ? SharedFile.Prepare(sizeHint, limit) : null;
            byte[] buffer;
            int count;
            long length;
            bool changing;
            DateTime lastWrite;
            using (SafeFileHandle handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, SharedFile.Sharing))
            {
                length = RandomAccess.GetLength(handle);
                if (length > maxContentBytes)
                {
                    return ReadLarge(handle, length, cancellationToken);
                }

                DateTime before = File.GetLastWriteTimeUtc(handle);
                buffer = SharedFile.ReadFromStart(handle, length, limit, prepared, out count);
                lastWrite = File.GetLastWriteTimeUtc(handle);
                changing = count != length || lastWrite != before || RandomAccess.GetLength(handle) != length;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (buffer.Length > count + (count / 4) + 8192)
            {
                buffer = SharedFile.Exact(buffer, count); // The file shrank a lot: do not keep the larger buffer alive in the event.
            }

            ReadOnlyMemory<byte> bytes = buffer.AsMemory(0, count);
            if (count > maxContentBytes)
            {
                // It grew past the limit while it was read: reported without bytes, hashed here; it is "changing", so the probe
                // looks again.
                return new FileReadResult(ReadStatus.Ok, new ReadContent(count, lastWrite, null, ContentHash.Compute(bytes.Span)), null, changing);
            }

            return new FileReadResult(ReadStatus.Ok, new ReadContent(count, lastWrite, bytes, null), null, changing);
        }
        catch (FileNotFoundException)
        {
            return FileReadResult.NotFound;
        }
        catch (DirectoryNotFoundException)
        {
            return FileReadResult.NotFound;
        }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) is ErrorSharingViolation or ErrorLockViolation)
        {
            return new FileReadResult(ReadStatus.SharingViolation, null, ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new FileReadResult(ReadStatus.Failed, null, ex.Message);
        }
    }

    /// <summary>
    /// Files above the content limit are hashed while streaming, so the handle stays open for the whole hash (seconds for a
    /// file of hundreds of megabytes). Such files are rare and are probed only on a confirmed change.
    /// </summary>
    private static FileReadResult ReadLarge(SafeFileHandle handle, long length, CancellationToken cancellationToken)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        DateTime before = File.GetLastWriteTimeUtc(handle);
        var buffer = new byte[ChunkBytes];
        long total = 0;
        int read;
        while ((read = RandomAccess.Read(handle, buffer, total)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            sha.AppendData(buffer, 0, read);
            total += read;
        }

        DateTime time = File.GetLastWriteTimeUtc(handle);
        bool changing = total != length || time != before;
        return new FileReadResult(ReadStatus.Ok, new ReadContent(total, time, null, Convert.ToHexStringLower(sha.GetHashAndReset())), null, changing);
    }

    public TreeListing EnumerateTree(string root, Func<string, bool> exclude, Func<string, bool> doNotDescend, bool recursive, CancellationToken cancellationToken)
    {
        var result = new List<TreeEntry>();
        var unlisted = new List<string>();
        HashSet<string>? gone = null;
        var pending = new Stack<string>();
        pending.Push(root);

        // IgnoreInaccessible must be false: when it is true, a folder that cannot be opened (access denied) is listed as
        // empty instead of throwing, and its whole subtree would look deleted (folio-pfn). Listing does not open the entries,
        // so the only failures left are the folder's own.
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = false,
            AttributesToSkip = 0,
            ReturnSpecialDirectories = false,
        };
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string directory = pending.Pop();
            IEnumerable<FileSystemInfo> entries;
            try
            {
                entries = new DirectoryInfo(directory).EnumerateFileSystemInfos("*", options).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                // A failed listing says nothing about what is inside. Only a folder that is not found on its own stat is gone
                // (it was deleted or renamed after its parent was listed); anything else is unknown and is listed again later.
                if (Stat(directory).IsMissing)
                {
                    if (string.Equals(directory, root, StringComparison.Ordinal))
                    {
                        return TreeListing.Empty;
                    }

                    (gone ??= new HashSet<string>(PathPolicy.Comparer)).Add(directory);
                }
                else
                {
                    unlisted.Add(directory);
                }

                continue;
            }

            foreach (FileSystemInfo info in entries)
            {
                if (exclude(info.FullName))
                {
                    continue;
                }

                bool isDirectory = info is DirectoryInfo;
                FileStat stat = isDirectory
                    ? new FileStat(true, true, 0, info.LastWriteTimeUtc)
                    : new FileStat(true, false, ((FileInfo)info).Length, info.LastWriteTimeUtc);
                result.Add(new TreeEntry(info.FullName, stat));

                // Do not follow directory links/junctions: they can loop and may leave the workspace.
                if (recursive && isDirectory && info.LinkTarget is null && !doNotDescend(info.FullName))
                {
                    pending.Push(info.FullName);
                }
            }
        }

        if (gone is not null)
        {
            result.RemoveAll(e => gone.Contains(e.FullPath));
        }

        return new TreeListing(result, unlisted);
    }

    public bool IsPollOnly(string path) => PathPolicy.IsPollOnly(path);

    public string? LinkTargetDirectory(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.LinkTarget is null)
            {
                return null;
            }

            FileSystemInfo? final = info.ResolveLinkTarget(returnFinalTarget: true);
            return final is null ? null : Path.GetDirectoryName(final.FullName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
