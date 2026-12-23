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

        using (HeldFile.AgainstReplacing(path, FileShare.ReadWrite))
        {
            Exception? refused = Record.Exception(() => AtomicFile.WriteAllBytes(path, Bytes("new")));
            Assert.True(refused is IOException || (!OperatingSystem.IsWindows() && refused is UnauthorizedAccessException), $"{refused}");
        }

        Assert.Equal("old", File.ReadAllText(path));
        Assert.Equal(["a.json"], temp.Entries());
    }

    [Fact]
    public void WriteAllBytes_MomentaryHold_IsRetried_AndReplaces()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), HeldFile.OnlyOnWindows);

        // folio-2jq: a scanner-like reader without FileShare.Delete during the first attempt only.
        using var temp = new TempDirectory();
        string path = temp.File("a.json");
        File.WriteAllText(path, "old");
        var holder = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        int pauses = 0;

        try
        {
            Assert.True(AtomicFile.WriteAllBytes(path, Bytes("new"), transientPause: _ =>
            {
                pauses++;
                holder.Dispose();
            }));
        }
        finally
        {
            holder.Dispose();
        }

        Assert.Equal(1, pauses);
        Assert.Equal("new", File.ReadAllText(path));
        Assert.Equal(["a.json"], temp.Entries());
    }

    [Fact]
    public void RetryTransient_RetriesHolds_ButNotOtherFailures()
    {
        int calls = 0;
        var pauses = new List<TimeSpan>();
        Assert.Throws<FileNotFoundException>(() => AtomicFile.RetryTransient(() => { calls++; throw new FileNotFoundException(); }, pauses.Add));
        Assert.Equal((1, 0), (calls, pauses.Count));

        calls = 0;
        int held = OperatingSystem.IsWindows() ? unchecked((int)0x80070020) : OperatingSystem.IsMacOS() ? 35 : 11; // ERROR_SHARING_VIOLATION, EWOULDBLOCK
        var sharing = new IOException("held", held);
        Assert.Same(sharing, Assert.Throws<IOException>(() => AtomicFile.RetryTransient(() => { calls++; throw sharing; }, pauses.Add)));
        Assert.Equal(AtomicFile.TransientAttempts, calls);
        Assert.Equal([TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(100)], pauses);

        Assert.Equal(OperatingSystem.IsWindows(), AtomicFile.IsTransientHold(new IOException("x", unchecked((int)0x80070497)))); // ERROR_UNABLE_TO_REMOVE_REPLACED
        Assert.True(AtomicFile.IsTransientHold(new UnauthorizedAccessException()));
        Assert.False(AtomicFile.IsTransientHold(new IOException("disk full", OperatingSystem.IsWindows() ? unchecked((int)0x80070070) : 28)));
    }

    [Fact]
    public void AnExclusivelyOpenedFile_CountsAsHeldByAnother_AndAMissingOneDoesNot()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.json");
        File.WriteAllText(path, "x");
        using var holder = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        IOException held = Assert.ThrowsAny<IOException>(() => new FileStream(path, FileMode.Open, FileAccess.Read, SharedFile.Sharing).Dispose());

        Assert.True(FileErrors.IsHeldByAnother(held), $"HResult 0x{held.HResult:X8}");
        Assert.False(FileErrors.IsHeldByAnother(Assert.Throws<FileNotFoundException>(() => File.OpenRead(temp.File("missing")))));
        if (!OperatingSystem.IsWindows())
        {
            // The Windows numbers are "broken pipe" and "argument out of domain" here.
            Assert.False(FileErrors.IsHeldByAnother(new IOException("x", 32)));
            Assert.False(FileErrors.IsHeldByAnother(new IOException("x", 33)));
        }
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
        using (HeldFile.AgainstReplacing(path, FileShare.Read))
        {
            Assert.False(AtomicFile.TryDelete(path, leftovers));
        }

        Assert.Equal([path], leftovers);
    }
}
