using System.Text.Json;
using Folio.Core.Documents;
using Folio.Core.Text;
using Xunit;

namespace Folio.Core.Tests.Documents;

/// <summary>Every file in fixtures/encoding/MANIFEST.json: detect, then save unchanged byte for byte (SPEC 5.3, 8.3).</summary>
public sealed class EncodingFixtureTests
{
    private static readonly Lazy<Dictionary<string, JsonElement>> Manifest = new(LoadManifest);

    public static TheoryData<string> ManifestFiles()
    {
        var data = new TheoryData<string>();
        foreach (string name in Manifest.Value.Keys.Order(StringComparer.Ordinal))
        {
            data.Add(name);
        }

        return data;
    }

    [Fact]
    public void Manifest_ListsEveryFixtureFile()
    {
        string[] onDisk = Directory.GetFiles(TestFiles.EncodingFixtures, "*.md").Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal).ToArray();

        Assert.Equal(13, Manifest.Value.Count);
        Assert.Equal(onDisk, Manifest.Value.Keys.Order(StringComparer.Ordinal).ToArray());
    }

    [Theory]
    [MemberData(nameof(ManifestFiles))]
    public async Task Fixture_IsDetectedAsInManifest(string file)
    {
        JsonElement entry = Manifest.Value[file];
        using var temp = new TempDirectory();
        string path = temp.CopyFixture(Path.Combine(TestFiles.EncodingFixtures, file));

        DocumentLoadResult result = await DocumentFile.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(DocumentLoadStatus.Loaded, result.Status);
        TextDocument doc = result.Document!;
        Assert.False(doc.IsReadOnly);
        Assert.Equal(entry.GetProperty("encoding").GetString(), doc.Encoding.Name);
        Assert.Equal(entry.GetProperty("bom").GetBoolean(), doc.Encoding.HasBom);
        Assert.Equal(entry.GetProperty("trailingNewline").GetBoolean(), doc.HasTrailingNewline);

        JsonElement counts = entry.GetProperty("lineEndingCounts");
        Assert.Equal(
            new LineEndingCounts(counts.GetProperty("lf").GetInt32(), counts.GetProperty("crlf").GetInt32(), counts.GetProperty("cr").GetInt32()),
            doc.LineEndingCounts);
        LineEndingStyle expectedStyle = entry.GetProperty("lineEnding").GetString() switch
        {
            "lf" => LineEndingStyle.Lf,
            "crlf" => LineEndingStyle.CrLf,
            "cr" => LineEndingStyle.Cr,
            "mixed" => LineEndingStyle.Mixed,
            "none" => LineEndingStyle.None,
            string other => throw new InvalidOperationException("Unknown lineEnding in manifest: " + other),
            null => throw new InvalidOperationException("lineEnding missing"),
        };
        Assert.Equal(expectedStyle, doc.LineEndingStyle);

        Assert.Equal(entry.GetProperty("sha256").GetString(), doc.Disk!.Sha256);
        Assert.Equal(entry.GetProperty("byteLength").GetInt64(), doc.Disk.Length);
        Assert.Equal(path, doc.Disk.Path);
    }

    [Theory]
    [MemberData(nameof(ManifestFiles))]
    public async Task Fixture_SavedUnchanged_IsByteIdentical(string file)
    {
        JsonElement entry = Manifest.Value[file];
        string expectedHash = entry.GetProperty("sha256").GetString()!;
        CancellationToken ct = TestContext.Current.CancellationToken;
        using var temp = new TempDirectory();
        string path = temp.CopyFixture(Path.Combine(TestFiles.EncodingFixtures, file));
        TextDocument doc = (await DocumentFile.LoadAsync(path, cancellationToken: ct)).Document!;

        Assert.Equal(expectedHash, DocumentCodec.Encode(doc).Sha256);
        SaveResult saved = await DocumentFile.SaveAsync(doc, ct);

        Assert.Equal(SaveMethod.Replaced, saved.Method);
        Assert.Equal(expectedHash, saved.Disk.Sha256);
        Assert.Equal(expectedHash, ContentHash.Compute(await File.ReadAllBytesAsync(path, ct)));
        Assert.Equal(await File.ReadAllBytesAsync(Path.Combine(TestFiles.EncodingFixtures, file), ct), await File.ReadAllBytesAsync(path, ct));
        Assert.Equal([file], temp.Entries());
        Assert.Empty(saved.LeftoverFiles);
    }

    [Theory]
    [MemberData(nameof(ManifestFiles))]
    public async Task Fixture_SaveAsToNewPath_IsByteIdentical(string file)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using var temp = new TempDirectory();
        string path = temp.CopyFixture(Path.Combine(TestFiles.EncodingFixtures, file));
        TextDocument doc = (await DocumentFile.LoadAsync(path, cancellationToken: ct)).Document!;
        string copy = temp.File("copy-" + file);

        SaveResult saved = await DocumentFile.SaveAsAsync(doc, copy, overwrite: false, ct);

        Assert.Equal(SaveMethod.CreatedNew, saved.Method);
        Assert.Equal(copy, saved.Document.Disk!.Path);
        Assert.Equal(await File.ReadAllBytesAsync(path, ct), await File.ReadAllBytesAsync(copy, ct));
        Assert.Equal(new[] { "copy-" + file, file }.Order(StringComparer.Ordinal), temp.Entries().Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Fixtures_AreNotModifiedByTheSuite()
    {
        // Guards ADR 0006: the originals still match the manifest.
        foreach ((string file, JsonElement entry) in Manifest.Value)
        {
            byte[] bytes = await File.ReadAllBytesAsync(Path.Combine(TestFiles.EncodingFixtures, file), TestContext.Current.CancellationToken);
            Assert.Equal(entry.GetProperty("sha256").GetString(), ContentHash.Compute(bytes));
        }
    }

    private static Dictionary<string, JsonElement> LoadManifest()
    {
        using JsonDocument json = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestFiles.EncodingFixtures, "MANIFEST.json")));
        return json.RootElement.GetProperty("files").EnumerateArray()
            .ToDictionary(e => e.GetProperty("file").GetString()!, e => e.Clone(), StringComparer.Ordinal);
    }
}
