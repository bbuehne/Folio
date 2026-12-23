using Folio.Core.Latex;
using Folio.Core.Tests.Documents;
using Microsoft.Extensions.Time.Testing;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Latex;

/// <summary>The compile step with a fake Tectonic process (folio-7kw.2, ADR 0202). The real one is in <see cref="LatexRealCompileTests"/>.</summary>
public class TectonicCompilerTests
{
    [Fact]
    public async Task Success_publishes_the_pdf_into_the_cache_and_leaves_the_source_folder_untouched()
    {
        using var temp = new TempDirectory();
        string latex = LatexTestData.CopyFixtures(temp);
        var before = LatexTestData.Snapshot(latex);
        var layout = new TectonicLayout(Path.Combine(temp.Path, "cache", "Tectonic"));
        var runner = new FakeRunner((run, emit, _) =>
        {
            emit("note: Running TeX ...", false);
            run.WriteOutput("simple.pdf", "%PDF-1.5");
            run.WriteOutput("simple.synctex.gz", "sync");
            run.WriteOutput("simple.log", "**\n(simple.tex\n)\n");
            return Task.FromResult(new ExternalProcessExit(0, false));
        });
        var compiler = new TectonicCompiler(new FakeEngine(), layout, runner);
        string root = Path.Combine(latex, "simple.tex");

        LatexCompileResult result = await compiler.CompileAsync(root, null, TestContext.Current.CancellationToken);

        Assert.Equal(LatexCompileStatus.Succeeded, result.Status);
        Assert.Equal(Path.Combine(compiler.BuildDirectoryFor(root), "out", "simple.pdf"), result.PdfPath);
        Assert.StartsWith(layout.BuildsDirectory, result.PdfPath);
        Assert.Equal("%PDF-1.5", File.ReadAllText(result.PdfPath!));
        Assert.Equal(Path.Combine(compiler.BuildDirectoryFor(root), "out", "simple.synctex.gz"), result.SyncTexPath);
        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Diagnostics);
        Assert.Contains(root, result.Dependencies);
        Assert.Equal(before, LatexTestData.Snapshot(latex));

