using System.Diagnostics;
using System.Text;
using Folio.Core.Documents;
using Folio.Core.Text;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Folio.Core.Tests.Documents;

/// <summary>The writer never destroys a version the caller did not expect (folio-yzu.1, ADR 0853), and the bounded folder for such versions.</summary>
public sealed class SaveGuardTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Hash(string text) => ContentHash.Compute(Encoding.UTF8.GetBytes(text));

    private static EncodedDocument Encoded(string text) => DocumentCodec.Encode(TextDocument.Create(text, DocumentEncoding.Utf8, LineEnding.Lf));

    private static Task<WriteResult> WriteAsync(string path, string text, SaveGuard guard) =>
        DocumentFile.WriteAsync(path, Encoded(text), overwrite: true, selfSave: null, guard, Ct);

    [Fact]
    public async Task Replace_KeepsAVersionWrittenRightBeforeIt_OutsideTheUsersFolder()
    {
        using var temp = new TempDirectory();
        using var data = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllTextAsync(path, "one\n", Ct);
        var guard = new SaveGuard([Hash("one\n")], new KeptVersionStore(data.File("kept"))) { BeforeCommit = () => File.WriteAllText(path, "theirs\n") };

        WriteResult result = await WriteAsync(path, "mine\n", guard);

        Assert.Equal(SaveMethod.Replaced, result.Method);
        Assert.Equal("mine\n", await File.ReadAllTextAsync(path, Ct));
        DisplacedVersion displaced = Assert.IsType<DisplacedVersion>(result.Displaced);
        Assert.Equal(Hash("theirs\n"), displaced.Sha256);
        Assert.Equal("theirs\n", await File.ReadAllTextAsync(displaced.Path, Ct));
        Assert.StartsWith(data.File("kept"), displaced.Path, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(result.LeftoverFiles);
        Assert.Equal(["a.md"], temp.Entries());
    }

    [Fact]
    public async Task Replace_KeepsAVersionThatWasRenamedOverTheFile()
    {
        using var temp = new TempDirectory();
        using var data = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllTextAsync(path, "one\n", Ct);
        var guard = new SaveGuard([Hash("one\n")], new KeptVersionStore(data.File("kept")))
        {
            BeforeCommit = () =>
            {
                File.WriteAllText(data.File("theirs.tmp"), "theirs\n");
                File.Move(data.File("theirs.tmp"), path, overwrite: true); // the usual atomic save of another program
            },
        };

        WriteResult result = await WriteAsync(path, "mine\n", guard);

        Assert.Equal("theirs\n", await File.ReadAllTextAsync(result.Displaced!.Path, Ct));
        Assert.Equal(["a.md"], temp.Entries());
    }

    [Theory]
    [InlineData("one\n")]
    [InlineData("confirmed\n")]
    [InlineData("mine\n")] // another program wrote exactly what is being saved: nothing is lost
    public async Task Replace_OfAnExpectedVersion_LeavesNothingBehind(string onDisk)
    {
        using var temp = new TempDirectory();
        using var data = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllTextAsync(path, onDisk, Ct);

        WriteResult result = await WriteAsync(path, "mine\n", new SaveGuard([Hash("one\n"), Hash("confirmed\n")], new KeptVersionStore(data.File("kept"))));

        Assert.Null(result.Displaced);
        Assert.Equal(["a.md"], temp.Entries());
        Assert.False(Directory.Exists(data.File("kept")));
    }

    [Fact]
    public async Task Replace_WhenTheCopyCannotBeWritten_LeavesTheOtherVersionInTheBackup_AndNamesIt()
    {
        using var temp = new TempDirectory();
        using var data = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllTextAsync(path, "theirs\n", Ct);
        await File.WriteAllTextAsync(data.File("kept"), "a file where the folder should be", Ct);

        WriteResult result = await WriteAsync(path, "mine\n", new SaveGuard([Hash("one\n")], new KeptVersionStore(data.File("kept"))));

        Assert.Equal("mine\n", await File.ReadAllTextAsync(path, Ct));
        Assert.Equal("theirs\n", await File.ReadAllTextAsync(result.Displaced!.Path, Ct));
        Assert.Equal([result.Displaced.Path], result.LeftoverFiles);
    }

    [Theory]
    [InlineData(false)] // written before the writer opens the file
    [InlineData(true)] // written while the backup copy was made
    public async Task InPlace_WritesNothingOverAnUnexpectedVersion(bool late)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Uses mklink /H.");
        using var temp = new TempDirectory();
        using var data = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllTextAsync(path, late ? "one\n" : "theirs\n", Ct);
        HardLink(temp.File("link.md"), path);
        var guard = new SaveGuard([Hash("one\n")], new KeptVersionStore(data.File("kept")))
        {
            BeforeCommit = late ? () => WriteShared(path, "theirs\n") : null,
        };

        DocumentSaveException ex = await Assert.ThrowsAsync<DocumentSaveException>(() => WriteAsync(path, "mine\n", guard));

        Assert.Equal(SaveFailureReason.ChangedOnDisk, ex.Reason);
        Assert.Equal("theirs\n", await File.ReadAllTextAsync(path, Ct));
        Assert.Equal(["a.md", "link.md"], temp.Entries());
    }

    [Fact]
    public async Task FallbackToInPlace_WhenReplaceIsBlocked_AlsoWritesNothingOverAnUnexpectedVersion()
    {
        using var temp = new TempDirectory();
        using var data = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllTextAsync(path, "theirs\n", Ct);

        // Without FileShare.Delete, File.Replace fails and the writer falls back to writing in place.
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            DocumentSaveException ex = await Assert.ThrowsAsync<DocumentSaveException>(
                () => WriteAsync(path, "mine\n", new SaveGuard([Hash("one\n")], new KeptVersionStore(data.File("kept")))));
            Assert.Equal(SaveFailureReason.ChangedOnDisk, ex.Reason);

            WriteResult expected = await WriteAsync(path, "mine\n", new SaveGuard([Hash("theirs\n")], null));
            Assert.Equal(SaveMethod.InPlace, expected.Method);
        }

        Assert.Equal("mine\n", await File.ReadAllTextAsync(path, Ct));
        Assert.Equal(["a.md"], temp.Entries());
    }

    [Fact]
    public async Task ReadDiskVersion_TellsPresentMissingAndUnreadableApart()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        Assert.Equal(DiskVersionStatus.Missing, (await DocumentFile.ReadDiskVersionAsync(path, Ct)).Status);
        Assert.Equal(DiskVersionStatus.Missing, (await DocumentFile.ReadDiskVersionAsync(temp.File("none/a.md"), Ct)).Status);

        await File.WriteAllTextAsync(path, "one\n", Ct);
        Assert.True((await DocumentFile.ReadDiskVersionAsync(path, Ct)).Is(Hash("one\n")));
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            DiskVersion locked = await DocumentFile.ReadDiskVersionAsync(path, Ct);
            Assert.Equal(DiskVersionStatus.Unreadable, locked.Status);
            Assert.NotNull(locked.Error);
        }
    }

    [Fact]
    public void KeptVersions_AreBounded_NewestStay_AndTheNewestAlwaysDoes()
    {
        using var data = new TempDirectory();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero));
        var store = new KeptVersionStore(data.File("kept"), clock) { MaxFiles = 3, MaxTotalBytes = 10 };
        for (int i = 0; i < 5; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            store.Keep(@"C:\work\notes.md", Encoding.UTF8.GetBytes(i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        string[] kept = [.. Directory.GetFiles(store.Directory).Order(StringComparer.Ordinal)];
        Assert.Equal(["2", "3", "4"], kept.Select(File.ReadAllText));
        Assert.All(kept, k => Assert.EndsWith("-notes.md", k, StringComparison.Ordinal));

        clock.Advance(TimeSpan.FromSeconds(1));
        string large = store.Keep(@"C:\work\" + new string('x', 200) + ".md", new byte[50]);
        Assert.Equal([large], Directory.GetFiles(store.Directory));
        Assert.EndsWith(".md", large, StringComparison.Ordinal);

        store.Release(data.File("elsewhere.md")); // not in the store: ignored
        store.Release(large);
        Assert.Empty(Directory.GetFiles(store.Directory));
    }

    private static void WriteShared(string path, string text)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        stream.Write(Encoding.UTF8.GetBytes(text));
    }

    private static void HardLink(string link, string target)
    {
        using Process p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /H \"{link}\" \"{target}\"") { CreateNoWindow = true, RedirectStandardOutput = true })!;
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Assert.True(File.Exists(link));
    }
}
