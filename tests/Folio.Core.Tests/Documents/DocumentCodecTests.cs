using System.Security.Cryptography;
using System.Text;
using Folio.Core.Documents;
using Folio.Core.Text;
using Xunit;

namespace Folio.Core.Tests.Documents;

public sealed class DocumentCodecTests
{
    private static DocumentLoadResult Dec(ReadOnlySpan<byte> bytes, DocumentLoadOptions? options = null) =>
        DocumentCodec.Decode(bytes, null, options, TestContext.Current.CancellationToken);

    private static TextDocument Loaded(byte[] bytes)
    {
        DocumentLoadResult result = Dec(bytes);
        Assert.Equal(DocumentLoadStatus.Loaded, result.Status);
        return result.Document!;
    }

    private static void AssertRoundTrips(byte[] bytes)
    {
        TextDocument doc = Loaded(bytes);
        Assert.False(doc.IsReadOnly);
        EncodedDocument encoded = DocumentCodec.Encode(doc);
        Assert.Equal(bytes, encoded.Bytes.ToArray());
        Assert.Equal(ContentHash.Compute(bytes), encoded.Sha256);
    }

    [Fact]
    public void BinaryFixture_IsRefused()
    {
        byte[] bytes = File.ReadAllBytes(TestFiles.Fixture("binary", "sample.bin"));

        DocumentLoadResult result = Dec(bytes);

        Assert.Equal(DocumentLoadStatus.Binary, result.Status);
        Assert.Null(result.Document);
    }

    [Fact]
    public async Task BinaryFixture_LoadAsync_IsRefusedWithDiskHash()
    {
        using var temp = new TempDirectory();
        string path = temp.CopyFixture(TestFiles.Fixture("binary", "sample.bin"));

        DocumentLoadResult result = await DocumentFile.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(DocumentLoadStatus.Binary, result.Status);
        Assert.Equal(ContentHash.Compute(File.ReadAllBytes(path)), result.Disk!.Sha256);
    }

    [Fact]
    public void ControlCharacterHeavyContent_WithoutNul_IsBinary()
    {
        byte[] bytes = new byte[4096];
        new Random(7).NextBytes(bytes);
        for (int i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == 0)
            {
                bytes[i] = 1;
            }
        }

