using System.Text.Json.Nodes;
using Xunit;
using Folio.Core.Recent;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Recent;

public sealed class RecentStoreTests
{
    private static RecentStore Create(TempRecentDir dir, int maxFiles = 20, int maxFolders = 10, RecentExistenceCheck? check = null, TimeSpan? timeout = null) =>
        new(dir.Paths, new RecentStoreOptions
        {
            MaxFiles = maxFiles,
            MaxFolders = maxFolders,
            ExistenceCheck = check,
            PruneTimeout = timeout ?? TimeSpan.FromSeconds(5),
            TimeProvider = new TickingTime(),
        });

    private static string[] Paths(IReadOnlyList<RecentEntry> entries) => [.. entries.Select(e => e.Path)];

    // ---- ordering, limits ----

    [Fact]
    public void Add_PutsNewestFirst_AndPromotesExisting()
    {
        using var dir = new TempRecentDir();
        using RecentStore store = Create(dir);

        store.AddFile(Here(@"C:\Docs\a.md"));
        store.AddFile(Here(@"C:\Docs\b.md"));
        store.AddFile(Here(@"C:\Docs\c.md"));
        Assert.Equal([Here(@"C:\Docs\c.md"), Here(@"C:\Docs\b.md"), Here(@"C:\Docs\a.md")], Paths(store.Files));

        store.AddFile(Here(@"C:\Docs\a.md"));
        Assert.Equal([Here(@"C:\Docs\a.md"), Here(@"C:\Docs\c.md"), Here(@"C:\Docs\b.md")], Paths(store.Files));
        Assert.True(store.Files[0].LastOpenedUtc > store.Files[1].LastOpenedUtc);
    }

    [Fact]
    public void FilesAndFolders_AreIndependentLists()
    {
        using var dir = new TempRecentDir();
        using RecentStore store = Create(dir);

        store.AddFile(Here(@"C:\Docs\a.md"));
        store.AddFolder(Here(@"C:\Docs"));

        Assert.Equal([Here(@"C:\Docs\a.md")], Paths(store.Files));
        Assert.Equal([Here(@"C:\Docs")], Paths(store.Folders));
        Assert.True(store.Contains(RecentKind.Folder, Here(@"C:\Docs")));
        Assert.False(store.Contains(RecentKind.File, Here(@"C:\Docs")));
    }

    [Fact]
    public void Add_TrimsOldestBeyondMax_PerList()
    {
        using var dir = new TempRecentDir();
        using RecentStore store = Create(dir, maxFiles: 3, maxFolders: 2);

        for (int i = 1; i <= 5; i++)
        {
            store.AddFile(Here($@"C:\Docs\f{i}.md"));
            store.AddFolder(Here($@"C:\Docs\d{i}"));
        }

        Assert.Equal([Here(@"C:\Docs\f5.md"), Here(@"C:\Docs\f4.md"), Here(@"C:\Docs\f3.md")], Paths(store.Files));
        Assert.Equal([Here(@"C:\Docs\d5"), Here(@"C:\Docs\d4")], Paths(store.Folders));
    }

    [Fact]
    public void DefaultLimits_AreTwentyFilesAndTenFolders()
    {
        using var dir = new TempRecentDir();
        using var store = new RecentStore(dir.Paths);

        for (int i = 0; i < 30; i++)
        {
            store.AddFile(Here($@"C:\Docs\f{i}.md"));
            store.AddFolder(Here($@"C:\Docs\d{i}"));
        }

        Assert.Equal(20, store.Files.Count);
        Assert.Equal(10, store.Folders.Count);
        Assert.Equal(Here(@"C:\Docs\f29.md"), store.Files[0].Path);
    }

