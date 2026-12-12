using System.Buffers.Binary;

namespace Folio.Core.Clipboard;

/// <summary>
/// The "PNG" clipboard format as a file (folio-9om, ADR 0812). A clipboard block is a whole global allocation, which may be
/// padded past the data; the file ends at the IEND chunk.
/// </summary>
public static class PngBlock
{
    private static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>True when <paramref name="bytes"/> starts with the PNG signature.</summary>
    public static bool HasSignature(ReadOnlySpan<byte> bytes) => bytes.StartsWith(Signature);

    /// <summary>
    /// <paramref name="block"/> cut after its IEND chunk. When the chunks cannot be walked to an IEND (not a PNG, or damaged)
    /// the block is returned whole, as it was read.
    /// </summary>
    public static byte[] TrimToEnd(byte[] block)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (!HasSignature(block))
        {
            return block;
        }

        long offset = Signature.Length;
        while (offset + 12 <= block.Length)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(block.AsSpan((int)offset));
            long end = offset + 12 + length; // length, type, data, CRC
            if (end > block.Length)
            {
                return block;
            }

            if (block.AsSpan((int)offset + 4, 4).SequenceEqual("IEND"u8))
            {
                return end == block.Length ? block : block[..(int)end];
            }

            offset = end;
        }

        return block;
    }
}
