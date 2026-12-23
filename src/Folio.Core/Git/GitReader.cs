using System.IO.Enumeration;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using Folio.Core.IO;
using Folio.Core.Paths;
using Folio.Core.Workspace;

namespace Folio.Core.Git;

/// <summary>Limits of <see cref="GitReader"/>. Above one there is no answer, never a wrong one.</summary>
public sealed record GitReaderOptions
{
    /// <summary>A changed file larger than this is not compared by content.</summary>
    public long MaxCompareBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>One scan compares at most this much by content; the rest is compared by the next scan (results are kept).</summary>
    public long MaxScanCompareBytes { get; init; } = 256L * 1024 * 1024;

    /// <summary>One scan looks at most at this many files and folders.</summary>
    public int MaxScanEntries { get; init; } = 200_000;

    /// <summary>One scan, or one comparison of the index with the last commit, takes at most this long.</summary>
    public TimeSpan MaxScanTime { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Finds the user's file of names ignored in every repository.</summary>
    public Func<string?> UserExcludesFile { get; init; } = GitUserSettings.FindExcludesFile;
}

/// <summary>
/// Reads how files stand against one Git repository (ADR 0873). It only reads: no program is started, so nothing the repository or its
/// configuration names can run; no lock is taken, nothing is written, nothing is fetched. What it cannot read or does not know gives no
/// answer. Methods do disk work (call them off the UI thread) and run one at a time.
/// </summary>
public sealed class GitReader
{
    private const int MaxTreeBytes = 32 * 1024 * 1024;
    private const int MaxTrees = 100_000;
    private const int MaxTreeDepth = 256;
    private const int MaxCommitBytes = 4 * 1024 * 1024;
    private const int MaxLfsPointerBytes = 1024;
    private const int MaxKnownFiles = 50_000;
    private const int MaxKnownTrees = 512;
    private static readonly byte[] LfsStart = "version https://git-lfs.github.com/spec/"u8.ToArray();

    private readonly Lock _gate = new();
    private readonly GitReaderOptions _options;
    private readonly GitObjects _objects;
    private readonly Dictionary<string, ComparedFile> _compared = new(StringComparer.Ordinal);
    private readonly Dictionary<GitId, TreeEntry[]> _trees = [];
    private GitIndex? _index;
    private (GitId Commit, GitId Tree)? _commit;
    private (GitIndex Index, GitId? Tree, StagedChanges Changes)? _staged;

    /// <param name="repository">The repository (<see cref="GitRepository.Find"/>).</param>
    /// <param name="options">Limits; null for the defaults.</param>
    /// <exception cref="IOException">The repository cannot be read.</exception>
    public GitReader(GitRepository repository, GitReaderOptions? options = null)
    {
        Repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _options = options ?? new GitReaderOptions();
        try
        {
            _objects = new GitObjects(repository);
        }
        catch (Exception ex) when (IsUnreadable(ex) && ex is not IOException)
        {
            throw new IOException("The repository cannot be read.", ex);
        }
    }

    private enum Comparison
    {
        Same,
        OnlyLineEndings,
        Different,
        Unknown,
    }

    /// <summary>The repository.</summary>
    public GitRepository Repository { get; }

    /// <summary>The status of one file; null when there is nothing to say (not in this repository, or it cannot be read).</summary>
    /// <exception cref="OperationCanceledException">Cancelled.</exception>
    public GitFileStatus? StatusOf(string fullPath, CancellationToken cancellationToken = default) =>
        Guarded<GitFileStatus?>(() => Status(fullPath, cancellationToken), null);

    /// <summary>The file as the last commit has it, under the name it had there.</summary>
    /// <param name="fullPath">The file.</param>
    /// <param name="maxBytes">A larger version is not read.</param>
    /// <param name="cancellationToken">Stops it.</param>
    /// <exception cref="OperationCanceledException">Cancelled.</exception>
    public GitHeadVersion ReadHead(string fullPath, int maxBytes, CancellationToken cancellationToken = default) =>
        Guarded(() => Head(fullPath, maxBytes, cancellationToken), new GitHeadVersion(GitHeadVersionStatus.Unreadable, [], string.Empty));

