using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Folio.Core.Documents;
using Folio.Core.Text;
using Xunit;

namespace Folio.Core.Tests.Documents;

public sealed class DocumentFileTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<TextDocument> LoadAsync(string path) =>
        (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;

    private static TextDocument AppendLine(TextDocument doc, string text) =>
        doc.ApplyEdits([TextEdit.Insert(doc.LineCount, doc.GetLineContent(doc.LineCount).Length + 1, text)]);

    [Fact]
    public async Task Load_HoldsNoHandle_FileCanBeRenamedAndDeletedRightAfter()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllTextAsync(path, "hello\n", Ct);

        await LoadAsync(path);

        File.Move(path, temp.File("b.md"));
        File.Delete(temp.File("b.md"));
        Assert.Empty(temp.Entries());
    }

    [Fact]
    public async Task Load_WhileAnotherProcessWritesWithSharing_Succeeds()
    {
        // An agent holding the file open for writing with FileShare.ReadWrite must not block Folio's read.
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllTextAsync(path, "hello\n", Ct);
        using var writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        TextDocument doc = await LoadAsync(path);

        Assert.Equal("hello\n", doc.Text);
    }

    [Fact]
    public async Task Load_DoesNotBlockAgentAtomicRename()
    {
        // Agent pattern: write temp, rename over the target. Must work right after Folio read it.
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllTextAsync(path, "v1\n", Ct);
        await LoadAsync(path);

        await File.WriteAllTextAsync(temp.File("a.md.tmp"), "v2\n", Ct);
        File.Move(temp.File("a.md.tmp"), path, overwrite: true);

        Assert.Equal("v2\n", (await LoadAsync(path)).Text);
    }

    [Fact]
    public async Task Load_RecordsDiskState()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        byte[] bytes = "x\r\ny"u8.ToArray();
        await File.WriteAllBytesAsync(path, bytes, Ct);

        TextDocument doc = await LoadAsync(path);

        Assert.Equal(Path.GetFullPath(path), doc.Disk!.Path);
        Assert.Equal(ContentHash.Compute(bytes), doc.Disk.Sha256);
        Assert.Equal(bytes.Length, doc.Disk.Length);
        Assert.Equal(File.GetLastWriteTimeUtc(path), doc.Disk.LastWriteTimeUtc);
    }

    [Fact]
    public async Task Load_AboveMaxBytes_IsTooLarge()
    {
        using var temp = new TempDirectory();
        string path = temp.File("big.txt");
        await File.WriteAllTextAsync(path, new string('a', 1000), Ct);

        DocumentLoadResult result = await DocumentFile.LoadAsync(path, new DocumentLoadOptions { MaxBytes = 999 }, Ct);

        Assert.Equal(DocumentLoadStatus.TooLarge, result.Status);
        Assert.Null(result.Document);
    }

    [Fact]
    public async Task Load_MissingFile_Throws()
    {
        using var temp = new TempDirectory();
        await Assert.ThrowsAsync<FileNotFoundException>(() => DocumentFile.LoadAsync(temp.File("nope.md"), cancellationToken: Ct));
    }

    [Fact]
    public async Task Load_Cancelled_Throws()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllTextAsync(path, "x", Ct);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DocumentFile.LoadAsync(path, cancellationToken: cts.Token));
    }

    [Fact]
    public async Task Save_EditedDocument_WritesEditAndReturnsNewHash()
    {
        using var temp = new TempDirectory();
        string path = temp.CopyFixture(Path.Combine(TestFiles.EncodingFixtures, "utf16le-bom-crlf.md"));
        TextDocument doc = await LoadAsync(path);
        TextDocument edited = AppendLine(doc, "added\nmore");

        EncodedDocument encoded = DocumentCodec.Encode(edited);
        SaveResult saved = await DocumentFile.SaveAsync(edited, Ct);

        byte[] onDisk = await File.ReadAllBytesAsync(path, Ct);
        Assert.Equal(encoded.Sha256, saved.Disk.Sha256);
        Assert.Equal(ContentHash.Compute(onDisk), saved.Disk.Sha256);
        Assert.NotEqual(doc.Disk!.Sha256, saved.Disk.Sha256);
        Assert.Equal(onDisk.Length, saved.Disk.Length);
        Assert.Equal(File.GetLastWriteTimeUtc(path), saved.Disk.LastWriteTimeUtc);
        Assert.Equal(saved.Disk, saved.Document.Disk);
        Assert.Equal([0xFF, 0xFE], onDisk[..2]);
        Assert.EndsWith("Last line\r\nadded\r\nmore", new UnicodeEncoding(false, false).GetString(onDisk, 2, onDisk.Length - 2), StringComparison.Ordinal);

        TextDocument reloaded = await LoadAsync(path);
        Assert.Equal(edited.Text, reloaded.Text);
        Assert.Equal([Path.GetFileName(path)], temp.Entries());
    }

    [Fact]
    public async Task Save_ReadOnlyFile_FailsCleanly_OriginalIntact_NoTempFiles()
    {
        using var temp = new TempDirectory();
        string path = temp.CopyFixture(Path.Combine(TestFiles.EncodingFixtures, "utf8-bom-crlf.md"));
        byte[] original = await File.ReadAllBytesAsync(path, Ct);
        TextDocument doc = await LoadAsync(path);
        File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);

        DocumentSaveException ex = await Assert.ThrowsAsync<DocumentSaveException>(() => DocumentFile.SaveAsync(AppendLine(doc, "x"), Ct));

        Assert.Equal(SaveFailureReason.TargetReadOnly, ex.Reason);
        Assert.Equal(original, await File.ReadAllBytesAsync(path, Ct));
        Assert.True(File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly));
        Assert.Equal([Path.GetFileName(path)], temp.Entries());
    }

    [Fact]
    public async Task Save_WhileOtherHandleHasReadWriteSharingWithoutDelete_FallsBackToInPlace()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), HeldFile.OnlyOnWindows);

        // File.Replace needs DELETE access, which a handle opened without FileShare.Delete denies.
        // Folio then writes in place, which FileShare.ReadWrite allows; the other handle sees the new bytes.
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllBytesAsync(path, "old content\r\n"u8.ToArray(), Ct);
        TextDocument doc = await LoadAsync(path);
        TextDocument edited = doc.ApplyEdits([new TextEdit(1, 1, 1, 4, "new")]);

        using (var other = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            SaveResult saved = await DocumentFile.SaveAsync(edited, Ct);

            Assert.Equal(SaveMethod.InPlace, saved.Method);
            other.Position = 0;
            byte[] seen = new byte[other.Length];
            other.ReadExactly(seen);
            Assert.Equal("new content\r\n"u8.ToArray(), seen);
        }

        Assert.Equal("new content\r\n"u8.ToArray(), await File.ReadAllBytesAsync(path, Ct));
        Assert.Equal([Path.GetFileName(path)], temp.Entries());
    }

    [Fact]
    public async Task Save_WhileOtherHandleSharesDelete_UsesReplace()
    {
        // A reader that opened like Folio does (ReadWrite | Delete) does not block the atomic replace.
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllBytesAsync(path, "old\n"u8.ToArray(), Ct);
        TextDocument doc = await LoadAsync(path);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            SaveResult saved = await DocumentFile.SaveAsync(AppendLine(doc, "x"), Ct);
            Assert.Equal(SaveMethod.Replaced, saved.Method);
        }

        Assert.Equal("old\nx"u8.ToArray(), await File.ReadAllBytesAsync(path, Ct));
        Assert.Equal([Path.GetFileName(path)], temp.Entries());
    }

    [Fact]
    public async Task Save_WhileOtherHandleDeniesWriting_FailsCleanly_OriginalIntact()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), HeldFile.OnlyOnWindows);

        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllBytesAsync(path, "old\n"u8.ToArray(), Ct);
        TextDocument doc = await LoadAsync(path);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            DocumentSaveException ex = await Assert.ThrowsAsync<DocumentSaveException>(() => DocumentFile.SaveAsync(AppendLine(doc, "x"), Ct));
            Assert.Equal(SaveFailureReason.SharingViolation, ex.Reason);
        }

        Assert.Equal("old\n"u8.ToArray(), await File.ReadAllBytesAsync(path, Ct));
        Assert.Equal([Path.GetFileName(path)], temp.Entries());
    }

    [Fact]
    public async Task Save_PreservesAttributesAndCreationTime()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllTextAsync(path, "a\n", Ct);
        var created = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        File.SetCreationTimeUtc(path, created);
        File.SetAttributes(path, FileAttributes.Hidden | FileAttributes.Archive);
        TextDocument doc = await LoadAsync(path);

        SaveResult saved = await DocumentFile.SaveAsync(AppendLine(doc, "b"), Ct);

        Assert.Equal(SaveMethod.Replaced, saved.Method);
        Assert.Equal(created, File.GetCreationTimeUtc(path));
        Assert.True(File.GetAttributes(path).HasFlag(FileAttributes.Hidden));
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public async Task Save_PreservesExplicitAcl()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Access control lists are a Windows feature.");

        // An explicit (non-inherited) ACE the temp file would not get from its folder.
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllTextAsync(path, "a\n", Ct);
        var guests = new SecurityIdentifier(WellKnownSidType.BuiltinGuestsSid, null);
        var info = new FileInfo(path);
        FileSecurity security = info.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(guests, FileSystemRights.ReadData, AccessControlType.Allow));
        info.SetAccessControl(security);
        TextDocument doc = await LoadAsync(path);

        SaveResult saved = await DocumentFile.SaveAsync(AppendLine(doc, "b"), Ct);

        Assert.Equal(SaveMethod.Replaced, saved.Method);
        AuthorizationRuleCollection rules = new FileInfo(path).GetAccessControl().GetAccessRules(true, false, typeof(SecurityIdentifier));
        Assert.Contains(
            rules.OfType<FileSystemAccessRule>(),
            r => r.IdentityReference == guests && r.AccessControlType == AccessControlType.Allow && r.FileSystemRights.HasFlag(FileSystemRights.ReadData));
        Assert.Equal("a\nb", await File.ReadAllTextAsync(path, Ct));
    }

    [Fact]
    public async Task Save_HardLinkedFile_WritesInPlace_AllNamesSeeNewContent()
    {
        Assert.SkipUnless(HardLinks.AreSupported, HardLinks.SkipReason);
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        string link = temp.File("link.md");
        await File.WriteAllTextAsync(path, "a\n", Ct);
        HardLinks.Create(link, path);
        TextDocument doc = await LoadAsync(path);

        SaveResult saved = await DocumentFile.SaveAsync(AppendLine(doc, "b"), Ct);

        Assert.Equal(SaveMethod.InPlace, saved.Method);
        Assert.Equal("a\nb"u8.ToArray(), await File.ReadAllBytesAsync(path, Ct));
        Assert.Equal("a\nb"u8.ToArray(), await File.ReadAllBytesAsync(link, Ct));
        Assert.Equal(["a.md", "link.md"], temp.Entries());
    }

    [Fact]
    public async Task Save_ThroughSymlink_WritesTarget_KeepsLink()
    {
        using var temp = new TempDirectory();
        string target = temp.File("target.md");
        string link = temp.File("link.md");
        await File.WriteAllTextAsync(target, "a\n", Ct);
        try
        {
            File.CreateSymbolicLink(link, target);
        }
        catch (IOException ex)
        {
            Assert.Skip("Creating symlinks needs Developer Mode or elevation here: " + ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            Assert.Skip("Creating symlinks needs Developer Mode or elevation here: " + ex.Message);
        }

        TextDocument doc = await LoadAsync(link);
        SaveResult saved = await DocumentFile.SaveAsync(AppendLine(doc, "b"), Ct);

        Assert.Equal(Path.GetFullPath(link), saved.Disk.Path);
        Assert.NotNull(new FileInfo(link).LinkTarget);
        Assert.Equal("a\nb"u8.ToArray(), await File.ReadAllBytesAsync(target, Ct));
        Assert.Equal(["link.md", "target.md"], temp.Entries());
    }

    [Fact]
    public async Task SaveAs_ExistingPathWithoutOverwrite_FailsAndKeepsBoth()
    {
        using var temp = new TempDirectory();
        string a = temp.File("a.md");
        string b = temp.File("b.md");
        await File.WriteAllTextAsync(a, "a\n", Ct);
        await File.WriteAllTextAsync(b, "b\n", Ct);
        TextDocument doc = await LoadAsync(a);

        DocumentSaveException ex = await Assert.ThrowsAsync<DocumentSaveException>(() => DocumentFile.SaveAsAsync(doc, b, overwrite: false, Ct));

        Assert.Equal(SaveFailureReason.TargetExists, ex.Reason);
        Assert.Equal("b\n", await File.ReadAllTextAsync(b, Ct));
        Assert.Equal(["a.md", "b.md"], temp.Entries());
    }

    [Fact]
    public async Task SaveAs_ExistingPathWithOverwrite_Replaces()
    {
        using var temp = new TempDirectory();
        string a = temp.File("a.md");
        string b = temp.File("b.md");
        await File.WriteAllTextAsync(a, "a\n", Ct);
        await File.WriteAllTextAsync(b, "b\n", Ct);
        TextDocument doc = await LoadAsync(a);

        SaveResult saved = await DocumentFile.SaveAsAsync(doc, b, overwrite: true, Ct);

        Assert.Equal(SaveMethod.Replaced, saved.Method);
        Assert.Equal(Path.GetFullPath(b), saved.Document.Disk!.Path);
        Assert.Equal("a\n", await File.ReadAllTextAsync(b, Ct));
    }

    [Fact]
    public async Task SaveAs_MissingFolder_Fails()
    {
        using var temp = new TempDirectory();
        TextDocument doc = TextDocument.Create("x", DocumentEncoding.Utf8, LineEnding.Lf);

        DocumentSaveException ex = await Assert.ThrowsAsync<DocumentSaveException>(
            () => DocumentFile.SaveAsAsync(doc, Path.Combine(temp.Path, "missing", "x.md"), overwrite: false, Ct));

        Assert.Equal(SaveFailureReason.DirectoryNotFound, ex.Reason);
        Assert.Empty(temp.Entries());
    }

    [Fact]
    public async Task SaveAs_DirectoryPath_Fails()
    {
        using var temp = new TempDirectory();
        Directory.CreateDirectory(temp.File("dir"));
        TextDocument doc = TextDocument.Create("x", DocumentEncoding.Utf8, LineEnding.Lf);

        DocumentSaveException ex = await Assert.ThrowsAsync<DocumentSaveException>(
            () => DocumentFile.SaveAsAsync(doc, temp.File("dir"), overwrite: true, Ct));

        Assert.Equal(SaveFailureReason.TargetIsDirectory, ex.Reason);
        Assert.Equal(["dir"], temp.Entries());
    }

    [Fact]
    public async Task Save_NeverSavedDocument_Throws()
    {
        TextDocument doc = TextDocument.Create("x", DocumentEncoding.Utf8, LineEnding.Lf);
        await Assert.ThrowsAsync<InvalidOperationException>(() => DocumentFile.SaveAsync(doc, Ct));
    }

    [Fact]
    public async Task Save_ReadOnlyDocument_Throws_NothingWritten()
    {
        using var temp = new TempDirectory();
        string path = temp.File("bad.md");
        byte[] bytes = [.. "日本 "u8, 0xFF, .. "\n"u8];
        await File.WriteAllBytesAsync(path, bytes, Ct);
        TextDocument doc = await LoadAsync(path);
        Assert.True(doc.IsReadOnly);

        await Assert.ThrowsAsync<InvalidOperationException>(() => DocumentFile.SaveAsync(doc, Ct));

        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, Ct));
        Assert.Equal(["bad.md"], temp.Entries());
    }

    [Fact]
    public async Task Save_Unencodable_Throws_NothingWritten()
    {
        using var temp = new TempDirectory();
        string path = temp.File("ansi.txt");
        byte[] bytes = [.. "caf"u8, 0xE9, (byte)'\n'];
        await File.WriteAllBytesAsync(path, bytes, Ct);
        TextDocument doc = await LoadAsync(path);
        Assert.Equal(DocumentEncoding.Windows1252, doc.Encoding);

        await Assert.ThrowsAsync<DocumentEncodingException>(() => DocumentFile.SaveAsync(AppendLine(doc, "日本"), Ct));

        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, Ct));
        Assert.Equal(["ansi.txt"], temp.Entries());
    }

    [Fact]
    public async Task WriteAsync_HashIsKnownBeforeWriting()
    {
        // M3 arms the self-save suppressor with encoded.Sha256 before WriteAsync touches the disk.
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllTextAsync(path, "a\n", Ct);
        TextDocument doc = AppendLine(await LoadAsync(path), "b");

        EncodedDocument encoded = DocumentCodec.Encode(doc);
        Assert.Equal("a\n", await File.ReadAllTextAsync(path, Ct));
        WriteResult written = await DocumentFile.WriteAsync(path, encoded, cancellationToken: Ct);

        Assert.Equal(encoded.Sha256, written.Disk.Sha256);
        Assert.Equal(encoded.Sha256, await DocumentFile.ComputeDiskHashAsync(path, Ct));
    }

    [Fact]
    public async Task WriteAsync_Cancelled_WritesNothing()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllTextAsync(path, "a\n", Ct);
        EncodedDocument encoded = DocumentCodec.Encode(TextDocument.Create("b", DocumentEncoding.Utf8, LineEnding.Lf));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DocumentFile.WriteAsync(path, encoded, cancellationToken: cts.Token));

        Assert.Equal("a\n", await File.ReadAllTextAsync(path, Ct));
        Assert.Equal(["a.md"], temp.Entries());
    }

    [Fact]
    public async Task Save_RepeatedSaves_LeaveNoTempFiles()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        await File.WriteAllTextAsync(path, "start\n", Ct);
        TextDocument doc = await LoadAsync(path);

        for (int i = 0; i < 20; i++)
        {
            doc = (await DocumentFile.SaveAsync(AppendLine(doc, i.ToString(System.Globalization.CultureInfo.InvariantCulture)), Ct)).Document;
        }

        Assert.Equal(["a.md"], temp.Entries());
        Assert.Equal(doc.Disk!.Sha256, await DocumentFile.ComputeDiskHashAsync(path, Ct));
    }

    [Fact]
    public async Task LargeFile_50MB_LoadsEditsAndSavesByteExact()
    {
        // SPEC 5.10. Timing and peak memory were measured outside the suite (a Release console run
        // over tools/largefile output; figures in the folio-72m.1 report). This test guards
        // correctness at that size: mixed EOLs, non-ASCII, async all the way.
        using var temp = new TempDirectory();
        string path = temp.File("large.md");
        string[] eols = ["\n", "\r\n", "\r"];
        var builder = new StringBuilder(52 * 1024 * 1024);
        for (int i = 0; builder.Length < 50 * 1024 * 1024; i++)
        {
            builder.Append("Line ").Append(i).Append(" — café 日本語 😀 lorem ipsum dolor sit amet").Append(eols[i % 7 == 0 ? 2 : i % 2]);
        }

        byte[] bytes = Encoding.UTF8.GetBytes(builder.ToString());
        await File.WriteAllBytesAsync(path, bytes, Ct);

        TextDocument doc = await LoadAsync(path);

        Assert.False(doc.IsReadOnly);
        Assert.Equal(LineEndingStyle.Mixed, doc.LineEndingStyle);
        Assert.Equal(ContentHash.Compute(bytes), DocumentCodec.Encode(doc).Sha256);

        TextDocument edited = doc.ApplyEdits([TextEdit.Insert(doc.LineCount / 2, 1, "EDIT\n")]);
        SaveResult saved = await DocumentFile.SaveAsync(edited, Ct);

        byte[] written = await File.ReadAllBytesAsync(path, Ct);
        Assert.Equal(saved.Disk.Sha256, ContentHash.Compute(written));
        Assert.Equal(bytes.Length + "EDIT".Length + doc.NewLineEnding.ToText().Length, written.Length);
        Assert.Equal(["large.md"], temp.Entries());
    }

    private static void RunCmd(string arguments)
    {
        using Process process = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        process.WaitForExit();
    }
}
