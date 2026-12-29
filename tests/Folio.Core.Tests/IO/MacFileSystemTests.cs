using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using Folio.Core.Documents;
using Folio.Core.IO;
using Folio.Core.Search;
using Folio.Core.Tests.Documents;
using Folio.Core.Text;
using Folio.Core.Workspace;
using Xunit;

namespace Folio.Core.Tests.IO;

/// <summary>What saves and renames promise on macOS (ADR 0870), against the real file system. <see cref="ExclusiveMove"/> is tested everywhere.</summary>
public sealed class MacFileSystemTests
{
    private const string MacOnly = "macOS file system calls.";
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---- a move never replaces ----

    [Fact]
    public void MoveFile_ToOneName_FromManyThreads_SucceedsOnce_AndLosesNothing()
    {
        using var temp = new TempDirectory();
        for (int round = 0; round < 50; round++)
        {
            string target = temp.File($"target-{round}");
            string[] sources = [.. Enumerable.Range(0, 4).Select(i => temp.File($"source-{round}-{i}"))];
            foreach (string source in sources)
            {
                File.WriteAllText(source, source);
            }

            int moved = 0;
            Parallel.ForEach(sources, source =>
            {
                try
                {
                    ExclusiveMove.MoveFile(source, target);
                    Interlocked.Increment(ref moved);
                }
                catch (IOException)
                {
                }
            });

            Assert.Equal(1, moved);
            string[] left = [.. sources.Where(File.Exists)];
            Assert.Equal(sources.Length - 1, left.Length);
            Assert.Equal(sources.Except(left).Single(), File.ReadAllText(target));
        }
    }

    [Fact]
    public void MoveDirectory_OntoAnEmptyFolder_IsRefused()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(temp.File("a"));
        Directory.CreateDirectory(temp.File("b"));

        Assert.ThrowsAny<IOException>(() => ExclusiveMove.MoveDirectory(temp.File("a"), temp.File("b")));

