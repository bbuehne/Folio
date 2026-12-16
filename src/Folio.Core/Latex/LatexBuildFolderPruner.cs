using System.Text.RegularExpressions;
using Folio.Core.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Core.Latex;

/// <summary>Limits for <see cref="LatexBuildFolderPruner"/> (ADR 0829).</summary>
public sealed record LatexBuildPruneOptions
{
    /// <summary>A build folder not used for this long is removed (unless its document is open or a compile holds it).</summary>
    public TimeSpan MaxAge { get; init; } = TimeSpan.FromDays(30);
}

/// <summary>What one prune did. Counts are build folders (direct children of <c>builds</c> with a build-folder name).</summary>
/// <param name="Removed">Folders deleted completely.</param>
/// <param name="KeptRecent">Used within <see cref="LatexBuildPruneOptions.MaxAge"/>.</param>
/// <param name="KeptOpen">Old, but the root document is open in a tab now.</param>
/// <param name="KeptBusy">Old, but its <c>build.lock</c> is held (a compile in this or another Folio process).</param>
/// <param name="Failed">Old and free, but something in it could not be deleted (left for the next start).</param>
/// <param name="Ignored">Entries in <c>builds</c> that are not Folio build folders (other names, files, links): never touched.</param>
public sealed record LatexBuildPruneResult(int Removed, int KeptRecent, int KeptOpen, int KeptBusy, int Failed, int Ignored)
{
    /// <summary>Nothing examined (no builds folder, refused, or cancelled before the first folder).</summary>
    public static LatexBuildPruneResult None { get; } = new(0, 0, 0, 0, 0, 0);
}

/// <summary>
/// Removes LaTeX build folders (<c>Cache\Tectonic\builds\&lt;name&gt;-&lt;hash&gt;</c>, ADR 0202) that were not used for
/// <see cref="LatexBuildPruneOptions.MaxAge"/> (ADR 0829). "Used" is the newest of the <c>last-used</c> stamp the compiler
/// writes on every compile and the write times of everything inside the folder (the <c>build.lock</c> excepted; the folder's
/// own time is ignored because NTFS does not update it for writes below it). A folder whose <c>build.lock</c> is held, or
/// whose root document is open, is kept. Deletes only direct children of <c>builds</c> with a build-folder name, never
/// follows a junction or symbolic link (the link itself is removed), refuses a <c>builds</c> folder that is itself a link,
/// and never touches <c>bin</c> or <c>cache</c>. Partial failures leave the rest and are retried next start; nothing throws.
/// </summary>
public sealed partial class LatexBuildFolderPruner
{
    /// <summary>The per-root lock file the compiler holds during a compile (<see cref="CacheFileLock"/>).</summary>
    public const string LockFileName = "build.lock";

    /// <summary>The stamp file whose write time the compiler sets on every compile.</summary>
    public const string LastUsedFileName = "last-used";

    private static readonly EnumerationOptions Everything = new()
    {
        AttributesToSkip = 0, // hidden and system files are ours too
        IgnoreInaccessible = false,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false,
    };

    private readonly TectonicLayout _layout;
    private readonly Func<IEnumerable<string>> _openBuildDirectories;
    private readonly LatexBuildPruneOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger _log;

    /// <param name="layout">Where the builds folder is.</param>
    /// <param name="openBuildDirectories">
    /// The build folders of documents open now (for example <see cref="LatexBuildService.OpenRootPaths"/> mapped through
    /// <see cref="ILatexCompiler.BuildDirectoryFor"/>). Asked once at the start and again just before each deletion.
    /// </param>
    /// <param name="options">Limits; null for the defaults.</param>
    /// <param name="timeProvider">Clock; null for the system clock.</param>
    /// <param name="loggerFactory">Logging; null for none.</param>
    public LatexBuildFolderPruner(
        TectonicLayout layout,
        Func<IEnumerable<string>>? openBuildDirectories = null,
        LatexBuildPruneOptions? options = null,
        TimeProvider? timeProvider = null,
        ILoggerFactory? loggerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        _layout = layout;
        _openBuildDirectories = openBuildDirectories ?? (() => []);
        _options = options ?? new LatexBuildPruneOptions();
        _time = timeProvider ?? TimeProvider.System;
        _log = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<LatexBuildFolderPruner>();
    }

