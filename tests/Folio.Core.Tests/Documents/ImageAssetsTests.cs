using System.Diagnostics;
using Folio.Core.Documents;
using Xunit;

namespace Folio.Core.Tests.Documents;

public sealed class ImageAssetsTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 10, 15, 0, TimeSpan.Zero);
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    private string Doc(string name = "note.md") => _dir.File(name);

    [Fact]
    public void Creates_assets_beside_the_document_and_writes_the_bytes()
    {
        SavedAsset saved = ImageAssets.SaveNew(Doc(), Png, ".png", Now);

        Assert.Equal("assets/image-20261210-101500.png", saved.RelativePath);
        Assert.Equal(Path.Combine(_dir.Path, "assets", "image-20261210-101500.png"), saved.FullPath);
        Assert.Equal(Png, File.ReadAllBytes(saved.FullPath));
    }

    [Fact]
    public void Leaves_no_temp_file_behind()
    {
        ImageAssets.SaveNew(Doc(), Png, ".png", Now);

        Assert.Equal(["image-20261210-101500.png"], Directory.GetFiles(Path.Combine(_dir.Path, "assets")).Select(Path.GetFileName));
    }

    [Fact]
    public void A_taken_name_is_never_overwritten_and_the_next_free_name_is_used()
    {
        string assets = Path.Combine(_dir.Path, "assets");
        Directory.CreateDirectory(assets);
        string existing = Path.Combine(assets, "image-20261210-101500.png");
        File.WriteAllBytes(existing, [9, 9, 9]);

        SavedAsset second = ImageAssets.SaveNew(Doc(), Png, ".png", Now);
        SavedAsset third = ImageAssets.SaveNew(Doc(), [7], ".png", Now);

        Assert.Equal("assets/image-20261210-101500-2.png", second.RelativePath);
        Assert.Equal("assets/image-20261210-101500-3.png", third.RelativePath);
        Assert.Equal([9, 9, 9], File.ReadAllBytes(existing));
        Assert.Equal(Png, File.ReadAllBytes(second.FullPath));
        Assert.Equal([7], File.ReadAllBytes(third.FullPath));
    }

    [Fact]
    public void Concurrent_pastes_in_the_same_second_each_get_their_own_file()
    {
        const int count = 24;
        var results = new SavedAsset[count];
        Parallel.For(0, count, i => results[i] = ImageAssets.SaveNew(Doc(), [(byte)i, 1], ".png", Now));

        Assert.Equal(count, results.Select(r => r.RelativePath).Distinct().Count());
        for (int i = 0; i < count; i++)
        {
            Assert.Equal([(byte)i, 1], File.ReadAllBytes(results[i].FullPath));
        }
    }

    [Fact]
    public void The_extension_is_lowercased_and_only_image_extensions_are_allowed()
    {
        Assert.EndsWith(".jpg", ImageAssets.SaveNew(Doc(), Png, ".JPG", Now).RelativePath, StringComparison.Ordinal);
        foreach (string bad in new[] { "", "png", ".exe", ".png/../x", "..\\x.png", ".md" })
        {
            Assert.Throws<ArgumentException>(() => ImageAssets.SaveNew(Doc(), Png, bad, Now));
        }
    }

    [Fact]
    public void Refuses_a_document_without_a_folder()
    {
        Assert.Throws<ArgumentException>(() => ImageAssets.SaveNew("", Png, ".png", Now));
        Assert.Throws<ArgumentException>(() => ImageAssets.SaveNew("note.md", Png, ".png", Now));
        Assert.Throws<ArgumentException>(() => ImageAssets.SaveNew("   ", Png, ".png", Now));
        Assert.False(Directory.Exists("assets"));
    }

    [Fact]
    public void Refuses_an_empty_image_and_creates_no_folder()
    {
        Assert.Throws<ArgumentException>(() => ImageAssets.SaveNew(Doc(), [], ".png", Now));
        Assert.False(Directory.Exists(Path.Combine(_dir.Path, "assets")));
    }

    [Fact]
    public void Refuses_when_assets_is_a_file_and_leaves_it_alone()
    {
        string assets = Path.Combine(_dir.Path, "assets");
        File.WriteAllText(assets, "mine");

        IOException error = Assert.Throws<IOException>(() => ImageAssets.SaveNew(Doc(), Png, ".png", Now));

        Assert.Contains("is a file", error.Message, StringComparison.Ordinal);
        Assert.Equal("mine", File.ReadAllText(assets));
    }

    [Fact]
    public void Refuses_when_assets_is_a_junction_to_another_folder()
    {
        string elsewhere = Path.Combine(_dir.Path, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        string assets = Path.Combine(_dir.Path, "assets");
        // mklink /J needs no elevation, unlike symbolic links.
        using Process process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{assets}\" \"{elsewhere}\"")
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        process.WaitForExit();
        Assert.True(Directory.Exists(assets), "the test could not create a junction");

        Assert.Throws<IOException>(() => ImageAssets.SaveNew(Doc(), Png, ".png", Now));
        Assert.Empty(Directory.GetFileSystemEntries(elsewhere));
        Directory.Delete(assets); // removes the junction only
    }

    [Fact]
    public void Never_touches_other_files_in_the_document_folder_or_in_assets()
    {
        string note = Doc();
        File.WriteAllText(note, "# note");
        string other = Path.Combine(_dir.Path, "other.png");
        File.WriteAllBytes(other, [1]);
        Directory.CreateDirectory(Path.Combine(_dir.Path, "assets"));
        string neighbour = Path.Combine(_dir.Path, "assets", "keep.png");
        File.WriteAllBytes(neighbour, [2]);

        ImageAssets.SaveNew(note, Png, ".png", Now);

        Assert.Equal("# note", File.ReadAllText(note));
        Assert.Equal([1], File.ReadAllBytes(other));
        Assert.Equal([2], File.ReadAllBytes(neighbour));
        Assert.Equal(["assets", "note.md", "other.png"], _dir.Entries());
    }

    [Fact]
    public void Works_when_the_document_name_has_unusual_characters()
    {
        SavedAsset saved = ImageAssets.SaveNew(Doc("a b (1) 日本.md"), Png, ".png", Now);

        Assert.StartsWith("assets/image-", saved.RelativePath, StringComparison.Ordinal);
        Assert.True(File.Exists(saved.FullPath));
    }
}