        Assert.Equal(["a", "b"], temp.Entries());
    }

    [Fact]
    public void Move_OfAMissingSource_Throws_AndCreatesNothing()
    {
        using var temp = new TempDirectory();
        Assert.Throws<FileNotFoundException>(() => ExclusiveMove.MoveFile(temp.File("missing"), temp.File("b")));
        Assert.Empty(temp.Entries());
    }

    [Fact]
    public void OnAVolumeWithoutExclusiveRename_ATakenNameIsStillRefused_AndAFreeOneTaken()
    {
        Assert.SkipUnless(MacFileSystem.IsSupported, MacOnly);
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("a"), "a");
        File.WriteAllText(temp.File("b"), "b");
        Directory.CreateDirectory(temp.File("folder"));
        File.WriteAllText(Path.Combine(temp.File("folder"), "inside"), "x");

        Assert.ThrowsAny<IOException>(() => MacFileSystem.RenameOverPlaceholder(temp.File("a"), temp.File("b"), isDirectory: false));
        Assert.Equal("b", File.ReadAllText(temp.File("b")));
        Assert.ThrowsAny<IOException>(() => MacFileSystem.RenameOverPlaceholder(temp.File("missing"), temp.File("c"), isDirectory: false));
        Assert.Equal(["a", "b", "folder"], temp.Entries());

        MacFileSystem.RenameOverPlaceholder(temp.File("a"), temp.File("c"), isDirectory: false);
        MacFileSystem.RenameOverPlaceholder(temp.File("folder"), temp.File("moved"), isDirectory: true);
        Assert.Equal("a", File.ReadAllText(temp.File("c")));
        Assert.Equal("x", File.ReadAllText(Path.Combine(temp.File("moved"), "inside")));

        // A change of letter case only finds "itself" at the target.
        MacFileSystem.RenameOverPlaceholder(temp.File("c"), temp.File("C"), isDirectory: false);
        Assert.Equal(["b", "C", "moved"], temp.Entries().Order(StringComparer.OrdinalIgnoreCase));

        // So does another spelling of an accented letter.
        File.WriteAllText(temp.File("\u00e9"), "accent");
        MacFileSystem.RenameOverPlaceholder(temp.File("\u00e9"), temp.File("e\u0301"), isDirectory: false);
        Assert.Contains("e\u0301", temp.Entries());
        Assert.Equal("accent", File.ReadAllText(temp.File("e\u0301")));
    }

    // ---- a save keeps what belongs to the file ----

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public async Task Save_KeepsPermissions_Tags_Acl_AndCreationTime_AndGivesANewModificationTime()
    {
        Assert.SkipUnless(MacFileSystem.IsSupported, MacOnly);
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllTextAsync(path, "a\n", Ct);
        var created = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        var modified = new DateTime(2011, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        File.SetCreationTimeUtc(path, created);
        File.SetLastWriteTimeUtc(path, modified);
        File.SetUnixFileMode(path, Private | UnixFileMode.UserExecute);
        Run("/usr/bin/xattr", "-w", "com.example.tag", "red", path);
        Run("/bin/chmod", "+a", "everyone allow readattr", path);
        DateTime before = DateTime.UtcNow.AddSeconds(-2);

        SaveMethod method = (await WriteAsync(path, "b\n", new SaveGuard([Hash("a\n")], null))).Method;

        Assert.Equal(SaveMethod.Replaced, method);
        Assert.Equal("b\n", await File.ReadAllTextAsync(path, Ct));
        Assert.Equal(Private | UnixFileMode.UserExecute, File.GetUnixFileMode(path));
        Assert.Equal("red", Run("/usr/bin/xattr", "-p", "com.example.tag", path).Trim());
        Assert.Contains("everyone allow readattr", Run("/bin/ls", "-le", path), StringComparison.Ordinal);
        Assert.Equal(created, File.GetCreationTimeUtc(path));
        Assert.True(File.GetLastWriteTimeUtc(path) > before, "The new content must not carry the old modification time.");
        Assert.Equal(["a.md"], temp.Entries());
    }

    [Fact]
    public async Task Save_WhereTheFileMayNotBeReplaced_WritesInPlace_AndStillChecksTheContent()
    {
        Assert.SkipUnless(MacFileSystem.IsSupported, MacOnly);
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllTextAsync(path, "a\n", Ct);
        Run("/bin/chmod", "+a", "everyone deny delete", path);
        try
        {
            await Assert.ThrowsAsync<DocumentSaveException>(() => WriteAsync(path, "b\n", new SaveGuard([Hash("other\n")], null)));
            Assert.Equal("a\n", await File.ReadAllTextAsync(path, Ct));

            Assert.Equal(SaveMethod.InPlace, (await WriteAsync(path, "b\n", new SaveGuard([Hash("a\n")], null))).Method);
            Assert.Equal("b\n", await File.ReadAllTextAsync(path, Ct));
        }
        finally
        {
            Run("/bin/chmod", "-N", path);
            foreach (string file in Directory.GetFiles(temp.Path))
            {
                Run("/bin/chmod", "-N", file);
            }
        }

        Assert.Equal(["a.md"], temp.Entries());
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void WriteAllBytes_KeepsPermissionsAndTags()
    {
        Assert.SkipUnless(MacFileSystem.IsSupported, MacOnly);
        using var temp = new TempDirectory();
        string path = temp.File("a.json");
        File.WriteAllText(path, "old");
        File.SetUnixFileMode(path, Private);
        Run("/usr/bin/xattr", "-w", "com.example.tag", "red", path);

        AtomicFile.WriteAllBytes(path, "new"u8);

        Assert.Equal("new", File.ReadAllText(path));
        Assert.Equal(Private, File.GetUnixFileMode(path));
        Assert.Equal("red", Run("/usr/bin/xattr", "-p", "com.example.tag", path).Trim());
        Assert.Equal(["a.json"], temp.Entries());
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void ATemporaryCopy_OfAPrivateFile_IsPrivateFromTheStart()
    {
        Assert.SkipUnless(MacFileSystem.IsSupported, MacOnly);
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("private"), "x");
        File.SetUnixFileMode(temp.File("private"), Private);

        AtomicFile.CreateFlushed(temp.File("copy"), "x"u8, permissionsOf: temp.File("private"));

        Assert.Equal(Private, File.GetUnixFileMode(temp.File("copy")));
    }

    [Fact]
    public void ALockedFile_IsSeenAsLocked_AlsoThroughALink_AndOnlyWhileItIs()
    {
        Assert.SkipUnless(MacFileSystem.IsSupported, MacOnly);
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        string link = temp.File("link.md");
        File.WriteAllText(path, "a\n");
        File.CreateSymbolicLink(link, path);
        Assert.Equal(FileProtection.None, FileProtections.Read(path));
        Run("/usr/bin/chflags", "uchg", path); // "Locked" in Finder
        try
        {
            Assert.Equal(FileProtection.Locked, FileProtections.Read(path));
            Assert.Equal(FileProtection.Locked, FileProtections.Read(link));
        }
        finally
        {
            Run("/usr/bin/chflags", "nouchg", path);
        }

        Assert.Equal(FileProtection.None, FileProtections.Read(path));
        File.SetAttributes(path, FileAttributes.ReadOnly);
        Assert.Equal(FileProtection.ReadOnly, FileProtections.Read(path));
        Assert.Throws<FileNotFoundException>(() => FileProtections.Read(temp.File("gone.md")));
    }

    [Fact]
    public void ReplaceInFiles_LeavesALockedFileAlone()
    {
        Assert.SkipUnless(MacFileSystem.IsSupported, MacOnly);
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        File.WriteAllText(path, "fox\n");
        Run("/usr/bin/chflags", "uchg", path);
        try
        {
            var query = new FindInFilesQuery { Root = temp.Path, Pattern = "fox" };
            Assert.True(ReplacePlanner.TryCreate(query, "cat", new FindInFilesLimits(), out ReplacePlanner? planner, out _));
            Assert.Equal(ReplaceFileStatus.ReadOnlyFile, planner!.PlanFile(path, "a.md", null, Ct).Status);
        }
        finally
        {
            Run("/usr/bin/chflags", "nouchg", path);
        }
    }

    [Fact]
    public async Task Save_OfALockedFile_IsRefused_AndLeavesNothingBehind()
    {
        Assert.SkipUnless(MacFileSystem.IsSupported, MacOnly);
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllTextAsync(path, "a\n", Ct);
        Run("/usr/bin/chflags", "uchg", path); // "Locked" in Finder
        try
        {
            DocumentSaveException ex = await Assert.ThrowsAsync<DocumentSaveException>(() => WriteAsync(path, "b\n", new SaveGuard([Hash("a\n")], null)));
            Assert.Equal(SaveFailureReason.TargetReadOnly, ex.Reason);
            Assert.Contains("Clear Locked in Finder", ex.Message, StringComparison.Ordinal);
            Assert.ThrowsAny<UnauthorizedAccessException>(() => AtomicFile.WriteAllBytes(path, "b\n"u8, transientPause: _ => { }));
        }
        finally
        {
            Run("/usr/bin/chflags", "nouchg", path);
        }

        Assert.Equal("a\n", await File.ReadAllTextAsync(path, Ct));
        Assert.Equal(["a.md"], temp.Entries());
    }

    // ---- a save never loses another program's version ----

    [Fact]
    public async Task Save_WhileAnotherProgramRenamesItsVersionOverTheFile_LosesNeitherSilently()
    {
        Assert.SkipUnless(MacFileSystem.IsSupported, MacOnly);
        using var temp = new TempDirectory();
        using var data = new TempDirectory();
        string path = temp.File("a.md");
        for (int round = 0; round < 200; round++)
        {
            string kept = data.File($"kept-{round}");
            string theirs = $"theirs {round}\n";
            string incoming = data.File("incoming");
            await File.WriteAllTextAsync(path, "one\n", Ct);
            await File.WriteAllTextAsync(incoming, theirs, Ct);
            Task? other = null;
            var guard = new SaveGuard([Hash("one\n")], new KeptVersionStore(kept))
            {
                BeforeCommit = () => other = Task.Run(() => File.Move(incoming, path, overwrite: true), Ct),
            };

            WriteResult result = await WriteAsync(path, "mine\n", guard);
            await other!;

            // Theirs came last and is the file, or it was displaced and kept.
            string now = await File.ReadAllTextAsync(path, Ct);
            if (now != theirs)
            {
                Assert.Equal("mine\n", now);
                Assert.Equal(theirs, await File.ReadAllTextAsync(Assert.IsType<DisplacedVersion>(result.Displaced).Path, Ct));
            }

            Assert.Equal(["a.md"], temp.Entries());
        }
    }

    // ---- which names are one file ----

    [Fact]
    public void HardLinks_AreCounted_AndShareOneIdentity()
    {
        Assert.SkipUnless(MacFileSystem.IsSupported, MacOnly);
        using var temp = new TempDirectory();
        File.WriteAllText(temp.File("a"), "a");
        File.WriteAllText(temp.File("other"), "a");
        Assert.Equal(1, FileLinks.GetLinkCount(temp.File("a")));
        HardLinks.Create(temp.File("b"), temp.File("a"));

        Assert.Equal(2, FileLinks.GetLinkCount(temp.File("a")));
        Assert.True(FileLinks.TryGetIdentity(temp.File("a"), out var a));
        Assert.True(FileLinks.TryGetIdentity(temp.File("b"), out var b));
        Assert.True(FileLinks.TryGetIdentity(temp.File("other"), out var other));
        Assert.Equal(a, b);
        Assert.NotEqual(a, other);
        Assert.False(FileLinks.TryGetIdentity(temp.File("missing"), out _));
    }

    [Fact]
    public void Rename_OntoANameTakenByAFolder_ChangesNothing()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(temp.File("a"));
        Directory.CreateDirectory(temp.File("b"));
        Assert.Throws<WorkspaceOperationException>(() => WorkspaceFileOperations.Rename(temp.File("a"), "b"));
        Assert.Equal(["a", "b"], temp.Entries());
    }

    private static string Hash(string text) => ContentHash.Compute(Encoding.UTF8.GetBytes(text));

    private static Task<WriteResult> WriteAsync(string path, string text, SaveGuard guard) => DocumentFile.WriteAsync(
        path, DocumentCodec.Encode(TextDocument.Create(text, DocumentEncoding.Utf8, LineEnding.Lf)), overwrite: true, selfSave: null, guard, Ct);

    private static string Run(string tool, params string[] arguments)
    {
        using Process p = Process.Start(new ProcessStartInfo(tool, arguments) { RedirectStandardOutput = true })!;
        string output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
        return output;
    }
}
