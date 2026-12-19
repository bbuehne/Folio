using System.Diagnostics;
using Folio.Core.Latex;
using Folio.Core.Paths;
using Folio.Core.Tests.Documents;
using Xunit;

namespace Folio.Core.Tests.Latex;

/// <summary>
/// The real thing: the pinned Tectonic downloaded from github.com and run on the real fixtures (folio-7kw.1-3, ADR 0013, 0202).
/// Needs the network on a cold cache (the binary, about 21 MB, then the TeX files the fixtures use), so it runs only where
/// <c>FOLIO_LATEX_REAL_TESTS=1</c> is set: the CI unit-test step sets it and caches the Tectonic folder with
/// <c>actions/cache</c>; locally run it with the variable set. The data dir is <c>FOLIO_LATEX_TEST_DATA_DIR</c> when set
/// (CI points it at the cached folder), else a fixed folder under the temp directory so reruns are warm. It is a Folio
/// data dir (<c>--data-dir</c> layout), never the real app data.
/// </summary>
[Trait("Category", "LatexReal")]
public class LatexRealCompileTests
{
    public const string OptInVariable = "FOLIO_LATEX_REAL_TESTS";

    public const string DataDirVariable = "FOLIO_LATEX_TEST_DATA_DIR";

    private const string NeedsOptIn = "Downloads Tectonic and TeX files: runs only with FOLIO_LATEX_REAL_TESTS=1 (set by CI).";

    /// <summary>xUnit SkipUnless condition.</summary>
    public static bool OptedIn => Environment.GetEnvironmentVariable(OptInVariable) == "1";

    private static TectonicLayout Layout()
    {
        string dataDir = Environment.GetEnvironmentVariable(DataDirVariable) is { Length: > 0 } configured
            ? configured
            : Path.Combine(Path.GetTempPath(), "folio-latex-real-tests");
        AppPaths paths = AppPaths.Resolve(Path.GetFullPath(dataDir), _ => null, _ => throw new InvalidOperationException("override expected"));
        return TectonicLayout.From(paths);
    }

    private static TectonicInstaller Installer(TectonicLayout layout) =>
        new(layout, new HttpClient { Timeout = Timeout.InfiniteTimeSpan });

