using Folio.Core.Tests.Documents;
using Folio.Core.Workspace;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Workspace;

public sealed class WorkspaceFileOperationsTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("a/b.md")]
    [InlineData("a\\b.md")]
    [InlineData("what?.md")]
    [InlineData("a:b")]
    [InlineData("star*.md")]
    [InlineData("quote\".md")]
    [InlineData("pipe|.md")]
    [InlineData("trailing.")]
    [InlineData("trailing ")]
    [InlineData("CON")]
    [InlineData("nul.md")]
    [InlineData("com1.txt")]
    [InlineData("LPT9")]
    public void ValidateName_RefusesNamesWindowsCannotHoldExactly(string name)
    {
        Assert.NotNull(WorkspaceFileOperations.ValidateName(name));
    }

    [Theory]
    [InlineData("notes.md")]
    [InlineData(".gitignore")]
    [InlineData("a b c.txt")]
    [InlineData("console.md")]
    [InlineData("com10.md")]
    [InlineData("übersicht.md")]
    public void ValidateName_AcceptsOrdinaryNames(string name)
    {
        Assert.Null(WorkspaceFileOperations.ValidateName(name));
    }

    [Fact]
    public void CreateFile_CreatesAnEmptyFile_AndNeverOverwritesAnExistingOne()
    {
        using var temp = new TempDirectory();
        string created = WorkspaceFileOperations.CreateFile(temp.Path, "new.md");
        Assert.Equal(Path.Combine(temp.Path, "new.md"), created);
        Assert.Empty(File.ReadAllBytes(created));

        File.WriteAllText(created, "agent wrote this");
        var ex = Assert.Throws<WorkspaceOperationException>(() => WorkspaceFileOperations.CreateFile(temp.Path, "NEW.md"));

        Assert.Contains("already exists", ex.Message);
        Assert.Equal("agent wrote this", File.ReadAllText(created));
    }

    [Fact]
    public void CreateFile_RefusesTheNameOfAFolder_AndAnInvalidName()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(Path.Combine(temp.Path, "docs"));

        Assert.Throws<WorkspaceOperationException>(() => WorkspaceFileOperations.CreateFile(temp.Path, "docs"));
        Assert.Throws<WorkspaceOperationException>(() => WorkspaceFileOperations.CreateFile(temp.Path, "a/b.md"));
        Assert.False(File.Exists(Path.Combine(temp.Path, "a", "b.md")));
    }

    [Fact]
    public void CreateFolder_CreatesIt_AndRefusesATakenName()
    {
        using var temp = new TempDirectory();
        string created = WorkspaceFileOperations.CreateFolder(temp.Path, "drafts");
        File.WriteAllText(Path.Combine(temp.Path, "taken.md"), "x");

        Assert.True(Directory.Exists(created));
        Assert.Throws<WorkspaceOperationException>(() => WorkspaceFileOperations.CreateFolder(temp.Path, "drafts"));
        Assert.Throws<WorkspaceOperationException>(() => WorkspaceFileOperations.CreateFolder(temp.Path, "taken.md"));
        Assert.Equal("x", File.ReadAllText(Path.Combine(temp.Path, "taken.md")));
    }

    [Fact]
    public void Rename_File_MovesItWithItsBytes()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "a.md");
        byte[] bytes = [0xEF, 0xBB, 0xBF, (byte)'x', (byte)'\r', (byte)'\n'];
        File.WriteAllBytes(path, bytes);

        string renamed = WorkspaceFileOperations.Rename(path, "b.md");

        Assert.Equal(Path.Combine(temp.Path, "b.md"), renamed);
        Assert.False(File.Exists(path));
        Assert.Equal(bytes, File.ReadAllBytes(renamed));
    }

    [Fact]
    public void Rename_NeverOverwritesAnExistingFileOrFolder_AndChangesNothing()
    {
        using var temp = new TempDirectory();
        string source = Path.Combine(temp.Path, "a.md");
        string existing = Path.Combine(temp.Path, "b.md");
        File.WriteAllText(source, "source");
        File.WriteAllText(existing, "precious");
        Directory.CreateDirectory(Path.Combine(temp.Path, "folder"));

        var ex = Assert.Throws<WorkspaceOperationException>(() => WorkspaceFileOperations.Rename(source, "B.MD"));
        Assert.Throws<WorkspaceOperationException>(() => WorkspaceFileOperations.Rename(source, "folder"));
        Assert.Throws<WorkspaceOperationException>(() => WorkspaceFileOperations.Rename(Path.Combine(temp.Path, "folder"), "b.md"));

        Assert.Contains("already exists", ex.Message);
        Assert.Equal("source", File.ReadAllText(source));
        Assert.Equal("precious", File.ReadAllText(existing));
        Assert.True(Directory.Exists(Path.Combine(temp.Path, "folder")));
    }

    [Fact]
    public void Rename_ACaseOnlyChange_RenamesTheSameFileAndFolder()
    {
        using var temp = new TempDirectory();
        string file = Path.Combine(temp.Path, "readme.md");
        File.WriteAllText(file, "x");
        string folder = Path.Combine(temp.Path, "docs");
        Directory.CreateDirectory(folder);

        string renamedFile = WorkspaceFileOperations.Rename(file, "README.md");
        string renamedFolder = WorkspaceFileOperations.Rename(folder, "Docs");

        Assert.Equal(["README.md"], Directory.GetFiles(temp.Path).Select(Path.GetFileName));
        Assert.Equal(["Docs"], Directory.GetDirectories(temp.Path).Select(Path.GetFileName));
        Assert.Equal("x", File.ReadAllText(renamedFile));
        Assert.EndsWith("Docs", renamedFolder, StringComparison.Ordinal);
    }

    [Fact]
    public void Rename_Folder_MovesEverythingInside()
    {
        using var temp = new TempDirectory();
        string folder = Path.Combine(temp.Path, "old");
        Directory.CreateDirectory(Path.Combine(folder, "deep"));
        File.WriteAllText(Path.Combine(folder, "deep", "a.md"), "a");

        string renamed = WorkspaceFileOperations.Rename(folder, "new");

        Assert.Equal("a", File.ReadAllText(Path.Combine(renamed, "deep", "a.md")));
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void Rename_ToTheSameName_DoesNothing_AndAMissingSourceIsRefused()
    {
        using var temp = new TempDirectory();
        string file = Path.Combine(temp.Path, "a.md");
        File.WriteAllText(file, "x");

        Assert.Equal(file, WorkspaceFileOperations.Rename(file, "a.md"));
        Assert.Throws<WorkspaceOperationException>(() => WorkspaceFileOperations.Rename(Path.Combine(temp.Path, "gone.md"), "b.md"));
        Assert.Throws<WorkspaceOperationException>(() => WorkspaceFileOperations.Rename(file, "bad|name.md"));
        Assert.Equal("x", File.ReadAllText(file));
    }

    [Theory]
    [InlineData(@"C:\ws\old.md", @"C:\ws\old.md", @"C:\ws\new.md", @"C:\ws\new.md")]
    [InlineData(@"C:\ws\OLD\a.md", @"C:\ws\old", @"C:\ws\new", @"C:\ws\new\a.md")]
    [InlineData(@"C:\ws\old\deep\a.md", @"C:\ws\old\", @"C:\ws\new", @"C:\ws\new\deep\a.md")]
    [InlineData(@"C:\ws\older\a.md", @"C:\ws\old", @"C:\ws\new", null)]
    [InlineData(@"C:\ws\other.md", @"C:\ws\old.md", @"C:\ws\new.md", null)]
    public void MapMovedPath_FollowsTheEntryAndItsChildrenOnly(string path, string oldPath, string newPath, string? expected)
    {
        Assert.Equal(expected is null ? null : Here(expected), WorkspaceFileOperations.MapMovedPath(Here(path), Here(oldPath), Here(newPath)));
    }

    [Fact]
    public void IsSameOrUnder_DoesNotMatchASiblingWithTheSamePrefix()
    {
        Assert.True(WorkspaceFileOperations.IsSameOrUnder(Here(@"C:\ws\a\b.md"), Here(@"C:\WS\a")));
        Assert.True(WorkspaceFileOperations.IsSameOrUnder(Here(@"C:\ws\a"), Here(@"C:\ws\a\")));
        Assert.False(WorkspaceFileOperations.IsSameOrUnder(Here(@"C:\ws\ab\b.md"), Here(@"C:\ws\a")));
    }
}