    [Fact]
    public void Pinned_ListedFirst_SurvivesPromotionAndTrimming()
    {
        using var dir = new TempRecentDir();
        using RecentStore store = Create(dir, maxFiles: 2);

        store.AddFile(Here(@"C:\Docs\old.md"));
        Assert.True(store.SetPinned(RecentKind.File, Here(@"C:\Docs\old.md"), true));
        store.AddFile(Here(@"C:\Docs\a.md"));
        store.AddFile(Here(@"C:\Docs\b.md"));
        store.AddFile(Here(@"C:\Docs\c.md"));

        Assert.Equal([Here(@"C:\Docs\old.md"), Here(@"C:\Docs\c.md"), Here(@"C:\Docs\b.md")], Paths(store.Files));
        Assert.True(store.Files[0].Pinned);

        store.AddFile(Here(@"C:\Docs\old.md"));
        Assert.True(store.Files[0].Pinned);

        Assert.True(store.SetPinned(RecentKind.File, Here(@"C:\Docs\old.md"), false));
        Assert.Equal([Here(@"C:\Docs\old.md"), Here(@"C:\Docs\c.md")], Paths(store.Files));
    }

    [Fact]
    public void SetPinned_OnUnknownPath_ReturnsFalse()
    {
        using var dir = new TempRecentDir();
        using RecentStore store = Create(dir);

        Assert.False(store.SetPinned(RecentKind.File, Here(@"C:\Nope\x.md"), true));
        Assert.False(store.SetPinned(RecentKind.File, "not absolute", true));
    }

    [Fact]
    public void Remove_And_Clear()
    {
        using var dir = new TempRecentDir();
        using RecentStore store = Create(dir);
        store.AddFile(Here(@"C:\Docs\a.md"));
        store.AddFile(Here(@"C:\Docs\b.md"));
        store.AddFile(Here(@"C:\Docs\c.md"));
        store.SetPinned(RecentKind.File, Here(@"C:\Docs\a.md"), true);
        store.AddFolder(Here(@"C:\Docs"));

        Assert.True(store.Remove(RecentKind.File, Here(@"c:\docs\C.MD")));
        Assert.False(store.Remove(RecentKind.File, Here(@"C:\Docs\c.md")));
        Assert.False(store.Remove(RecentKind.File, "relative.md"));
        Assert.Equal([Here(@"C:\Docs\a.md"), Here(@"C:\Docs\b.md")], Paths(store.Files));

        Assert.Equal(1, store.Clear(RecentKind.File));
        Assert.Equal([Here(@"C:\Docs\a.md")], Paths(store.Files));
        Assert.Equal(1, store.Clear(RecentKind.File, includePinned: true));
        Assert.Empty(store.Files);
        Assert.Single(store.Folders);
    }

    // ---- normalization ----

