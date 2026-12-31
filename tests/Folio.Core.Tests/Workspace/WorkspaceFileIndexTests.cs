using System.Diagnostics;
using Folio.Core.Tests.Documents;
using Folio.Core.Workspace;
using Xunit;
using Xunit.Sdk;

namespace Folio.Core.Tests.Workspace;

/// <summary>Quick Open's file index (ADR 0540, 0541): built off the caller's thread, cancellable, filtered like the tree, kept current.</summary>
public sealed class WorkspaceFileIndexTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(20);

    private static void Write(string root, string relative, string content = "x")
    {
        string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private static List<string> Paths(WorkspaceFileIndex index) => [.. index.Files.Select(f => f.RelativePath)];

    /// <summary>A folder with <c>count</c> files whose listing can be held, to observe the index while a build runs.</summary>
    private sealed class SlowFileSystem(int count) : IWorkspaceFileSystem
    {
        public ManualResetEventSlim Release { get; } = new(initialState: false);

        public ManualResetEventSlim Listing { get; } = new(initialState: false);

        public int ListThread { get; private set; }

        public IEnumerable<WorkspaceEntry> EnumerateDirectory(string directoryPath)
        {
            ListThread = Environment.CurrentManagedThreadId;
            Listing.Set();
            Release.Wait(TestContext.Current.CancellationToken);
            for (int i = 0; i < count; i++)
            {
                yield return new WorkspaceEntry($"file{i:D6}.md", IsDirectory: false, Length: 1, IsReparsePoint: false);
            }
        }

        public byte[] ReadFile(string filePath, long maxBytes) => throw new FileNotFoundException(filePath);

        public bool DirectoryExists(string path) => path.EndsWith("synthetic", StringComparison.Ordinal);

        public bool FileExists(string path) => false;
    }

    [Fact]
    public async Task The_index_lists_files_like_the_tree_honouring_gitignore_and_the_skipped_folders()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, ".gitignore", "*.log\nbuild/\n");
        Write(temp.Path, "readme.md");
        Write(temp.Path, "debug.log");
        Write(temp.Path, "build/out.js");
        Write(temp.Path, "src/app.cs");
        Write(temp.Path, "node_modules/pkg/index.js");
        Write(temp.Path, ".git/HEAD");
        Write(temp.Path, "src/bin/x.dll");
        using var index = new WorkspaceFileIndex(temp.Path);

        index.Start();
        await index.WhenIdleAsync(Ct);

        Assert.Equal([".gitignore", "readme.md", "src/app.cs"], Paths(index));
        Assert.True(index.IsComplete);
        Assert.False(index.IsBuilding);
        Assert.Null(index.Error);
        Assert.All(index.Files, f => Assert.Equal(Path.Combine(temp.Path, f.RelativePath.Replace('/', Path.DirectorySeparatorChar)), f.FullPath));
    }

    [Fact]
    public async Task Start_returns_at_once_and_the_listing_runs_on_another_thread()
    {
        var fs = new SlowFileSystem(3);
        using var index = new WorkspaceFileIndex(@"C:\synthetic", new WorkspaceFileEnumerator(fs));

        index.Start(); // the listing is held: Start must not wait for it
        Assert.True(fs.Listing.Wait(TimeSpan.FromSeconds(10), Ct));
        Assert.NotEqual(Environment.CurrentManagedThreadId, fs.ListThread);
        Assert.True(index.IsBuilding);
        Assert.Empty(index.Files);

        fs.Release.Set();
        await index.WhenIdleAsync(Ct);

        Assert.Equal(3, index.Files.Count);
        Assert.False(index.IsBuilding);
    }

    [Fact]
    public async Task The_first_build_publishes_partial_snapshots_and_the_last_one_is_complete()
    {
        var fs = new SlowFileSystem((WorkspaceFileIndex.PartialBatch * 2) + 17);
        fs.Release.Set();
        using var index = new WorkspaceFileIndex(@"C:\synthetic", new WorkspaceFileEnumerator(fs));
        var sizes = new List<(int Count, bool Complete)>();
        index.Changed += (_, _) =>
        {
            lock (sizes)
            {
                sizes.Add((index.Files.Count, index.IsComplete));
            }
        };

        index.Start();
        await index.WhenIdleAsync(Ct);

        lock (sizes)
        {
            Assert.Contains(sizes, s => s.Count == WorkspaceFileIndex.PartialBatch && !s.Complete);
            Assert.Contains(sizes, s => s.Count == WorkspaceFileIndex.PartialBatch * 2 && !s.Complete);
            Assert.Equal((WorkspaceFileIndex.PartialBatch * 2) + 17, index.Files.Count);
            Assert.True(index.IsComplete);
        }
    }

    [Fact]
    public async Task Disposing_cancels_a_running_build_and_publishes_nothing()
    {
        var fs = new SlowFileSystem(10);
        var index = new WorkspaceFileIndex(@"C:\synthetic", new WorkspaceFileEnumerator(fs));
        index.Start();
        Assert.True(fs.Listing.Wait(TimeSpan.FromSeconds(10), Ct));

        index.Dispose();
        fs.Release.Set();
        await index.WhenIdleAsync(Ct); // disposing completes the idle task

        await Task.Delay(100, Ct); // give a (wrongly) surviving build time to publish
        Assert.Empty(index.Files);
    }

    [Fact]
    public async Task A_folder_that_cannot_be_listed_gives_an_empty_list_and_an_error()
    {
        using var temp = new TempDirectory();
        string gone = Path.Combine(temp.Path, "gone");
        using var index = new WorkspaceFileIndex(gone);

        index.Start();
        await index.WhenIdleAsync(Ct);

        Assert.Empty(index.Files);
        Assert.NotNull(index.Error);
        Assert.True(index.IsComplete);
    }

    [Fact]
    public async Task Invalidate_rebuilds_so_added_removed_and_renamed_files_show_up()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md");
        Write(temp.Path, "b.md");
        using var index = new WorkspaceFileIndex(temp.Path, refreshDelay: Quick);
        index.Start();
        await index.WhenIdleAsync(Ct);
        Assert.Equal(["a.md", "b.md"], Paths(index));

        Write(temp.Path, "added.md");
        index.Invalidate(Path.Combine(temp.Path, "added.md"));
        await index.WhenIdleAsync(Ct);
        Assert.Equal(["a.md", "added.md", "b.md"], Paths(index));

        File.Delete(Path.Combine(temp.Path, "a.md"));
        index.Invalidate(Path.Combine(temp.Path, "a.md"), deleted: true);
        await index.WhenIdleAsync(Ct);
        Assert.Equal(["added.md", "b.md"], Paths(index));

        File.Move(Path.Combine(temp.Path, "b.md"), Path.Combine(temp.Path, "renamed.md"));
        index.Invalidate(Path.Combine(temp.Path, "renamed.md"));
        await index.WhenIdleAsync(Ct);
        Assert.Equal(["added.md", "renamed.md"], Paths(index));
    }

    [Fact]
    public async Task SetExcludedDirectoryNames_changes_what_the_next_rebuild_skips()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md");
        Write(temp.Path, "node_modules/dep.js");
        Write(temp.Path, "dist/out.js");
        using var index = new WorkspaceFileIndex(temp.Path, refreshDelay: Quick);
        index.Start();
        await index.WhenIdleAsync(Ct);
        Assert.Equal(["a.md", "dist/out.js"], Paths(index)); // the default four names

        index.SetExcludedDirectoryNames(["dist"]);
        await index.WhenIdleAsync(Ct);
        Assert.Equal(["a.md", "node_modules/dep.js"], Paths(index));

        index.SetExcludedDirectoryNames([]);
        await index.WhenIdleAsync(Ct);
        Assert.Equal(["a.md", "dist/out.js", "node_modules/dep.js"], Paths(index));
    }

    [Fact]
    public async Task A_burst_of_invalidations_causes_one_rebuild_and_the_old_list_serves_until_it_finishes()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md");
        var fs = new CountingFileSystem();
        // The delay must outlast writing the 20 files below: with 150 ms a slow CI runner rebuilt mid-burst (run 49061554662).
        using var index = new WorkspaceFileIndex(temp.Path, new WorkspaceFileEnumerator(fs), refreshDelay: TimeSpan.FromSeconds(2));
        index.Start();
        await index.WhenIdleAsync(Ct);
        int listedAfterFirst = fs.Listed.Count;

        for (int i = 0; i < 20; i++)
        {
            Write(temp.Path, $"new{i}.md");
            index.Invalidate(Path.Combine(temp.Path, $"new{i}.md"));
        }

        Assert.Equal(["a.md"], Paths(index)); // nothing changed yet: the old snapshot is still the one in use
        await index.WhenIdleAsync(Ct);

        Assert.Equal(21, index.Files.Count);
        Assert.Equal(1, fs.Listed.Count - listedAfterFirst); // one folder, listed once more: a single rebuild
    }

    [Fact]
    public async Task Changes_that_cannot_alter_the_list_do_not_rebuild()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md");
        var fs = new CountingFileSystem();
        using var index = new WorkspaceFileIndex(temp.Path, new WorkspaceFileEnumerator(fs), refreshDelay: Quick);
        index.Start();
        await index.WhenIdleAsync(Ct);
        int listed = fs.Listed.Count;

        index.Invalidate(Path.Combine(temp.Path, "a.md"), affectsList: false); // a content change
        index.Invalidate(Path.Combine(temp.Path, "ignored.log"), deleted: true); // a file the index never listed
        await index.WhenIdleAsync(Ct);
        await Task.Delay(100, Ct);

        Assert.Equal(listed, fs.Listed.Count);
    }

    [Fact]
    public async Task Invalidate_before_Start_is_ignored_because_the_first_build_reads_the_folder_as_it_is_then()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md");
        var fs = new CountingFileSystem();
        using var index = new WorkspaceFileIndex(temp.Path, new WorkspaceFileEnumerator(fs), refreshDelay: Quick);

        index.Invalidate(Path.Combine(temp.Path, "a.md"));
        await Task.Delay(100, Ct);

        Assert.Empty(fs.Listed);
        Assert.False(index.IsBuilding);
    }

    [Fact]
    public async Task A_new_gitignore_rule_removes_files_from_the_list_on_rebuild()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "keep.md");
        Write(temp.Path, "drop.tmp");
        using var index = new WorkspaceFileIndex(temp.Path, refreshDelay: Quick);
        index.Start();
        await index.WhenIdleAsync(Ct);
        Assert.Equal(["drop.tmp", "keep.md"], Paths(index));

        Write(temp.Path, ".gitignore", "*.tmp\n");
        index.Invalidate(Path.Combine(temp.Path, ".gitignore"));
        await index.WhenIdleAsync(Ct);

        Assert.Equal([".gitignore", "keep.md"], Paths(index));
    }

    /// <summary>
    /// The 20,000-file measurement (ADR 0541): a real folder of 20,000 files (plus 5,000 in node_modules and in a gitignored
    /// folder, which must not be listed), built off-thread, then ranked with several queries. The bounds are loose
    /// (a slow or cold disk, a busy CI machine); the measured numbers are written to the test output and recorded in ADR 0541.
    /// </summary>
    [Fact]
    public async Task A_20000_file_workspace_builds_in_the_background_and_ranks_each_query_quickly()
    {
        using var temp = new TempDirectory();
        string root = temp.Path;
        Write(root, ".gitignore", "generated/\n");
        for (int d = 0; d < 100; d++)
        {
            string dir = Path.Combine(root, "src", $"module{d:D3}", "components");
            Directory.CreateDirectory(dir);
            for (int f = 0; f < 200; f++)
            {
                File.WriteAllBytes(Path.Combine(dir, $"Widget{f:D3}View.tsx"), []);
            }
        }

        foreach (string hidden in new[] { "node_modules/pkg", "generated" })
        {
            string dir = Path.Combine(root, hidden.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(dir);
            for (int f = 0; f < 5000; f++)
            {
                File.WriteAllBytes(Path.Combine(dir, $"skipped{f:D5}.js"), []);
            }
        }

        using var index = new WorkspaceFileIndex(root);
        var sw = Stopwatch.StartNew();
        index.Start();
        long startReturnedMs = sw.ElapsedMilliseconds;
        await index.WhenIdleAsync(Ct);
        long buildMs = sw.ElapsedMilliseconds;

        // .gitignore itself plus the 20,000 source files; neither skipped folder was listed.
        Assert.Equal(20001, index.Files.Count);
        Assert.DoesNotContain(index.Files, f => f.RelativePath.StartsWith("generated/", StringComparison.Ordinal) || f.RelativePath.Contains("node_modules", StringComparison.Ordinal));

        IReadOnlyList<IndexedFile> files = index.Files;
        var report = new List<string>();
        foreach (string query in new[] { "w", "wid", "m042wid120", "src/m0/w", "zzzz", "WidgetView" })
        {
            Rank(); // warm up the JIT for this shape of query
            // The best of three: a single time also counts what other tests on the same processors took from it (CI run 52967661075).
            TimeSpan best = TimeSpan.MaxValue;
            FuzzyRanking ranking = null!;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                var timer = Stopwatch.StartNew();
                ranking = Rank();
                if (timer.Elapsed < best) best = timer.Elapsed;
            }

            report.Add($"'{query}': {ranking.TotalMatches} matches, top {ranking.Hits.Count}, {best.TotalMilliseconds:F1} ms");
            Assert.True(best < TimeSpan.FromSeconds(1), $"ranking '{query}' over 20,000 files took {best.TotalMilliseconds:F0} ms");

            FuzzyRanking Rank() => FuzzyMatcher.Rank(files, f => f.RelativePath, query, 100, Ct);
        }

        TestContext.Current.TestOutputHelper!.WriteLine($"Quick Open index, 20,000 files: Start() returned in {startReturnedMs} ms; build finished after {buildMs} ms (warm cache, Debug).");
        foreach (string line in report)
        {
            TestContext.Current.TestOutputHelper!.WriteLine("  rank " + line);
        }

        Assert.True(startReturnedMs < 500, $"Start() blocked for {startReturnedMs} ms");
        Assert.True(buildMs < 20000, $"the build took {buildMs} ms");
        if (report.Count != 6)
        {
            throw new XunitException("every query must have been measured");
        }
    }

    /// <summary>A file system whose listing fails in a way nobody expects (not an I/O or access error).</summary>
    private sealed class BrokenFileSystem : IWorkspaceFileSystem
    {
        public bool Broken { get; set; } = true;

        public IEnumerable<WorkspaceEntry> EnumerateDirectory(string directoryPath) =>
            Broken ? throw new InvalidOperationException("Unexpected.") : [new WorkspaceEntry("a.md", IsDirectory: false, Length: 1, IsReparsePoint: false)];

        public byte[] ReadFile(string filePath, long maxBytes) => throw new FileNotFoundException(filePath);

        public bool DirectoryExists(string path) => path.EndsWith("synthetic", StringComparison.Ordinal);

        public bool FileExists(string path) => false;
    }

    [Fact]
    public async Task An_unexpected_failure_ends_the_build_with_an_error_and_the_next_one_recovers()
    {
        var fs = new BrokenFileSystem();
        using var index = new WorkspaceFileIndex(@"C:\synthetic", new WorkspaceFileEnumerator(fs), refreshDelay: Quick);
        index.Start();
        await index.WhenIdleAsync(Ct).WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.False(index.IsBuilding);
        Assert.Equal("Unexpected.", index.Error);

        fs.Broken = false;
        index.Invalidate();
        await index.WhenIdleAsync(Ct).WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.Null(index.Error);
        Assert.Equal(["a.md"], Paths(index));
    }

    /// <summary>Who waits for the index and then reads what a subscriber made of it must not be overtaken by the last notice (folio-zdrz).</summary>
    [Fact]
    public async Task The_index_is_idle_only_after_its_last_change_notice_was_delivered()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md");
        using var index = new WorkspaceFileIndex(temp.Path, refreshDelay: Quick);
        using var release = new ManualResetEventSlim(initialState: false);
        var last = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        index.Changed += (_, _) =>
        {
            if (index.IsBuilding) return;
            last.TrySetResult();
            release.Wait(TimeSpan.FromSeconds(30), Ct);
        };
        index.Start();
        await last.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Task idle = index.WhenIdleAsync(Ct);
        bool early = idle.IsCompleted;
        release.Set();
        await idle.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.False(early, "The index said it was idle while its last notice was still being delivered.");
    }

    [Fact]
    public async Task A_subscriber_that_throws_does_not_leave_the_index_building()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md");
        using var index = new WorkspaceFileIndex(temp.Path);
        int calls = 0;
        index.Changed += (_, _) =>
        {
            if (Interlocked.Increment(ref calls) > 1)
            {
                throw new InvalidOperationException("Subscriber."); // not on Start's own call
            }
        };
        index.Start();
        await index.WhenIdleAsync(Ct).WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.False(index.IsBuilding);
        Assert.Equal(["a.md"], Paths(index));
    }
}
