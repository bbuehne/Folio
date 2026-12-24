using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Folio.Core.IO;
using Folio.Core.Paths;
using Microsoft.Win32.SafeHandles;

namespace Folio.Core.Git;

/// <summary>One line of the index: a file Git tracks, as it was when Git last looked at it.</summary>
internal readonly record struct GitIndexEntry(string Path, GitId Id, int Mode, int Stage, uint Size, uint ModifiedSeconds, uint ModifiedNanoseconds, bool IsAssumedUnchanged, bool IsIntentToAdd)
{
    public const int FolderMode = 0x4000; // 040000
    public const int LinkMode = 0xA000; // 120000
    public const int ModuleMode = 0xE000; // 160000

    public int Kind => Mode & 0xF000;
}

/// <summary>
/// The index of a working tree (https://git-scm.com/docs/gitformat-index, versions 2 to 4). It is read in one go and closed, because Git
/// replaces the file by a rename, which an open handle can hold up.
/// </summary>
internal sealed class GitIndex
{
    private const int MaxBytes = 128 * 1024 * 1024;
    private const int MaxEntries = 500_000;
    private const int MaxPathBytes = 4096;
    private const long MaxAllPathBytes = 64L * 1024 * 1024;

    private readonly Dictionary<string, int> _exact;
    private readonly Dictionary<string, int>? _folded;
    private readonly HashSet<string> _folders;

    private GitIndex(GitIndexEntry[] entries, Dictionary<string, GitId> trees, DateTime writtenUtc, long length)
    {
        Entries = entries;
        Trees = trees;
        WrittenUtc = writtenUtc;
        Length = length;
        _exact = new Dictionary<string, int>(entries.Length, StringComparer.Ordinal);
        _folded = PathIdentity.PlatformCase != PathCase.Sensitive ? new Dictionary<string, int>(entries.Length, PathIdentity.Comparer) : null;
        _folders = new HashSet<string>(PathIdentity.Comparer);
        Ranges = new Dictionary<string, (int Start, int Count)>(StringComparer.Ordinal);
        for (int i = 0; i < entries.Length; i++)
        {
            string path = entries[i].Path;
            _exact.TryAdd(path, i);
            _folded?.TryAdd(path, i);
            for (string parent = FolderOf(path); ; parent = FolderOf(parent))
            {
                // The entries below one folder follow each other.
                Ranges[parent] = Ranges.TryGetValue(parent, out (int Start, int Count) range) ? (range.Start, range.Count + 1) : (i, 1);
                if (parent.Length == 0)
                {
                    break;
                }

                _folders.Add(parent);
            }
        }
    }

    /// <summary>The entries, sorted as Git sorts them.</summary>
    public GitIndexEntry[] Entries { get; }

    /// <summary>Folders ("" is the top) whose entries are exactly a tree Git has already written.</summary>
    public Dictionary<string, GitId> Trees { get; }

    /// <summary>The entries at and below a folder, by its path as Git writes it.</summary>
    public Dictionary<string, (int Start, int Count)> Ranges { get; }

    public DateTime WrittenUtc { get; }

    public long Length { get; }

    public static GitIndex Empty { get; } = new([], [], default, 0);

    public static string FolderOf(string path)
    {
        int slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path[..slash];
    }

    /// <summary>The entries at and below a folder, by its path as the disk writes it (by the platform's rule).</summary>
    public IEnumerable<GitIndexEntry> EntriesBelow(string folder) =>
        folder.Length == 0
            ? Entries
            : Ranges.Where(r => PathIdentity.Equals(r.Key, folder)).SelectMany(r => Entries.Skip(r.Value.Start).Take(r.Value.Count));

    /// <summary>The position of a path as Git writes it, or -1.</summary>
    public int FindExact(string path) => _exact.TryGetValue(path, out int i) ? i : -1;

    /// <summary>The position of a path as the disk writes it (letter case by the platform's rule), or -1.</summary>
    public int Find(string path) => _exact.TryGetValue(path, out int i) || _folded?.TryGetValue(path, out i) == true ? i : -1;

    /// <summary>True when a tracked file is somewhere below the folder.</summary>
    public bool HasFolder(string path) => path.Length == 0 || _folders.Contains(path);

    /// <summary>The index at <paramref name="path"/>; <paramref name="known"/> again when the file did not change; empty when there is none.</summary>
    /// <exception cref="GitFormatException">The index is damaged, or of a kind Folio does not read (a split index, a very large one).</exception>
    /// <exception cref="IOException">It cannot be read now.</exception>
    public static GitIndex Read(string path, int idLength, GitIndex? known)
    {
        byte[] bytes;
        int count;
        DateTime written;
        try
        {
            var info = new FileInfo(path);
            if (known is not null && info.Exists && info.LastWriteTimeUtc == known.WrittenUtc && info.Length == known.Length)
            {
                return known;
            }

            GitRepository.RefuseLink(path);
            using SafeFileHandle handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, SharedFile.Sharing);
            written = File.GetLastWriteTimeUtc(handle);
            long length = RandomAccess.GetLength(handle);
            if (length > MaxBytes)
            {
                throw new GitFormatException("The index is too large.");
            }

            bytes = SharedFile.ReadFromStart(handle, length, MaxBytes, out count);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return Empty;
        }

