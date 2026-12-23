using System.Buffers.Binary;
using System.Text;
using Folio.Core.IO;

namespace Folio.Core.Git;

/// <summary>Finds the commit HEAD names: in files (loose and packed) or in the reftable format.</summary>
internal static class GitHead
{
    private const int MaxLinks = 5;
    private const int MaxRefBytes = 32 * 1024;
    private const int MaxTableBytes = 64 * 1024 * 1024;
    private const int MaxNameBytes = 4096;

    /// <summary>The commit, or null for a repository without one.</summary>
    /// <exception cref="GitFormatException">The branches are not readable.</exception>
    /// <exception cref="IOException">They cannot be read now.</exception>
    public static GitId? Read(GitRepository repository)
    {
        string name = "HEAD";
        for (int i = 0; i <= MaxLinks; i++)
        {
            string folder = name == "HEAD" ? repository.GitDirectory : repository.CommonDirectory;
            string? value = repository.HasReftable ? ReadTables(repository, folder, name) : ReadFiles(repository, folder, name);
            if (value is null)
            {
                return null;
            }

            const string Link = "ref:";
            if (!value.StartsWith(Link, StringComparison.Ordinal))
            {
                return GitId.TryParse(value.AsSpan().Trim(), repository.IdLength, out GitId id) ? id : throw new GitFormatException("HEAD is not a commit.");
            }

            name = value[Link.Length..].Trim();
            if (!IsBranchName(name))
            {
                throw new GitFormatException("HEAD names no branch.");
            }
        }

        throw new GitFormatException("HEAD leads in a circle.");
    }

    /// <summary>
    /// The folders, besides the repository's own Git folder, in which something is written when the branch HEAD names moves. Git writes
    /// there after everything else a commit writes, and nothing in the Git folder itself has to follow. Never throws for what it finds.
    /// </summary>
    public static IReadOnlyList<string> BranchFolders(GitRepository repository)
    {
        try
        {
            if (repository.HasReftable)
            {
                // A linked worktree has its HEAD in tables of its own.
                return [.. new[] { repository.CommonDirectory, repository.GitDirectory }
                    .Distinct(StringComparer.Ordinal).Select(f => Path.Join(f, "reftable")).Where(GitRepository.IsPlainFolder)];
            }

            const string Link = "ref:";
            if (ReadFiles(repository, repository.GitDirectory, "HEAD") is not { } value || !value.StartsWith(Link, StringComparison.Ordinal)
                || value[Link.Length..].Trim() is not { } name || !IsBranchName(name))
            {
                return []; // a commit without a branch: HEAD itself is written
            }

            // A packed branch may have no folder yet: the closest one there is hears of the next.
            string folder = repository.CommonDirectory;
            foreach (string part in name.Split('/')[..^1])
            {
                string next = Path.Join(folder, part);
                if (!GitRepository.IsPlainFolder(next))
                {
                    break;
                }

                folder = next;
            }

            return [folder];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or GitFormatException or ArgumentException or NotSupportedException)
        {
            return [];
        }
    }

    // The name becomes a path below the Git folder.
    private static bool IsBranchName(string name) =>
        name.StartsWith("refs/", StringComparison.Ordinal)
        && !name.Split('/').Any(part => part.Length == 0 || part.StartsWith('.'))
        && name.AsSpan().IndexOfAny("\\:*?\"<>|\0") < 0
        && !name.Contains("..", StringComparison.Ordinal);

    private static string? ReadFiles(GitRepository repository, string folder, string name)
    {
        string file = folder;
        foreach (string part in name.Split('/'))
        {
            file = Path.Join(file, part);
            GitRepository.RefuseLink(file);
        }

        // Packing moves a branch from its own file into packed-refs: one missing in both may have moved in between.
        return ReadLoose(file) ?? (name == "HEAD" ? null : ReadPacked(repository, name) ?? ReadLoose(file));
    }

    private static string? ReadLoose(string file)
    {
        if (Directory.Exists(file))
        {
            return null; // "refs/heads/a" while the branch "a/b" exists
        }

        return GitRepository.ReadOwnText(file, MaxRefBytes);
    }

    private static string? ReadPacked(GitRepository repository, string name)
    {
        string? text = GitRepository.ReadOwnText(Path.Join(repository.CommonDirectory, "packed-refs"), MaxTableBytes);
        foreach (ReadOnlySpan<char> line in text.AsSpan().EnumerateLines())
        {
            if (line.Length > (repository.IdLength * 2) + 1 && line[repository.IdLength * 2] == ' ' && line[((repository.IdLength * 2) + 1)..].Equals(name, StringComparison.Ordinal))
            {
                return line[..(repository.IdLength * 2)].ToString();
            }
        }

        return null;
    }

