using Folio.Core.IO;
using Folio.Core.Tests.Documents;
using Xunit;

namespace Folio.Core.Tests.IO;

public sealed class SharedFileTests
{
    [Fact]
    public void ReadAllBytes_ReturnsContent_AndHoldsNoHandle()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.txt");
        File.WriteAllText(path, "hello");

        Assert.Equal("hello"u8.ToArray(), SharedFile.ReadAllBytes(path));

        File.Move(path, temp.File("b.txt"));
        File.Delete(temp.File("b.txt"));
        Assert.Empty(temp.Entries());
    }

    [Fact]
    public void ReadAllBytes_WhileWriterHoldsFileWithReadWriteDelete_Succeeds()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.txt");
        using var writer = new FileStream(path, FileMode.Create, FileAccess.Write, SharedFile.Sharing);
        writer.Write("abc"u8);
        writer.Flush();

        Assert.Equal("abc"u8.ToArray(), SharedFile.ReadAllBytes(path));
    }

    [Fact]
    public void ReadAllBytes_Missing_ThrowsFileNotFoundOrDirectoryNotFound()
    {
        using var temp = new TempDirectory();

        Assert.Throws<FileNotFoundException>(() => SharedFile.ReadAllBytes(temp.File("nope")));
        Assert.Throws<DirectoryNotFoundException>(() => SharedFile.ReadAllBytes(Path.Combine(temp.Path, "x", "nope")));
    }
}
