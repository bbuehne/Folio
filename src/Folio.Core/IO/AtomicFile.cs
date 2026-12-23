using System.Runtime.Versioning;

namespace Folio.Core.IO;

/// <summary>
/// The shared building blocks of Folio's atomic file writes: a flushed temp file beside the target, then
/// <c>File.Replace</c> (or a non-overwriting <c>File.Move</c> when the target is missing), with the temp file
/// removed on every path. Readers see the old file or the new one, never a partial one.
/// </summary>
/// <remarks>
/// Each store layers its own policy on top: settings veto the commit when the file changed under them,
/// recent files are last-writer-wins, and documents use the richer ADR 0031 strategy (links, read-only,
/// backup and in-place fallback) built from <see cref="CreateFlushed"/> and <see cref="TryDelete"/>.
/// </remarks>
internal static class AtomicFile
{
    private const int MaxRaceRetries = 2;

    /// <summary>Attempts of <see cref="RetryTransient"/> in all (pauses of 50 ms, then 100 ms: about 0.15 s).</summary>
    internal const int TransientAttempts = 3;

    /// <summary>
    /// Atomically replaces the contents of <paramref name="path"/> with <paramref name="bytes"/>. The folder must exist.
    /// The replace is retried (<see cref="RetryTransient"/>) while another process briefly holds the target, typically an
    /// antivirus or indexer opening a file that was just written.
    /// </summary>
    /// <param name="path">The target file; it is created when missing.</param>
    /// <param name="bytes">The new content.</param>
    /// <param name="beforeCommit">
    /// Called after the temp file is written and flushed, just before it replaces the target. Return false to
    /// abandon the write: the target is untouched and the temp file is removed.
    /// </param>
    /// <param name="transientPause">Waits between attempts of the replace; <see cref="Thread.Sleep(TimeSpan)"/> when null (tests pass their own).</param>
    /// <returns>True when the target now holds <paramref name="bytes"/>; false when <paramref name="beforeCommit"/> vetoed.</returns>
    /// <exception cref="IOException">The write or replace failed; the target is unchanged and the temp file is removed.</exception>
    /// <exception cref="UnauthorizedAccessException">Access was denied; the target is unchanged and the temp file is removed.</exception>
    public static bool WriteAllBytes(string path, ReadOnlySpan<byte> bytes, Func<bool>? beforeCommit = null, Action<TimeSpan>? transientPause = null)
    {
        string directory = Path.GetDirectoryName(path)!;
        string temp = Path.Combine(directory, $"{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            CreateFlushed(temp, bytes, permissionsOf: path);
            if (beforeCommit is not null && !beforeCommit())
            {
                return false;
            }

            RetryTransient(() => Commit(temp, path), transientPause);
            return true;
        }
        finally
        {
            TryDelete(temp);
        }
    }

    /// <summary>
    /// Creates a new file (failing if it exists, with no sharing while open) holding <paramref name="bytes"/>,
    /// flushed to disk. If writing fails the partial file is removed; a removal that fails too is added to
    /// <paramref name="leftovers"/> when given.
    /// </summary>
    /// <param name="path">The file to create.</param>
    /// <param name="bytes">Its content.</param>
    /// <param name="leftovers">Collects a partial file that could not be removed.</param>
    /// <param name="permissionsOf">
    /// Not on Windows (a new file takes the folder's ACL there): the file whose permissions limit the new one from the start, so a
    /// copy of a private file is never readable by others. Ignored when it does not exist.
    /// </param>
    public static void CreateFlushed(string path, ReadOnlySpan<byte> bytes, ICollection<string>? leftovers = null, string? permissionsOf = null)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, BufferSize = 0 };
        if (!OperatingSystem.IsWindows() && permissionsOf is not null && TryGetPermissions(permissionsOf) is { } mode)
        {
            options.UnixCreateMode = mode | UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        // Creation is outside the try so a pre-existing file (CreateNew fails) is never deleted.
        using var stream = new FileStream(path, options);
        try
        {
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            stream.Dispose();
            TryDelete(path, leftovers);
            throw;
        }
    }

    /// <summary>The read, write and execute permissions of a file, or null when it does not exist (any more).</summary>
    [UnsupportedOSPlatform("windows")]
    private static UnixFileMode? TryGetPermissions(string path)
    {
        const UnixFileMode Permissions = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
            | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;
        try
        {
            return File.GetUnixFileMode(path) & Permissions;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Deletes a file, ignoring a missing file and I/O or access failures. A file that could not be deleted is
    /// added to <paramref name="leftovers"/> when given. Returns true when the file is gone.
    /// </summary>
    public static bool TryDelete(string path, ICollection<string>? leftovers = null)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            leftovers?.Add(path);
            return false;
        }
    }

    /// <summary>
    /// Runs a replace or rename of a file Folio just wrote (or a read, <see cref="SharedFile.ReadAllBytesRetrying"/>), retrying it (<see cref="TransientAttempts"/> attempts, about 0.15 s
    /// in all) while another process briefly holds the file: an antivirus or indexer that opens a new file without sharing
    /// delete makes <c>File.Replace</c> fail with a sharing or lock violation, "unable to remove the file to be replaced", or
    /// access denied (folio-2jq). Each failed attempt leaves both files as they were. Any other failure, or the last one, is
    /// thrown.
    /// </summary>
    /// <param name="action">The replace or rename.</param>
    /// <param name="pause">Waits between attempts; <see cref="Thread.Sleep(TimeSpan)"/> when null.</param>
    internal static void RetryTransient(Action action, Action<TimeSpan>? pause = null)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception ex) when (attempt < TransientAttempts && IsTransientHold(ex))
            {
                (pause ?? Thread.Sleep)(TimeSpan.FromMilliseconds(50 * attempt));
            }
        }
    }

    /// <summary>A failure that another process holding the file for a moment explains (see <see cref="RetryTransient"/>).</summary>
    internal static bool IsTransientHold(Exception ex) =>
        ex is UnauthorizedAccessException
        || (ex is IOException io and not FileNotFoundException and not DirectoryNotFoundException
            && (FileErrors.IsHeldByAnother(io) || (OperatingSystem.IsWindows() && (io.HResult & 0xFFFF) == 1175 /* unable to remove replaced */)));

    /// <summary>
    /// Moves <paramref name="temp"/> over <paramref name="target"/>. Another process may create or delete the
    /// target between the existence check and the move, so each of those races is retried as the other operation.
    /// </summary>
    private static void Commit(string temp, string target)
    {
        for (int attempt = 0; ; attempt++)
        {
            bool existed = File.Exists(target);
            try
            {
                if (existed)
                {
                    if (MacFileSystem.IsSupported)
                    {
                        // File.Replace is a plain rename there and would drop them.
                        MacFileSystem.CarryMetadata(target, temp, requireSameOwner: false);
                    }

                    File.Replace(temp, target, destinationBackupFileName: null);
                }
                else
                {
                    ExclusiveMove.MoveFile(temp, target);
                }

                return;
            }
            catch (FileNotFoundException) when (existed && attempt < MaxRaceRetries)
            {
                // Deleted between the check and the replace; retry as a plain move.
            }
            catch (IOException) when (!existed && attempt < MaxRaceRetries && File.Exists(target))
            {
                // Created in the meantime; retry as a replace.
            }
        }
    }
}
