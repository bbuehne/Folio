using Folio.Core.Tests.Documents;
using Folio.Core.Text;
using Folio.Core.Watching;
using Xunit;
using static Folio.Core.Tests.TestPath;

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
    public void Read_ReturnsTheWholeContent_NotHashed_NotChanging(int size, long sizeHint)
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        byte[] content = new byte[size];
        new Random(size).NextBytes(content);
        File.WriteAllBytes(path, content);

        FileReadResult read = Fs.Read(path, 1024 * 1024, sizeHint, Ct);

        Assert.Equal(ReadStatus.Ok, read.Status);
        Assert.False(read.Changing);
        Assert.Null(read.Content!.StreamedSha256); // The engine hashes bytes it got (folio-a0n.5).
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
        Assert.Equal(ContentHash.Compute(content), read.Content.StreamedSha256);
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

    [Fact]
    public void ALinkToAShare_IsRecognized_AndAnEntryStatDoesNotFollowIt()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsForms);

        // The share does not exist; the loopback name keeps this on the machine even if something did follow the link.
        const string Share = @"\\localhost\folio-no-such-share$";
        using var temp = new TempDirectory();
        string link = temp.File("link");
        try
        {
            Directory.CreateSymbolicLink(link, Share);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            Assert.Skip("Creating a symbolic link needs Developer Mode or elevation on this machine.");
        }

        Assert.Equal(Share + @"\sub\a.md", Fs.LeavesPlace(Path.Combine(link, "sub", "a.md")));
        Assert.Null(Fs.LeavesPlace(temp.File("a.md")));

        FileStat entry = Fs.StatEntry(link);
        Assert.True(entry.Exists);
        Assert.True(entry.IsDirectory);
        Assert.True(entry.LeadsElsewhere);
    }

    [Fact]
    public void EnumerateTree_AFolderThatCannotBeListed_IsUnlisted_NotEmpty()
    {
        // folio-pfn. A deny-ListDirectory entry for the current user on a folder inside the temp folder (no admin needed; the
        // owner keeps the right to change the folder's permissions, so it is removed again in finally).
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The access-denied folder is made with a Windows ACL.");
        }
        else
        {
            EnumerateTreeWithADeniedFolder();
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void EnumerateTreeWithADeniedFolder()
    {
        using var temp = new TempDirectory();
        string root = temp.File("root");
        string locked = Path.Combine(root, "locked");
        Directory.CreateDirectory(Path.Combine(locked, "inner"));
        File.WriteAllText(Path.Combine(root, "a.md"), "a");
        File.WriteAllText(Path.Combine(locked, "x.md"), "x");

        var lockedInfo = new DirectoryInfo(locked);
        var deny = new System.Security.AccessControl.FileSystemAccessRule(
            System.Security.Principal.WindowsIdentity.GetCurrent().User!,
            System.Security.AccessControl.FileSystemRights.ListDirectory,
            System.Security.AccessControl.AccessControlType.Deny);
        System.Security.AccessControl.DirectorySecurity security = lockedInfo.GetAccessControl();
        security.AddAccessRule(deny);
        lockedInfo.SetAccessControl(security);
        try
        {
            // Why IgnoreInaccessible had to go: with it, the folder lists as empty instead of failing.
            Assert.Empty(Directory.EnumerateFileSystemEntries(locked, "*", new EnumerationOptions { IgnoreInaccessible = true }));
            Assert.Throws<UnauthorizedAccessException>(() => Directory.EnumerateFileSystemEntries(locked, "*", new EnumerationOptions { IgnoreInaccessible = false }).ToList());

            TreeListing tree = Fs.EnumerateTree(root, _ => false, Ct);
            Assert.Equal([Path.Combine(root, "a.md"), locked], tree.Entries.Select(e => e.FullPath).Order(StringComparer.Ordinal));
            Assert.Equal([locked], tree.Unlisted);

            TreeListing lockedRoot = Fs.EnumerateTree(locked, _ => false, Ct);
            Assert.Empty(lockedRoot.Entries);
            Assert.Equal([locked], lockedRoot.Unlisted); // The root itself: unknown, not an empty tree.
        }
        finally
        {
            security = lockedInfo.GetAccessControl();
            security.RemoveAccessRule(deny);
            lockedInfo.SetAccessControl(security);
        }
    }

    [Fact]
    public void EnumerateTree_RootNotFound_IsEmpty_WithNothingUnknown()
    {
        using var temp = new TempDirectory();
        TreeListing tree = Fs.EnumerateTree(temp.File("gone"), _ => false, Ct);
        Assert.Empty(tree.Entries);
        Assert.Empty(tree.Unlisted);
    }

    [Fact]
    public void EnumerateTree_NotRecursive_ListsOnlyTheDirectChildren()
    {
        // A children-only watch of an expanded node_modules lists that one folder (folio-y2u.10).
        using var temp = new TempDirectory();
        string root = temp.File("node_modules");
        Directory.CreateDirectory(Path.Combine(root, "pkg", "lib"));
        File.WriteAllText(Path.Combine(root, "pkg", "lib", "deep.js"), "d");
        File.WriteAllText(Path.Combine(root, ".package-lock.json"), "{}");

        TreeListing tree = Fs.EnumerateTree(root, _ => false, recursive: false, Ct);

        Assert.Equal(
            [(Path.Combine(root, ".package-lock.json"), false), (Path.Combine(root, "pkg"), true)],
            tree.Entries.Select(e => (e.FullPath, e.Stat.IsDirectory)).OrderBy(e => e.FullPath, StringComparer.Ordinal));
        Assert.Empty(tree.Unlisted);
    }

    private static int MemoryMarshalArrayLength(ReadOnlyMemory<byte> memory) =>
        System.Runtime.InteropServices.MemoryMarshal.TryGetArray(memory, out ArraySegment<byte> segment) ? segment.Array!.Length : memory.Length;
}