    [Fact(SkipUnless = nameof(OptedIn), Skip = NeedsOptIn)]
    public async Task Pinned_release_installs_and_runs()
    {
        TectonicLayout layout = Layout();
        TectonicInstaller installer = Installer(layout);

        string exe = await installer.EnsureInstalledAsync(null, TestContext.Current.CancellationToken);

        Assert.True(installer.IsInstalled);
        Assert.StartsWith(layout.BinDirectory, exe);
        var info = new ProcessStartInfo(exe, "--version") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        using Process process = Process.Start(info)!;
        string version = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, process.ExitCode);
        Assert.Contains(TectonicRelease.Pinned.Version, version);
    }

    [Fact(SkipUnless = nameof(OptedIn), Skip = NeedsOptIn)]
    public async Task Simple_fixture_compiles_to_pdf_and_nothing_is_written_beside_it()
    {
        using var temp = new TempDirectory();
        string latex = LatexTestData.CopyFixtures(temp);
        var before = LatexTestData.Snapshot(latex);
        TectonicLayout layout = Layout();
        var compiler = new TectonicCompiler(Installer(layout), layout);

        LatexCompileResult result = await compiler.CompileAsync(Path.Combine(latex, "simple.tex"), null, TestContext.Current.CancellationToken);

        Assert.True(result.Status == LatexCompileStatus.Succeeded, $"{result.Status}: {result.Message}\n{string.Join('\n', result.ConsoleOutput)}");
        Assert.StartsWith(layout.BuildsDirectory, result.PdfPath);
        byte[] pdf = File.ReadAllBytes(result.PdfPath!);
        Assert.Equal("%PDF"u8.ToArray(), pdf[..4]);
        Assert.True(File.Exists(result.SyncTexPath), "SyncTeX output is on for the later SyncTeX task");
        Assert.DoesNotContain(result.Diagnostics, d => d.Severity == LatexDiagnosticSeverity.Error);
        Assert.Equal(before, LatexTestData.Snapshot(latex));
    }

    [Fact(SkipUnless = nameof(OptedIn), Skip = NeedsOptIn)]
    public async Task SyncTeX_of_the_project_maps_lines_to_the_pdf_and_back_including_an_included_chapter()
    {
        using var temp = new TempDirectory();
        string project = Path.Combine(LatexTestData.CopyFixtures(temp), "project");
        string main = Path.Combine(project, "main.tex");
        string intro = Path.Combine(project, "chapters", "intro.tex");
        TectonicLayout layout = Layout();
        var compiler = new TectonicCompiler(Installer(layout), layout);

        LatexCompileResult result = await compiler.CompileAsync(main, null, TestContext.Current.CancellationToken);

        Assert.True(result.Status == LatexCompileStatus.Succeeded, $"{result.Status}: {result.Message}\n{string.Join('\n', result.ConsoleOutput)}");
        SyncTexReadResult read = SyncTexReader.ReadFile(result.SyncTexPath!, new SyncTexReadOptions { RootDirectory = project, ProjectFiles = result.Dependencies });
        Assert.True(read.Document is not null, read.Problem);
        SyncTexDocument sync = read.Document!;
        Assert.Contains(main, sync.Inputs, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(intro, sync.Inputs, StringComparer.OrdinalIgnoreCase);
        Assert.False(sync.IsTruncated);

        // Line 4 of the chapter is body text: it is on a page, inside a US Letter or A4 page, and a point in its box maps back to it.
        SyncTexForwardResult forward = sync.Forward(intro, 4)!;
        Assert.NotNull(forward);
        SyncTexRect box = forward.Boxes[0];
        Assert.InRange(box.Left, 36, 300);
        Assert.InRange(box.Top, 36, 800);
        Assert.InRange(box.Width, 1, 600);
        SyncTexInverseResult back = sync.Inverse(forward.Page, box.Left + 2, box.Top + (box.Height / 2))!;
        Assert.Equal(intro, back.Path, ignoreCase: true);
        Assert.InRange(back.Line, 3, 6);
    }

    [Fact(SkipUnless = nameof(OptedIn), Skip = NeedsOptIn)]
    public async Task Error_fixture_fails_with_its_error_at_line_10()
    {
        using var temp = new TempDirectory();
        string latex = LatexTestData.CopyFixtures(temp);
        var before = LatexTestData.Snapshot(latex);
        TectonicLayout layout = Layout();
        var compiler = new TectonicCompiler(Installer(layout), layout);

        LatexCompileResult result = await compiler.CompileAsync(Path.Combine(latex, "error.tex"), null, TestContext.Current.CancellationToken);

        Assert.Equal(LatexCompileStatus.Failed, result.Status);
        LatexDiagnostic error = Assert.Single(result.Diagnostics, d => d.Severity == LatexDiagnosticSeverity.Error);
        Assert.Equal(Path.Combine(latex, "error.tex"), error.FullPath);
        Assert.Equal(10, error.Line);
        Assert.Contains("Undefined control sequence", error.Message);
        Assert.Equal(before, LatexTestData.Snapshot(latex));
    }

    [Fact(SkipUnless = nameof(OptedIn), Skip = NeedsOptIn)]
    public async Task Project_builds_from_an_included_chapter_and_rebuilds_when_the_bib_changes()
    {
        using var temp = new TempDirectory();
        string project = Path.Combine(LatexTestData.CopyFixtures(temp), "project");
        var before = LatexTestData.Snapshot(project);
        TectonicLayout layout = Layout();
        var compiler = new TectonicCompiler(Installer(layout), layout);
        await using var service = new LatexBuildService(compiler, options: new LatexBuildOptions { Debounce = TimeSpan.FromMilliseconds(200) });
        using ILatexBuild build = service.Open(Path.Combine(project, "chapters", "results.tex"));
        var results = new List<LatexCompileResult>();
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        build.Completed += (_, r) =>
        {
            lock (results)
            {
                results.Add(r);
                (results.Count == 1 ? first : second).TrySetResult();
            }
        };

        Assert.Equal(Path.Combine(project, "main.tex"), build.Root.RootPath);
        build.RequestBuild(LatexBuildTrigger.Opened);
        await first.Task.WaitAsync(TimeSpan.FromMinutes(6), TestContext.Current.CancellationToken);
        Assert.True(results[0].Status == LatexCompileStatus.Succeeded, $"{results[0].Status}: {results[0].Message}\n{string.Join('\n', results[0].ConsoleOutput)}");
        Assert.Contains(Path.Combine(project, "refs.bib"), results[0].Dependencies, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(results[0].Diagnostics, d => d.Severity == LatexDiagnosticSeverity.Error);
        Assert.Equal(before, LatexTestData.Snapshot(project));

        // An agent edits the bibliography of the temp copy: the watcher rebuilds without being asked.
        File.AppendAllText(Path.Combine(project, "refs.bib"), "\n@misc{extra2026, title = {Extra}, year = {2026}}\n");
        await second.Task.WaitAsync(TimeSpan.FromMinutes(6), TestContext.Current.CancellationToken);
        Assert.Equal(LatexCompileStatus.Succeeded, results[1].Status);
    }
}
