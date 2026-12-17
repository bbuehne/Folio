using Folio.Core.Documents;
using Folio.Core.Text;
using Xunit;

namespace Folio.Core.Tests.Documents;

/// <summary>
/// Loads and saves hand back the exact bytes they read or wrote (folio-d64.1.2, ADR 0833), so local history keeps a version
/// without reading the user's file a second time.
/// </summary>
public sealed class DocumentFileBytesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("utf8-bom-crlf.md")]
    [InlineData("utf16le-bom-crlf.md")]
    [InlineData("no-trailing-newline-crlf.md")]
    [InlineData("mixed-line-endings.md")]
    public async Task Load_returns_the_bytes_it_read_and_save_the_bytes_it_wrote(string fixture)
    {
        using var temp = new TempDirectory();
        string path = temp.CopyFixture(Path.Combine(TestFiles.EncodingFixtures, fixture));
        byte[] original = await File.ReadAllBytesAsync(path, Ct);

        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: Ct);

        Assert.Equal(original, load.Bytes!.Value.ToArray());
        Assert.Equal(ContentHash.Compute(original), load.Disk!.Sha256);

        TextDocument edited = load.Document!.ApplyEdits([new TextEdit(1, 1, 1, 1, "x")]);
        SaveResult saved = await DocumentFile.SaveAsync(edited, Ct);

        byte[] written = await File.ReadAllBytesAsync(path, Ct);
        Assert.Equal(written, saved.Bytes!.Value.ToArray());
        Assert.Equal(ContentHash.Compute(written), saved.Disk.Sha256);
    }

    [Fact]
    public void Decoding_bytes_from_memory_has_no_bytes_and_a_result_built_by_hand_has_none_either()
    {
        DocumentLoadResult decoded = DocumentCodec.Decode("text"u8, cancellationToken: Ct);
        Assert.Null(decoded.Bytes);

        var result = new SaveResult(decoded.Document!, new DiskState(@"C:\x.md", new string('0', 64), 0, DateTime.UnixEpoch), default, []);
        Assert.Null(result.Bytes);
    }
}