    /// <summary>
    /// The status of every file below a folder of the working tree; null when it cannot be read or is larger than the limits. Links,
    /// nested repositories and ignored folders are not entered.
    /// </summary>
    /// <exception cref="OperationCanceledException">Cancelled.</exception>
    public GitTreeSnapshot? Scan(string folder, CancellationToken cancellationToken = default) =>
        Guarded(() => new Scanner(this, cancellationToken).Run(folder), null);

    /// <summary>The content of the file is not on this computer: a cloud drive would download it when it is read.</summary>
    internal static bool IsElsewhere(FileAttributes attributes)
    {
        const FileAttributes RecallOnOpen = (FileAttributes)0x40000;
        const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;
        return (attributes & (FileAttributes.Offline | RecallOnOpen | RecallOnDataAccess)) != 0;
    }

    // Damaged or hostile data ends in one of these: every size is checked against a limit, and every read against the end of its buffer.
    private static bool IsUnreadable(Exception ex) => ex is IOException or UnauthorizedAccessException or GitFormatException or ArgumentException
        or IndexOutOfRangeException or OverflowException or FormatException or InvalidDataException or NotSupportedException or SecurityException;

    private T Guarded<T>(Func<T> read, T unreadable)
    {
        lock (_gate)
        {
            try
            {
                return read();
            }
            catch (Exception ex) when (IsUnreadable(ex))
            {
                return unreadable;
            }
        }
    }

    private GitFileStatus? Status(string fullPath, CancellationToken cancellationToken)
    {
        if (Repository.RelativeOf(fullPath) is not { Length: > 0 } path || IsInGitFolder(path))
        {
            return null;
        }

        GitIndex index = ReadIndex();
        var rules = new GitPathRules(Repository, _options.UserExcludesFile());
        int position = index.Find(path);
        var file = new FileInfo(Path.GetFullPath(fullPath));
        bool exists = file.Exists;
        GitId? tree = ReadCommit(cancellationToken)?.Tree;
        if (position < 0)
        {
            bool inCommit = tree is { } t && Lookup(t, path, cancellationToken) is not null;
            return exists
                ? rules.IsIgnored(path) ? GitFileStatus.Ignored : new GitFileStatus(GitFileState.Untracked) { IsNew = !inCommit }
                : inCommit ? new GitFileStatus(GitFileState.Deleted) { IsStaged = true } : null;
        }

        GitIndexEntry entry = index.Entries[position];
        TreeEntry? committed = tree is { } root ? Lookup(root, entry.Path, cancellationToken) : null;
        string? renamedFrom = null;
        if (committed is null && entry is { Stage: 0, IsIntentToAdd: false })
        {
            renamedFrom = TryStaged(index, tree, cancellationToken)?.Renamed.GetValueOrDefault(entry.Path);
        }

        long budget = _options.MaxCompareBytes;
        FileEntry? onDisk = exists ? new FileEntry(file.Name, false, file.Length, file.LastWriteTimeUtc, file.Attributes, GitRepository.IsLink(file)) : null;
        return Combine(index, entry, committed, renamedFrom, onDisk, rules, ref budget, cancellationToken);
    }

    private static bool IsInGitFolder(string path) => path.Split('/').Any(part => part.Equals(".git", StringComparison.OrdinalIgnoreCase));

    // Null: unknown.
    private GitFileStatus? Combine(
        GitIndex index, GitIndexEntry entry, TreeEntry? committed, string? renamedFrom, FileEntry? onDisk, GitPathRules rules, ref long budget, CancellationToken cancellationToken)
    {
        if (entry.Stage != 0)
        {
            return new GitFileStatus(GitFileState.Conflict);
        }

        if (entry.Kind is GitIndexEntry.ModuleMode or GitIndexEntry.FolderMode)
        {
            return null;
        }

        if (entry.IsIntentToAdd)
        {
            return new GitFileStatus(onDisk is null ? GitFileState.Deleted : GitFileState.Untracked) { IsNew = true };
        }

        bool staged = committed is not { } c || c.Id != entry.Id || c.Mode != entry.Mode;
        var status = new GitFileStatus(staged ? GitFileState.Staged : GitFileState.Clean) { IsStaged = staged, IsNew = committed is null && renamedFrom is null, RenamedFrom = renamedFrom };
        if (entry.IsAssumedUnchanged)
        {
            return status;
        }

        if (onDisk is not { } file)
        {
            return status with { State = GitFileState.Deleted };
        }

        return Compare(index, entry, file, rules, ref budget, cancellationToken) switch
        {
            Comparison.Same => status,
            Comparison.OnlyLineEndings => status with { OnlyLineEndingsDiffer = true },
            Comparison.Different => status with { State = GitFileState.Modified },
            _ => null,
        };
    }