    /// <summary>
    /// Prunes on the thread pool and returns its task. The task never faults: cancellation (checked between folders) and
    /// unexpected errors are logged and give <see cref="LatexBuildPruneResult.None"/>; folders already removed stay removed.
    /// </summary>
    public Task<LatexBuildPruneResult> StartAsync(CancellationToken cancellationToken) =>
        Task.Run(
            () =>
            {
                try
                {
                    LatexBuildPruneResult result = Prune(cancellationToken);
                    _log.LogInformation(
                        "LaTeX build folders pruned: {Removed} removed, {Recent} recent, {Open} open, {Busy} busy, {Failed} failed, {Ignored} ignored",
                        result.Removed, result.KeptRecent, result.KeptOpen, result.KeptBusy, result.Failed, result.Ignored);
                    return result;
                }
                catch (OperationCanceledException)
                {
                    _log.LogInformation("Pruning LaTeX build folders stopped at exit");
                    return LatexBuildPruneResult.None;
                }
                catch (Exception ex)
                {
                    _log.LogWarning(ex, "Pruning LaTeX build folders failed; they are left as they are");
                    return LatexBuildPruneResult.None;
                }
            },
            CancellationToken.None);

    /// <summary>
    /// Prunes now, on the calling thread. Throws only <see cref="OperationCanceledException"/> (between folders) and for a
    /// failing <c>openBuildDirectories</c> callback; file system problems are counted and logged.
    /// </summary>
    public LatexBuildPruneResult Prune(CancellationToken cancellationToken)
    {
        string builds = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_layout.BuildsDirectory));
        DirectoryInfo buildsInfo = new(builds);
        List<DirectoryInfo> children;
        try
        {
            if (!buildsInfo.Exists)
            {
                return LatexBuildPruneResult.None;
            }

            if (buildsInfo.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                _log.LogWarning("The LaTeX builds folder is a link to another place; it is not pruned");
                return LatexBuildPruneResult.None;
            }

            children = [.. buildsInfo.EnumerateDirectories("*", Everything)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "The LaTeX builds folder could not be listed; it is not pruned");
            return LatexBuildPruneResult.None;
        }

        int removed = 0, recent = 0, open = 0, busy = 0, failed = 0, ignored = 0;
        DateTime now = _time.GetUtcNow().UtcDateTime;
        HashSet<string> openNow = OpenDirectories();
        foreach (DirectoryInfo child in children)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string full = Path.GetFullPath(child.FullName);
            if (!IsBuildFolderName(child.Name)
                || !string.Equals(Path.GetDirectoryName(full), builds, StringComparison.OrdinalIgnoreCase)
                || child.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                ignored++; // not one of ours, or a link someone put here: never followed, never deleted
                continue;
            }

            if (openNow.Contains(full))
            {
                open++;
                continue;
            }

            if (!IsOld(full, now))
            {
                recent++;
                continue;
            }

            switch (TryRemove(full, now))
            {
                case Outcome.Removed:
                    removed++;
                    break;
                case Outcome.Busy:
                    busy++;
                    break;
                case Outcome.Recent:
                    recent++;
                    break;
                case Outcome.Open:
                    open++;
                    break;
                default:
                    failed++;
                    break;
            }
        }

        return new LatexBuildPruneResult(removed, recent, open, busy, failed, ignored);
    }

    /// <summary>True for a name <see cref="TectonicCompiler.BuildDirectoryFor"/> can produce: <c>[stem-]</c> plus 16 lowercase hex digits.</summary>
    internal static bool IsBuildFolderName(string name) => BuildFolderName().IsMatch(name);

    /// <summary>Marks a build folder used now (the compiler calls this while it holds the folder's lock).</summary>
    internal static void TouchLastUsed(string buildDirectory, DateTimeOffset now)
    {
        string stamp = Path.Combine(buildDirectory, LastUsedFileName);
        if (!File.Exists(stamp))
        {
            File.WriteAllBytes(stamp, []);
        }

        File.SetLastWriteTimeUtc(stamp, now.UtcDateTime);
    }

    /// <summary>
    /// The newest write time in the folder: the stamp, every file and every subfolder below it, links included as the link
    /// itself (never followed). The folder's own time and <c>build.lock</c> are left out: taking the lock may create it.
    /// </summary>
    internal static DateTime LastUsed(string buildDirectory)
    {
        DateTime newest = DateTime.MinValue;
        var pending = new Stack<(DirectoryInfo Dir, bool Top)>();
        pending.Push((new DirectoryInfo(buildDirectory), true));
        while (pending.Count > 0)
        {
            (DirectoryInfo dir, bool top) = pending.Pop();
            foreach (FileSystemInfo entry in dir.EnumerateFileSystemInfos("*", Everything))
            {
                if (top && entry is FileInfo && string.Equals(entry.Name, LockFileName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (entry.LastWriteTimeUtc > newest)
                {
                    newest = entry.LastWriteTimeUtc;
                }

                if (entry is DirectoryInfo sub && !sub.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    pending.Push((sub, false));
                }
            }
        }

        return newest;
    }

    private bool IsOld(string buildDirectory, DateTime now)
    {
        try
        {
            return now - LastUsed(buildDirectory) >= _options.MaxAge;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogDebug(ex, "LaTeX build folder {Folder} could not be read; kept", LogPrivacy.HashPath(buildDirectory));
            return false; // unknown age: keep it
        }
    }

    private HashSet<string> OpenDirectories() =>
        new(_openBuildDirectories().Select(d => Path.TrimEndingDirectorySeparator(Path.GetFullPath(d))), StringComparer.OrdinalIgnoreCase);

    private Outcome TryRemove(string buildDirectory, DateTime now)
    {
        string lockPath = Path.Combine(buildDirectory, LockFileName);
        int failures;
        using (CacheFileLock? held = CacheFileLock.TryAcquire(lockPath))
        {
            if (held is null)
            {
                return Outcome.Busy; // a compile has it (or the folder vanished under us): leave it
            }

            // Again under the lock: a compile may have finished between the first look and taking the lock, or the document
            // may have been opened meanwhile.
            if (OpenDirectories().Contains(buildDirectory))
            {
                return Outcome.Open;
            }

            if (!IsOld(buildDirectory, now))
            {
                return Outcome.Recent;
            }

            failures = DeleteContents(buildDirectory, top: true);
        }

        if (failures > 0)
        {
            _log.LogInformation("LaTeX build folder {Folder}: {Failures} entries could not be deleted; retried next start", LogPrivacy.HashPath(buildDirectory), failures);
            return Outcome.Failed;
        }

        // The lock file and the folder go after the lock is released (an open handle without delete sharing cannot be deleted).
        // A compile that takes the lock in between keeps the folder: deleting the lock file then fails and the folder stays.
        try
        {
            File.Delete(lockPath);
            Directory.Delete(buildDirectory, recursive: false);
            return Outcome.Removed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogDebug(ex, "LaTeX build folder {Folder} was emptied but not removed (taken by a new compile?)", LogPrivacy.HashPath(buildDirectory));
            return Outcome.Failed;
        }
    }

    /// <summary>Deletes everything in <paramref name="directory"/> it can, depth first. Returns how many entries could not be deleted.</summary>
    private int DeleteContents(string directory, bool top)
    {
        List<FileSystemInfo> entries;
        try
        {
            entries = [.. new DirectoryInfo(directory).EnumerateFileSystemInfos("*", Everything)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogDebug(ex, "LaTeX build subfolder could not be listed");
            return 1;
        }

        int failures = 0;
        foreach (FileSystemInfo entry in entries)
        {
            if (top && entry is FileInfo && string.Equals(entry.Name, LockFileName, StringComparison.OrdinalIgnoreCase))
            {
                continue; // held by us right now; deleted after release
            }

            try
            {
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    // A junction or symbolic link: remove the link itself. Never recursed into, attributes never changed
                    // (that could reach the target).
                    if (entry is DirectoryInfo)
                    {
                        Directory.Delete(entry.FullName, recursive: false);
                    }
                    else
                    {
                        File.Delete(entry.FullName);
                    }
                }
                else if (entry is DirectoryInfo sub)
                {
                    int below = DeleteContents(sub.FullName, top: false);
                    failures += below;
                    if (below == 0)
                    {
                        ClearReadOnly(sub);
                        Directory.Delete(sub.FullName, recursive: false);
                    }
                }
                else
                {
                    ClearReadOnly(entry); // our cache: a read-only file in it is still ours to delete (ADR 0829)
                    File.Delete(entry.FullName);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.LogDebug(ex, "A file in a LaTeX build folder could not be deleted (open in another program?)");
                failures++;
            }
        }

        return failures;
    }

    private static void ClearReadOnly(FileSystemInfo entry)
    {
        if (entry.Attributes.HasFlag(FileAttributes.ReadOnly))
        {
            entry.Attributes &= ~FileAttributes.ReadOnly;
        }
    }

    [GeneratedRegex("^(?:[A-Za-z0-9_-]{1,40}-)?[0-9a-f]{16}$", RegexOptions.CultureInvariant)]
    private static partial Regex BuildFolderName();

    private enum Outcome
    {
        Removed,
        Busy,
        Recent,
        Open,
        Failed,
    }
}