    // https://git-scm.com/docs/reftable: the tables of the stack, the newest first; the first that has the name decides.
    private static string? ReadTables(GitRepository repository, string folder, string name)
    {
        string stack = Path.Join(folder, "reftable");
        GitRepository.RefuseLink(stack);
        for (int attempt = 0; ; attempt++)
        {
            string[] tables = (GitRepository.ReadOwnText(Path.Join(stack, "tables.list"), MaxConfigListBytes) ?? string.Empty)
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            try
            {
                for (int i = tables.Length - 1; i >= 0; i--)
                {
                    if (tables[i] != Path.GetFileName(tables[i]) || tables[i].Contains(':', StringComparison.Ordinal))
                    {
                        throw new GitFormatException("A table name is not a file name.");
                    }

                    GitRepository.RefuseLink(Path.Join(stack, tables[i]));
                    byte[] table = SharedFile.ReadUpTo(Path.Join(stack, tables[i]), MaxTableBytes + 1L);
                    if (table.Length > MaxTableBytes)
                    {
                        throw new GitFormatException("A reftable is larger than expected.");
                    }

                    if (FindInTable(table, Encoding.UTF8.GetBytes(name), out string? value))
                    {
                        return value;
                    }
                }

                return null;
            }
            catch (FileNotFoundException) when (attempt < 3)
            {
                // The stack was compacted between the list and the table: read the list again.
            }
        }
    }

    private const int MaxConfigListBytes = 1024 * 1024;

    // True when the table has a record of the name; the value is null when it records that the branch was deleted.
    internal static bool FindInTable(byte[] table, byte[] name, out string? value)
    {
        value = null;
        if (table.Length < 24 || !table.AsSpan(0, 4).SequenceEqual("REFT"u8) || table[4] is not (1 or 2))
        {
            throw new GitFormatException("Not a reftable.");
        }

        int header = table[4] == 1 ? 24 : 28;
        int idLength = table[4] == 2 && table.AsSpan(24, 4).SequenceEqual("s256"u8) ? GitId.Sha256Length : GitId.Sha1Length;
        int footer = header + 44;
        int blockSize = UInt24(table, 5);
        int block = 0;
        while (block < table.Length - footer)
        {
            int start = block == 0 ? header : block;
            if (table[start] != (byte)'r')
            {
                return false;
            }

            int length = UInt24(table, start + 1);
            int end = checked(block + length);
            if (length < 6 || end > table.Length)
            {
                throw new GitFormatException("A reftable block is damaged.");
            }

            int records = end - 2 - (3 * BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(end - 2)));
            int position = start + 4;
            byte[] previous = [];
            while (position < records)
            {
                int prefix = Varint(table, ref position);
                int suffixAndType = Varint(table, ref position);
                int suffix = suffixAndType >> 3;
                if (prefix > previous.Length || suffix > records - position || prefix + suffix > MaxNameBytes) // each name repeats the start of the one before
                {
                    throw new GitFormatException("A reftable record is damaged.");
                }

                byte[] current = [.. previous.AsSpan(0, prefix), .. table.AsSpan(position, suffix)];
                position += suffix;
                _ = Varint(table, ref position);
                bool found = current.AsSpan().SequenceEqual(name);
                switch (suffixAndType & 7)
                {
                    case 0:
                        break;
                    case 1:
                        value = found ? GitId.Read(table.AsSpan(position, idLength)).ToHex(idLength) : null;
                        position += idLength;
                        break;
                    case 2:
                        value = found ? GitId.Read(table.AsSpan(position, idLength)).ToHex(idLength) : null;
                        position += 2 * idLength;
                        break;
                    case 3:
                        int target = Varint(table, ref position);
                        value = found ? "ref: " + Encoding.UTF8.GetString(table, position, target) : null;
                        position += target;
                        break;
                    default:
                        throw new GitFormatException("A reftable record is of an unknown kind.");
                }

                if (found)
                {
                    return true;
                }

                previous = current;
            }

            // Blocks are padded to the block size unless the next one follows directly.
            block = blockSize == 0 || (end < table.Length && table[end] != 0) ? end : checked(block + Math.Max(blockSize, length));
        }

        return false;
    }

    private static int UInt24(byte[] data, int offset) => (data[offset] << 16) | (data[offset + 1] << 8) | data[offset + 2];

    /// <summary>The variable-width number of pack offsets, the index (version 4) and reftables.</summary>
    internal static int Varint(ReadOnlySpan<byte> data, ref int position)
    {
        int c = data[position++];
        int value = c & 0x7f;
        while ((c & 0x80) != 0)
        {
            c = data[position++];
            value = checked(((value + 1) << 7) | (c & 0x7f));
            if (value < 0)
            {
                throw new GitFormatException("A number is too large.");
            }
        }

        return value;
    }
}
