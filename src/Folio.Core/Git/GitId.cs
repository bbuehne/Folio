using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace Folio.Core.Git;

/// <summary>The data of a repository is not in a form Folio understands. Never shown: the reader then has no answer.</summary>
internal sealed class GitFormatException(string message) : Exception(message);

/// <summary>An object name: 20 bytes in a SHA-1 repository, 32 in a SHA-256 one (the rest is zero).</summary>
internal readonly record struct GitId(ulong A, ulong B, ulong C, ulong D)
{
    public const int Sha1Length = 20;
    public const int Sha256Length = 32;

    public static GitId Read(ReadOnlySpan<byte> bytes)
    {
        Span<byte> padded = stackalloc byte[Sha256Length];
        padded.Clear();
        bytes.CopyTo(padded);
        return new GitId(
            BinaryPrimitives.ReadUInt64BigEndian(padded),
            BinaryPrimitives.ReadUInt64BigEndian(padded[8..]),
            BinaryPrimitives.ReadUInt64BigEndian(padded[16..]),
            BinaryPrimitives.ReadUInt64BigEndian(padded[24..]));
    }

    /// <summary>Reads exactly <paramref name="length"/> bytes written as hex digits.</summary>
    public static bool TryParse(ReadOnlySpan<char> hex, int length, out GitId id)
    {
        id = default;
        if (hex.Length != length * 2)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[Sha256Length];
        if (Convert.FromHexString(hex, bytes, out _, out int written) != System.Buffers.OperationStatus.Done || written != length)
        {
            return false;
        }

        id = Read(bytes[..length]);
        return true;
    }

    public void Write(Span<byte> target)
    {
        Span<byte> all = stackalloc byte[Sha256Length];
        BinaryPrimitives.WriteUInt64BigEndian(all, A);
        BinaryPrimitives.WriteUInt64BigEndian(all[8..], B);
        BinaryPrimitives.WriteUInt64BigEndian(all[16..], C);
        BinaryPrimitives.WriteUInt64BigEndian(all[24..], D);
        all[..target.Length].CopyTo(target);
    }

    public string ToHex(int length)
    {
        Span<byte> bytes = stackalloc byte[length];
        Write(bytes);
        return Convert.ToHexStringLower(bytes);
    }

    /// <summary>The name Git gives an object: the hash of "type length NUL content".</summary>
    [SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "The object name format of SHA-1 repositories; not used to protect anything.")]
    public static GitId Hash(string type, int idLength, ReadOnlySpan<byte> content)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(idLength == Sha256Length ? HashAlgorithmName.SHA256 : HashAlgorithmName.SHA1);
        hash.AppendData(Encoding.ASCII.GetBytes($"{type} {content.Length}\0"));
        hash.AppendData(content);
        Span<byte> result = stackalloc byte[Sha256Length];
        return Read(result[..hash.GetHashAndReset(result)]);
    }
}