        return Parse(bytes.AsSpan(0, count), idLength, written);
    }

    internal static GitIndex Parse(ReadOnlySpan<byte> data, int idLength, DateTime writtenUtc)
    {
        if (data.Length < 12 + idLength || !data[..4].SequenceEqual("DIRC"u8))
        {
            throw new GitFormatException("Not an index.");
        }

        int version = BinaryPrimitives.ReadInt32BigEndian(data[4..]);
        uint count = BinaryPrimitives.ReadUInt32BigEndian(data[8..]);
        if (version is not (2 or 3 or 4))
        {
            throw new GitFormatException("The index is of an unknown version.");
        }

        if (count > MaxEntries || count > data.Length / 50)
        {
            throw new GitFormatException("The index has too many entries.");
        }

        var entries = new GitIndexEntry[count];
        int position = 12;
        byte[] name = new byte[512]; // the path of the entry before, which version 4 builds on
        int nameLength = 0;
        long allPathBytes = 0;
        for (int i = 0; i < entries.Length; i++)
        {
            int start = position;
            ReadOnlySpan<byte> entry = data[position..];
            uint seconds = BinaryPrimitives.ReadUInt32BigEndian(entry[8..]);
            uint nanoseconds = BinaryPrimitives.ReadUInt32BigEndian(entry[12..]);
            int mode = BinaryPrimitives.ReadInt32BigEndian(entry[24..]);
            uint size = BinaryPrimitives.ReadUInt32BigEndian(entry[36..]);
            GitId id = GitId.Read(entry.Slice(40, idLength));
            int flags = BinaryPrimitives.ReadUInt16BigEndian(entry[(40 + idLength)..]);
            position += 42 + idLength;
            int extended = 0;
            if ((flags & 0x4000) != 0)
            {
                extended = version >= 3 ? BinaryPrimitives.ReadUInt16BigEndian(data[position..]) : throw new GitFormatException("An index entry is damaged.");
                position += 2;
            }

            int kept = 0;
            if (version == 4)
            {
                int removed = GitHead.Varint(data, ref position);
                kept = removed <= nameLength ? nameLength - removed : throw new GitFormatException("An index entry is damaged.");
            }

            int length = data[position..].IndexOf((byte)0);
            if (length < 0)
            {
                throw new GitFormatException("An index entry is damaged.");
            }

            // Version 4 repeats the start of the path before, so a small file can stand for very long paths.
            allPathBytes += kept + length;
            if (kept + length > MaxPathBytes || allPathBytes > MaxAllPathBytes)
            {
                throw new GitFormatException("The paths of the index are too long.");
            }

            if (kept + length > name.Length)
            {
                Array.Resize(ref name, (kept + length) * 2);
            }

            data.Slice(position, length).CopyTo(name.AsSpan(kept));
            nameLength = kept + length;
            position = version == 4 ? position + length + 1 : start + ((position - start + length + 8) & ~7);
            entries[i] = new GitIndexEntry(
                Encoding.UTF8.GetString(name, 0, nameLength), id, mode, (flags >> 12) & 3, size, seconds, nanoseconds,
                IsAssumedUnchanged: (flags & 0x8000) != 0 || (extended & 0x4000) != 0, IsIntentToAdd: (extended & 0x2000) != 0);
        }

        var trees = new Dictionary<string, GitId>(StringComparer.Ordinal);
        int end = data.Length - idLength;
        while (position + 8 <= end)
        {
            ReadOnlySpan<byte> signature = data.Slice(position, 4);
            int size = BinaryPrimitives.ReadInt32BigEndian(data[(position + 4)..]);
            ReadOnlySpan<byte> content = data.Slice(position + 8, size);
            if (signature.SequenceEqual("TREE"u8))
            {
                ReadTrees(content, idLength, trees);
            }
            else if (signature[0] is < (byte)'A' or > (byte)'Z' && !signature.SequenceEqual("sdir"u8))
            {
                throw new GitFormatException("The index needs an extension Folio does not read."); // "link": a split index
            }

            position += 8 + size;
        }

        return new GitIndex(entries, trees, writtenUtc, data.Length);
    }

    private static void ReadTrees(ReadOnlySpan<byte> content, int idLength, Dictionary<string, GitId> trees)
    {
        var open = new Stack<(string Path, int Left)>();
        int position = 0;
        long allPathChars = 0;
        while (position < content.Length)
        {
            int nameEnd = position + content[position..].IndexOf((byte)0);
            int lineEnd = nameEnd + content[nameEnd..].IndexOf((byte)'\n');
            string name = Encoding.UTF8.GetString(content[position..nameEnd]);
            string[] numbers = Encoding.ASCII.GetString(content[(nameEnd + 1)..lineEnd]).Split(' ');
            int entries = int.Parse(numbers[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            int children = int.Parse(numbers[1], NumberStyles.None, CultureInfo.InvariantCulture);
            position = lineEnd + 1;
            while (open.TryPeek(out (string Path, int Left) done) && done.Left == 0)
            {
                open.Pop();
            }

            string path = name;
            if (open.TryPop(out (string Path, int Left) parent))
            {
                open.Push((parent.Path, parent.Left - 1));
                path = parent.Path.Length == 0 ? name : parent.Path + "/" + name;
            }

            // Each folder repeats the path of the one it is in, so a small file can stand for very long paths.
            allPathChars += path.Length;
            if (path.Length > MaxPathBytes || allPathChars > MaxAllPathBytes)
            {
                throw new GitFormatException("The paths of the index are too long.");
            }

            if (entries >= 0)
            {
                trees[path] = GitId.Read(content.Slice(position, idLength));
                position += idLength;
            }

            open.Push((path, children));
        }
    }
}
