using System.Diagnostics;
using Folio.Core.Latex;
using Folio.Core.Tests.Documents;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Folio.Core.Tests.Latex;

/// <summary>Pruning old LaTeX build folders (folio-06s.1, ADR 0829), in a temp data dir with a fake clock.</summary>
public sealed class LatexBuildFolderPrunerTests : IDisposable
{
    private const string OldName = "paper-0123456789abcdef";
    private const string RecentName = "thesis-fedcba9876543210";

    private readonly TempDirectory _temp = new();
    private readonly TectonicLayout _layout;

    // Every file the test writes has the real time, so a clock 60 days ahead makes them all 60 days old.
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow.AddDays(60));

    public LatexBuildFolderPrunerTests()
    {
        _layout = new TectonicLayout(Path.Combine(_temp.Path, "local", "Cache", "Tectonic"));
        Directory.CreateDirectory(_layout.BuildsDirectory);
    }

    public void Dispose()
    {
        foreach (string file in Directory.EnumerateFiles(_temp.Path, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        _temp.Dispose();
    }

    [Fact]
    public void Old_unused_folder_is_removed_and_a_recent_one_kept()
    {
        string old = MakeBuildFolder(OldName);
        string recent = MakeBuildFolder(RecentName);
        LatexBuildFolderPruner.TouchLastUsed(recent, _clock.GetUtcNow().AddDays(-1));

        LatexBuildPruneResult result = Pruner().Prune(TestContext.Current.CancellationToken);

        Assert.False(Directory.Exists(old));
        Assert.True(File.Exists(Path.Combine(recent, "out", "doc.pdf")));
        Assert.Equal(new LatexBuildPruneResult(Removed: 1, KeptRecent: 1, KeptOpen: 0, KeptBusy: 0, Failed: 0, Ignored: 0), result);
    }

    [Fact]
    public void A_recent_pdf_without_a_stamp_keeps_the_folder()
    {
        // Folders from before the stamp existed: the newest file inside counts, not the folder's own time.
        string folder = MakeBuildFolder(OldName);
        File.SetLastWriteTimeUtc(Path.Combine(folder, "out", "doc.pdf"), _clock.GetUtcNow().UtcDateTime.AddDays(-2));
        Directory.SetLastWriteTimeUtc(folder, _clock.GetUtcNow().UtcDateTime.AddDays(-400));

        LatexBuildPruneResult result = Pruner().Prune(TestContext.Current.CancellationToken);

        Assert.True(Directory.Exists(folder));
        Assert.Equal(1, result.KeptRecent);
    }

    [Fact]
    public void Max_age_boundary_follows_the_clock()
    {
        string folder = MakeBuildFolder(OldName);
        LatexBuildFolderPruner.TouchLastUsed(folder, _clock.GetUtcNow());
        var options = new LatexBuildPruneOptions { MaxAge = TimeSpan.FromDays(30) };

        _clock.Advance(TimeSpan.FromDays(29));
        Assert.Equal(1, Pruner(options: options).Prune(TestContext.Current.CancellationToken).KeptRecent);
        Assert.True(Directory.Exists(folder));

        _clock.Advance(TimeSpan.FromDays(2));
        Assert.Equal(1, Pruner(options: options).Prune(TestContext.Current.CancellationToken).Removed);
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void A_held_build_lock_keeps_the_folder()
    {
        string folder = MakeBuildFolder(OldName);
        // The same lock the compiler takes for its whole compile.
        using (CacheFileLock? compiling = CacheFileLock.TryAcquire(Path.Combine(folder, LatexBuildFolderPruner.LockFileName)))
        {
            Assert.NotNull(compiling);
            LatexBuildPruneResult result = Pruner().Prune(TestContext.Current.CancellationToken);
            Assert.Equal(1, result.KeptBusy);
            Assert.True(File.Exists(Path.Combine(folder, "out", "doc.pdf")));
        }

        Assert.Equal(1, Pruner().Prune(TestContext.Current.CancellationToken).Removed);
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void A_lock_held_by_a_plain_second_handle_keeps_the_folder()
    {
        string folder = MakeBuildFolder(OldName);
        using var other = new FileStream(Path.Combine(folder, LatexBuildFolderPruner.LockFileName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        LatexBuildPruneResult result = Pruner().Prune(TestContext.Current.CancellationToken);

        Assert.Equal(1, result.KeptBusy);
        Assert.True(File.Exists(Path.Combine(folder, "out", "doc.pdf")));
    }

    [Fact]
    public void The_folder_of_an_open_document_is_kept_however_old()
    {
        string folder = MakeBuildFolder(OldName);
        string other = MakeBuildFolder(RecentName);

        LatexBuildPruneResult result = Pruner(open: () => [folder + Path.DirectorySeparatorChar]).Prune(TestContext.Current.CancellationToken);

        Assert.True(File.Exists(Path.Combine(folder, "out", "doc.pdf")));
        Assert.False(Directory.Exists(other));
        Assert.Equal(1, result.KeptOpen);
        Assert.Equal(1, result.Removed);
    }

    [Fact]
    public async Task The_open_folders_come_from_the_build_service_through_the_compiler()
    {
        string tex = Path.Combine(_temp.Path, "docs", "paper.tex");
        Directory.CreateDirectory(Path.GetDirectoryName(tex)!);
        File.WriteAllText(tex, "\\documentclass{article}\\begin{document}x\\end{document}");
        var compiler = new TectonicCompiler(new TectonicCompilerTests.FakeEngine(), _layout,
            new TectonicCompilerTests.FakeRunner((_, _, _) => Task.FromResult(new ExternalProcessExit(0, false))));
        await using var service = new LatexBuildService(compiler, new NoWatcher());
        string folder = MakeBuildFolder(Path.GetFileName(compiler.BuildDirectoryFor(tex)));
        var pruner = Pruner(open: () => service.OpenRootPaths().Select(compiler.BuildDirectoryFor));

        using (service.Open(tex))
        {
            Assert.Equal(1, pruner.Prune(TestContext.Current.CancellationToken).KeptOpen);
            Assert.True(Directory.Exists(folder));
        }

        Assert.Empty(service.OpenRootPaths());
        Assert.Equal(1, pruner.Prune(TestContext.Current.CancellationToken).Removed);
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void A_junction_inside_an_old_folder_is_unlinked_and_its_target_survives()
    {
        string outside = Path.Combine(_temp.Path, "elsewhere");
        Directory.CreateDirectory(outside);
        string sentinel = Path.Combine(outside, "sentinel.txt");
        File.WriteAllText(sentinel, "keep me");
        string folder = MakeBuildFolder(OldName);
        string link = Path.Combine(folder, "staging", "link");
        Assert.SkipUnless(TryCreateJunction(link, outside), "mklink /J is not available here.");
        Age(folder);

        LatexBuildPruneResult result = Pruner().Prune(TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Removed);
        Assert.False(Directory.Exists(folder));
        Assert.Equal("keep me", File.ReadAllText(sentinel));
    }

    [Fact]
    public void A_junction_at_the_builds_level_is_neither_followed_nor_deleted()
    {
        string outside = Path.Combine(_temp.Path, "elsewhere");
        Directory.CreateDirectory(outside);
        string sentinel = Path.Combine(outside, "sentinel.txt");
        File.WriteAllText(sentinel, "keep me");
        File.SetLastWriteTimeUtc(sentinel, DateTime.UtcNow.AddDays(-400));
        string link = Path.Combine(_layout.BuildsDirectory, OldName);
        Assert.SkipUnless(TryCreateJunction(link, outside), "mklink /J is not available here.");

        LatexBuildPruneResult result = Pruner().Prune(TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Ignored);
        Assert.Equal(0, result.Removed);
        Assert.True(Directory.Exists(link));
        Assert.Equal("keep me", File.ReadAllText(sentinel));
    }

    [Fact]
    public void A_builds_folder_that_is_a_junction_is_refused()
    {
        string realBuilds = Path.Combine(_temp.Path, "real-builds");
        Directory.CreateDirectory(Path.Combine(realBuilds, OldName, "out"));
        string pdf = Path.Combine(realBuilds, OldName, "out", "doc.pdf");
        File.WriteAllText(pdf, "%PDF");
        Directory.Delete(_layout.BuildsDirectory);
        Assert.SkipUnless(TryCreateJunction(_layout.BuildsDirectory, realBuilds), "mklink /J is not available here.");

        LatexBuildPruneResult result = Pruner().Prune(TestContext.Current.CancellationToken);

        Assert.Equal(LatexBuildPruneResult.None, result);
        Assert.True(File.Exists(pdf));
    }

    [Fact]
    public void Other_names_files_bin_and_the_package_cache_are_untouched()
    {
        string[] notOurs =
        [
            Path.Combine(_layout.BuildsDirectory, "notes"), // no hash
            Path.Combine(_layout.BuildsDirectory, "paper-0123456789ABCDEF"), // uppercase hex: the compiler never makes it
            Path.Combine(_layout.BuildsDirectory, "paper-0123456789abcde"), // 15 digits
            Path.Combine(_layout.BuildsDirectory, "x-0123456789abcdef.old"),
        ];
        foreach (string dir in notOurs)
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "f.txt"), "x");
        }

        string looseFile = Path.Combine(_layout.BuildsDirectory, "0123456789abcdef");
        File.WriteAllText(looseFile, "a file with a folder's name");
        string bin = Path.Combine(_layout.BinDirectory, "0.17.0", "tectonic.exe");
        string package = Path.Combine(_layout.PackageCacheDirectory, "0123456789abcdef", "f.sty");
        foreach (string file in new[] { bin, package })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "x");
        }

        Age(_layout.Root);

        LatexBuildPruneResult result = Pruner().Prune(TestContext.Current.CancellationToken);

        Assert.Equal(notOurs.Length, result.Ignored);
        Assert.Equal(0, result.Removed);
        Assert.All(notOurs, d => Assert.True(File.Exists(Path.Combine(d, "f.txt"))));
        Assert.True(File.Exists(looseFile));
        Assert.True(File.Exists(bin));
        Assert.True(File.Exists(package));
    }

    [Fact]
    public void A_name_without_a_stem_is_a_build_folder()
    {
        Assert.True(LatexBuildFolderPruner.IsBuildFolderName("0123456789abcdef"));
        Assert.True(LatexBuildFolderPruner.IsBuildFolderName("my-paper_v2-0123456789abcdef"));
        Assert.False(LatexBuildFolderPruner.IsBuildFolderName("..\\0123456789abcdef"));
        Assert.False(LatexBuildFolderPruner.IsBuildFolderName("bin"));
        Assert.False(LatexBuildFolderPruner.IsBuildFolderName("cache"));
        Assert.False(LatexBuildFolderPruner.IsBuildFolderName(new string('a', 41) + "-0123456789abcdef"));
    }

    [Fact]
    public void Read_only_and_hidden_files_in_an_old_folder_are_deleted()
    {
        string folder = MakeBuildFolder(OldName);
        string readOnly = Path.Combine(folder, "out", "doc.synctex.gz");
        File.WriteAllText(readOnly, "sync");
        File.SetAttributes(readOnly, FileAttributes.ReadOnly | FileAttributes.Hidden);
        Age(folder);

        LatexBuildPruneResult result = Pruner().Prune(TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Removed);
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void A_file_locked_by_another_program_leaves_it_and_the_rest_is_still_pruned()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), HeldFile.OnlyOnWindows);

        string stuck = MakeBuildFolder(OldName);
        string other = MakeBuildFolder(RecentName);
        string viewerOpen = Path.Combine(stuck, "out", "doc.pdf");
        string deletable = Path.Combine(stuck, "out", "doc.log");
        File.WriteAllText(deletable, "log");
        Age(stuck);

        LatexBuildPruneResult result;
        using (new FileStream(viewerOpen, FileMode.Open, FileAccess.Read, FileShare.None)) // a PDF viewer without delete sharing
        {
            result = Pruner().Prune(TestContext.Current.CancellationToken);
        }

        Assert.Equal(1, result.Failed);
        Assert.Equal(1, result.Removed);
        Assert.False(Directory.Exists(other));
        Assert.True(File.Exists(viewerOpen));
        Assert.False(File.Exists(deletable));

        // Next start: the viewer is closed, the folder goes.
        Assert.Equal(1, Pruner().Prune(TestContext.Current.CancellationToken).Removed);
        Assert.False(Directory.Exists(stuck));
    }

    [Fact]
    public async Task StartAsync_never_faults()
    {
        MakeBuildFolder(OldName);
        var throwing = Pruner(open: () => throw new InvalidOperationException("boom"));
        Assert.Equal(LatexBuildPruneResult.None, await throwing.StartAsync(TestContext.Current.CancellationToken));

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        Assert.Equal(LatexBuildPruneResult.None, await Pruner().StartAsync(cancelled.Token));
        Assert.True(Directory.Exists(Path.Combine(_layout.BuildsDirectory, OldName)));

        Assert.Equal(1, (await Pruner().StartAsync(TestContext.Current.CancellationToken)).Removed);
    }

    [Fact]
    public void No_builds_folder_is_nothing_to_do()
    {
        Directory.Delete(_layout.BuildsDirectory);
        Assert.Equal(LatexBuildPruneResult.None, Pruner().Prune(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Every_compile_stamps_its_folder_as_used()
    {
        string tex = Path.Combine(_temp.Path, "docs", "paper.tex");
        Directory.CreateDirectory(Path.GetDirectoryName(tex)!);
        File.WriteAllText(tex, "\\documentclass{article}\\begin{document}x\\end{document}");
        var compiler = new TectonicCompiler(new TectonicCompilerTests.FakeEngine(), _layout,
            new TectonicCompilerTests.FakeRunner((run, _, _) =>
            {
                run.WriteOutput("paper.pdf", "%PDF");
                return Task.FromResult(new ExternalProcessExit(0, false));
            }),
            timeProvider: _clock);

        await compiler.CompileAsync(tex, null, TestContext.Current.CancellationToken);
        string folder = compiler.BuildDirectoryFor(tex);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, File.GetLastWriteTimeUtc(Path.Combine(folder, LatexBuildFolderPruner.LastUsedFileName)));

        _clock.Advance(TimeSpan.FromDays(29));
        Assert.Equal(1, Pruner().Prune(TestContext.Current.CancellationToken).KeptRecent);
        _clock.Advance(TimeSpan.FromDays(2));
        Assert.Equal(1, Pruner().Prune(TestContext.Current.CancellationToken).Removed);
        Assert.False(Directory.Exists(folder));

        // A later compile of the same document builds again into a fresh folder.
        LatexCompileResult again = await compiler.CompileAsync(tex, null, TestContext.Current.CancellationToken);
        Assert.Equal(LatexCompileStatus.Succeeded, again.Status);
        Assert.True(File.Exists(again.PdfPath));
    }

    [Fact]
    public async Task A_compile_waiting_for_the_lock_recreates_a_folder_pruned_meanwhile()
    {
        string folder = MakeBuildFolder(OldName);
        string lockPath = Path.Combine(folder, LatexBuildFolderPruner.LockFileName);
        var delays = new FakeTimeProvider();
        CacheFileLock first = CacheFileLock.TryAcquire(lockPath)!;
        Task<CacheFileLock> waiting = CacheFileLock.AcquireAsync(lockPath, TimeSpan.FromSeconds(1), delays, TestContext.Current.CancellationToken);
        Assert.False(waiting.IsCompleted);

        // What the pruner does once the lock is free: the lock file and the folder go.
        first.Dispose();
        Directory.Delete(folder, recursive: true);
        delays.Advance(TimeSpan.FromSeconds(1));

        using CacheFileLock acquired = await waiting.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.True(File.Exists(lockPath));
    }

    private LatexBuildFolderPruner Pruner(Func<IEnumerable<string>>? open = null, LatexBuildPruneOptions? options = null) =>
        new(_layout, open, options, _clock);

    /// <summary>A build folder as the compiler leaves it: lock, stamp-less, out\doc.pdf, staging\, deps.mk.</summary>
    private string MakeBuildFolder(string name)
    {
        string folder = Path.Combine(_layout.BuildsDirectory, name);
        Directory.CreateDirectory(Path.Combine(folder, "out"));
        Directory.CreateDirectory(Path.Combine(folder, "staging"));
        File.WriteAllText(Path.Combine(folder, "out", "doc.pdf"), "%PDF");
        File.WriteAllText(Path.Combine(folder, "deps.mk"), "doc.pdf: doc.tex");
        File.WriteAllBytes(Path.Combine(folder, LatexBuildFolderPruner.LockFileName), []);
        return folder;
    }

    /// <summary>Sets every write time under <paramref name="root"/> to 60 days before the fake clock (the real time already is, but a write in the test may be later).</summary>
    private void Age(string root)
    {
        DateTime old = _clock.GetUtcNow().UtcDateTime.AddDays(-60);
        foreach (string path in Directory.EnumerateFileSystemEntries(root, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
        {
            if (Directory.Exists(path))
            {
                Directory.SetLastWriteTimeUtc(path, old);
            }
            else
            {
                File.SetLastWriteTimeUtc(path, old);
            }
        }
    }

    private static bool TryCreateJunction(string link, string target)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("cmd.exe", ["/d", "/c", "mklink", "/J", link, target])
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            process.StandardOutput.ReadToEnd();
            process.WaitForExit(10_000);
            return process.ExitCode == 0 && Directory.Exists(link);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private sealed class NoWatcher : ILatexDependencyWatcher
    {
        public IDisposable Watch(string path, Action onChanged) => new Nothing();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private sealed class Nothing : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }
}
