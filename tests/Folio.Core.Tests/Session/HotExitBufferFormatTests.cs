using Folio.Core.Documents;
using Folio.Core.Session;
using Folio.Core.Tests.Documents;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Session;

/// <summary>Hot-exit buffers rebuild the exact TextDocument (SPEC 5.3): text, encoding, BOM, every line ending.</summary>
public sealed class HotExitBufferFormatTests
{
    public static TheoryData<string> EncodingFixtures()
    {
        // Every fixture in fixtures/encoding (EncodingFixtureTests checks the folder matches MANIFEST.json).
        var data = new TheoryData<string>();
        foreach (string name in Directory.GetFiles(TestFiles.EncodingFixtures, "*.md").Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal))
        {
            data.Add(name);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EncodingFixtures))]
    public async Task EveryEncodingFixture_AfterEdits_RoundTripsExactly(string file)
    {
        using var temp = new TempDirectory();
        string path = temp.CopyFixture(Path.Combine(TestFiles.EncodingFixtures, file));
        TextDocument original = await TempSessionDir.LoadAsync(path);

        // Edits at the start, in the middle and at the end, with inserted line breaks and non-ASCII text.
        TextDocument edited = original.ApplyEdits([TextEdit.Insert(1, 1, "Edited ü 𝄞 ✓\nsecond\r\n")]);
        edited = edited.ApplyEdits([TextEdit.Insert(edited.LineCount, edited.GetLineText(edited.LineCount).Length + 1, "\ntail")]);
        Assert.NotEqual(original.Text, edited.Text);

        foreach (TextDocument document in new[] { original, edited })
        {
            byte[] bytes = HotExitBufferFormat.Serialize(document, "tab-1");
            Assert.True(HotExitBufferFormat.TryDeserialize(bytes, out string tabId, out TextDocument? restored, out string error), error);
            Assert.Equal("tab-1", tabId);
            SessionAssert.SameDocument(document, restored!);
        }
    }

    [Fact]
    public void SplitCrThenLf_KeepsTwoLines()
    {
        // A CR inserted before an existing LF terminator: two lines in memory although the characters read "\r\n".
        TextDocument document = TextDocument.Create("a\nb", DocumentEncoding.Utf8, LineEnding.Cr)
            .ApplyEdits([TextEdit.Insert(1, 2, "\n")]);
        Assert.Equal("a\r\nb", document.Text);
        Assert.Equal(3, document.LineCount);
        Assert.Equal([2], document.GetSplitCrLfOffsets());

        byte[] bytes = HotExitBufferFormat.Serialize(document, "t");
        Assert.True(HotExitBufferFormat.TryDeserialize(bytes, out _, out TextDocument? restored, out string error), error);
        SessionAssert.SameDocument(document, restored!);
        Assert.Equal(LineEnding.Cr, restored!.GetLineEnding(1));
        Assert.Equal(LineEnding.Lf, restored.GetLineEnding(2));
    }

    [Fact]
    public void MixedEndingsWithEveryKind_RoundTrip()
    {
        TextDocument document = TextDocument.Create("one\r\ntwo\nthree\rfour\r\r\n\n", DocumentEncoding.Utf16BeBom, LineEnding.CrLf);
        byte[] bytes = HotExitBufferFormat.Serialize(document, "t");
        Assert.True(HotExitBufferFormat.TryDeserialize(bytes, out _, out TextDocument? restored, out string error), error);
        SessionAssert.SameDocument(document, restored!);
        Assert.Equal(LineEndingStyle.Mixed, restored!.LineEndingStyle);
    }

    [Fact]
    public void LoneSurrogate_IsKeptExactly()
    {
        // Possible after an edit that splits a surrogate pair; UTF-8 cannot hold it, so the payload falls back to UTF-16.
        TextDocument document = TextDocument.Create("x\uD834y\n", DocumentEncoding.Utf8, LineEnding.Lf);
        byte[] bytes = HotExitBufferFormat.Serialize(document, "t");
        Assert.True(HotExitBufferFormat.TryDeserialize(bytes, out _, out TextDocument? restored, out string error), error);
        Assert.Equal(document.Text, restored!.Text);
        Assert.Equal('\uD834', restored.Text[1]);
    }

    [Theory]
    [InlineData(TextEncodingKind.Utf8, false)]
    [InlineData(TextEncodingKind.Utf8, true)]
    [InlineData(TextEncodingKind.Utf16LittleEndian, false)]
    [InlineData(TextEncodingKind.Utf16BigEndian, true)]
    [InlineData(TextEncodingKind.Utf32LittleEndian, true)]
    [InlineData(TextEncodingKind.Utf32BigEndian, true)]
    [InlineData(TextEncodingKind.Windows1252, false)]
    public void EveryEncoding_AndDiskState_RoundTrip(TextEncodingKind kind, bool bom)
    {
        var disk = new DiskState(Here(@"C:\docs\file.md"), new string('a', 64), 1234, new DateTime(2026, 5, 6, 7, 8, 9, 123, DateTimeKind.Utc).AddTicks(4567));
        TextDocument document = TextDocument.Create("caf\u00e9 \u20ac\r\nline\n", new DocumentEncoding(kind, bom), LineEnding.CrLf, disk);
        byte[] bytes = HotExitBufferFormat.Serialize(document, "t");
        Assert.True(HotExitBufferFormat.TryDeserialize(bytes, out _, out TextDocument? restored, out string error), error);
        SessionAssert.SameDocument(document, restored!);
        Assert.Equal(disk.LastWriteTimeUtc.Ticks, restored!.Disk!.LastWriteTimeUtc.Ticks);
    }

    [Fact]
    public void ReadOnlyDocument_KeepsItsReason()
    {
        DocumentLoadResult loaded = DocumentCodec.Decode([0x61, 0xE9, 0x62, 0xC3, 0xA9], cancellationToken: TestContext.Current.CancellationToken); // damaged UTF-8 next to valid UTF-8
        TextDocument document = loaded.Document!;
        Assert.True(document.IsReadOnly);
        byte[] bytes = HotExitBufferFormat.Serialize(document, "t");
        Assert.True(HotExitBufferFormat.TryDeserialize(bytes, out _, out TextDocument? restored, out string error), error);
        SessionAssert.SameDocument(document, restored!);
    }

    [Fact]
    public void Serialize_IsDeterministic()
    {
        TextDocument document = TextDocument.Create("same\n", DocumentEncoding.Utf8, LineEnding.Lf);
        Assert.Equal(HotExitBufferFormat.Serialize(document, "t"), HotExitBufferFormat.Serialize(document, "t"));
        Assert.NotEqual(HotExitBufferFormat.Serialize(document, "t"), HotExitBufferFormat.Serialize(document, "u"));
    }

    [Fact]
    public void DamagedBytes_NeverThrow_AndAreRejected()
    {
        TextDocument document = TextDocument.Create("a\r\nb\rc\n", DocumentEncoding.Utf8Bom, LineEnding.CrLf)
            .ApplyEdits([TextEdit.Insert(1, 2, "\n")]);
        byte[] good = HotExitBufferFormat.Serialize(document, "tab");

        for (int length = 0; length < good.Length; length++)
        {
            Assert.False(HotExitBufferFormat.TryDeserialize(good.AsSpan(0, length), out _, out _, out string error));
            Assert.NotEmpty(error);
        }

        // Single-byte damage anywhere either is rejected or (for bytes inside the text) yields a valid document;
        // the store's SHA-256 check rejects those before this parser runs. The parser itself must never throw.
        for (int i = 0; i < good.Length; i++)
        {
            byte[] bad = (byte[])good.Clone();
            bad[i] ^= 0x5A;
            _ = HotExitBufferFormat.TryDeserialize(bad, out _, out _, out _);
        }
    }

    [Fact]
    public void Restore_RejectsInvalidSplitOffsets()
    {
        Assert.Throws<ArgumentException>(() => TextDocument.Restore("a\nb", [1], DocumentEncoding.Utf8, LineEnding.Lf, null, ReadOnlyReason.None));
        Assert.Throws<ArgumentException>(() => TextDocument.Restore("a\r\nb\r\nc", [2, 2], DocumentEncoding.Utf8, LineEnding.Lf, null, ReadOnlyReason.None));
        Assert.Throws<ArgumentException>(() => TextDocument.Restore("a\r\n", [3], DocumentEncoding.Utf8, LineEnding.Lf, null, ReadOnlyReason.None));
    }

    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef.fhx", true)]
    [InlineData("0123456789ABCDEF0123456789abcdef0123456789abcdef0123456789abcdef.fhx", false)]
    [InlineData("..\\23456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef.fhx", false)]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef.txt", false)]
    [InlineData("session.json", false)]
    [InlineData(null, false)]
    public void IsBufferFileName_AcceptsOnlyHashNames(string? name, bool expected) =>
        Assert.Equal(expected, HotExitBufferFormat.IsBufferFileName(name));
}
