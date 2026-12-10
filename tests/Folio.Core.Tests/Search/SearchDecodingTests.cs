using Folio.Core.Documents;
using Folio.Core.Search;
using Folio.Core.Tests.Documents;
using Xunit;

namespace Folio.Core.Tests.Search;

/// <summary>Find in Files decodes every file exactly as the editor does (ADR 0502); checked on the whole encoding fixture corpus.</summary>
public sealed class SearchDecodingTests
{
    [Fact]
    public void TryDecodeText_AgreesWithTheEditorsDecode_OnEveryEncodingFixture()
    {
        string[] fixtures = Directory.GetFiles(TestFiles.EncodingFixtures, "*", SearchOption.AllDirectories);
        Assert.NotEmpty(fixtures);

        foreach (string path in fixtures)
        {
            byte[] bytes = File.ReadAllBytes(path); // read only; fixtures are never written (ADR 0006)
            DocumentLoadResult editor = DocumentCodec.Decode(bytes, cancellationToken: TestContext.Current.CancellationToken);

            bool text = DocumentCodec.TryDecodeText(bytes, out string decoded, out DocumentEncoding encoding);

            Assert.True(text == (editor.Status == DocumentLoadStatus.Loaded), path);
            if (text)
            {
                Assert.Equal(editor.Document!.Text, decoded);
                Assert.Equal(editor.Document.Encoding, encoding);
            }
        }
    }

    [Theory]
    [InlineData(new byte[] { 0x61, 0x00, 0x62, 0x00 }, false)] // UTF-16 LE without a BOM, ASCII text
    [InlineData(new byte[] { 0xFF, 0xFE, 0x61, 0x00 }, false)] // UTF-16 LE BOM
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52 }, true)] // PNG header: NULs without a UTF-16 shape
    [InlineData(new byte[] { 0x61, 0x62, 0x63 }, false)]
    [InlineData(new byte[0], false)]
    public void Sniff(byte[] bytes, bool binary)
    {
        Assert.Equal(binary, FindInFilesEngine.LooksBinary(bytes));
    }
}