    private Comparison Compare(GitIndex index, GitIndexEntry entry, FileEntry file, GitPathRules rules, ref long budget, CancellationToken cancellationToken)
    {
        if (file.IsLink)
        {
            return entry.Kind == GitIndexEntry.LinkMode ? Comparison.Unknown : Comparison.Different;
        }

        if (HasSameStamp(index, entry, file))
        {
            return Comparison.Same;
        }

        if (_compared.TryGetValue(entry.Path, out ComparedFile known) && known.Id == entry.Id && known.Length == file.Length && known.ModifiedUtc == file.ModifiedUtc)
        {
            return known.Result;
        }

        if (IsElsewhere(file.Attributes) || file.Length > _options.MaxCompareBytes || file.Length > budget)
        {
            return Comparison.Unknown;
        }

        budget -= file.Length;
        cancellationToken.ThrowIfCancellationRequested();
        byte[] content = SharedFile.ReadUpTo(rules.FullPath(entry.Path), _options.MaxCompareBytes + 1);
        if (content.LongLength > _options.MaxCompareBytes)
        {
            return Comparison.Unknown;
        }

        Comparison result = CompareContent(entry, content, rules, cancellationToken);

        // A file written this moment can be written again with the same time and length.
        if (result != Comparison.Unknown && content.LongLength == file.Length && DateTime.UtcNow - file.ModifiedUtc > TimeSpan.FromSeconds(2))
        {
            if (_compared.Count >= MaxKnownFiles)
            {
                _compared.Clear();
            }

            _compared[entry.Path] = new ComparedFile(entry.Id, file.Length, file.ModifiedUtc, result);
        }

        return result;
    }

    // https://git-scm.com/docs/racy-git: the same size and time prove it, unless the file was written when the index was or later.
    private static bool HasSameStamp(GitIndex index, GitIndexEntry entry, FileEntry file)
    {
        (uint seconds, uint nanoseconds) = Stamp(file.ModifiedUtc);
        if (entry.Size != unchecked((uint)file.Length) || entry.ModifiedSeconds != seconds
            || (entry.ModifiedNanoseconds != 0 && entry.ModifiedNanoseconds != nanoseconds)
            || entry.Size == 0) // also Git's mark for "look again"; reading an empty file costs nothing
        {
            return false;
        }

        (uint indexSeconds, uint indexNanoseconds) = Stamp(index.WrittenUtc);
        return entry.ModifiedNanoseconds == 0
            ? seconds < indexSeconds
            : seconds < indexSeconds || (seconds == indexSeconds && nanoseconds < indexNanoseconds);
    }

    private static (uint Seconds, uint Nanoseconds) Stamp(DateTime utc)
    {
        long ticks = utc.Ticks - DateTime.UnixEpoch.Ticks;
        long seconds = Math.DivRem(ticks, TimeSpan.TicksPerSecond, out long rest);
        return (unchecked((uint)seconds), unchecked((uint)(rest * 100)));
    }

