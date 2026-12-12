using System.Buffers.Binary;

namespace Folio.Core.Clipboard;

/// <summary>
/// Turns the clipboard's CF_DIB block (a BITMAPINFO header, colour table or masks, then the pixels) into a .bmp file by
/// putting the 14-byte BITMAPFILEHEADER in front (folio-9om, ADR 0812), so any BMP decoder can read it. Pure.
/// </summary>
public static class DibFile
{
    private const int FileHeaderSize = 14;
    private const int CoreHeaderSize = 12; // BITMAPCOREHEADER
    private const int InfoHeaderSize = 40; // BITMAPINFOHEADER
    private const uint BiBitFields = 3;
    private const uint BiAlphaBitFields = 6;

    /// <summary>The .bmp file for <paramref name="dib"/>.</summary>
    /// <exception cref="InvalidDataException">The block is not a DIB this method understands.</exception>
    public static byte[] ToBmpFile(ReadOnlySpan<byte> dib)
    {
        if (dib.Length < 4)
        {
            throw new InvalidDataException("The bitmap is too short to have a header.");
        }

        int headerSize = BinaryPrimitives.ReadInt32LittleEndian(dib);
        if (headerSize is not (CoreHeaderSize or InfoHeaderSize or 52 or 56 or 108 or 124) || dib.Length < headerSize)
        {
            throw new InvalidDataException($"Unknown bitmap header size {headerSize}.");
        }

        long tableBytes;
        if (headerSize == CoreHeaderSize)
        {
            int bitCount = BinaryPrimitives.ReadUInt16LittleEndian(dib[10..]);
            tableBytes = bitCount <= 8 ? (1L << bitCount) * 3 : 0;
        }
        else
        {
            int bitCount = BinaryPrimitives.ReadUInt16LittleEndian(dib[14..]);
            uint compression = BinaryPrimitives.ReadUInt32LittleEndian(dib[16..]);
            uint colorsUsed = BinaryPrimitives.ReadUInt32LittleEndian(dib[32..]);
            long colors = colorsUsed != 0 ? colorsUsed : bitCount is > 0 and <= 8 ? 1L << bitCount : 0;
            // A plain BITMAPINFOHEADER carries its channel masks after the header; the larger headers hold them inside.
            long masks = headerSize == InfoHeaderSize ? compression switch { BiBitFields => 12, BiAlphaBitFields => 16, _ => 0 } : 0;
            tableBytes = masks + (colors * 4);
        }

        long pixelOffset = FileHeaderSize + headerSize + tableBytes;
        long fileSize = FileHeaderSize + (long)dib.Length;
        if (pixelOffset > fileSize || fileSize > int.MaxValue)
        {
            throw new InvalidDataException("The bitmap's colour table runs past its end.");
        }

        var file = new byte[fileSize];
        file[0] = (byte)'B';
        file[1] = (byte)'M';
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(2), (uint)fileSize);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(10), (uint)pixelOffset);
        dib.CopyTo(file.AsSpan(FileHeaderSize));
        return file;
    }
}
