using System.Security.Cryptography;
using Folio.Core.IO;
using Folio.Core.Text;

namespace Folio.Core.Watching;

/// <summary>What a stat of a path found. Symbolic links are followed to their final target.</summary>
internal readonly record struct FileStat(bool Exists, bool IsDirectory, long Length, DateTime LastWriteTimeUtc)
{
    public static readonly FileStat Missing = new(false, false, 0, default);
}

/// <summary>An entry found while enumerating a watched folder.</summary>
internal readonly record struct TreeEntry(string FullPath, FileStat Stat);

internal enum ReadStatus
{
    Ok = 0,
    NotFound,

    /// <summary>Another process holds the file in a way that denies reading (ERROR_SHARING_VIOLATION / LOCK_VIOLATION).</summary>
    SharingViolation,

    /// <summary>Any other failure (access denied, device error). Retried like a sharing violation.</summary>
    Failed,
}

/// <summary>Result of reading a whole file for a probe.</summary>
internal sealed record FileReadResult(ReadStatus Status, FileContentSnapshot? Content, string? Error)
{
    public static FileReadResult NotFound { get; } = new(ReadStatus.NotFound, null, null);
}

/// <summary>
/// The file system as the monitor sees it. The real implementation reads with <see cref="SharedFile.Sharing"/> and never
/// holds a handle past the call (ADR 0031, 0051); tests substitute an in-memory one so every ordering is reproducible.
/// </summary>
internal interface IFileSystemAccess
{
    FileStat Stat(string path);

    /// <summary>Reads and hashes the whole file. Never throws for I/O conditions; reports them in the status.</summary>
    FileReadResult Read(string path, long maxContentBytes, CancellationToken cancellationToken);

    /// <summary>Every file and folder below <paramref name="root"/>, skipping (and not descending into) excluded paths.</summary>
    IReadOnlyList<TreeEntry> EnumerateTree(string root, Func<string, bool> exclude, CancellationToken cancellationToken);

    /// <summary>True for paths where change notifications are not trusted and polling is the only mechanism (ADR 0342).</summary>
    bool IsPollOnly(string path);

    /// <summary>The folder holding the file's final target when the path is a symbolic link, else null.</summary>
    string? LinkTargetDirectory(string path);
}

/// <summary>The real file system.</summary>
internal sealed class PhysicalFileSystemAccess : IFileSystemAccess
{
    private const int ErrorSharingViolation = 32;
    private const int ErrorLockViolation = 33;
    private const int ChunkBytes = 1024 * 1024;

    public static PhysicalFileSystemAccess Instance { get; } = new();

    public FileStat Stat(string path)
    {
        try
        {
            FileSystemInfo info = new FileInfo(path);
            if (!info.Exists)
            {
                var dir = new DirectoryInfo(path);
                if (!dir.Exists)
                {
                    return FileStat.Missing;
                }

                info = dir;
            }

            if (info.LinkTarget is not null)
            {
                FileSystemInfo? final = info.ResolveLinkTarget(returnFinalTarget: true);
                if (final is null || !final.Exists)
                {
                    return FileStat.Missing;
                }

                info = final;
            }

            return info is FileInfo file
                ? new FileStat(true, false, file.Length, file.LastWriteTimeUtc)
                : new FileStat(true, true, 0, info.LastWriteTimeUtc);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // An unreachable share or a path that vanished half way: report missing; the next poll looks again.
            return FileStat.Missing;
        }
    }

    public FileReadResult Read(string path, long maxContentBytes, CancellationToken cancellationToken)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, SharedFile.Sharing, bufferSize: 0, FileOptions.SequentialScan);
            long expected = stream.Length;
            if (expected > maxContentBytes)
            {
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[ChunkBytes];
                long total = 0;
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    sha.AppendData(buffer, 0, read);
                    total += read;
                }

                DateTime time = File.GetLastWriteTimeUtc(stream.SafeFileHandle);
                return new FileReadResult(ReadStatus.Ok, new FileContentSnapshot(Convert.ToHexStringLower(sha.GetHashAndReset()), total, time, null), null);
            }

            using var memory = new MemoryStream(expected > 0 ? (int)expected : 0);
            var chunk = new byte[(int)Math.Clamp(expected, 4096, ChunkBytes)];
            int n;
            while ((n = stream.Read(chunk, 0, chunk.Length)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                memory.Write(chunk, 0, n);
            }

            DateTime lastWrite = File.GetLastWriteTimeUtc(stream.SafeFileHandle);
            byte[] bytes = memory.ToArray();
            return new FileReadResult(ReadStatus.Ok, new FileContentSnapshot(ContentHash.Compute(bytes), bytes.LongLength, lastWrite, bytes), null);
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

    public IReadOnlyList<TreeEntry> EnumerateTree(string root, Func<string, bool> exclude, CancellationToken cancellationToken)
    {
        var result = new List<TreeEntry>();
        var pending = new Stack<string>();
        pending.Push(root);
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = true,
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
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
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
                if (isDirectory && info.LinkTarget is null)
                {
                    pending.Push(info.FullName);
                }
            }
        }

        return result;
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