    private Comparison CompareContent(GitIndexEntry entry, byte[] content, GitPathRules rules, CancellationToken cancellationToken)
    {
        if (GitId.Hash("blob", Repository.IdLength, content) == entry.Id)
        {
            return Comparison.Same;
        }

        GitStorageRules storage = rules.StorageOf(entry.Path);
        if (storage.Filter == "lfs")
        {
            // The pointer names the content; the lfs program is not needed for that, and not run.
            return _objects.Read(entry.Id, MaxLfsPointerBytes, cancellationToken).Content is { } pointer && LfsHash(pointer) is { } hash
                ? string.Equals(hash, Convert.ToHexStringLower(SHA256.HashData(content)), StringComparison.OrdinalIgnoreCase) ? Comparison.Same : Comparison.Different
                : Comparison.Unknown;
        }

        if (storage.Filter is not null || storage.IsConverted)
        {
            return Comparison.Unknown; // only the filter program could tell
        }

        return WithLf(content) is { } lf && GitId.Hash("blob", Repository.IdLength, lf) == entry.Id ? Comparison.OnlyLineEndings : Comparison.Different;
    }

    // CRLF as LF, as Git stores text (core.autocrlf, the text attribute); null for binary data or when there is none.
    private static byte[]? WithLf(byte[] content)
    {
        if (content.AsSpan().IndexOf("\r\n"u8) < 0 || content.AsSpan().Contains((byte)0))
        {
            return null;
        }

        byte[] result = new byte[content.Length];
        int written = 0;
        for (int i = 0; i < content.Length; i++)
        {
            if (content[i] != (byte)'\r' || i + 1 == content.Length || content[i + 1] != (byte)'\n')
            {
                result[written++] = content[i];
            }
        }

        return result[..written];
    }

    private static string? LfsHash(byte[] pointer)
    {
        const string Key = "oid sha256:";
        return !pointer.AsSpan().StartsWith(LfsStart)
            ? null
            : Encoding.UTF8.GetString(pointer).Split('\n').FirstOrDefault(l => l.StartsWith(Key, StringComparison.Ordinal))?[Key.Length..].Trim();
    }

    private GitHeadVersion Head(string fullPath, int maxBytes, CancellationToken cancellationToken)
    {
        if (Repository.RelativeOf(fullPath) is not { Length: > 0 } path || IsInGitFolder(path))
        {
            return new GitHeadVersion(GitHeadVersionStatus.NotInCommit, [], string.Empty);
        }

        if (ReadCommit(cancellationToken) is not { } commit)
        {
            return new GitHeadVersion(GitHeadVersionStatus.NoCommit, [], string.Empty);
        }

        string name = commit.Commit.ToHex(Repository.IdLength)[..7];
        GitIndex? index = TryRead(ReadIndex);
        int position = index?.Find(path) ?? -1;
        string tracked = position >= 0 ? index!.Entries[position].Path : path;
        TreeEntry? found = Lookup(commit.Tree, tracked, cancellationToken);
        string? renamedFrom = null;
        if (found is null && index is not null && TryStaged(index, commit.Tree, cancellationToken)?.Renamed.TryGetValue(tracked, out renamedFrom) == true)
        {
            found = Lookup(commit.Tree, renamedFrom, cancellationToken);
        }

        if (found is not { } entry || (entry.Mode & 0xF000) is GitIndexEntry.ModuleMode or GitIndexEntry.FolderMode)
        {
            return new GitHeadVersion(GitHeadVersionStatus.NotInCommit, [], name);
        }

        GitObject blob = _objects.Read(entry.Id, maxBytes, cancellationToken);
        return blob.Content is { } content
            ? new GitHeadVersion(GitHeadVersionStatus.Found, content, name, renamedFrom) { IsLfsPointer = content.Length <= MaxLfsPointerBytes && LfsHash(content) is not null }
            : new GitHeadVersion(blob.IsTooLarge ? GitHeadVersionStatus.TooLarge : GitHeadVersionStatus.NotOnThisComputer, [], name, renamedFrom);
    }

    private static T? TryRead<T>(Func<T> read)
        where T : class
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (IsUnreadable(ex))
        {
            return null;
        }
    }

    private GitIndex ReadIndex() => _index = GitIndex.Read(Path.Join(Repository.GitDirectory, "index"), Repository.IdLength, _index);

