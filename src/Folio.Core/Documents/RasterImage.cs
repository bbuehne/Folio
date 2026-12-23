using System.Buffers.Binary;

namespace Folio.Core.Documents;

/// <summary>The image formats Folio shows as pictures. SVG is not here: it is text (ADR 0875).</summary>
public enum ImageFormat
{
    Png = 0,
    Jpeg,
    Gif,
    WebP,
}

/// <summary>What the first bytes of an image file say (ADR 0875).</summary>
/// <param name="Format">The format, by content; the extension may say another one.</param>
/// <param name="Width">Pixels, as stored (a JPEG may be shown turned).</param>
/// <param name="Height">Pixels, as stored.</param>
/// <param name="IsComplete">False when the end of the file is missing, most often because it is being written.</param>
public sealed record ImageInfo(ImageFormat Format, int Width, int Height, bool IsComplete)
{
    public long Pixels => (long)Width * Height;
}

/// <summary>
/// Raster images (<c>.png .jpg .jpeg .gif .webp</c>): documents without text (ADR 0875). Reads only what the headers and the
/// structure of the file say; no pixel is ever decoded here. Safe for any input.
/// </summary>
public static class RasterImage
{
    /// <summary>
    /// The most pixels a picture may have to be shown. 100 million take about 400 MB decoded; a file that claims more may be a
    /// decompression bomb of a few kilobytes.
    /// </summary>
    public const long MaxPixels = 100_000_000;

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>True when Folio shows files with this path's extension as pictures and never reads them as text.</summary>
    public static bool IsRasterPath(string? path) =>
        Path.GetExtension(path)?.ToUpperInvariant() is ".PNG" or ".JPG" or ".JPEG" or ".GIF" or ".WEBP";

    /// <summary>Format, size and completeness; null when the bytes are none of the formats, or end before the size.</summary>
    public static ImageInfo? Read(ReadOnlySpan<byte> bytes)
    {
        ImageInfo? info = bytes.StartsWith(PngSignature) ? ReadPng(bytes)
            : bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8) ? ReadGif(bytes)
            : bytes.StartsWith("RIFF"u8) && bytes.Length >= 12 && bytes[8..].StartsWith("WEBP"u8) ? ReadWebP(bytes)
            : bytes.Length > 2 && bytes[0] == 0xFF && bytes[1] == 0xD8 ? ReadJpeg(bytes)
            : null;
        return info is { Width: > 0, Height: > 0 } ? info : null;
    }

    private static ImageInfo? ReadPng(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 24 || !bytes[12..].StartsWith("IHDR"u8))
        {
            return null;
        }

        uint width = BinaryPrimitives.ReadUInt32BigEndian(bytes[16..]);
        uint height = BinaryPrimitives.ReadUInt32BigEndian(bytes[20..]);
        if (width > int.MaxValue || height > int.MaxValue)
        {
            return null;
        }

        // Chunks: length, type, data, CRC. The last one is IEND; what follows it does not matter.
        bool complete = false;
        long at = PngSignature.Length;
        while (at + 12 <= bytes.Length)
        {
            ReadOnlySpan<byte> chunk = bytes[(int)at..];
            if (chunk[4..].StartsWith("IEND"u8))
            {
                complete = true;
                break;
            }

            at += 12L + BinaryPrimitives.ReadUInt32BigEndian(chunk);
        }

        return new ImageInfo(ImageFormat.Png, (int)width, (int)height, complete);
    }

    private static ImageInfo? ReadGif(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 13)
        {
            return null;
        }

        int width = BinaryPrimitives.ReadUInt16LittleEndian(bytes[6..]);
        int height = BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..]);
        return new ImageInfo(ImageFormat.Gif, width, height, EndsGif(bytes));
    }

    /// <summary>Walks the blocks of a GIF to its trailer.</summary>
    private static bool EndsGif(ReadOnlySpan<byte> bytes)
    {
        int at = 13 + ColorTable(bytes[10]);
        while (at < bytes.Length)
        {
            switch (bytes[at])
            {
                case 0x3B:
                    return true;
                case 0x21: // extension: label, then sub-blocks
                    at += 2;
                    break;
                case 0x2C when at + 10 < bytes.Length: // image: position, size, flags, color table, code size, then sub-blocks
                    at += 11 + ColorTable(bytes[at + 9]);
                    break;
                default:
                    return false;
            }

            while (at < bytes.Length && bytes[at] != 0)
            {
                at += 1 + bytes[at];
            }

            at++;
        }

        return false;

        static int ColorTable(byte flags) => (flags & 0x80) == 0 ? 0 : 3 << ((flags & 7) + 1);
    }

    private static ImageInfo? ReadWebP(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 30)
        {
            return null;
        }

        ReadOnlySpan<byte> data = bytes[20..];
        (int width, int height) = (0, 0);
        if (bytes[12..].StartsWith("VP8X"u8))
        {
            (width, height) = (1 + UInt24(data[4..]), 1 + UInt24(data[7..]));
        }
        else if (bytes[12..].StartsWith("VP8L"u8) && data[0] == 0x2F)
        {
            uint bits = BinaryPrimitives.ReadUInt32LittleEndian(data[1..]);
            (width, height) = (1 + (int)(bits & 0x3FFF), 1 + (int)((bits >> 14) & 0x3FFF));
        }
        else if (bytes[12..].StartsWith("VP8 "u8) && data[3] == 0x9D && data[4] == 0x01 && data[5] == 0x2A)
        {
            width = BinaryPrimitives.ReadUInt16LittleEndian(data[6..]) & 0x3FFF;
            height = BinaryPrimitives.ReadUInt16LittleEndian(data[8..]) & 0x3FFF;
        }

        bool complete = 8L + BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]) <= bytes.Length;
        return new ImageInfo(ImageFormat.WebP, width, height, complete);

        static int UInt24(ReadOnlySpan<byte> b) => b[0] | (b[1] << 8) | (b[2] << 16);
    }

    /// <summary>Walks the segments of a JPEG: the size is in its frame header, a thumbnail inside a segment is skipped.</summary>
    private static ImageInfo? ReadJpeg(ReadOnlySpan<byte> bytes)
    {
        (int width, int height) = (0, 0);
        int at = 2;
        while (at + 4 <= bytes.Length)
        {
            if (bytes[at] != 0xFF)
            {
                return null;
            }

            byte marker = bytes[at + 1];
            if (marker == 0xFF)
            {
                at++; // fill byte
                continue;
            }

            if (marker is 0x01 or (>= 0xD0 and <= 0xD8))
            {
                at += 2; // a marker without data
                continue;
            }

            if (marker == 0xDA)
            {
                break; // the pixels follow
            }

            // SOF0 to SOF15 without the three other markers in that range (DHT, JPG, DAC)
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC) && at + 9 <= bytes.Length)
            {
                height = BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + 5)..]);
                width = BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + 7)..]);
            }

            at += 2 + BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + 2)..]);
        }

        // In the pixel data FF is always followed by 00 or a restart marker, so FF D9 is the end of the image.
        bool complete = at < bytes.Length && bytes[at..].LastIndexOf([(byte)0xFF, (byte)0xD9]) >= 0;
        return new ImageInfo(ImageFormat.Jpeg, width, height, complete);
    }
}
