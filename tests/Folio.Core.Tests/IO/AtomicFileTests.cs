using System.Text;
using Folio.Core.IO;
using Folio.Core.Tests.Documents;
using Xunit;

namespace Folio.Core.Tests.IO;

public sealed class AtomicFileTests
{
    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    [Fact]
    public void WriteAllBytes_MissingTarget_CreatesIt_AndLeavesNoTemp()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.json");

        bool committed = AtomicFile.WriteAllBytes(path, Bytes("one"));

        Assert.True(committed);
        Assert.Equal("one", File.ReadAllText(path));
        Assert.Equal(["a.json"], temp.Entries());
    }

    [Fact]
    public void WriteAllBytes_ExistingTarget_ReplacesIt_AndLeavesNoTemp()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.json");
        File.WriteAllText(path, "old");

        Assert.True(AtomicFile.WriteAllBytes(path, Bytes("new")));

        Assert.Equal("new", File.ReadAllText(path));
        Assert.Equal(["a.json"], temp.Entries());
    }

    [Fact]
    public void WriteAllBytes_BeforeCommitVeto_LeavesTargetIntact_AndRemovesTemp()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.json");
        File.WriteAllText(path, "old");
        bool tempSeenDuringCallback = false;

        bool committed = AtomicFile.WriteAllBytes(path, Bytes("new"), beforeCommit: () =>
        {
            tempSeenDuringCallback = Directory.GetFiles(temp.Path).Length == 2;
            return false;
        });

        Assert.False(committed);
        Assert.True(tempSeenDuringCallback);
        Assert.Equal("old", File.ReadAllText(path));
        Assert.Equal(["a.json"], temp.Entries());
    }

    [Fact]
    public void WriteAllBytes_BeforeCommitThrows_LeavesTargetIntact_AndRemovesTemp()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.json");
        File.WriteAllText(path, "old");

        Assert.Throws<IOException>(() => AtomicFile.WriteAllBytes(path, Bytes("new"), () => throw new IOException("boom")));

        Assert.Equal("old", File.ReadAllText(path));
        Assert.Equal(["a.json"], temp.Entries());
    }

    [Fact]
    public void WriteAllBytes_ReplaceFails_LeavesOriginalIntact_AndRemovesTemp()
    {
        // A reader that denies FileShare.Delete makes File.Replace fail with a sharing violation.
        using var temp = new TempDirectory();
        string path = temp.File("a.json");
        File.WriteAllText(path, "old");

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            Assert.ThrowsAny<IOException>(() => AtomicFile.WriteAllBytes(path, Bytes("new")));
        }

        Assert.Equal("old", File.ReadAllText(path));
        Assert.Equal(["a.json"], temp.Entries());
    }

    [Fact]
    public void WriteAllBytes_MissingFolder_Throws_AndCreatesNothing()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "missing", "a.json");

        Assert.Throws<DirectoryNotFoundException>(() => AtomicFile.WriteAllBytes(path, Bytes("x")));

        Assert.Empty(temp.Entries());
    }

    [Fact]
    public void WriteAllBytes_ReaderWithReadWriteDelete_IsNotBlocked_AndSeesOldOrNew()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.json");
        File.WriteAllText(path, "old");

        using var reader = new FileStream(path, FileMode.Open, FileAccess.Read, SharedFile.Sharing);
        Assert.True(AtomicFile.WriteAllBytes(path, Bytes("new")));

        Assert.Equal("new", File.ReadAllText(path));
        Assert.Equal(["a.json"], temp.Entries());
    }

    [Fact]
    public void CreateFlushed_ExistingFile_ThrowsAndKeepsIt()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.bin");
        File.WriteAllText(path, "keep");
        var leftovers = new List<string>();

        Assert.Throws<IOException>(() => AtomicFile.CreateFlushed(path, Bytes("x"), leftovers));

        Assert.Equal("keep", File.ReadAllText(path));
        Assert.Empty(leftovers);
    }

    [Fact]
    public void TryDelete_MissingFile_ReturnsTrue_AndOpenFileIsReportedAsLeftover()
    {
        using var temp = new TempDirectory();
        Assert.True(AtomicFile.TryDelete(temp.File("nope")));

        string path = temp.File("held");
        File.WriteAllText(path, "x");
        var leftovers = new List<string>();
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(AtomicFile.TryDelete(path, leftovers));
        }

        Assert.Equal([path], leftovers);
    }
}