        Assert.Equal(DocumentLoadStatus.Binary, Dec(bytes).Status);
    }

    [Fact]
    public void FewControlCharacters_InText_AreNotBinary()
    {
        // Form feeds, ESC (ANSI colour logs) and a couple of stray controls are still text.
        string text = "page one\f\npage two \u001b[31mred\u001b[0m\n" + new string('x', 1000) + "\u0001\u0002\n";
        TextDocument doc = Loaded(Encoding.UTF8.GetBytes(text));
        Assert.Equal(text, doc.Text);
    }

    [Fact]
    public void Utf8WithNul_IsBinary()
    {
        Assert.Equal(DocumentLoadStatus.Binary, Dec("abc\0def\n"u8.ToArray()).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Utf16WithoutBom_DecodesAndRoundTrips(bool bigEndian)
    {
        string text = "# Heading\r\nCafé – naïve 日本語 😀\nlast";
        byte[] bytes = new UnicodeEncoding(bigEndian, byteOrderMark: false).GetBytes(text);

        TextDocument doc = Loaded(bytes);

        Assert.Equal(bigEndian ? TextEncodingKind.Utf16BigEndian : TextEncodingKind.Utf16LittleEndian, doc.Encoding.Kind);
        Assert.False(doc.Encoding.HasBom);
        Assert.Equal(text, doc.Text);
        AssertRoundTrips(bytes);
    }

    [Fact]
    public void Utf16WithoutBom_OddLength_IsBinary()
    {
        byte[] bytes = [.. Encoding.Unicode.GetBytes("hello world"), 0x41];
        Assert.Equal(DocumentLoadStatus.Binary, Dec(bytes).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Utf32WithBom_DecodesAndRoundTrips(bool bigEndian)
    {
        var encoding = new UTF32Encoding(bigEndian, byteOrderMark: true);
        byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes("a\nb 😀\r\n")];

        TextDocument doc = Loaded(bytes);

        Assert.Equal(bigEndian ? TextEncodingKind.Utf32BigEndian : TextEncodingKind.Utf32LittleEndian, doc.Encoding.Kind);
        Assert.True(doc.Encoding.HasBom);
        Assert.Equal("a\nb 😀\r\n", doc.Text);
        AssertRoundTrips(bytes);
    }

    [Fact]
    public void InvalidUtf8WithoutAnyValidMultibyte_FallsBackToWindows1252_AndRoundTrips()
    {
        // "café" and "naïve" in Windows-1252: 0xE9 and 0xEF are not valid UTF-8 here.
        byte[] bytes = [.. "caf"u8, 0xE9, .. "\r\nna"u8, 0xEF, .. "ve "u8, 0x80, .. " quote "u8, 0x93, 0x94, (byte)'\n'];

        TextDocument doc = Loaded(bytes);

        Assert.Equal(DocumentEncoding.Windows1252, doc.Encoding);
        Assert.False(doc.IsReadOnly);
        Assert.StartsWith("café\r\nnaïve", doc.Text, StringComparison.Ordinal);
        Assert.Contains("“”", doc.Text, StringComparison.Ordinal);
        AssertRoundTrips(bytes);
    }

    [Fact]
    public void Windows1252_AllDefinedHighBytes_RoundTrip()
    {
        // 0x81, 0x8D, 0x8F, 0x90, 0x9D are undefined in Windows-1252; see the next test.
        byte[] undefined = [0x81, 0x8D, 0x8F, 0x90, 0x9D];
        byte[] bytes = [.. Enumerable.Range(0x80, 0x80).Select(i => (byte)i).Where(b => !undefined.Contains(b)), (byte)'\n'];

        TextDocument doc = Loaded(bytes);

        Assert.Equal(DocumentEncoding.Windows1252, doc.Encoding);
        AssertRoundTrips(bytes);
    }

    [Fact]
    public void Windows1252_UndefinedBytes_MapToC1Controls_AndRoundTrip()
    {
        // .NET's code page 1252 (CodePagesEncodingProvider) maps the five undefined bytes to U+0081 etc.
        // and back, so such files stay editable and byte-exact.
        byte[] bytes = [.. "x "u8, 0x81, 0x8D, 0x8F, 0x90, 0x9D, .. " y\n"u8];

        TextDocument doc = Loaded(bytes);

        Assert.Equal(DocumentEncoding.Windows1252, doc.Encoding);
        Assert.Equal("x \u0081\u008D\u008F\u0090\u009D y\n", doc.Text);
        AssertRoundTrips(bytes);
    }

    [Fact]
    public void DamagedUtf8_WithValidMultibyte_IsUtf8ReadOnly()
    {
        byte[] bytes = [.. "日本語 ok "u8, 0xFF, .. " end\n"u8];

        TextDocument doc = Loaded(bytes);

        Assert.Equal(DocumentEncoding.Utf8, doc.Encoding);
        Assert.Equal(ReadOnlyReason.InvalidEncodedData, doc.ReadOnlyReason);
        Assert.True(doc.IsReadOnly);
        Assert.Contains('�', doc.Text);
        Assert.StartsWith("日本語 ok ", doc.Text, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => DocumentCodec.Encode(doc));
        Assert.Throws<InvalidOperationException>(() => doc.ApplyEdits([TextEdit.Insert(1, 1, "x")]));
        Assert.Throws<InvalidOperationException>(() => doc.WithLineEndings(LineEnding.Lf));
    }

    [Fact]
    public void Utf8BomWithInvalidBytes_IsReadOnly()
    {
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. "abc"u8, 0xC3, (byte)'\n'];

        TextDocument doc = Loaded(bytes);

        Assert.Equal(DocumentEncoding.Utf8Bom, doc.Encoding);
        Assert.Equal(ReadOnlyReason.InvalidEncodedData, doc.ReadOnlyReason);
    }

    [Fact]
    public void Utf16WithLoneSurrogate_IsReadOnly()
    {
        // FF FE BOM, "a", lone high surrogate D800, "b".
        byte[] bytes = [0xFF, 0xFE, 0x61, 0x00, 0x00, 0xD8, 0x62, 0x00];

        TextDocument doc = Loaded(bytes);

        Assert.True(doc.IsReadOnly);
        Assert.Throws<InvalidOperationException>(() => DocumentCodec.Encode(doc));
    }

    [Fact]
    public void Utf16BomOddLength_IsReadOnly()
    {
        byte[] bytes = [0xFF, 0xFE, 0x61, 0x00, 0x62];

        TextDocument doc = Loaded(bytes);

        Assert.True(doc.IsReadOnly);
    }

    [Fact]
    public void ReadOnlyDocument_ConvertEncoding_IsExplicitlyEditable()
    {
        byte[] bytes = [.. "日本 "u8, 0xFF, .. "\n"u8];
        TextDocument doc = Loaded(bytes);

        TextDocument converted = doc.ConvertEncoding(DocumentEncoding.Utf8Bom);

        Assert.False(converted.IsReadOnly);
        byte[] written = DocumentCodec.Encode(converted).Bytes.ToArray();
        Assert.Equal([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("日本 �\n")], written);
    }

    [Fact]
    public void Empty_IsUtf8WithOneEmptyLine()
    {
        TextDocument doc = Loaded([]);

        Assert.Equal(DocumentEncoding.Utf8, doc.Encoding);
        Assert.Equal(1, doc.LineCount);
        Assert.Equal(string.Empty, doc.GetLineText(1));
        Assert.False(doc.HasTrailingNewline);
        Assert.Equal(LineEndingStyle.None, doc.LineEndingStyle);
        Assert.Equal(LineEnding.Lf, doc.NewLineEnding);
        Assert.Empty(DocumentCodec.Encode(doc).Bytes.ToArray());
    }

    [Fact]
    public void BomOnly_RoundTrips()
    {
        AssertRoundTrips([0xEF, 0xBB, 0xBF]);
        AssertRoundTrips([0xFF, 0xFE]);
        AssertRoundTrips([0xFE, 0xFF]);
    }

    [Fact]
    public void MixedLineEndings_AreRecordedPerLine()
    {
        TextDocument doc = Loaded("a\r\nb\nc\rd\r\n\re"u8.ToArray());

        Assert.Equal(6, doc.LineCount);
        Assert.Equal(
            [LineEnding.CrLf, LineEnding.Lf, LineEnding.Cr, LineEnding.CrLf, LineEnding.Cr, LineEnding.None],
            Enumerable.Range(1, doc.LineCount).Select(doc.GetLineEnding));
        Assert.Equal(["a", "b", "c", "d", "", "e"], Enumerable.Range(1, doc.LineCount).Select(doc.GetLineText));
        Assert.Equal(new LineEndingCounts(1, 2, 2), doc.LineEndingCounts);
        Assert.Equal(LineEndingStyle.Mixed, doc.LineEndingStyle);
        Assert.Equal(LineEnding.CrLf, doc.NewLineEnding); // tie CRLF/CR resolves to CRLF
        Assert.False(doc.HasTrailingNewline);
    }

    [Theory]
    [InlineData("a\nb\nc\r\n", LineEnding.Lf)]
    [InlineData("a\r\nb\r\nc\n", LineEnding.CrLf)]
    [InlineData("a\rb\rc\n", LineEnding.Cr)]
    [InlineData("a\nb\r\n", LineEnding.CrLf)]
    [InlineData("single line", LineEnding.Lf)]
    public void NewLineEnding_IsDominantTerminator(string text, LineEnding expected)
    {
        Assert.Equal(expected, Loaded(Encoding.UTF8.GetBytes(text)).NewLineEnding);
    }

    [Fact]
    public void DefaultNewLineEnding_OptionAppliesOnlyWithoutTerminators()
    {
        var options = new DocumentLoadOptions { DefaultNewLineEnding = LineEnding.CrLf };

        Assert.Equal(LineEnding.CrLf, Dec("one line"u8, options: options).Document!.NewLineEnding);
        Assert.Equal(LineEnding.Lf, Dec("a\nb"u8, options: options).Document!.NewLineEnding);
    }

    [Fact]
    public void Encode_Windows1252_UnrepresentableCharacter_ThrowsWithPosition()
    {
        TextDocument doc = TextDocument.Create("ok\r\nab日c", DocumentEncoding.Windows1252, LineEnding.CrLf);

        DocumentEncodingException ex = Assert.Throws<DocumentEncodingException>(() => DocumentCodec.Encode(doc));

        Assert.Equal(2, ex.Line);
        Assert.Equal(3, ex.Column);
    }

    [Fact]
    public void Encode_Utf8_LoneSurrogate_Throws()
    {
        TextDocument doc = TextDocument.Create("a\uD800b", DocumentEncoding.Utf8, LineEnding.Lf);

        Assert.Throws<DocumentEncodingException>(() => DocumentCodec.Encode(doc));
    }

    [Fact]
    public void LfNormalizedHash_MatchesUtf8OfLfJoinedText()
    {
        TextDocument doc = Loaded("a\r\nb\rc\n😀\r\n"u8.ToArray());

        string expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("a\nb\nc\n😀\n")));
        Assert.Equal(expected, doc.ComputeLfNormalizedSha256());
    }

    [Fact]
    public void LfNormalizedHash_LongLine_AcrossChunks()
    {
        string line = string.Concat(Enumerable.Repeat("日本語😀abc", 20_000));
        TextDocument doc = TextDocument.Create(line + "\r\n" + line, DocumentEncoding.Utf8, LineEnding.CrLf);

        string expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(line + "\n" + line)));
        Assert.Equal(expected, doc.ComputeLfNormalizedSha256());
    }

    [Fact]
    public void LfNormalizedHash_LoneSurrogate_HashesAsReplacementCharacter()
    {
        TextDocument doc = TextDocument.Create("a\uD800\nb", DocumentEncoding.Utf8, LineEnding.Lf);

        string expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("a�\nb")));
        Assert.Equal(expected, doc.ComputeLfNormalizedSha256());
    }

    [Fact]
    public void Decode_RespectsCancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => DocumentCodec.Decode("abc"u8, cancellationToken: cts.Token));
    }

    [Fact]
    public void DocumentEncoding_Windows1252WithBom_IsRejected()
    {
        Assert.Throws<ArgumentException>(() => new DocumentEncoding(TextEncodingKind.Windows1252, hasBom: true));
    }

    [Theory]
    [InlineData(TextEncodingKind.Utf8, true, "utf-8", "UTF-8 with BOM")]
    [InlineData(TextEncodingKind.Utf8, false, "utf-8", "UTF-8")]
    [InlineData(TextEncodingKind.Utf16LittleEndian, true, "utf-16le", "UTF-16 LE")]
    [InlineData(TextEncodingKind.Utf16BigEndian, false, "utf-16be", "UTF-16 BE (no BOM)")]
    [InlineData(TextEncodingKind.Windows1252, false, "windows-1252", "Windows-1252")]
    public void DocumentEncoding_Names(TextEncodingKind kind, bool bom, string name, string display)
    {
        var encoding = new DocumentEncoding(kind, bom);
        Assert.Equal(name, encoding.Name);
        Assert.Equal(display, encoding.DisplayName);
        Assert.Equal(new DocumentEncoding(kind, bom), encoding);
    }
}