        ExternalProcessStart start = Assert.Single(runner.Starts);
        Assert.Equal(FakeEngine.ExecutablePath, start.FileName);
        Assert.Contains("--untrusted", start.Arguments);
        Assert.Contains("--synctex", start.Arguments);
        Assert.Contains("--keep-logs", start.Arguments);
        Assert.Equal(root, start.Arguments[^1]);
        string outDir = start.Arguments[start.Arguments.ToList().IndexOf("--outdir") + 1];
        Assert.StartsWith(layout.BuildsDirectory, outDir);
        Assert.StartsWith(layout.BuildsDirectory, start.WorkingDirectory);
        Assert.Equal(layout.PackageCacheDirectory, start.Environment["TECTONIC_CACHE_DIR"]);
        Assert.DoesNotContain(start.Arguments, a => a.Contains("shell-escape", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Failure_reports_the_error_and_keeps_the_last_good_pdf()
    {
        using var temp = new TempDirectory();
        string latex = LatexTestData.CopyFixtures(temp);
        (string[] console, string? log) = LatexTestData.Capture("error", "error.log");
        bool fail = false;
        var runner = new FakeRunner((run, emit, _) =>
        {
            if (fail)
            {
                foreach (string line in console)
                {
                    emit(line, line.StartsWith("error:", StringComparison.Ordinal));
                }

                run.WriteOutput("error.log", log!);
                return Task.FromResult(new ExternalProcessExit(1, false));
            }

            run.WriteOutput("error.pdf", "%PDF good");
            return Task.FromResult(new ExternalProcessExit(0, false));
        });
        var compiler = new TectonicCompiler(new FakeEngine(), new TectonicLayout(Path.Combine(temp.Path, "cache")), runner);
        string root = Path.Combine(latex, "error.tex");
        LatexCompileResult good = await compiler.CompileAsync(root, null, TestContext.Current.CancellationToken);
        fail = true;

        LatexCompileResult bad = await compiler.CompileAsync(root, null, TestContext.Current.CancellationToken);

        Assert.Equal(LatexCompileStatus.Failed, bad.Status);
        Assert.Null(bad.PdfPath);
        Assert.Equal(1, bad.ExitCode);
        Assert.Contains("1 error", bad.Message);
        Assert.Contains("error.tex:10", bad.Message);
        LatexDiagnostic error = Assert.Single(bad.Diagnostics);
        Assert.Equal(10, error.Line);
        Assert.Equal("%PDF good", File.ReadAllText(good.PdfPath!));
    }

    [Fact]
    public async Task Cancel_kills_the_process_and_reports_cancelled()
    {
        using var temp = new TempDirectory();
        string latex = LatexTestData.CopyFixtures(temp);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new FakeRunner(async (_, _, ct) =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => { }, TaskScheduler.Default);
            return new ExternalProcessExit(-1, Killed: true);
        });
        var compiler = new TectonicCompiler(new FakeEngine(), new TectonicLayout(Path.Combine(temp.Path, "cache")), runner);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        Task<LatexCompileResult> compile = compiler.CompileAsync(Path.Combine(latex, "simple.tex"), null, cts.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        cts.Cancel();
        LatexCompileResult result = await compile.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(LatexCompileStatus.Cancelled, result.Status);
        Assert.True(runner.SawCancellation);
    }

    [Fact]
    public async Task Overall_timeout_kills_the_compile_with_a_clear_message()
    {
        using var temp = new TempDirectory();
        string latex = LatexTestData.CopyFixtures(temp);
        var time = new FakeTimeProvider();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new FakeRunner(async (_, emit, ct) =>
        {
            emit("note: Running TeX ...", false);
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => { }, TaskScheduler.Default);
            return new ExternalProcessExit(-1, Killed: true);
        });
        var options = new TectonicCompilerOptions { CompileTimeout = TimeSpan.FromMinutes(2) };
        var compiler = new TectonicCompiler(new FakeEngine(), new TectonicLayout(Path.Combine(temp.Path, "cache")), runner, options, time);

        Task<LatexCompileResult> compile = compiler.CompileAsync(Path.Combine(latex, "simple.tex"), null, TestContext.Current.CancellationToken);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        time.Advance(TimeSpan.FromSeconds(119));
        Assert.False(compile.IsCompleted);
        time.Advance(TimeSpan.FromSeconds(2));
        LatexCompileResult result = await compile.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(LatexCompileStatus.TimedOut, result.Status);
        Assert.Contains("stopped after 2 minutes", result.Message);
    }

    [Fact]
    public async Task Stalled_package_download_fails_clearly_instead_of_hanging()
    {
        using var temp = new TempDirectory();
        string latex = LatexTestData.CopyFixtures(temp);
        var time = new FakeTimeProvider();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new FakeRunner(async (_, emit, ct) =>
        {
            emit("note: downloading amsmath.sty", false);
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => { }, TaskScheduler.Default);
            return new ExternalProcessExit(-1, Killed: true);
        });
        var compiler = new TectonicCompiler(new FakeEngine(), new TectonicLayout(Path.Combine(temp.Path, "cache")), runner,
            new TectonicCompilerOptions { DownloadStallTimeout = TimeSpan.FromSeconds(30) }, time);
        var reports = new List<LatexCompileProgress>();

