using System.Diagnostics;
using System.Text;
using Folio.Core.Search;
using Folio.Core.Tests.Documents;
using Folio.Core.Tests.Workspace;
using Xunit;

namespace Folio.Core.Tests.Search;

/// <summary>
/// SPEC 5.7 "must stay responsive on folders with tens of thousands of files": a generated workspace of 20,000 searchable files,
/// plus 10,000 in node_modules and 10,000 in a .gitignore'd folder that must never be listed or read. Numbers go to the test
/// output (ADR 0501 records a measured run).
/// </summary>
public sealed class FindInFilesBenchmarkTests(ITestOutputHelper output)
{
    private const int Folders = 200;
    private const int FilesPerFolder = 100;
    private const int SkippedFilesPerTree = 10_000;

    /// <summary>Generous: a measured run is a few seconds (ADR 0501); the bound catches a hang or an accidental O(n^2), not noise.</summary>
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(60);

    // About 12 s wall in all (generating and deleting 40,000 files dominates; the search itself is well under 1 s), so it is
    // tagged: exclude it from a quick local run with -trait- "Category=Benchmark". The gates run it.
    [Fact]
    [Trait("Category", "Benchmark")]
    public async Task TwentyThousandFiles_SearchFinishesInBoundedTime_AndIgnoredTreesAreNeverTouched()
    {
        using var temp = new TempDirectory();
        var generate = Stopwatch.StartNew();
        Directory.CreateDirectory(Path.Combine(temp.Path, ".git"));
        File.WriteAllText(Path.Combine(temp.Path, ".gitignore"), "/build/\n");
        string filler = string.Concat(Enumerable.Repeat("Some ordinary prose line for the search to scan.\n", 6));
        Parallel.For(0, Folders, f =>
        {
            string dir = Path.Combine(temp.Path, "docs", $"d{f:000}");
            Directory.CreateDirectory(dir);
            for (int i = 0; i < FilesPerFolder; i++)
            {
                string text = i == 42 ? filler + "the needle is here\n" : filler;
                File.WriteAllBytes(Path.Combine(dir, $"f{i:000}.md"), Encoding.UTF8.GetBytes(text));
            }
        });
        foreach (string skipped in new[] { "node_modules", "build" })
        {
            Parallel.For(0, SkippedFilesPerTree / 100, f =>
            {
                string dir = Path.Combine(temp.Path, skipped, $"p{f:000}");
                Directory.CreateDirectory(dir);
                for (int i = 0; i < 100; i++)
                {
                    File.WriteAllBytes(Path.Combine(dir, $"x{i:000}.md"), "the needle is here too\n"u8.ToArray());
                }
            });
        }

        generate.Stop();
        var fs = new CountingFileSystem();
        var engine = new FindInFilesEngine(fs);

        var search = Stopwatch.StartNew();
        using FindInFilesRun run = engine.Start(new FindInFilesQuery { Root = temp.Path, Pattern = "needle" }, TestContext.Current.CancellationToken);
        TimeSpan? first = null;
        int files = 0;
        using var timeout = new CancellationTokenSource(Bound);
        await foreach (FileSearchResult result in run.Results.WithCancellation(timeout.Token))
        {
            first ??= search.Elapsed;
            files++;
        }

        FindInFilesSummary summary = await run.Completion.WaitAsync(Bound, TestContext.Current.CancellationToken);
        search.Stop();

        output.WriteLine(
            $"generated {Folders * FilesPerFolder + (2 * SkippedFilesPerTree)} files in {generate.Elapsed.TotalSeconds:F1} s; " +
            $"search: {search.Elapsed.TotalSeconds:F2} s total, first result after {first?.TotalMilliseconds:F0} ms, " +
            $"{summary.FilesSearched} files searched, {fs.Read.Count} reads, {fs.Listed.Count} folders listed, " +
            $"{summary.MatchCount} matches, parallelism {Math.Clamp(Environment.ProcessorCount, 1, 8)}");

        Assert.Equal(FindInFilesStatus.Completed, summary.Status);
        Assert.Equal(Folders, summary.MatchCount);
        Assert.Equal(Folders, files);
        Assert.Equal((Folders * FilesPerFolder) + 1, summary.FilesSearched); // + the .gitignore
        Assert.Empty(fs.Touched("node_modules"));
        Assert.Empty(fs.Touched("build"));
        Assert.Equal(1, summary.IgnoredDirectories);
        Assert.Equal(2, summary.ExcludedDirectories); // node_modules and .git, by name
        Assert.True(search.Elapsed < Bound, $"search took {search.Elapsed}");
    }
}
