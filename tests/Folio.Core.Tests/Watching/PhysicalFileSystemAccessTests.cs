using Folio.Core.Tests.Documents;
using Folio.Core.Text;
using Folio.Core.Watching;
using Xunit;

namespace Folio.Core.Tests.Watching;

/// <summary>The monitor's real file access: the probe's single read (folio-53e, ADR 0375).</summary>
public sealed class PhysicalFileSystemAccessTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IFileSystemAccess Fs => PhysicalFileSystemAccess.Instance;

    [Theory]
    [InlineData(0, -1)]
    [InlineData(1, -1)]
    [InlineData(4096, 4096)]
    [InlineData(300_000, 1000)] // The last known size is stale: the read still gets everything.
    [InlineData(300_000, 5_000_000)] // Much larger than the file: the event does not keep the big buffer.
    public void Read_ReturnsTheWholeContentAndItsHash_NotChanging(int size, long sizeHint)
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        byte[] content = new byte[size];
        new Random(size).NextBytes(content);
        File.WriteAllBytes(path, content);

        FileReadResult read = Fs.Read(path, 1024 * 1024, sizeHint, Ct);

        Assert.Equal(ReadStatus.Ok, read.Status);
        Assert.False(read.Changing);
        Assert.Equal(ContentHash.Compute(content), read.Content!.Sha256);
        Assert.Equal(size, read.Content.Length);
        Assert.Equal(content, read.Content.Bytes!.Value.ToArray());
        Assert.Equal(File.GetLastWriteTimeUtc(path), read.Content.LastWriteTimeUtc);
        Assert.True(sizeHint <= size || MemoryMarshalArrayLength(read.Content.Bytes.Value) <= size + (size / 4) + 8192);

        File.Move(temp.File("a.md"), temp.File("b.md")); // No handle left open.
    }

    [Fact]
    public void Read_AboveTheContentLimit_HashesWithoutKeepingBytes()
    {
        using var temp = new TempDirectory();
        string path = temp.File("big.md");
        byte[] content = new byte[5000];
        new Random(1).NextBytes(content);
        File.WriteAllBytes(path, content);

        FileReadResult read = Fs.Read(path, 4096, 5000, Ct);

        Assert.Equal(ReadStatus.Ok, read.Status);
        Assert.False(read.Changing);
        Assert.Null(read.Content!.Bytes);
        Assert.Equal(ContentHash.Compute(content), read.Content.Sha256);
        Assert.Equal(5000, read.Content.Length);
    }

    [Fact]
    public void Read_MissingFileOrFolder_IsNotFound_AndAFolder_IsNotOk()
    {
        using var temp = new TempDirectory();
        Assert.Equal(ReadStatus.NotFound, Fs.Read(temp.File("nope.md"), 4096, -1, Ct).Status);
        Assert.Equal(ReadStatus.NotFound, Fs.Read(Path.Combine(temp.Path, "x", "nope.md"), 4096, -1, Ct).Status);

        Directory.CreateDirectory(temp.File("folder.md"));
        FileReadResult folder = Fs.Read(temp.File("folder.md"), 4096, -1, Ct);
        Assert.NotEqual(ReadStatus.Ok, folder.Status);
        Assert.True(Fs.Stat(temp.File("folder.md")).IsDirectory); // The engine treats this as "missing" (ChangeMonitorEngine.Probe).
    }

    [Fact]
    public void Stat_NotFound_IsMissing_NotUnknown_ForTheFileAndForAMissingFolderOnTheWay()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("there.md"), "x");

        FileStat there = Fs.Stat(temp.File("there.md"));
        Assert.True(there.Exists);
        Assert.False(there.Indeterminate);
        Assert.Equal(1, there.Length);

        Assert.Equal(FileStat.Missing, Fs.Stat(temp.File("nope.md")));
        Assert.Equal(FileStat.Missing, Fs.Stat(Path.Combine(temp.Path, "no-folder", "nope.md")));
        Assert.True(Fs.Stat(temp.File("nope.md")).IsMissing);
    }

    [Fact]
    public void Stat_BrokenSymbolicLink_IsMissing()
    {
        using var temp = new TempDirectory();
        string link = temp.File("link.md");
        try
        {
            File.CreateSymbolicLink(link, temp.File("target-that-does-not-exist.md"));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            Assert.Skip("Creating a symbolic link needs Developer Mode or elevation on this machine.");
        }

        Assert.Equal(FileStat.Missing, Fs.Stat(link));
    }

    private static int MemoryMarshalArrayLength(ReadOnlyMemory<byte> memory) =>
        System.Runtime.InteropServices.MemoryMarshal.TryGetArray(memory, out ArraySegment<byte> segment) ? segment.Array!.Length : memory.Length;
}