    [Theory]
    [InlineData(@"C:\Docs\a.md", @"C:\Docs\a.md")]
    [InlineData(@"c:\docs\A.MD", @"c:\docs\A.MD")]
    [InlineData("C:/Docs/a.md", @"C:\Docs\a.md")]
    [InlineData(@"C:\Docs\sub\..\a.md", @"C:\Docs\a.md")]
    [InlineData(@"C:\Docs\.\a.md", @"C:\Docs\a.md")]
    [InlineData(@"C:\Docs\", @"C:\Docs")]
    [InlineData(@"C:\Docs\\", @"C:\Docs")]
    [InlineData(@"C:\", @"C:\")]
    [InlineData(@"\\?\C:\Docs\a.md", @"C:\Docs\a.md")]
    [InlineData(@"\\?\c:\Docs\", @"c:\Docs")]
    [InlineData(@"\\?\UNC\srv\share\a.md", @"\\srv\share\a.md")]
    [InlineData(@"\\srv\share\dir\", @"\\srv\share\dir")]
    [InlineData(@"\\srv\share\", @"\\srv\share")]
    public void Normalize_ProducesCanonicalForm(string input, string expected)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() || !input.StartsWith(@"\\", StringComparison.Ordinal), WindowsForms);
        Assert.Equal(Here(expected), RecentPath.Normalize(Here(input)));
    }

    [Fact]
    public void Normalize_KeepsOtherExtendedForms()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsForms);
        const string volume = @"\\?\Volume{12345678-1234-1234-1234-123456789abc}\Docs\a.md";
        Assert.Equal(volume, RecentPath.Normalize(volume));
    }

    [Fact]
    public void Normalize_HandlesLongPaths()
    {
        string deep = Here(@"C:\" + string.Join('\\', Enumerable.Repeat(new string('d', 40), 10)) + @"\a.md");
        Assert.True(deep.Length > 260);
        Assert.Equal(deep, RecentPath.Normalize((OperatingSystem.IsWindows() ? @"\\?\" : "") + deep));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(@"docs\a.md")]
    [InlineData(@"C:a.md")]
    [InlineData(@"\rooted\a.md")]
    public void Normalize_RejectsEmptyAndNonFullyQualified(string input)
    {
        Assert.ThrowsAny<ArgumentException>(() => RecentPath.Normalize(input));
        Assert.Null(RecentPath.TryNormalize(input));
    }

    [Fact]
    public void Add_TreatsEquivalentSpellingsAsOneEntry()
    {
        using var dir = new TempRecentDir();
        using RecentStore store = Create(dir);

        bool windows = OperatingSystem.IsWindows(); // the \\?\ forms exist only there

        store.AddFile(Here(@"C:\Docs\a.md"));
        store.AddFile(Here(@"c:\DOCS\A.MD"));
        store.AddFile(Here("C:/Docs/a.md"));
        store.AddFile(windows ? @"\\?\C:\Docs\x\..\a.md" : Here(@"C:\Docs\x\..\a.md"));
        store.AddFolder(Here(@"C:\Docs\"));
        store.AddFolder(windows ? @"\\?\C:\Docs" : Here(@"C:\Docs"));
        store.AddFolder(Here(@"C:\docs"));
        store.AddFolder(windows ? @"\\?\UNC\srv\share\d" : Here(@"\\srv\share\d"));
        store.AddFolder(Here(@"\\srv\SHARE\d\"));

        Assert.Single(store.Files);
        Assert.Equal(Here(@"C:\Docs\a.md"), store.Files[0].Path);
        Assert.Equal(2, store.Folders.Count);
        Assert.Equal(Here(@"\\srv\SHARE\d"), store.Folders[0].Path);
        Assert.Equal(Here(@"C:\docs"), store.Folders[1].Path);
    }

    [Fact]
    public void Add_RejectsRelativePaths()
    {
        using var dir = new TempRecentDir();
        using RecentStore store = Create(dir);

        Assert.Throws<ArgumentException>(() => store.AddFile(Here(@"docs\a.md")));
        Assert.Empty(store.Files);
    }

    // ---- prune ----

    [Fact]
    public async Task Prune_RemovesMissingFilesAndFolders_KeepsExisting()
    {
        using var dir = new TempRecentDir();
        using RecentStore store = Create(dir);
        string keepFile = dir.CreateFile("keep.md");
        string goneFile = dir.CreateFile("gone.md");
        string keepFolder = dir.CreateFolder("keepdir");
        string goneFolder = dir.CreateFolder("gonedir");
        store.AddFile(keepFile);
        store.AddFile(goneFile);
        store.AddFolder(keepFolder);
        store.AddFolder(goneFolder);
        File.Delete(goneFile);
        Directory.Delete(goneFolder);

        int removed = await store.PruneAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, removed);
        Assert.Equal([keepFile], Paths(store.Files));
        Assert.Equal([keepFolder], Paths(store.Folders));
    }

    [Fact]
    public async Task Prune_UsesKindToPickFileOrDirectoryCheck()
    {
        using var dir = new TempRecentDir();
        using RecentStore store = Create(dir);
        string folder = dir.CreateFolder("a-folder");
        store.AddFile(folder); // a folder recorded as a file: File.Exists is false

        Assert.Equal(1, await store.PruneAsync(TestContext.Current.CancellationToken));
        Assert.Empty(store.Files);
    }

    [Fact]
    public async Task Prune_KeepsEntryWhoseCheckTimesOut_AndCancelsThatCheck()
    {
        using var dir = new TempRecentDir();
        var timedOutTokenCancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var never = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool> Check(string path, RecentKind kind, CancellationToken ct)
        {
            if (path.StartsWith(Here(@"\\slow\"), StringComparison.OrdinalIgnoreCase))
            {
                ct.Register(() => timedOutTokenCancelled.TrySetResult());
                return never.Task;
            }

            return Task.FromResult(path.EndsWith("gone.md", StringComparison.OrdinalIgnoreCase) ? false : true);
        }

        using RecentStore store = Create(dir, check: Check, timeout: TimeSpan.FromMilliseconds(50));
        store.AddFile(Here(@"\\slow\share\a.md"));
        store.AddFile(Here(@"C:\Docs\gone.md"));
        store.AddFile(Here(@"C:\Docs\here.md"));

        int removed = await store.PruneAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, removed);
        Assert.Equal([Here(@"C:\Docs\here.md"), Here(@"\\slow\share\a.md")], Paths(store.Files));
        await timedOutTokenCancelled.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        never.SetResult(true); // release the abandoned check
    }

    [Fact]
    public async Task Prune_WithManySlowPaths_TimesOutInParallelNotInSequence()
    {
        using var dir = new TempRecentDir();
        var never = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int concurrent = 0;
        int peak = 0;
        async Task<bool> Check(string path, RecentKind kind, CancellationToken ct)
        {
            int now = Interlocked.Increment(ref concurrent);
            int seen;
            while (now > (seen = Volatile.Read(ref peak)) && Interlocked.CompareExchange(ref peak, now, seen) != seen)
            {
            }

            try
            {
                return await never.Task.WaitAsync(ct);
            }
            finally
            {
                Interlocked.Decrement(ref concurrent);
            }
        }

        using var store = new RecentStore(dir.Paths, new RecentStoreOptions
        {
            ExistenceCheck = Check,
            PruneTimeout = TimeSpan.FromMilliseconds(50),
            PruneParallelism = 4,
        });
        for (int i = 0; i < 12; i++)
        {
            store.AddFile(Here($@"\\dead\share\f{i}.md"));
        }

        Assert.Equal(0, await store.PruneAsync(TestContext.Current.CancellationToken));
        Assert.Equal(12, store.Files.Count);
        Assert.InRange(peak, 2, 4);
    }

    [Fact]
    public async Task Prune_KeepsEntryWhoseCheckThrows()
    {
        using var dir = new TempRecentDir();
        Task<bool> Check(string path, RecentKind kind, CancellationToken ct) =>
            path.Contains("denied", StringComparison.OrdinalIgnoreCase)
                ? throw new UnauthorizedAccessException("no")
                : Task.FromException<bool>(new IOException("network"));

        using RecentStore store = Create(dir, check: Check);
        store.AddFile(Here(@"C:\denied\a.md"));
        store.AddFile(Here(@"C:\other\b.md"));

        Assert.Equal(0, await store.PruneAsync(TestContext.Current.CancellationToken));
        Assert.Equal(2, store.Files.Count);
    }

    [Fact]
    public async Task Prune_Cancelled_AppliesNothing()
    {
        using var dir = new TempRecentDir();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> Check(string path, RecentKind kind, CancellationToken ct)
        {
            if (path.EndsWith("hang.md", StringComparison.OrdinalIgnoreCase))
            {
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite, ct);
            }

            return false;
        }

        using RecentStore store = Create(dir, check: Check);
        store.AddFile(Here(@"C:\Docs\gone.md"));
        store.AddFile(Here(@"C:\Docs\hang.md"));

        Task<int> prune = store.PruneAsync(cts.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => prune);
        Assert.Equal(2, store.Files.Count);
    }

    [Fact]
    public async Task Prune_RemovesPinnedMissingEntriesToo()
    {
        using var dir = new TempRecentDir();
        using RecentStore store = Create(dir, check: (_, _, _) => Task.FromResult(false));
        store.AddFile(Here(@"C:\Docs\a.md"));
        store.SetPinned(RecentKind.File, Here(@"C:\Docs\a.md"), true);

        Assert.Equal(1, await store.PruneAsync(TestContext.Current.CancellationToken));
        Assert.Empty(store.Files);
    }

    // ---- persistence ----

    [Fact]
    public void NoFile_IsEmpty_AndNothingIsCreatedUntilAChange()
    {
        using var dir = new TempRecentDir();
        using RecentStore store = Create(dir);

        Assert.Empty(store.Files);
        Assert.Empty(store.Folders);
        Assert.Empty(store.Diagnostics);
        Assert.True(store.Flush());
        Assert.False(File.Exists(dir.RecentFile));
        Assert.False(Directory.Exists(dir.StateDirectory));
    }

    [Fact]
    public void RoundTrip_PreservesOrderPinsAndTimestamps()
    {
        using var dir = new TempRecentDir();
        IReadOnlyList<RecentEntry> files;
        IReadOnlyList<RecentEntry> folders;
        using (RecentStore store = Create(dir))
        {
            store.AddFile(Here(@"C:\Docs\a.md"));
            store.AddFile(Here(@"C:\Docs\b.md"));
            store.AddFile(Here(@"\\srv\share\c.md"));
            store.SetPinned(RecentKind.File, Here(@"C:\Docs\a.md"), true);
            store.AddFolder(Here(@"C:\Docs"));
            store.AddFolder(Here(@"\\srv\share"));
            Assert.True(store.Flush());
            files = store.Files;
            folders = store.Folders;
        }

        using RecentStore reloaded = Create(dir);
        Assert.Equal(files, reloaded.Files);
        Assert.Equal(folders, reloaded.Folders);
        Assert.Empty(reloaded.Diagnostics);
        Assert.True(reloaded.Files[0].Pinned);
    }

    [Fact]
    public void Dispose_FlushesPendingChanges()
    {
        using var dir = new TempRecentDir();
        RecentStore store = Create(dir);
        store.AddFile(Here(@"C:\Docs\a.md"));
        store.Dispose();

        using RecentStore reloaded = Create(dir);
        Assert.Equal([Here(@"C:\Docs\a.md")], Paths(reloaded.Files));
        Assert.Throws<ObjectDisposedException>(() => store.AddFile(Here(@"C:\Docs\b.md")));
    }

    [Fact]
    public async Task FlushAsync_WritesFileInTheStateFolder_WithDocumentedShape()
    {
        using var dir = new TempRecentDir();
        using RecentStore store = Create(dir);
        store.AddFile(Here(@"C:\Docs\a.md"));

        Assert.True(await store.FlushAsync());

        JsonObject root = JsonNode.Parse(File.ReadAllText(dir.RecentFile))!.AsObject();
        Assert.Equal(1, (int)root["schemaVersion"]!);
        Assert.Equal(Here(@"C:\Docs\a.md"), (string)root["files"]![0]!["path"]!);
        Assert.False((bool)root["files"]![0]!["pinned"]!);
        Assert.Empty(root["folders"]!.AsArray());
        Assert.Equal(store.FilePath, dir.RecentFile);
    }

    [Fact]
    public void Write_LeavesNoTempFiles_AndSucceedsWhileAReaderHasTheFileOpen()
    {
        using var dir = new TempRecentDir();
        using RecentStore store = Create(dir);
        store.AddFile(Here(@"C:\Docs\a.md"));
        Assert.True(store.Flush());

        // A reader with the sharing mode other tools use (or Folio itself) must not break the replace.
        using (var reader = new FileStream(dir.RecentFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            store.AddFile(Here(@"C:\Docs\b.md"));
            Assert.True(store.Flush());
        }

        for (int i = 0; i < 5; i++)
        {
            store.AddFile(Here($@"C:\Docs\n{i}.md"));
            Assert.True(store.Flush());
        }

        Assert.Equal(["recent.json"], dir.StateDirectoryFiles());
        Assert.Contains("n4.md", File.ReadAllText(dir.RecentFile));
    }

    [Fact]
    public void FailedWrite_KeepsMemory_ReportsDiagnostic_AndRetriesOnNextFlush()
    {
        using var dir = new TempRecentDir();
        using RecentStore store = Create(dir);
        // A file where the State directory must be makes the write impossible.
        Directory.CreateDirectory(Path.GetDirectoryName(dir.StateDirectory)!);
        File.WriteAllText(dir.StateDirectory, "blocker");

        store.AddFile(Here(@"C:\Docs\a.md"));
        Assert.False(store.Flush());
        Assert.Equal(RecentDiagnosticCode.WriteFailed, Assert.Single(store.Diagnostics).Code);
        Assert.Equal([Here(@"C:\Docs\a.md")], Paths(store.Files));

        File.Delete(dir.StateDirectory);
        Assert.True(store.Flush());
        Assert.Empty(store.Diagnostics);
        using RecentStore reloaded = Create(dir);
        Assert.Equal([Here(@"C:\Docs\a.md")], Paths(reloaded.Files));
    }

    // ---- tolerant load ----

    [Fact]
    public void CorruptFile_LoadsEmpty_WithDiagnostic_AndIsLeftUntouchedUntilTheNextWrite()
    {
        using var dir = new TempRecentDir();
        const string garbage = "{ this is not json";
        dir.WriteRecent(garbage);
        using RecentStore store = Create(dir);

        Assert.Empty(store.Files);
        Assert.Equal(RecentDiagnosticCode.CorruptFile, Assert.Single(store.Diagnostics).Code);
        Assert.True(store.Flush());
        Assert.Equal(garbage, File.ReadAllText(dir.RecentFile));

        store.AddFile(Here(@"C:\Docs\a.md"));
        Assert.True(store.Flush());

        using RecentStore reloaded = Create(dir);
        Assert.Equal([Here(@"C:\Docs\a.md")], Paths(reloaded.Files));
        Assert.Empty(reloaded.Diagnostics);
        Assert.Equal(garbage, File.ReadAllText(dir.RecentFile + ".corrupt"));
        Assert.Equal(["recent.json", "recent.json.corrupt"], dir.StateDirectoryFiles());
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("null")]
    public void NonObjectOrEmptyFile_IsCorrupt(string content)
    {
        using var dir = new TempRecentDir();
        dir.WriteRecent(content);
        using RecentStore store = Create(dir);

        Assert.Empty(store.Files);
        Assert.Equal(RecentDiagnosticCode.CorruptFile, Assert.Single(store.Diagnostics).Code);
    }

    [Fact]
    public void InvalidEntries_AreSkippedIndividually_AndDuplicatesCollapse()
    {
        using var dir = new TempRecentDir();
        dir.WriteRecent(HereInJson("""
            {
              "schemaVersion": 1,
              "files": [
                { "path": "C:\\Docs\\a.md", "lastOpened": "2026-03-01T00:00:00+00:00", "pinned": true },
                { "path": "relative\\b.md" },
                "just a string",
                { "nopath": 1 },
                { "path": "c:\\docs\\A.md" },
                { "path": "C:\\Docs\\c.md", "lastOpened": "garbage", "pinned": "yes" }
              ],
              "folders": "oops"
            }
            """));
        using RecentStore store = Create(dir);

        Assert.Equal([Here(@"C:\Docs\a.md"), Here(@"C:\Docs\c.md")], Paths(store.Files));
        Assert.True(store.Files[0].Pinned);
        Assert.Equal(new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero), store.Files[0].LastOpenedUtc);
        Assert.False(store.Files[1].Pinned);
        Assert.Empty(store.Folders);
        Assert.All(store.Diagnostics, d => Assert.Equal(RecentDiagnosticCode.InvalidEntry, d.Code));
        Assert.Equal(4, store.Diagnostics.Count);
    }

    [Fact]
    public void Load_TrimsToTheConfiguredMax()
    {
        using var dir = new TempRecentDir();
        using (RecentStore big = Create(dir))
        {
            for (int i = 0; i < 6; i++)
            {
                big.AddFile(Here($@"C:\Docs\f{i}.md"));
            }
        }

        using RecentStore small = Create(dir, maxFiles: 3);
        Assert.Equal([Here(@"C:\Docs\f5.md"), Here(@"C:\Docs\f4.md"), Here(@"C:\Docs\f3.md")], Paths(small.Files));
    }

    [Fact]
    public void NewerSchema_IsReadBestEffort_WithDiagnostic()
    {
        using var dir = new TempRecentDir();
        dir.WriteRecent(HereInJson("""{ "schemaVersion": 9, "files": [ { "path": "C:\\Docs\\a.md" } ], "folders": [] }"""));
        using RecentStore store = Create(dir);

        Assert.Equal([Here(@"C:\Docs\a.md")], Paths(store.Files));
        Assert.Equal(RecentDiagnosticCode.NewerSchema, Assert.Single(store.Diagnostics).Code);
    }

    [Fact]
    public void UnreadableFile_IsReportedAndNotTreatedAsCorrupt()
    {
        using var dir = new TempRecentDir();
        dir.WriteRecent(HereInJson("""{ "files": [ { "path": "C:\\Docs\\a.md" } ] }"""));
        using var exclusive = new FileStream(dir.RecentFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        using RecentStore store = Create(dir);

        Assert.Empty(store.Files);
        Assert.Equal(RecentDiagnosticCode.UnreadableFile, Assert.Single(store.Diagnostics).Code);
    }

    // ---- events ----

    [Fact]
    public async Task Changed_FiresForEachRealChange_AndOnlyForThose()
    {
        using var dir = new TempRecentDir();
        using RecentStore store = Create(dir, check: (_, _, _) => Task.FromResult(false));
        var events = new List<(bool Files, bool Folders)>();
        store.Changed += (_, e) => events.Add((e.FilesChanged, e.FoldersChanged));

        store.AddFile(Here(@"C:\Docs\a.md"));
        store.AddFolder(Here(@"C:\Docs"));
        store.SetPinned(RecentKind.File, Here(@"C:\Docs\a.md"), true);
        store.SetPinned(RecentKind.File, Here(@"C:\Docs\a.md"), true); // no change
        store.Remove(RecentKind.File, Here(@"C:\Nope.md")); // no change
        Assert.Equal(1, store.Clear(RecentKind.Folder));
        Assert.Equal(0, store.Clear(RecentKind.Folder)); // already empty: no change
        await store.PruneAsync(TestContext.Current.CancellationToken);

        Assert.Equal(
            [(true, false), (false, true), (true, false), (false, true), (true, false)],
            events);
    }

    [Fact]
    public async Task Changed_AfterPrune_ReportsOnlyTheListsThatChanged()
    {
        using var dir = new TempRecentDir();
        using RecentStore store = Create(dir, check: (p, _, _) => Task.FromResult(!p.EndsWith("gone", StringComparison.Ordinal)));
        store.AddFile(Here(@"C:\Docs\a.md"));
        store.AddFolder(Here(@"C:\Docs\gone"));
        RecentChangedEventArgs? args = null;
        store.Changed += (_, e) => args = e;

        await store.PruneAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(args);
        Assert.False(args.FilesChanged);
        Assert.True(args.FoldersChanged);
    }

    // ---- concurrency ----

    [Fact]
    public async Task ConcurrentAdds_StayConsistent_AndPersist()
    {
        using var dir = new TempRecentDir();
        using RecentStore store = Create(dir, maxFiles: 10);
        Task[] tasks = [.. Enumerable.Range(0, 8).Select(t => Task.Run(() =>
        {
            for (int i = 0; i < 50; i++)
            {
                store.AddFile(Here($@"C:\Docs\t{t}-{i % 15}.md"));
                _ = store.Files;
            }
        }, TestContext.Current.CancellationToken))];
        await Task.WhenAll(tasks);
        Assert.True(store.Flush());

        Assert.Equal(10, store.Files.Count);
        Assert.Equal(10, store.Files.Select(e => e.Path.ToUpperInvariant()).Distinct().Count());
        using RecentStore reloaded = Create(dir, maxFiles: 10);
        Assert.Equal(Paths(store.Files), Paths(reloaded.Files));
        Assert.Equal(["recent.json"], dir.StateDirectoryFiles());
    }

    [Fact]
    public void TwoStoresOnTheSameFile_LastWriterWins_AndFileStaysValid()
    {
        using var dir = new TempRecentDir();
        using RecentStore first = Create(dir);
        using RecentStore second = Create(dir);

        first.AddFile(Here(@"C:\Docs\first.md"));
        Assert.True(first.Flush());
        second.AddFile(Here(@"C:\Docs\second.md"));
        Assert.True(second.Flush());

        using RecentStore reloaded = Create(dir);
        Assert.Equal([Here(@"C:\Docs\second.md")], Paths(reloaded.Files));
        Assert.Empty(reloaded.Diagnostics);
        Assert.Equal(["recent.json"], dir.StateDirectoryFiles());
    }
}