        Task<LatexCompileResult> compile = compiler.CompileAsync(Path.Combine(latex, "simple.tex"), new ListProgress<LatexCompileProgress>(reports), TestContext.Current.CancellationToken);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        time.Advance(TimeSpan.FromSeconds(31));
        LatexCompileResult result = await compile.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(LatexCompileStatus.TimedOut, result.Status);
        Assert.Contains("stalled", result.Message);
        Assert.Contains("amsmath.sty", result.Message);
        Assert.Contains(reports, r => r.Phase == LatexCompilePhase.DownloadingPackages && r.FilesDownloaded == 1);
    }

    [Fact]
    public async Task First_run_output_reports_package_download_progress()
    {
        using var temp = new TempDirectory();
        string latex = LatexTestData.CopyFixtures(temp);
        (string[] console, _) = LatexTestData.Capture("first-run", null);
        var runner = new FakeRunner((run, emit, _) =>
        {
            foreach (string line in console)
            {
                emit(line, false);
            }

            run.WriteOutput("simple.pdf", "%PDF");
            return Task.FromResult(new ExternalProcessExit(0, false));
        });
        var compiler = new TectonicCompiler(new FakeEngine(), new TectonicLayout(Path.Combine(temp.Path, "cache")), runner);
        var reports = new List<LatexCompileProgress>();

        LatexCompileResult result = await compiler.CompileAsync(Path.Combine(latex, "simple.tex"), new ListProgress<LatexCompileProgress>(reports), TestContext.Current.CancellationToken);

        int expected = console.Count(l => l.StartsWith("note: downloading ", StringComparison.Ordinal));
        Assert.True(expected > 100, "the captured first run downloads the LaTeX format's files");
        Assert.Equal(expected, result.FilesDownloaded);
        Assert.Contains(reports, r => r.Phase == LatexCompilePhase.GeneratingFormat);
        Assert.Contains(reports, r => r.Phase == LatexCompilePhase.Compiling);
        Assert.Equal(expected, reports.Where(r => r.Phase == LatexCompilePhase.DownloadingPackages).Max(r => r.FilesDownloaded));
        Assert.Equal(LatexCompileStatus.Succeeded, result.Status);
    }

    [Fact]
    public async Task Engine_that_cannot_be_installed_is_reported_without_running_anything()
    {
        using var temp = new TempDirectory();
        string latex = LatexTestData.CopyFixtures(temp);
        var runner = new FakeRunner((_, _, _) => throw new InvalidOperationException("must not run"));
        var engine = new FakeEngine { Failure = new TectonicInstallException("no network") };
        var compiler = new TectonicCompiler(engine, new TectonicLayout(Path.Combine(temp.Path, "cache")), runner);

        LatexCompileResult result = await compiler.CompileAsync(Path.Combine(latex, "simple.tex"), null, TestContext.Current.CancellationToken);

        Assert.Equal(LatexCompileStatus.EngineUnavailable, result.Status);
        Assert.Equal("no network", result.Message);
        Assert.Empty(runner.Starts);
    }

    [Fact]
    public async Task Two_compiles_of_one_root_never_run_at_once()
    {
        using var temp = new TempDirectory();
        string latex = LatexTestData.CopyFixtures(temp);
        int running = 0;
        int maxRunning = 0;
        var runner = new FakeRunner(async (run, _, _) =>
        {
            int now = Interlocked.Increment(ref running);
            InterlockedMax(ref maxRunning, now);
            await Task.Delay(150, TestContext.Current.CancellationToken);
            run.WriteOutput("simple.pdf", "%PDF");
            Interlocked.Decrement(ref running);
            return new ExternalProcessExit(0, false);
        });
        var layout = new TectonicLayout(Path.Combine(temp.Path, "cache"));
        // Two compilers stand for two Folio processes sharing the cache.
        var a = new TectonicCompiler(new FakeEngine(), layout, runner, new TectonicCompilerOptions { BuildLockPollInterval = TimeSpan.FromMilliseconds(10) });
        var b = new TectonicCompiler(new FakeEngine(), layout, runner, new TectonicCompilerOptions { BuildLockPollInterval = TimeSpan.FromMilliseconds(10) });
        string root = Path.Combine(latex, "simple.tex");

        LatexCompileResult[] results = await Task.WhenAll(
            a.CompileAsync(root, null, TestContext.Current.CancellationToken),
            b.CompileAsync(root, null, TestContext.Current.CancellationToken));

        Assert.All(results, r => Assert.Equal(LatexCompileStatus.Succeeded, r.Status));
        Assert.Equal(1, maxRunning);
    }

    /// <summary>folio-927.10: the holder is another process that never lets go (suspended).</summary>
    [Fact]
    public async Task A_build_folder_that_stays_in_use_ends_the_wait_with_a_message()
    {
        using var temp = new TempDirectory();
        string root = Path.Combine(LatexTestData.CopyFixtures(temp), "simple.tex");
        var time = new FakeTimeProvider();
        var runner = new FakeRunner((run, _, _) =>
        {
            run.WriteOutput("simple.pdf", "%PDF");
            return Task.FromResult(new ExternalProcessExit(0, false));
        });
        var compiler = new TectonicCompiler(new FakeEngine(), new TectonicLayout(Path.Combine(temp.Path, "cache")), runner, timeProvider: time);
        string folder = compiler.BuildDirectoryFor(root);
        Directory.CreateDirectory(folder);
        using (CacheFileLock.TryAcquire(Path.Combine(folder, "build.lock")))
        {
            Task<LatexCompileResult> compile = compiler.CompileAsync(root, null, TestContext.Current.CancellationToken);
            time.Advance(TimeSpan.FromMinutes(5));
            await Task.Delay(100, TestContext.Current.CancellationToken);
            Assert.False(compile.IsCompleted);

            time.Advance(TimeSpan.FromMinutes(1));
            LatexCompileResult result = await compile.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            Assert.Equal(LatexCompileStatus.TimedOut, result.Status);
            Assert.Contains("another build of this document", result.Message, StringComparison.Ordinal);
        }

        Assert.Empty(runner.Starts);
        Assert.Equal(LatexCompileStatus.Succeeded, (await compiler.CompileAsync(root, null, TestContext.Current.CancellationToken)).Status);
    }

    [Fact]
    public void Build_folders_are_per_root_and_stable()
    {
        var compiler = new TectonicCompiler(new FakeEngine(), new TectonicLayout(Here(@"C:\cache\Tectonic")), new FakeRunner((_, _, _) => throw new InvalidOperationException()));

        string a = compiler.BuildDirectoryFor(Here(@"C:\docs\paper\main.tex"));

        Assert.Equal(a, compiler.BuildDirectoryFor(Here(@"c:\DOCS\paper\main.tex")));
        Assert.NotEqual(a, compiler.BuildDirectoryFor(Here(@"C:\docs\other\main.tex")));
        Assert.StartsWith(Here(@"C:\cache\Tectonic\builds\main-"), a);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int current;
        while ((current = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, current) != current)
        {
        }
    }

    internal sealed class FakeEngine : ITectonicProvider
    {
        public const string ExecutablePath = @"C:\fake\tectonic.exe";

        public Exception? Failure { get; init; }

        public TectonicRelease Release => TectonicRelease.Pinned;

        public bool IsInstalled => Failure is null;

        public Task<string> EnsureInstalledAsync(IProgress<TectonicInstallProgress>? progress, CancellationToken cancellationToken) =>
            Failure is null ? Task.FromResult(ExecutablePath) : Task.FromException<string>(Failure);
    }

    /// <summary>A Tectonic stand-in: the delegate emits console lines and writes files into the run's --outdir.</summary>
    internal sealed class FakeRunner(Func<FakeRun, Action<string, bool>, CancellationToken, Task<ExternalProcessExit>> behave) : IExternalProcessRunner
    {
        private readonly List<ExternalProcessStart> _starts = [];

        public IReadOnlyList<ExternalProcessStart> Starts
        {
            get
            {
                lock (_starts)
                {
                    return [.. _starts];
                }
            }
        }

        public bool SawCancellation { get; private set; }

        public async Task<ExternalProcessExit> RunAsync(ExternalProcessStart start, Action<string, bool> onOutputLine, CancellationToken cancellationToken)
        {
            lock (_starts)
            {
                _starts.Add(start);
            }

            ExternalProcessExit exit = await behave(new FakeRun(start), onOutputLine, cancellationToken);
            SawCancellation |= cancellationToken.IsCancellationRequested;
            return exit;
        }
    }

    internal sealed class FakeRun(ExternalProcessStart start)
    {
        public string OutDir => start.Arguments[start.Arguments.ToList().IndexOf("--outdir") + 1];

        public void WriteOutput(string name, string content) => File.WriteAllText(Path.Combine(OutDir, name), content);
    }
}
