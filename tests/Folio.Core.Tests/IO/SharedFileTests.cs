using Folio.Core.IO;
using Folio.Core.Tests.Documents;
using Xunit;

namespace Folio.Core.Tests.IO;

public sealed class SharedFileTests
{
    [Fact]
    public void A_limited_read_is_tried_again_while_another_program_holds_the_file_for_a_moment()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses a file that another program has open.");
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "abcdef");
            using var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            int waits = 0;

            byte[] bytes = SharedFile.ReadUpToRetrying(path, 4, _ =>
            {
                waits++;
                held.Dispose();
            });

            Assert.Equal("abcd"u8.ToArray(), bytes);
            Assert.Equal(1, waits);
        }
        finally
        {
            File.Delete(path);
        }
    }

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
    public void ReadUpTo_StopsAtTheLimit_AndReadsShortFilesWhole()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.txt");
        File.WriteAllText(path, "0123456789");

        Assert.Equal("01234"u8.ToArray(), SharedFile.ReadUpTo(path, 5));
        Assert.Equal("0123456789"u8.ToArray(), SharedFile.ReadUpTo(path, 11));
        Assert.Equal("0123456789"u8.ToArray(), SharedFile.ReadUpTo(path, 1000));
        Assert.Empty(SharedFile.ReadUpTo(path, 0));
    }

    [Fact]
    public async Task ReadUpToAsync_ReadsLikeTheSyncVersion_AndHoldsNoHandle()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.txt");
        byte[] content = new byte[3 * 1024 * 1024 + 17];
        new Random(5).NextBytes(content);
        await File.WriteAllBytesAsync(path, content, TestContext.Current.CancellationToken);

        Assert.Equal(content, await SharedFile.ReadUpToAsync(path, long.MaxValue, TestContext.Current.CancellationToken));
        Assert.Equal(content.AsSpan(0, 100).ToArray(), await SharedFile.ReadUpToAsync(path, 100, TestContext.Current.CancellationToken));

        File.Move(path, temp.File("b.txt"), overwrite: true); // Would fail if a handle were still open.
    }

    [Fact]
    public void ReadFromStart_ReadsOnWhenTheFileIsLongerThanExpected()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.txt");
        byte[] content = new byte[100_000];
        new Random(7).NextBytes(content);
        File.WriteAllBytes(path, content);

        using Microsoft.Win32.SafeHandles.SafeFileHandle handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, SharedFile.Sharing);

        // Expected 10 bytes (a stale size): the buffer grows until the end.
        byte[] buffer = SharedFile.ReadFromStart(handle, 10, long.MaxValue, out int count);
        Assert.Equal(content, buffer.AsSpan(0, count).ToArray());

        // A prepared buffer that is too small for the real length is replaced, one that fits is used.
        byte[] small = new byte[16];
        Assert.NotSame(small, SharedFile.ReadFromStart(handle, content.Length, long.MaxValue, small, out count));
        Assert.Equal(content.Length, count);
        byte[] prepared = SharedFile.Prepare(content.Length, long.MaxValue);
        Assert.Same(prepared, SharedFile.ReadFromStart(handle, content.Length, long.MaxValue, prepared, out count));
        Assert.Equal(content, prepared.AsSpan(0, count).ToArray());
    }

    [Fact]
    public void ReadAllBytes_Missing_ThrowsFileNotFoundOrDirectoryNotFound()
    {
        using var temp = new TempDirectory();

        Assert.Throws<FileNotFoundException>(() => SharedFile.ReadAllBytes(temp.File("nope")));
        Assert.Throws<DirectoryNotFoundException>(() => SharedFile.ReadAllBytes(Path.Combine(temp.Path, "x", "nope")));
    }
}