    private (GitId Commit, GitId Tree)? ReadCommit(CancellationToken cancellationToken)
    {
        if (GitHead.Read(Repository) is not { } id)
        {
            return null;
        }

        if (_commit is { } known && known.Commit == id)
        {
            return known;
        }

        GitObject commit = _objects.Read(id, MaxCommitBytes, cancellationToken);
        const string Start = "tree ";
        if (commit.Type != GitObjectType.Commit || commit.Content is not { } content || !content.AsSpan().StartsWith("tree "u8)
            || !GitId.TryParse(Encoding.ASCII.GetString(content, Start.Length, Repository.IdLength * 2), Repository.IdLength, out GitId tree))
        {
            throw new GitFormatException("The commit cannot be read.");
        }

        _commit = (id, tree);
        return _commit;
    }

    private TreeEntry[] ReadTree(GitId id, CancellationToken cancellationToken)
    {
        if (_trees.TryGetValue(id, out TreeEntry[]? known))
        {
            return known;
        }

        GitObject tree = _objects.Read(id, MaxTreeBytes, cancellationToken);
        if (tree.Type != GitObjectType.Tree || tree.Content is not { } content)
        {
            throw new GitFormatException("A folder of the commit cannot be read.");
        }

        var entries = new List<TreeEntry>();
        for (int position = 0; position < content.Length;)
        {
            int space = position + content.AsSpan(position).IndexOf((byte)' ');
            int end = space + content.AsSpan(space).IndexOf((byte)0);
            if (space < position || end < space)
            {
                throw new GitFormatException("A folder of the commit is damaged.");
            }

            int mode = Convert.ToInt32(Encoding.ASCII.GetString(content, position, space - position), 8);
            entries.Add(new TreeEntry(Encoding.UTF8.GetString(content, space + 1, end - space - 1), mode, GitId.Read(content.AsSpan(end + 1, Repository.IdLength))));
            position = end + 1 + Repository.IdLength;
        }

        if (_trees.Count >= MaxKnownTrees)
        {
            _trees.Clear();
        }

        return _trees[id] = [.. entries];
    }

    private TreeEntry? Lookup(GitId tree, string path, CancellationToken cancellationToken)
    {
        string[] parts = path.Split('/');
        for (int i = 0; ; i++)
        {
            TreeEntry[] entries = ReadTree(tree, cancellationToken);
            int found = Array.FindIndex(entries, e => e.Name == parts[i]);
            found = found >= 0 ? found : Array.FindIndex(entries, e => PathIdentity.Equals(e.Name, parts[i]));
            if (found < 0)
            {
                return null;
            }

            if (i == parts.Length - 1)
            {
                return entries[found];
            }

            if ((entries[found].Mode & 0xF000) != GitIndexEntry.FolderMode)
            {
                return null;
            }

            tree = entries[found].Id;
        }
    }

    private StagedChanges? TryStaged(GitIndex index, GitId? tree, CancellationToken cancellationToken) => TryRead(() => Staged(index, tree, cancellationToken));

    // Everything that differs between the index and the last commit. Folders Git itself noted as equal are not read.
    private StagedChanges Staged(GitIndex index, GitId? tree, CancellationToken cancellationToken)
    {
        if (_staged is { } known && ReferenceEquals(known.Index, index) && known.Tree == tree)
        {
            return known.Changes;
        }

        var changes = new StagedChanges();
        if (tree is { } root)
        {
            long deadline = Environment.TickCount64 + (long)_options.MaxScanTime.TotalMilliseconds;
            int trees = 0;
            Walk(root, string.Empty, 0);

            void Walk(GitId id, string folder, int depth)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (index.Trees.TryGetValue(folder, out GitId same) && same == id)
                {
                    return;
                }

                if (++trees > MaxTrees || depth > MaxTreeDepth || Environment.TickCount64 > deadline)
                {
                    throw new GitFormatException("The commit is too large to compare.");
                }

                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (TreeEntry entry in ReadTree(id, cancellationToken))
                {
                    names.Add(entry.Name);
                    string path = folder.Length == 0 ? entry.Name : folder + "/" + entry.Name;
                    if ((entry.Mode & 0xF000) == GitIndexEntry.FolderMode)
                    {
                        Walk(entry.Id, path, depth + 1);
                        continue;
                    }

                    int position = index.FindExact(path);
                    if (position < 0)
                    {
                        changes.Removed[path] = entry;
                    }
                    else if (index.Entries[position] is { } now && (now.Id != entry.Id || now.Mode != entry.Mode))
                    {
                        changes.Changed[path] = entry;
                    }
                }

                (int start, int count) = index.Ranges.GetValueOrDefault(folder);
                int skip = folder.Length == 0 ? 0 : folder.Length + 1;
                for (int i = start; i < start + count; i++)
                {
                    string path = index.Entries[i].Path;
                    int slash = path.IndexOf('/', skip);
                    string child = slash < 0 ? path[skip..] : path[skip..slash];
                    if (!names.Contains(child))
                    {
                        changes.Added.Add(path);
                    }
                    else if (slash >= 0)
                    {
                        i += index.Ranges[path[..slash]].Count - 1; // that folder was, or is, compared on its own
                    }
                }
            }
        }
        else
        {
            changes.Added.UnionWith(index.Entries.Select(e => e.Path));
        }

