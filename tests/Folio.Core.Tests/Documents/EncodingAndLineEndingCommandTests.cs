using System.Text;
using Folio.Core.Documents;
using Folio.Core.Session;
using Folio.Core.Text;
using Xunit;

namespace Folio.Core.Tests.Documents;

/// <summary>
/// The explicit "Save with Encoding", "Reopen with Encoding" and "Change Line Endings" operations (ADR 0220-0222, folio-7aq.16):
/// every result must still save byte for byte, refuse what it cannot represent, and survive hot exit.
/// </summary>
public sealed class EncodingAndLineEndingCommandTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static TextDocument Doc(string text, DocumentEncoding? encoding = null, LineEnding newLine = LineEnding.Lf) =>
        TextDocument.Create(text, encoding ?? DocumentEncoding.Utf8, newLine);

    private static byte[] Bytes(TextDocument doc) => DocumentCodec.Encode(doc).Bytes.ToArray();

    // ---- Line endings ------------------------------------------------------------------------------

    [Theory]
    [InlineData("a\r\nb\r\nc\r\n", LineEnding.Lf, "a\nb\nc\n")]
    [InlineData("a\nb\nc", LineEnding.CrLf, "a\r\nb\r\nc")]
    [InlineData("a\r\nb\nc\rd", LineEnding.Lf, "a\nb\nc\nd")]
    [InlineData("a\r\nb\nc\rd\r\n", LineEnding.CrLf, "a\r\nb\r\nc\r\nd\r\n")]
    [InlineData("", LineEnding.CrLf, "")]
    [InlineData("single line", LineEnding.CrLf, "single line")]
    public void WithLineEndings_ConvertsEveryTerminatorAndKeepsTrailingNewlineState(string text, LineEnding target, string expected)
    {
        TextDocument doc = Doc(text);

        TextDocument converted = doc.WithLineEndings(target);

        Assert.Equal(expected, converted.Text);
        Assert.Equal(doc.HasTrailingNewline, converted.HasTrailingNewline);
        Assert.Equal(doc.LineCount, converted.LineCount);
        Assert.Equal(target, converted.NewLineEnding);
        Assert.Equal(Encoding.UTF8.GetBytes(expected), Bytes(converted));
    }

    [Fact]
    public async Task MixedFixture_IsPreservedUntouchedUntilTheCommandRuns_ThenSavesUniformBytes()
    {
        using var temp = new TempDirectory();
        string path = temp.CopyFixture(Path.Combine(TestFiles.EncodingFixtures, "mixed-line-endings.md"));
        byte[] original = await File.ReadAllBytesAsync(path, Ct);
        TextDocument doc = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;
        Assert.Equal(LineEndingStyle.Mixed, doc.LineEndingStyle);

        // Opening and saving without the command changes nothing.
        await DocumentFile.SaveAsync(doc, Ct);
        Assert.Equal(original, await File.ReadAllBytesAsync(path, Ct));

        TextDocument crlf = doc.WithLineEndings(LineEnding.CrLf);
        await DocumentFile.SaveAsync(crlf, Ct);

        string text = Encoding.UTF8.GetString(await File.ReadAllBytesAsync(path, Ct));
        Assert.Equal(LineEndingStyle.CrLf, crlf.LineEndingStyle);
        string withoutCrlf = text.Replace("\r\n", string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain('\n', withoutCrlf);
        Assert.DoesNotContain('\r', withoutCrlf);
        static string LfOnly(string s) => s.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        Assert.Equal(LfOnly(doc.Text), LfOnly(text));
    }

    [Theory]
    [InlineData("utf8-bom-crlf.md", LineEnding.Lf)]
    [InlineData("utf16le-bom-crlf.md", LineEnding.Lf)]
    [InlineData("utf16be-bom-lf.md", LineEnding.CrLf)]
    [InlineData("utf8-nobom-lf.md", LineEnding.CrLf)]
    [InlineData("no-trailing-newline-crlf.md", LineEnding.Lf)]
    [InlineData("utf16le-bom-no-trailing-newline-crlf.md", LineEnding.Lf)]
    public async Task EolConversion_KeepsEncodingBomAndTrailingNewline_AndConvertingBackRestoresTheFile(string fixture, LineEnding target)
    {
        using var temp = new TempDirectory();
        string path = temp.CopyFixture(Path.Combine(TestFiles.EncodingFixtures, fixture));
        byte[] original = await File.ReadAllBytesAsync(path, Ct);
        TextDocument doc = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;
        LineEnding before = doc.NewLineEnding;

        await DocumentFile.SaveAsync(doc.WithLineEndings(target), Ct);

        byte[] written = await File.ReadAllBytesAsync(path, Ct);
        Assert.NotEqual(original, written);
        Assert.True(written.AsSpan().StartsWith(doc.Encoding.Preamble));
        TextDocument reloaded = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;
        Assert.False(reloaded.IsReadOnly);
        Assert.Equal(doc.Encoding, reloaded.Encoding);
        Assert.Equal(doc.HasTrailingNewline, reloaded.HasTrailingNewline);
        Assert.Equal(target.ToText() == "\n" ? LineEndingStyle.Lf : LineEndingStyle.CrLf, reloaded.LineEndingStyle);

        await DocumentFile.SaveAsync(reloaded.WithLineEndings(before), Ct);
        Assert.Equal(original, await File.ReadAllBytesAsync(path, Ct));
    }

    [Fact]
    public void WithLineEndings_OnReadOnlyDocument_Throws()
    {
        TextDocument doc = DocumentCodec.Decode([0xFF, 0xFE, 0x61, 0x00, 0x62], cancellationToken: Ct).Document!;
        Assert.True(doc.IsReadOnly);

        Assert.Throws<InvalidOperationException>(() => doc.WithLineEndings(LineEnding.CrLf));
    }

    // ---- Save with encoding ------------------------------------------------------------------------

    [Fact]
    public void ConvertEncoding_ToWindows1252_RefusesAndNamesTheCharacters_WithoutChangingTheDocument()
    {
        TextDocument doc = Doc("café\n日本語 x €\nok\n日本\n");

        DocumentEncodingException ex = Assert.Throws<DocumentEncodingException>(() => doc.ConvertEncoding(DocumentEncoding.Windows1252));

        EncodingFitReport report = Assert.IsType<EncodingFitReport>(ex.Report);
        Assert.False(report.Fits);
        Assert.Equal(5, report.TotalOccurrences);
        Assert.Equal(3, report.DistinctCount);
        Assert.Equal(["日", "本", "語"], report.Characters.Select(c => c.Text));
        Assert.Equal((2, 1), (report.Characters[0].Line, report.Characters[0].Column));
        Assert.Equal(2, report.Characters[0].Occurrences);
        Assert.Equal(0x8A9E, report.Characters[2].CodePoint);
        Assert.Equal((2, 1), (ex.Line, ex.Column));
        Assert.Contains("U+65E5", ex.Message, StringComparison.Ordinal);
        Assert.Equal(DocumentEncoding.Utf8, doc.Encoding);
        Assert.Equal("café\n日本語 x €\nok\n日本\n", Encoding.UTF8.GetString(Bytes(doc)));
    }

    [Fact]
    public void FindUnrepresentable_CountsRunesAndSurrogatePairsAsOneCharacter()
    {
        TextDocument doc = Doc("a😀b😀\n");

        EncodingFitReport report = doc.FindUnrepresentable(DocumentEncoding.Windows1252);

        UnrepresentableCharacter emoji = Assert.Single(report.Characters);
        Assert.Equal("😀", emoji.Text);
        Assert.Equal(0x1F600, emoji.CodePoint);
        Assert.Equal(2, emoji.Occurrences);
        Assert.Equal(2, report.TotalOccurrences);
        Assert.True(doc.FindUnrepresentable(DocumentEncoding.Utf16LeBom).Fits);
    }

    [Fact]
    public void FindUnrepresentable_ReportsLoneSurrogatesForEveryEncoding()
    {
        TextDocument doc = Doc("a\uD800b");

        foreach (DocumentEncoding encoding in DocumentEncoding.SaveChoices)
        {
            EncodingFitReport report = doc.FindUnrepresentable(encoding);
            Assert.Equal(1, report.TotalOccurrences);
            Assert.Equal(0xD800, Assert.Single(report.Characters).CodePoint);
            Assert.Throws<DocumentEncodingException>(() => doc.ConvertEncoding(encoding));
        }
    }

    [Fact]
    public void FindUnrepresentable_ListsAtMostTheRequestedNumberOfDistinctCharacters()
    {
        TextDocument doc = Doc("日本語中文字符");

        EncodingFitReport report = doc.FindUnrepresentable(DocumentEncoding.Windows1252, maxDistinct: 3);

        Assert.Equal(7, report.TotalOccurrences);
        Assert.Equal(7, report.DistinctCount);
        Assert.Equal(3, report.Characters.Count);
        Assert.Contains("4 more kinds of character", report.Describe(DocumentEncoding.Windows1252), StringComparison.Ordinal);
    }

    [Fact]
    public void TryConvertEncoding_ReportsRefusalAsValue()
    {
        TextDocument doc = Doc("日\n");

        Assert.False(doc.TryConvertEncoding(DocumentEncoding.Windows1252, out TextDocument? none, out EncodingFitReport report));

        Assert.Null(none);
        Assert.Equal(1, report.TotalOccurrences);
        Assert.True(doc.TryConvertEncoding(DocumentEncoding.Utf16BeBom, out TextDocument? ok, out _));
        Assert.Equal(DocumentEncoding.Utf16BeBom, ok!.Encoding);
    }

    [Fact]
    public async Task ConvertEncoding_BetweenUnicodeEncodings_RoundTripsThroughDisk()
    {
        using var temp = new TempDirectory();
        string path = temp.CopyFixture(Path.Combine(TestFiles.EncodingFixtures, "utf8-bom-crlf.md"));
        TextDocument original = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;

        foreach (DocumentEncoding target in DocumentEncoding.SaveChoices.Where(e => e.Kind != TextEncodingKind.Windows1252))
        {
            TextDocument current = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;
            TextDocument converted = current.ConvertEncoding(target);
            await DocumentFile.SaveAsync(converted, Ct);

            byte[] written = await File.ReadAllBytesAsync(path, Ct);
            Assert.True(written.AsSpan().StartsWith(target.Preamble), target.Id);
            TextDocument reloaded = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;
            Assert.False(reloaded.IsReadOnly, target.Id);
            Assert.Equal(target, reloaded.Encoding);
            Assert.Equal(original.Text, reloaded.Text); // text and every CRLF unchanged
        }
    }

    [Fact]
    public void ConvertEncoding_RemovesAndAddsTheBomExplicitly()
    {
        TextDocument withBom = Doc("é\n", DocumentEncoding.Utf8Bom);

        TextDocument without = withBom.ConvertEncoding(DocumentEncoding.Utf8);
        TextDocument again = without.ConvertEncoding(DocumentEncoding.Utf8Bom);

        Assert.Equal([0xC3, 0xA9, 0x0A], Bytes(without));
        Assert.Equal([0xEF, 0xBB, 0xBF, 0xC3, 0xA9, 0x0A], Bytes(again));
    }

    [Fact]
    public async Task ConvertEncoding_ToWindows1252_WhenTheTextFits_WritesLegacyBytes()
    {
        using var temp = new TempDirectory();
        string path = temp.File("legacy.md");
        TextDocument doc = Doc("café €\r\n").ConvertEncoding(DocumentEncoding.Windows1252);
        await DocumentFile.SaveAsAsync(doc, path, overwrite: false, Ct);

        // 1252 has the euro sign at 0x80.
        Assert.Equal([0x63, 0x61, 0x66, 0xE9, 0x20, 0x80, 0x0D, 0x0A], await File.ReadAllBytesAsync(path, Ct));
        TextDocument reloaded = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;
        Assert.Equal(DocumentEncoding.Windows1252, reloaded.Encoding);
        Assert.False(reloaded.IsReadOnly);
    }

    [Fact]
    public void ConvertEncoding_OfALossyReadOnlyDocument_To1252IsRefusedBecauseOfTheReplacementCharacter()
    {
        byte[] bytes = [.. "日本 "u8, 0xFF, .. "\n"u8];
        TextDocument doc = DocumentCodec.Decode(bytes, cancellationToken: Ct).Document!;
        Assert.True(doc.IsReadOnly);

        EncodingFitReport report = doc.FindUnrepresentable(DocumentEncoding.Windows1252);

        Assert.Contains(report.Characters, c => c.CodePoint == 0xFFFD);
        Assert.False(doc.ConvertEncoding(DocumentEncoding.Utf8).IsReadOnly);
    }

    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-8-bom")]
    [InlineData("utf-16le")]
    [InlineData("utf-16be")]
    [InlineData("utf-16le-nobom")]
    [InlineData("utf-32be")]
    [InlineData("windows-1252")]
    public void EncodingId_RoundTripsThroughTryParseId(string id)
    {
        Assert.True(DocumentEncoding.TryParseId(id, out DocumentEncoding encoding));
        Assert.Equal(id, encoding.Id);
    }

    [Fact]
    public void EncodingId_RejectsUnknownNames()
    {
        Assert.False(DocumentEncoding.TryParseId("utf-9", out _));
        Assert.False(DocumentEncoding.TryParseId(null, out _));
        Assert.False(DocumentEncoding.TryParseId("windows-1252-bom", out _));
    }

    // ---- Reopen with encoding ----------------------------------------------------------------------

    [Fact]
    public async Task ReopenWith_ReDecodesTheBytesOnDisk_AndStillSavesThemUnchanged()
    {
        using var temp = new TempDirectory();
        string path = temp.File("latin.md");
        byte[] bytes = [.. "caf"u8, 0xE9, .. " ok\n"u8]; // Windows-1252 text that is not valid UTF-8
        await File.WriteAllBytesAsync(path, bytes, Ct);

        TextDocument detected = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;
        Assert.Equal(DocumentEncoding.Windows1252, detected.Encoding);

        // Re-decoding as UTF-8 cannot work: the lone E9 byte is invalid, so the document is a read-only lossy view.
        DocumentLoadResult asUtf8 = await DocumentFile.LoadAsync(path, new DocumentLoadOptions { ForcedEncoding = TextEncodingKind.Utf8 }, Ct);
        Assert.Equal(DocumentLoadStatus.Loaded, asUtf8.Status);
        Assert.Equal(ReadOnlyReason.InvalidEncodedData, asUtf8.Document!.ReadOnlyReason);
        Assert.Contains('�', asUtf8.Document.Text);

        // Re-decoding as 1252 explicitly gives the same editable document the detection did.
        DocumentLoadResult as1252 = await DocumentFile.LoadAsync(path, new DocumentLoadOptions { ForcedEncoding = TextEncodingKind.Windows1252 }, Ct);
        Assert.False(as1252.Document!.IsReadOnly);
        Assert.Equal(detected.Text, as1252.Document.Text);
        await DocumentFile.SaveAsync(as1252.Document, Ct);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, Ct));
    }

    [Fact]
    public async Task ReopenWith_UtfBytesAsWindows1252_ShowsTheMojibakeEditablyAndRoundTrips()
    {
        using var temp = new TempDirectory();
        string path = temp.File("utf8.md");
        byte[] bytes = [.. "café\n"u8];
        await File.WriteAllBytesAsync(path, bytes, Ct);

        DocumentLoadResult result = await DocumentFile.LoadAsync(path, new DocumentLoadOptions { ForcedEncoding = TextEncodingKind.Windows1252 }, Ct);

        TextDocument doc = result.Document!;
        Assert.Equal("cafÃ©\n", doc.Text);
        Assert.Equal(DocumentEncoding.Windows1252, doc.Encoding);
        Assert.False(doc.IsReadOnly);
        Assert.Equal(bytes, Bytes(doc));
    }

    [Fact]
    public async Task ReopenWith_KeepsTheBomOnlyWhenTheBytesHaveThatEncodingsOwn()
    {
        using var temp = new TempDirectory();
        string bomFile = temp.CopyFixture(Path.Combine(TestFiles.EncodingFixtures, "utf8-bom-lf.md"));
        string plainFile = temp.CopyFixture(Path.Combine(TestFiles.EncodingFixtures, "utf8-nobom-lf.md"));
        var utf8 = new DocumentLoadOptions { ForcedEncoding = TextEncodingKind.Utf8 };

        TextDocument withBom = (await DocumentFile.LoadAsync(bomFile, utf8, Ct)).Document!;
        TextDocument plain = (await DocumentFile.LoadAsync(plainFile, utf8, Ct)).Document!;

        Assert.Equal(DocumentEncoding.Utf8Bom, withBom.Encoding);
        Assert.Equal(DocumentEncoding.Utf8, plain.Encoding);
        Assert.Equal(await File.ReadAllBytesAsync(bomFile, Ct), Bytes(withBom));
    }

    [Fact]
    public async Task ReopenWith_Utf16BytesAsUtf8_IsRefusedAsBinary()
    {
        using var temp = new TempDirectory();
        string path = temp.CopyFixture(Path.Combine(TestFiles.EncodingFixtures, "utf16le-bom-lf.md"));

        DocumentLoadResult result = await DocumentFile.LoadAsync(path, new DocumentLoadOptions { ForcedEncoding = TextEncodingKind.Utf8 }, Ct);

        Assert.Equal(DocumentLoadStatus.Binary, result.Status);
        Assert.Null(result.Document);
    }

    // ---- Hot exit ----------------------------------------------------------------------------------

    [Theory]
    [InlineData("utf8-bom-crlf.md")]
    [InlineData("utf16le-bom-crlf.md")]
    [InlineData("mixed-line-endings.md")]
    public async Task HotExitBuffer_KeepsAChangedEncodingAndLineEndings(string fixture)
    {
        using var temp = new TempDirectory();
        string path = temp.CopyFixture(Path.Combine(TestFiles.EncodingFixtures, fixture));
        TextDocument loaded = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;
        TextDocument changed = loaded.WithLineEndings(LineEnding.Lf).ConvertEncoding(DocumentEncoding.Utf16BeBom);

        byte[] buffer = HotExitBufferFormat.Serialize(changed, "tab1");

        Assert.True(HotExitBufferFormat.TryDeserialize(buffer, out _, out TextDocument? restored, out string error), error);
        Assert.Equal(DocumentEncoding.Utf16BeBom, restored!.Encoding);
        Assert.Equal(LineEnding.Lf, restored.NewLineEnding);
        Assert.Equal(LineEndingStyle.Lf, restored.LineEndingStyle);
        Assert.Equal(changed.Text, restored.Text);
        Assert.Equal(Bytes(changed), Bytes(restored));
    }

    // ---- Word count --------------------------------------------------------------------------------

    [Theory]
    [InlineData("", 0)]
    [InlineData("   \r\n\t ", 0)]
    [InlineData("one", 1)]
    [InlineData("one two  three\nfour\r\nfive", 5)]
    [InlineData("# Title\n\n- item one\n- item two\n\n---\n", 5)]
    [InlineData("don't well-known 3.14 über", 4)]
    [InlineData("| a | b |\n|---|---|\n| 1 | 2 |", 4)]
    public void WordCounter_CountsTokensWithALetterOrDigit(string text, int expected) =>
        Assert.Equal(expected, WordCounter.Count(text));
}
