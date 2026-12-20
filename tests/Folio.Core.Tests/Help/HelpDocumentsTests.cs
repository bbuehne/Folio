using Folio.Core.Help;
using Folio.Core.Paths;
using Xunit;

namespace Folio.Core.Tests.Help;

/// <summary>
/// The help documents that ship with Folio (folio-tdo): copied byte for byte into the cache and marked read-only, the
/// pictures beside them, and nothing when the build ships none.
/// </summary>
public sealed class HelpDocumentsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("folio-help-").FullName;

    public void Dispose()
    {
        foreach (string file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_root, recursive: true);
    }

    private string App => Path.Combine(_root, "app");

    private AppPaths Paths => AppPaths.Resolve(Path.Combine(_root, "data"), _ => null, _ => throw new InvalidOperationException());

    private HelpDocuments Create() => new(Paths, App);

    private void Ship(string relative, byte[] bytes)
    {
        string path = Path.Combine(App, HelpDocuments.FolderName, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    [Fact]
    public void A_build_without_the_docs_folder_has_no_help_and_copies_nothing()
    {
        HelpDocuments help = Create();

        Assert.False(help.IsAvailable(HelpDocument.UserGuide));
        Assert.False(help.IsAvailable(HelpDocument.GettingStarted));
        Assert.Null(help.Materialize(HelpDocument.UserGuide));
        Assert.False(Directory.Exists(Paths.HelpDirectory));
    }

    [Fact]
    public void The_copy_has_the_exact_bytes_is_read_only_and_lives_in_the_cache_not_the_install()
    {
        // A BOM, CRLF and a missing final newline: the copy keeps them all (SPEC 5.3: no rewriting).
        byte[] bytes = [0xEF, 0xBB, 0xBF, (byte)'#', (byte)' ', (byte)'G', 0x0D, 0x0A, (byte)'x'];
        Ship(HelpDocuments.GettingStartedFileName, bytes);
        HelpDocuments help = Create();

        Assert.True(help.IsAvailable(HelpDocument.GettingStarted));
        string? path = help.Materialize(HelpDocument.GettingStarted);

        Assert.NotNull(path);
        Assert.Equal(Path.Combine(Paths.HelpDirectory, HelpDocuments.GettingStartedFileName), path);
        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.True(File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly));
        Assert.True(help.IsHelpCopy(path));
        Assert.False(help.IsHelpCopy(Path.Combine(App, HelpDocuments.FolderName, HelpDocuments.GettingStartedFileName)));
        Assert.False(help.IsHelpCopy(null));
        Assert.False(File.GetAttributes(Path.Combine(App, HelpDocuments.FolderName, HelpDocuments.GettingStartedFileName)).HasFlag(FileAttributes.ReadOnly));
    }

    [Fact]
    public void Showing_it_again_rewrites_the_read_only_copy_with_the_shipped_text()
    {
        Ship(HelpDocuments.UserGuideFileName, "# Old"u8.ToArray());
        HelpDocuments help = Create();
        string first = help.Materialize(HelpDocument.UserGuide)!;

        Ship(HelpDocuments.UserGuideFileName, "# New"u8.ToArray()); // an update changed the guide
        string? second = help.Materialize(HelpDocument.UserGuide);

        Assert.Equal(first, second);
        Assert.Equal("# New"u8.ToArray(), File.ReadAllBytes(second!));
        Assert.True(File.GetAttributes(second!).HasFlag(FileAttributes.ReadOnly));
    }

    [Fact]
    public void The_pictures_are_copied_beside_the_document_at_their_relative_paths()
    {
        Ship(HelpDocuments.UserGuideFileName, "![x](screenshots/guide/a.png)"u8.ToArray());
        Ship(Path.Combine("screenshots", "guide", "a.png"), [1, 2, 3]);
        Ship(Path.Combine("screenshots", "m9", "b.png"), [4, 5]);

        string guide = Create().Materialize(HelpDocument.UserGuide)!;

        string folder = Path.GetDirectoryName(guide)!;
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Path.Combine(folder, "screenshots", "guide", "a.png")));
        Assert.Equal([4, 5], File.ReadAllBytes(Path.Combine(folder, "screenshots", "m9", "b.png")));
        Assert.False(File.GetAttributes(Path.Combine(folder, "screenshots", "guide", "a.png")).HasFlag(FileAttributes.ReadOnly));
    }

    [Fact]
    public void A_changed_picture_is_copied_again()
    {
        Ship(HelpDocuments.UserGuideFileName, "g"u8.ToArray());
        Ship("a.png", [1]);
        HelpDocuments help = Create();
        string folder = Path.GetDirectoryName(help.Materialize(HelpDocument.UserGuide)!)!;

        Ship("a.png", [1, 2]);
        help.Materialize(HelpDocument.UserGuide);

        Assert.Equal([1, 2], File.ReadAllBytes(Path.Combine(folder, "a.png")));
    }

    [Theory]
    [InlineData(HelpDocument.UserGuide, "USER_GUIDE.md")]
    [InlineData(HelpDocument.GettingStarted, "GETTING_STARTED.md")]
    public void Each_document_has_its_file_name(HelpDocument document, string name) =>
        Assert.Equal(name, HelpDocuments.FileName(document));
}