        var gone = new Dictionary<GitId, string>();
        foreach ((string path, TreeEntry entry) in changes.Removed)
        {
            gone.TryAdd(entry.Id, path);
        }

        GitId empty = GitId.Hash("blob", Repository.IdLength, []);
        foreach (string path in changes.Added)
        {
            GitIndexEntry entry = index.Entries[index.FindExact(path)];
            if (entry.Id != empty && !entry.IsIntentToAdd && gone.Remove(entry.Id, out string? from))
            {
                changes.Renamed[path] = from;
            }
        }

        _staged = (index, tree, changes);
        return changes;
    }

    private readonly record struct TreeEntry(string Name, int Mode, GitId Id);

    private readonly record struct FileEntry(string Name, bool IsFolder, long Length, DateTime ModifiedUtc, FileAttributes Attributes, bool IsLink);

    private readonly record struct ComparedFile(GitId Id, long Length, DateTime ModifiedUtc, Comparison Result);

    /// <summary>What is staged: paths of the index and of the commit.</summary>
    private sealed class StagedChanges
    {
        public Dictionary<string, TreeEntry> Changed { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, TreeEntry> Removed { get; } = new(StringComparer.Ordinal);

        public HashSet<string> Added { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, string> Renamed { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>One pass over the files below a folder.</summary>
    private sealed class Scanner(GitReader reader, CancellationToken cancellationToken)
    {
        private static readonly EnumerationOptions ListOptions = new() { IgnoreInaccessible = false, AttributesToSkip = 0, ReturnSpecialDirectories = false };

        private readonly Dictionary<string, GitFileStatus> _changed = new(PathIdentity.Comparer);
        private readonly HashSet<string> _ignored = new(PathIdentity.Comparer);
        private readonly HashSet<string> _unknown = new(PathIdentity.Comparer);

        public GitTreeSnapshot? Run(string folder)
        {
            if (reader.Repository.RelativeOf(folder) is not { } start || IsInGitFolder(start))
            {
                return null;
            }

            GitReaderOptions options = reader._options;
            long deadline = Environment.TickCount64 + (long)options.MaxScanTime.TotalMilliseconds;
            GitIndex index = reader.ReadIndex();
            GitId? tree = reader.ReadCommit(cancellationToken)?.Tree;
            StagedChanges staged = reader.Staged(index, tree, cancellationToken);
            var rules = new GitPathRules(reader.Repository, options.UserExcludesFile());
            long budget = options.MaxScanCompareBytes;
            int entries = 0;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var closed = new List<string>();
            var pending = new Stack<string>();
            pending.Push(start);
            while (pending.TryPop(out string? current))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!TryList(rules.FullPath(current), out List<FileEntry> listed) || (current != start && listed.Any(e => e.Name.Equals(".git", StringComparison.OrdinalIgnoreCase))))
                {
                    closed.Add(current); // unreadable, or a repository of its own
                    _unknown.Add(current);
                    continue;
                }

                (IgnoreRules ignore, bool isIgnored) = rules.In(current);
                if (isIgnored && !index.HasFolder(current))
                {
                    _ignored.Add(current);
                    continue;
                }

                foreach (FileEntry item in listed)
                {
                    if (++entries > options.MaxScanEntries || Environment.TickCount64 > deadline)
                    {
                        return null;
                    }

                    if (item.Name.Equals(".git", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string path = current.Length == 0 ? item.Name : current + "/" + item.Name;
                    if (item.IsFolder)
                    {
                        if (item.IsLink)
                        {
                            closed.Add(path);
                            _unknown.Add(path);
                        }
                        else if (!index.HasFolder(path) && (isIgnored || ignore.IsIgnored(path, isDirectory: true)))
                        {
                            _ignored.Add(path);
                        }
                        else
                        {
                            pending.Push(path);
                        }

                        continue;
                    }

                    int position = index.Find(path);
                    if (position < 0)
                    {
                        if (isIgnored || ignore.IsIgnored(path, isDirectory: false))
                        {
                            _ignored.Add(path);
                        }
                        else
                        {
                            _changed[path] = new GitFileStatus(GitFileState.Untracked) { IsNew = !staged.Removed.ContainsKey(path) };
                        }

                        continue;
                    }

                    GitIndexEntry entry = index.Entries[position];
                    seen.Add(entry.Path);
                    Note(path, StatusOf(index, entry, staged, item, rules, ref budget));
                }
            }

            (int first, int count) = index.Ranges.GetValueOrDefault(start);
            for (int i = first; i < first + count; i++)
            {
                GitIndexEntry entry = index.Entries[i];
                if (!seen.Contains(entry.Path) && !closed.Exists(c => IsBelow(entry.Path, c)))
                {
                    Note(entry.Path, StatusOf(index, entry, staged, null, rules, ref budget));
                }
            }

            var renamed = staged.Renamed.Values.ToHashSet(StringComparer.Ordinal); // the new name says it
            foreach (string path in staged.Removed.Keys.Where(p => (start.Length == 0 || IsBelow(p, start)) && !renamed.Contains(p)))
            {
                _changed.TryAdd(path, new GitFileStatus(GitFileState.Deleted) { IsStaged = true });
            }

            return new GitTreeSnapshot(reader.Repository, index, _changed, _ignored, _unknown);
        }

        private static bool IsBelow(string path, string folder) =>
            path.Length > folder.Length && path[folder.Length] == '/' && path.StartsWith(folder, PathIdentity.Comparison);

        private GitFileStatus? StatusOf(GitIndex index, GitIndexEntry entry, StagedChanges staged, FileEntry? file, GitPathRules rules, ref long budget)
        {
            string? renamedFrom = staged.Renamed.GetValueOrDefault(entry.Path);
            TreeEntry? committed = staged.Added.Contains(entry.Path)
                ? null
                : staged.Changed.TryGetValue(entry.Path, out TreeEntry changed) ? changed : new TreeEntry(string.Empty, entry.Mode, entry.Id);
            try
            {
                return reader.Combine(index, entry, committed, renamedFrom, file, rules, ref budget, cancellationToken);
            }
            catch (Exception ex) when (IsUnreadable(ex))
            {
                return null; // this one file; it may be held by another program
            }
        }

        private void Note(string path, GitFileStatus? status)
        {
            if (status is null)
            {
                _unknown.Add(path);
            }
            else if (status.State != GitFileState.Clean)
            {
                _changed[path] = status;
            }
        }

        // From the folder listing, which opens no file (ADR 0375).
        private static bool TryList(string folder, out List<FileEntry> entries)
        {
            entries = [];
            try
            {
                entries.AddRange(new FileSystemEnumerable<FileEntry>(
                    folder,
                    (ref FileSystemEntry e) => new FileEntry(
                        e.FileName.ToString(), e.IsDirectory, e.IsDirectory ? 0 : e.Length, e.LastWriteTimeUtc.UtcDateTime, e.Attributes,
                        (e.Attributes & FileAttributes.ReparsePoint) != 0 && GitRepository.IsLink(e.ToFileSystemInfo())),
                    ListOptions));
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
