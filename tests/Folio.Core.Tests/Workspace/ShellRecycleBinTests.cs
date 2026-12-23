using System.Runtime.Versioning;
using Folio.Core.Tests.Documents;
using Folio.Core.Workspace;
using Xunit;

namespace Folio.Core.Tests.Workspace;

/// <summary>
/// The real shell Recycle Bin (ADR 0522). Each test recycles a file or folder it created in a temp folder, checks that the shell
/// put it in the Recycle Bin (not deleted it permanently), and then removes exactly that item and its <c>$I</c> record from the
/// bin, so the user's Recycle Bin is left as it was.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ShellRecycleBinTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RecycleAsync_File_MovesItIntoTheRecycleBin()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The recycle bin of the Windows shell.");

        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, $"folio-recycle-test-{Guid.NewGuid():N}.md");
        await File.WriteAllTextAsync(path, "recycle me", Ct);

        string? recycled = await ShellRecycleBin.Instance.RecycleAsync(path, Ct);
        try
        {
            Assert.False(File.Exists(path));
            Assert.NotNull(recycled);
            Assert.Contains("$Recycle.Bin", recycled, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("recycle me", await File.ReadAllTextAsync(recycled, Ct)); // in the bin, not destroyed
        }
        finally
        {
            RemoveFromBin(recycled);
        }
    }

    [Fact]
    public async Task RecycleAsync_Folder_MovesItWithItsContentIntoTheRecycleBin()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The recycle bin of the Windows shell.");

        using var temp = new TempDirectory();
        string folder = Path.Combine(temp.Path, $"folio-recycle-folder-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(folder, "inner"));
        await File.WriteAllTextAsync(Path.Combine(folder, "inner", "a.md"), "a", Ct);

        string? recycled = await ShellRecycleBin.Instance.RecycleAsync(folder, Ct);
        try
        {
            Assert.False(Directory.Exists(folder));
            Assert.NotNull(recycled);
            Assert.Equal("a", await File.ReadAllTextAsync(Path.Combine(recycled, "inner", "a.md"), Ct));
        }
        finally
        {
            RemoveFromBin(recycled);
        }
    }

    [Fact]
    public async Task RecycleAsync_MissingPath_IsRefused_WithoutDeletingAnything()
    {
        using var temp = new TempDirectory();
        string sibling = Path.Combine(temp.Path, "keep.md");
        await File.WriteAllTextAsync(sibling, "keep", Ct);

        await Assert.ThrowsAsync<RecycleBinException>(() => ShellRecycleBin.Instance.RecycleAsync(Path.Combine(temp.Path, "gone.md"), Ct));

        Assert.Equal("keep", await File.ReadAllTextAsync(sibling, Ct));
    }

    // The bin stores an item as $R<id><ext> with its record $I<id><ext> beside it. Only the test's own item is removed.
    private static void RemoveFromBin(string? recycled)
    {
        if (recycled is null || !recycled.Contains("$Recycle.Bin", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        string name = Path.GetFileName(recycled);
        Assert.StartsWith("$R", name, StringComparison.Ordinal);
        string record = Path.Combine(Path.GetDirectoryName(recycled)!, "$I" + name[2..]);
        if (Directory.Exists(recycled))
        {
            Directory.Delete(recycled, recursive: true);
        }
        else if (File.Exists(recycled))
        {
            File.Delete(recycled);
        }

        if (File.Exists(record))
        {
            File.Delete(record);
        }
    }
}
