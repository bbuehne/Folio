using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using Folio.Core.IO;
using Microsoft.Win32.SafeHandles;

namespace Folio.Core.Git;

/// <summary>What an object is.</summary>
internal enum GitObjectType
{
    Commit = 1,
    Tree = 2,
    Blob = 3,
    Tag = 4,
}

/// <summary>An object that was read, or why it was not.</summary>
/// <param name="Content">Its content; null when it is not on this computer or larger than was asked for.</param>
/// <param name="IsTooLarge">It exists and is larger than was asked for.</param>
internal readonly record struct GitObject(GitObjectType Type, byte[]? Content, bool IsTooLarge = false);

/// <summary>
/// Reads objects of a repository: loose ones, packs with their deltas, and shared object folders
/// (https://git-scm.com/docs/gitformat-pack, gitrepository-layout). An object that is not on this computer (a partial clone) is only
/// reported as missing; it is never fetched. Files are opened for one read and closed. Not thread-safe.
/// </summary>
internal sealed class GitObjects
{
    private const int MaxDeltaDepth = 4096;
    private const int OtherPackCost = 512; // a base in another pack costs a call; Git does not write such packs, so few are allowed
    private const int MaxPacks = 10_000;
    private const int MaxSharedDepth = 5;
    private const int OffsetDelta = 6;
    private const int NameDelta = 7;

    private readonly int _idLength;
    private readonly List<string> _folders = [];
    private List<string> _packs = [];

    public GitObjects(GitRepository repository)
    {
        _idLength = repository.IdLength;
        AddFolder(Path.Join(repository.CommonDirectory, "objects"), 0);
        _packs = ListPacks();
    }

    /// <summary>Reads an object of at most <paramref name="maxBytes"/>. Its content is checked against its name.</summary>
    /// <exception cref="GitFormatException">The object is damaged.</exception>
    /// <exception cref="IOException">It cannot be read now.</exception>
    public GitObject Read(GitId id, int maxBytes, CancellationToken cancellationToken)
    {
        GitObject found = Find(id, maxBytes, depth: 0, cancellationToken);
        if (found.Content is { } content && GitId.Hash(TypeName(found.Type), _idLength, content) != id)
        {
            throw new GitFormatException("An object does not match its name.");
        }

        return found;
    }

    private static string TypeName(GitObjectType type) => type switch
    {
        GitObjectType.Commit => "commit",
        GitObjectType.Tree => "tree",
        GitObjectType.Blob => "blob",
        _ => "tag",
    };

    private void AddFolder(string folder, int depth)
    {
        if (_folders.Contains(folder, Paths.PathIdentity.Comparer))
        {
            return;
        }

        _folders.Add(folder);
        if (depth >= MaxSharedDepth || GitRepository.ReadOwnText(Path.Join(folder, "info", "alternates"), 1024 * 1024) is not { } shared)
        {
            return;
        }

        foreach (string line in shared.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (line[0] != '#' && GitRepository.Resolve(folder, line) is { } other && Directory.Exists(other))
            {
                AddFolder(other, depth + 1);
            }
        }
    }

    private List<string> ListPacks()
    {
        var packs = new List<string>();
        foreach (string folder in _folders)
        {
            var info = new DirectoryInfo(Path.Join(folder, "pack"));
            GitRepository.RefuseLink(info.FullName);
            if (info.Exists)
            {
                packs.AddRange(info.EnumerateFiles("pack-*.idx").Where(f => !GitRepository.IsLink(f)).Take(MaxPacks).OrderByDescending(f => f.LastWriteTimeUtc).Select(f => f.FullName));
            }
        }

        return packs;
    }

    private GitObject Find(GitId id, int maxBytes, int depth, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (depth > MaxDeltaDepth)
        {
            throw new GitFormatException("A chain of deltas is too long.");
        }

        for (int attempt = 0; ; attempt++)
        {
            string hex = id.ToHex(_idLength);
            foreach (string folder in _folders)
            {
                GitRepository.RefuseLink(Path.Join(folder, hex[..2]));
                if (ReadLoose(Path.Join(folder, hex[..2], hex[2..]), maxBytes) is { } loose)
                {
                    return loose;
                }
            }

            for (int i = 0; i < _packs.Count; i++)
            {
                string pack = _packs[i];
                try
                {
                    if (Locate(pack, id) is { } offset)
                    {
                        if (i > 0)
                        {
                            _packs.RemoveAt(i); // the next object is likely to be in the same pack
                            _packs.Insert(0, pack);
                        }

                        return ReadPacked(Path.ChangeExtension(pack, ".pack"), pack, offset, maxBytes, depth, cancellationToken);
                    }
                }
                catch (FileNotFoundException) when (attempt == 0)
                {
                    break; // Git packed again; list them anew
                }
            }

            if (attempt > 0)
            {
                return default;
            }

            _packs = ListPacks();
        }
    }

