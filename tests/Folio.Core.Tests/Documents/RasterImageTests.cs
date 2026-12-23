using System.Buffers.Binary;
using System.Text;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Session;
using Folio.Core.Watching;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Folio.Core.Tests.Documents;

/// <summary>
/// Image files as documents without text (folio-d64.9, ADR 0875): what the headers say, also for damaged and hostile ones, and that no
/// path through Core treats the bytes as text, writes them or compares them as lines.
/// </summary>
public sealed class RasterImageTests
{
    private const string PngPath = @"C:\work\shot.png";

    private static byte[] Join(params byte[][] parts) => [.. parts.SelectMany(p => p)];

    private static byte[] Ascii(string text) => Encoding.Latin1.GetBytes(text);

    private static byte[] Big32(uint value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] Chunk(string type, byte[] data) => Join(Big32((uint)data.Length), Ascii(type), data, new byte[4]);

    /// <summary>The structure of a PNG; the pixels are not a real picture, which nothing here may notice.</summary>
    internal static byte[] Png(uint width, uint height, byte seed = 1) => Join(
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A],
        Chunk("IHDR", Join(Big32(width), Big32(height), [8, 6, 0, 0, 0])),
        Chunk("IDAT", [seed, 0, 0x0A, 0x0D, 0xFF]),
        Chunk("IEND", []));

    private static byte[] Gif(ushort width, ushort height) => Join(
        Ascii("GIF89a"), [(byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8), 0x80, 0, 0], new byte[6],
        [0x21, 0xF9, 4, 0, 0, 0, 0, 0],
        [0x2C, 0, 0, 0, 0, 1, 0, 1, 0, 0, 2, 2, 0x3B, 0x3B, 0],
        [0x3B]);

    private static byte[] Jpeg(ushort width, ushort height) => Join(
        [0xFF, 0xD8],
        [0xFF, 0xE1, 0, 15, 0xFF, 0xD8, 0xFF, 0xC0, 0, 7, 8, 0, 9, 0, 9, 0xFF, 0xD9], // a thumbnail with its own size and end
        [0xFF, 0xFF, 0xC2, 0, 11, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 1, 1, 0x11, 0],
        [0xFF, 0xDA, 0, 2, 0x12, 0xFF, 0, 0x34],
        [0xFF, 0xD9]);

    private static byte[] WebP(string kind, params byte[] data)
    {
        byte[] body = Join(Ascii("WEBP"), Ascii(kind), [(byte)data.Length, 0, 0, 0], data);
        return Join(Ascii("RIFF"), [(byte)body.Length, 0, 0, 0], body);
    }

    public static TheoryData<byte[], ImageFormat, int, int> Pictures => new()
    {
        { Png(640, 480), ImageFormat.Png, 640, 480 },
        { Gif(300, 2), ImageFormat.Gif, 300, 2 },
        { Jpeg(1920, 1080), ImageFormat.Jpeg, 1920, 1080 },
        { WebP("VP8X", 0, 0, 0, 0, 0xFF, 1, 0, 0x2B, 1, 0), ImageFormat.WebP, 512, 300 },
        { WebP("VP8L", 0x2F, 0x7F, 0x40, 0x0C, 0, 0, 0, 0, 0, 0), ImageFormat.WebP, 128, 50 },
        { WebP("VP8 ", 0, 0, 0, 0x9D, 0x01, 0x2A, 0x40, 0x01, 0xF0, 0x40), ImageFormat.WebP, 320, 240 },
    };

    [Theory]
    [MemberData(nameof(Pictures))]
    public void The_header_says_format_and_size_and_a_cut_file_is_not_complete(byte[] bytes, ImageFormat format, int width, int height)
    {
        Assert.Equal(new ImageInfo(format, width, height, true), RasterImage.Read(bytes));

        ImageInfo? cut = RasterImage.Read(bytes.AsSpan(0, bytes.Length - 1));
        if (format == ImageFormat.WebP && bytes.Length - 1 < 30)
        {
            Assert.Null(cut); // the size itself is cut
        }
        else
        {
            Assert.Equal(new ImageInfo(format, width, height, false), cut);
        }
    }

    [Theory]
    [MemberData(nameof(Pictures))]
    public void No_cut_or_changed_byte_makes_the_reader_throw_or_loop(byte[] bytes, ImageFormat format, int width, int height)
    {
        Assert.Equal((format, width, height), (RasterImage.Read(bytes)!.Format, RasterImage.Read(bytes)!.Width, RasterImage.Read(bytes)!.Height));
        for (int length = 0; length < bytes.Length; length++)
        {
            Assert.NotEqual(true, RasterImage.Read(bytes.AsSpan(0, length))?.IsComplete);
        }

        for (int at = 0; at < bytes.Length; at++)
        {
            foreach (byte value in new byte[] { 0, 0x7F, 0x80, 0xFF })
            {
                byte[] changed = [.. bytes];
                changed[at] = value;
                ImageInfo? info = RasterImage.Read(changed);
                Assert.True(info is null or { Width: > 0, Height: > 0 });
            }
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("# notes\n")]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'/>")]
    [InlineData("GIF89")]
    public void Anything_else_is_not_an_image(string text) => Assert.Null(RasterImage.Read(Ascii(text)));

    [Theory]
    [InlineData(0u, 5u)]
    [InlineData(5u, 0u)]
    [InlineData(0x8000_0000u, 5u)]
    public void A_size_no_picture_can_have_is_not_an_image(uint width, uint height) => Assert.Null(RasterImage.Read(Png(width, height)));

    [Fact]
    public void A_claimed_size_is_counted_without_overflow() =>
        Assert.Equal((long)int.MaxValue * int.MaxValue, RasterImage.Read(Png(int.MaxValue, int.MaxValue))!.Pixels);

    [Theory]
    [InlineData("a.png", true)]
    [InlineData(@"C:\x\A.JPeG", true)]
    [InlineData("a.jpg", true)]
    [InlineData("a.gif", true)]
    [InlineData("a.webp", true)]
    [InlineData("a.svg", false)] // text
    [InlineData("a.png.md", false)]
    [InlineData("png", false)]
    [InlineData(null, false)]
    public void The_extension_decides_what_is_read_as_a_picture(string? path, bool expected) => Assert.Equal(expected, RasterImage.IsRasterPath(path));

    // ---- the document ----

    [Fact]
    public async Task An_image_opens_without_text_and_cannot_be_edited_encoded_or_saved()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "shot.png");
        byte[] bytes = Png(640, 480);
        await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);

        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(DocumentLoadStatus.Loaded, load.Status);
        TextDocument document = load.Document!;
        Assert.False(document.IsText);
        Assert.Equal(ReadOnlyReason.NotText, document.ReadOnlyReason);
        Assert.Equal(string.Empty, document.Text);
        Assert.Equal(new ImageInfo(ImageFormat.Png, 640, 480, true), document.Image);
        Assert.Equal(bytes.Length, document.Disk!.Length);
        Assert.Throws<InvalidOperationException>(() => document.ApplyEdits([new TextEdit(1, 1, 1, 1, "x")]));
        Assert.ThrowsAny<InvalidOperationException>(() => DocumentCodec.Encode(document));
        await Assert.ThrowsAnyAsync<Exception>(() => DocumentFile.SaveAsync(document, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.Same(document.Image, document.WithDisk(document.Disk with { Path = @"C:\other.png" }).Image);
    }

    /// <summary>Text with an image's extension, and an image's bytes with a text's: the name decides, never a guess.</summary>
    [Fact]
    public void The_name_decides_whether_bytes_are_text()
    {
        TextDocument text = DiskContent.FromBytes(PngPath, Ascii("just text\n")).Document!;
        Assert.False(text.IsText);
        Assert.Null(text.Image);
        Assert.Equal(DocumentLoadStatus.Binary, DiskContent.FromBytes(@"C:\work\shot.txt", Png(1, 1)).Status);
    }

    // ---- changes on disk ----

    private static DocumentChangeStateMachine Machine(TextDocument buffer, WatchMode mode, FakeTimeProvider time) =>
        new(PngPath, buffer.Disk!.Sha256, mode, false, time, null);

    private static FileChange Change(FakeTimeProvider time, FileChangeKind kind) => new(time.GetUtcNow(), PngPath, kind, null, null);

    [Fact]
    public void Two_images_are_the_same_only_when_their_bytes_are()
    {
        TextDocument one = DiskContent.FromBytes(PngPath, Png(4, 4)).Document!;
        Assert.Equal(DiskComparisonResult.Same, DiskComparison.Compare(one, DiskContent.FromBytes(PngPath, Png(4, 4)).Document!));
        Assert.Equal(DiskComparisonResult.Different, DiskComparison.Compare(one, DiskContent.FromBytes(PngPath, Png(4, 4, seed: 2)).Document!));
        TextDocument empty = DiskContent.FromBytes(@"C:\work\empty.txt", []).Document!;
        Assert.Equal(DiskComparisonResult.Different, DiskComparison.Compare(one, empty)); // both have the text ""
    }

    [Fact]
    public void A_rewritten_image_is_loaded_again_by_itself()
    {
        var time = new FakeTimeProvider();
        TextDocument buffer = DiskContent.FromBytes(PngPath, Png(4, 4)).Document!;
        DocumentChangeStateMachine machine = Machine(buffer, WatchMode.Live, time);

        IReadOnlyList<DocumentChangeEffect> effects = machine.OnFileChange(Change(time, FileChangeKind.Changed), DiskContent.FromBytes(PngPath, Png(9, 9)), new BufferState(buffer, false));

        Assert.Equal(9, Assert.Single(effects.OfType<ReloadRequested>()).Content.Document!.Image!.Width);
        Assert.Null(machine.Notice);
    }

    [Fact]
    public void The_notices_about_an_image_offer_no_comparison_and_no_unsaved_copy()
    {
        var time = new FakeTimeProvider();
        TextDocument buffer = DiskContent.FromBytes(PngPath, Png(4, 4)).Document!;
        var state = new BufferState(buffer, false);
        DocumentChangeStateMachine machine = Machine(buffer, WatchMode.Monitored, time);

        machine.OnFileChange(Change(time, FileChangeKind.Changed), DiskContent.FromBytes(PngPath, Png(9, 9)), state);
        Assert.Equal(ExternalChangeKind.ChangedOnDisk, machine.Notice!.Kind);
        Assert.Equal(ExternalChangeActions.Reload | ExternalChangeActions.KeepMine, machine.Notice.Actions);

        machine.OnFileChange(Change(time, FileChangeKind.Deleted), null, state);
        time.Advance(TimeSpan.FromMinutes(1));
        machine.ProcessDue(state);
        Assert.Equal(ExternalChangeKind.Deleted, machine.Notice!.Kind);
        Assert.Equal(ExternalChangeActions.Close, machine.Notice.Actions);
    }
}
