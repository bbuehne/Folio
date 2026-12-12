using System.Buffers.Binary;
using Folio.Core.Clipboard;
using Xunit;

namespace Folio.Core.Tests.Clipboard;

/// <summary>
/// The clipboard's image blocks as files (folio-9om, ADR 0812): CF_DIB gets a BITMAPFILEHEADER with the right pixel offset
/// for each header kind; the "PNG" block is cut after IEND.
/// </summary>
public sealed class ClipboardImageBlockTests
{
    /// <summary>A BITMAPINFOHEADER-family header of <paramref name="headerSize"/> bytes followed by <paramref name="tail"/> bytes.</summary>
    private static byte[] Dib(int headerSize, ushort bitCount, uint compression = 0, uint colorsUsed = 0, int tail = 16)
    {
        var dib = new byte[headerSize + tail];
        BinaryPrimitives.WriteInt32LittleEndian(dib, headerSize);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(4), 2); // width
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8), 2); // height
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(12), 1); // planes
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(14), bitCount);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(16), compression);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(32), colorsUsed);
        return dib;
    }

    private static (uint Size, uint Offset) FileHeader(byte[] file)
    {
        Assert.Equal((byte)'B', file[0]);
        Assert.Equal((byte)'M', file[1]);
        Assert.Equal(0u, BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(6))); // reserved
        return (BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(2)), BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(10)));
    }

    [Fact]
    public void A_32_bit_info_header_dib_has_its_pixels_right_after_the_header()
    {
        byte[] dib = Dib(40, 32);

        byte[] file = DibFile.ToBmpFile(dib);

        Assert.Equal(((uint)(14 + dib.Length), 54u), FileHeader(file));
        Assert.Equal(dib, file[14..]);
    }

    [Fact]
    public void Bitfields_masks_after_an_info_header_move_the_pixels()
    {
        Assert.Equal(54u + 12, FileHeader(DibFile.ToBmpFile(Dib(40, 32, compression: 3))).Offset);
        Assert.Equal(54u + 16, FileHeader(DibFile.ToBmpFile(Dib(40, 32, compression: 6))).Offset);
    }

    [Fact]
    public void A_v5_header_holds_its_masks_inside()
    {
        Assert.Equal(14u + 124, FileHeader(DibFile.ToBmpFile(Dib(124, 32, compression: 3))).Offset);
    }

    [Fact]
    public void A_palette_is_counted_from_the_bit_count_or_colours_used()
    {
        Assert.Equal(54u + (256 * 4), FileHeader(DibFile.ToBmpFile(Dib(40, 8, tail: 1100))).Offset);
        Assert.Equal(54u + (16 * 4), FileHeader(DibFile.ToBmpFile(Dib(40, 8, colorsUsed: 16, tail: 100))).Offset);
        Assert.Equal(54u + (2 * 4), FileHeader(DibFile.ToBmpFile(Dib(40, 1))).Offset);
    }

    [Fact]
    public void A_core_header_uses_three_byte_palette_entries()
    {
        var dib = new byte[12 + 48 + 8];
        BinaryPrimitives.WriteInt32LittleEndian(dib, 12);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(10), 4); // 16 colours

        Assert.Equal(14u + 12 + 48, FileHeader(DibFile.ToBmpFile(dib)).Offset);
    }

    [Theory]
    [InlineData(new byte[] { 1, 2 })]
    [InlineData(new byte[] { 41, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 })]
    public void Not_a_dib_is_refused(byte[] block)
    {
        Assert.Throws<InvalidDataException>(() => DibFile.ToBmpFile(block));
    }

    [Fact]
    public void A_palette_running_past_the_block_is_refused()
    {
        Assert.Throws<InvalidDataException>(() => DibFile.ToBmpFile(Dib(40, 8, tail: 10)));
    }

    private static readonly byte[] TinyPng =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0, 0, 0, 2, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 7, 7, 1, 2, 3, 4,
        0, 0, 0, 0, (byte)'I', (byte)'E', (byte)'N', (byte)'D', 0xAE, 0x42, 0x60, 0x82,
    ];

    [Fact]
    public void A_padded_png_block_is_cut_after_iend()
    {
        byte[] padded = [.. TinyPng, 0, 0, 0, 0, 0, 0, 0];

        Assert.Equal(TinyPng, PngBlock.TrimToEnd(padded));
    }

    [Fact]
    public void An_exact_png_block_is_returned_as_is()
    {
        Assert.Same(TinyPng, PngBlock.TrimToEnd(TinyPng));
    }

    [Fact]
    public void A_damaged_or_foreign_block_is_kept_whole()
    {
        byte[] truncated = TinyPng[..20];
        byte[] foreign = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13];

        Assert.Same(truncated, PngBlock.TrimToEnd(truncated));
        Assert.Same(foreign, PngBlock.TrimToEnd(foreign));
        Assert.True(PngBlock.HasSignature(TinyPng));
        Assert.False(PngBlock.HasSignature(foreign));
    }
}