    private static GitObject? ReadLoose(string file, int maxBytes)
    {
        SafeFileHandle handle;
        GitRepository.RefuseLink(file);
        try
        {
            handle = File.OpenHandle(file, FileMode.Open, FileAccess.Read, SharedFile.Sharing);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }

        using (handle)
        using (var inflate = new ZLibStream(new HandleStream(handle, 0), CompressionMode.Decompress))
        {
            // "blob 123\0", then the content.
            Span<byte> header = stackalloc byte[32];
            int length = 0;
            while (true)
            {
                int next = ReadByte(inflate);
                if (next == 0)
                {
                    break;
                }

                if (length == header.Length)
                {
                    throw new GitFormatException("An object has no header.");
                }

                header[length++] = (byte)next;
            }

            string[] parts = System.Text.Encoding.ASCII.GetString(header[..length]).Split(' ');
            GitObjectType type = parts[0] switch
            {
                "commit" => GitObjectType.Commit,
                "tree" => GitObjectType.Tree,
                "blob" => GitObjectType.Blob,
                "tag" => GitObjectType.Tag,
                _ => throw new GitFormatException("An object is of an unknown kind."),
            };
            if (parts.Length != 2 || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out long size))
            {
                throw new GitFormatException("An object has no size.");
            }

            return size > maxBytes ? new GitObject(type, null, IsTooLarge: true) : new GitObject(type, Inflate(inflate, (int)size));
        }
    }

    private static int ReadByte(ZLibStream stream)
    {
        try
        {
            int value = stream.ReadByte();
            return value >= 0 ? value : throw new GitFormatException("An object ends early.");
        }
        catch (InvalidDataException)
        {
            throw new GitFormatException("An object is damaged.");
        }
    }

    private static byte[] Inflate(ZLibStream stream, int size)
    {
        byte[] content = new byte[size];
        try
        {
            stream.ReadExactly(content);
            return stream.ReadByte() < 0 ? content : throw new GitFormatException("An object is longer than it says.");
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
        {
            throw new GitFormatException("An object is damaged.");
        }
    }

    // The place of an object in the pack of this .idx file, read with a few small reads: these files can be very large.
    private long? Locate(string index, GitId id)
    {
        using SafeFileHandle handle = File.OpenHandle(index, FileMode.Open, FileAccess.Read, SharedFile.Sharing, FileOptions.RandomAccess);
        Span<byte> start = stackalloc byte[8];
        ReadExactly(handle, start, 0);
        bool version2 = BinaryPrimitives.ReadUInt32BigEndian(start) == 0xff744f63;
        if (version2 && BinaryPrimitives.ReadUInt32BigEndian(start[4..]) != 2)
        {
            throw new GitFormatException("A pack index is of an unknown version.");
        }

        long fanOut = version2 ? 8 : 0;
        Span<byte> name = stackalloc byte[GitId.Sha256Length];
        name = name[.._idLength];
        id.Write(name);
        long low = name[0] == 0 ? 0 : ReadUInt32(handle, fanOut + ((name[0] - 1) * 4L));
        long high = ReadUInt32(handle, fanOut + (name[0] * 4L));
        long count = ReadUInt32(handle, fanOut + (255 * 4L));
        long table = fanOut + (256 * 4);
        int stride = version2 ? _idLength : _idLength + 4;
        int skip = version2 ? 0 : 4;
        Span<byte> candidate = stackalloc byte[GitId.Sha256Length];
        candidate = candidate[.._idLength];
        while (low < high)
        {
            long middle = low + ((high - low) / 2);
            ReadExactly(handle, candidate, table + (middle * stride) + skip);
            int order = name.SequenceCompareTo(candidate);
            if (order == 0)
            {
                if (!version2)
                {
                    return ReadUInt32(handle, table + (middle * stride));
                }

                long offsets = table + (count * (_idLength + 4L)); // after the names and their checksums
                uint offset = ReadUInt32(handle, offsets + (middle * 4));
                if ((offset & 0x80000000) == 0)
                {
                    return offset;
                }

                Span<byte> large = stackalloc byte[8];
                ReadExactly(handle, large, offsets + (count * 4) + ((offset & 0x7fffffff) * 8L));
                return BinaryPrimitives.ReadInt64BigEndian(large);
            }

            if (order < 0)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        return null;
    }

    private GitObject ReadPacked(string pack, string index, long offset, int maxBytes, int depth, CancellationToken cancellationToken)
    {
        GitRepository.RefuseLink(pack);
        using SafeFileHandle handle = File.OpenHandle(pack, FileMode.Open, FileAccess.Read, SharedFile.Sharing, FileOptions.RandomAccess);
        var deltas = new Stack<byte[]>();
        long held = 0;
        GitObject result;
        Span<byte> start = stackalloc byte[64]; // a size, then a distance or a name
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int available = RandomAccess.Read(handle, start, offset);
            ReadOnlySpan<byte> header = start[..available];
            int position = 0;
            int c = header[position++];
            int type = (c >> 4) & 7;
            long size = c & 15;
            for (int shift = 4; (c & 0x80) != 0; shift += 7)
            {
                c = header[position++];
                size |= shift > 56 ? throw new GitFormatException("An object has no size.") : (long)(c & 0x7f) << shift;
            }

            if (type is >= (int)GitObjectType.Commit and <= (int)GitObjectType.Tag)
            {
                result = size > maxBytes ? new GitObject((GitObjectType)type, null, IsTooLarge: true) : new GitObject((GitObjectType)type, InflateAt(handle, offset + position, (int)size));
                break;
            }

            if (type is not (OffsetDelta or NameDelta))
            {
                throw new GitFormatException("A pack entry is of an unknown kind.");
            }

            if (size > maxBytes - held)
            {
                return new GitObject(GitObjectType.Blob, null, IsTooLarge: true);
            }

            held += size;

            if (++depth > MaxDeltaDepth)
            {
                throw new GitFormatException("A chain of deltas is too long.");
            }

            if (type == OffsetDelta)
            {
                long distance = header[position] & 0x7f;
                while ((header[position++] & 0x80) != 0)
                {
                    distance = ((distance + 1) << 7) | (long)(header[position] & 0x7f);
                }

                deltas.Push(InflateAt(handle, offset + position, (int)size));
                if (distance <= 0 || distance >= offset)
                {
                    throw new GitFormatException("A delta has no base.");
                }

                offset -= distance;
                continue;
            }

            GitId baseId = GitId.Read(header.Slice(position, _idLength));
            deltas.Push(InflateAt(handle, offset + position + _idLength, (int)size));
            if (Locate(index, baseId) is { } inSamePack)
            {
                offset = inSamePack;
                continue;
            }

            result = Find(baseId, maxBytes, depth + OtherPackCost, cancellationToken);
            break;
        }

        while (result.Content is { } content && deltas.TryPop(out byte[]? delta))
        {
            cancellationToken.ThrowIfCancellationRequested();
            result = ApplyDelta(content, delta, maxBytes) is { } next ? new GitObject(result.Type, next) : new GitObject(result.Type, null, IsTooLarge: true);
        }

        return result;
    }

    private static byte[] InflateAt(SafeFileHandle handle, long offset, int size)
    {
        using var inflate = new ZLibStream(new HandleStream(handle, offset), CompressionMode.Decompress);
        return Inflate(inflate, size);
    }

    // Null when the result is larger than maxBytes.
    private static byte[]? ApplyDelta(byte[] source, byte[] delta, int maxBytes)
    {
        int position = 0;
        if (DeltaSize(delta, ref position) != source.Length)
        {
            throw new GitFormatException("A delta does not fit its base.");
        }

        long size = DeltaSize(delta, ref position);
        if (size > maxBytes)
        {
            return null;
        }

        byte[] target = new byte[size];
        int written = 0;
        while (position < delta.Length)
        {
            int instruction = delta[position++];
            if ((instruction & 0x80) != 0)
            {
                uint from = 0;
                int length = 0;
                for (int i = 0; i < 4; i++)
                {
                    if ((instruction & (1 << i)) != 0)
                    {
                        from |= (uint)delta[position++] << (8 * i);
                    }
                }

                for (int i = 0; i < 3; i++)
                {
                    if ((instruction & (0x10 << i)) != 0)
                    {
                        length |= delta[position++] << (8 * i);
                    }
                }

                length = length == 0 ? 0x10000 : length;
                source.AsSpan(checked((int)from), length).CopyTo(target.AsSpan(written));
                written += length;
            }
            else if (instruction != 0)
            {
                delta.AsSpan(position, instruction).CopyTo(target.AsSpan(written));
                position += instruction;
                written += instruction;
            }
            else
            {
                throw new GitFormatException("A delta has an unknown instruction.");
            }
        }

        return written == target.Length ? target : throw new GitFormatException("A delta ends early.");
    }

    private static long DeltaSize(byte[] delta, ref int position)
    {
        long size = 0;
        for (int shift = 0; ; shift += 7)
        {
            int c = delta[position++];
            size |= shift > 56 ? throw new GitFormatException("A delta has no size.") : (long)(c & 0x7f) << shift;
            if ((c & 0x80) == 0)
            {
                return size;
            }
        }
    }

    private static uint ReadUInt32(SafeFileHandle handle, long offset)
    {
        Span<byte> bytes = stackalloc byte[4];
        ReadExactly(handle, bytes, offset);
        return BinaryPrimitives.ReadUInt32BigEndian(bytes);
    }

    private static void ReadExactly(SafeFileHandle handle, Span<byte> target, long offset)
    {
        while (target.Length > 0)
        {
            int read = RandomAccess.Read(handle, target, offset);
            if (read == 0)
            {
                throw new GitFormatException("A pack file ends early.");
            }

            target = target[read..];
            offset += read;
        }
    }

    /// <summary>Reads on from a place in an open file, which it does not close.</summary>
    private sealed class HandleStream(SafeFileHandle handle, long position) : Stream
    {
        private long _position = position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            int read = RandomAccess.Read(handle, buffer, _position);
            _position += read;
            return read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
