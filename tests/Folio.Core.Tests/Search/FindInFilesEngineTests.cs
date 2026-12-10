using System.Text;
using Folio.Core.Documents;
using Folio.Core.Search;
using Folio.Core.Tests.Documents;
using Folio.Core.Tests.Workspace;
using Xunit;

namespace Folio.Core.Tests.Search;

public sealed class FindInFilesEngineTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private static void Write(string root, string relative, string content) => WriteBytes(root, relative, Encoding.UTF8.GetBytes(content));

    private static void WriteBytes(string root, string relative, byte[] bytes)
    {
        string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    private static async Task<(List<FileSearchResult> Files, FindInFilesSummary Summary)> RunAsync(
        FindInFilesQuery query, FindInFilesEngine? engine = null)
    {
        using FindInFilesRun run = (engine ?? new FindInFilesEngine()).Start(query);
        var files = new List<FileSearchResult>();
        using var cts = new CancellationTokenSource(Timeout);
        await foreach (FileSearchResult file in run.Results.WithCancellation(cts.Token))
        {
            files.Add(file);
        }

        FindInFilesSummary summary = await run.Completion.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        files.Sort((a, b) => string.CompareOrdinal(a.RelativePath, b.RelativePath));
        return (files, summary);
    }

    private static FindInFilesQuery Query(string root, string pattern) => new() { Root = root, Pattern = pattern };

    [Fact]
    public async Task Text_FindsEveryMatch_WithLineColumnLengthAndPreview()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md", "# Title\nsome foo here, Foo there\n\tfoo\n");
        Write(temp.Path, "b.md", "nothing\n");

        (List<FileSearchResult> files, FindInFilesSummary summary) = await RunAsync(Query(temp.Path, "foo"));

        Assert.Equal(FindInFilesStatus.Completed, summary.Status);
        FileSearchResult file = Assert.Single(files);
        Assert.Equal("a.md", file.RelativePath);
        Assert.Equal(Path.Combine(temp.Path, "a.md"), file.FullPath);
        Assert.Equal(DocumentEncoding.Utf8, file.Encoding);
        Assert.Equal(
            [
                new SearchMatch(2, 6, 3, 2, 9, "some foo here, Foo there", 0, 5, 3),
                new SearchMatch(2, 16, 3, 2, 19, "some foo here, Foo there", 0, 15, 3),
                new SearchMatch(3, 2, 3, 3, 5, "\tfoo", 0, 1, 3),
            ],
            file.Matches);
        Assert.Equal(2, summary.FilesSearched);
        Assert.Equal(1, summary.FilesWithMatches);
        Assert.Equal(3, summary.MatchCount);
        Assert.False(summary.Truncated);
    }

    [Fact]
    public async Task MatchCase_And_WholeWord()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.txt", "Foo foo food _foo foo_ foo-bar éfoo");

        (List<FileSearchResult> sensitive, _) = await RunAsync(Query(temp.Path, "Foo") with { MatchCase = true });
        (List<FileSearchResult> words, _) = await RunAsync(Query(temp.Path, "foo") with { WholeWord = true });

        Assert.Equal([1], Assert.Single(sensitive).Matches.Select(m => m.Column));
        // Word characters are letters (any script), digits and '_': "food", "_foo", "foo_" and "éfoo" are not whole words.
        Assert.Equal([1, 5, 24], Assert.Single(words).Matches.Select(m => m.Column));
    }

    [Fact]
    public async Task Regex_LineAnchorsWorkOnCrlfFiles_AndColumnsAreUtf16CodeUnits()
    {
        using var temp = new TempDirectory();
        // "😀" is two UTF-16 code units; "é" one; CRLF, LF and a lone CR are all line breaks (Monaco's).
        Write(temp.Path, "a.md", "😀é end\r\nend\rx end\nend");

        (List<FileSearchResult> files, _) = await RunAsync(Query(temp.Path, "end$") with { IsRegex = true });

        Assert.Equal(
            [(1, 5, 1, 8), (2, 1, 2, 4), (3, 3, 3, 6), (4, 1, 4, 4)],
            Assert.Single(files).Matches.Select(m => (m.Line, m.Column, m.EndLine, m.EndColumn)));
    }

    [Fact]
    public async Task Regex_WithALineBreak_SearchesAcrossLines()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md", "alpha\r\nbeta\ngamma");

        (List<FileSearchResult> files, _) = await RunAsync(Query(temp.Path, @"a\r?\nb") with { IsRegex = true });

        SearchMatch match = Assert.Single(Assert.Single(files).Matches);
        Assert.Equal((1, 5, 4, 2, 2), (match.Line, match.Column, match.Length, match.EndLine, match.EndColumn));
        Assert.Equal("alpha", match.Preview);
        Assert.Equal((4, 1), (match.PreviewMatchStart, match.PreviewMatchLength));
    }

    [Fact]
    public async Task Regex_ZeroLengthMatchesAreSkipped()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md", "abc\nxyz\n");

        (List<FileSearchResult> files, FindInFilesSummary summary) = await RunAsync(Query(temp.Path, "q*") with { IsRegex = true });

        Assert.Empty(files);
        Assert.Equal(FindInFilesStatus.Completed, summary.Status);
    }

    [Fact]
    public async Task LongLines_GetAPreviewWindowAroundTheMatch()
    {
        using var temp = new TempDirectory();
        string line = new string('a', 1000) + "NEEDLE" + new string('b', 1000);
        Write(temp.Path, "min.js", line);

        (List<FileSearchResult> files, _) = await RunAsync(Query(temp.Path, "needle"));

        SearchMatch match = Assert.Single(Assert.Single(files).Matches);
        Assert.Equal(1001, match.Column);
        Assert.Equal(250, match.Preview.Length);
        Assert.Equal(960, match.PreviewOffset);
        Assert.Equal("NEEDLE", match.Preview.Substring(match.PreviewMatchStart, match.PreviewMatchLength));
    }

    [Fact]
    public async Task Encodings_AreDecodedAsTheEditorDoes()
    {
        using var temp = new TempDirectory();
        byte[] utf16 = [.. new byte[] { 0xFF, 0xFE }, .. Encoding.Unicode.GetBytes("line one\r\nUmlaut über\r\n")];
        WriteBytes(temp.Path, "utf16.md", utf16);
        byte[] utf16NoBom = Encoding.Unicode.GetBytes("plain über text\n");
        WriteBytes(temp.Path, "utf16-nobom.md", utf16NoBom);
        WriteBytes(temp.Path, "utf8bom.md", [.. new byte[] { 0xEF, 0xBB, 0xBF }, .. Encoding.UTF8.GetBytes("über\n")]);
        // Windows-1252: "über" with ü = 0xFC is not valid UTF-8, so the editor falls back to Windows-1252 (ADR 0034).
        WriteBytes(temp.Path, "cp1252.md", [0x78, 0x20, 0xFC, 0x62, 0x65, 0x72, 0x0A]);

        (List<FileSearchResult> files, FindInFilesSummary summary) = await RunAsync(Query(temp.Path, "über"));

        Assert.Equal(["cp1252.md", "utf16-nobom.md", "utf16.md", "utf8bom.md"], files.Select(f => f.RelativePath));
        Assert.Equal(DocumentEncoding.Windows1252, files[0].Encoding);
        Assert.Equal((1, 3), (files[0].Matches[0].Line, files[0].Matches[0].Column));
        Assert.Equal(new DocumentEncoding(TextEncodingKind.Utf16LittleEndian, false), files[1].Encoding);
        Assert.Equal(DocumentEncoding.Utf16LeBom, files[2].Encoding);
        Assert.Equal((2, 8), (files[2].Matches[0].Line, files[2].Matches[0].Column)); // BOM not counted
        Assert.Equal(DocumentEncoding.Utf8Bom, files[3].Encoding);
        Assert.Equal((1, 1), (files[3].Matches[0].Line, files[3].Matches[0].Column));
        Assert.Equal(0, summary.SkippedBinaryFiles);
    }

    [Fact]
    public async Task BinaryFiles_AreSkippedAndCounted_IncludingLargeOnesFromTheSniffAlone()
    {
        using var temp = new TempDirectory();
        WriteBytes(temp.Path, "image.png", [0x89, 0x50, 0x4E, 0x47, 0x00, 0x00, 0x00, 0x0D, .. Encoding.ASCII.GetBytes("needle")]);
        byte[] big = new byte[300 * 1024];
        Encoding.ASCII.GetBytes("needle").CopyTo(big, 200_000);
        WriteBytes(temp.Path, "big.bin", big);
        Write(temp.Path, "text.md", "needle");
        var fs = new CountingFileSystem();

        (List<FileSearchResult> files, FindInFilesSummary summary) = await RunAsync(Query(temp.Path, "needle"), new FindInFilesEngine(fs));

        Assert.Equal(["text.md"], files.Select(f => f.RelativePath));
        Assert.Equal(2, summary.SkippedBinaryFiles);
        Assert.Equal(1, fs.Read.Count(p => p.EndsWith("big.bin", StringComparison.Ordinal))); // the 8 KiB sniff only
    }

    [Fact]
    public async Task FilesAboveTheSizeLimit_AreSkippedAndCounted()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "small.md", "needle");
        Write(temp.Path, "large.md", "needle" + new string('x', 2000));
        var fs = new CountingFileSystem();
        var engine = new FindInFilesEngine(fs, new FindInFilesLimits { MaxFileBytes = 1000 });

        (List<FileSearchResult> files, FindInFilesSummary summary) = await RunAsync(Query(temp.Path, "needle"), engine);

        Assert.Equal(["small.md"], files.Select(f => f.RelativePath));
        Assert.Equal(1, summary.SkippedLargeFiles);
        Assert.DoesNotContain(fs.Read, p => p.EndsWith("large.md", StringComparison.Ordinal));
    }

    [Fact]
    public async Task IncludeExcludeAndIgnoreFiles_ApplyToTheSearch()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, ".gitignore", "generated/\n");
        Write(temp.Path, "a.md", "needle");
        Write(temp.Path, "a.txt", "needle");
        Write(temp.Path, "drafts/b.md", "needle");
        Write(temp.Path, "generated/c.md", "needle");
        Write(temp.Path, "node_modules/d.md", "needle");

        (List<FileSearchResult> files, FindInFilesSummary summary) = await RunAsync(Query(temp.Path, "needle") with { Include = "*.md", Exclude = "drafts" });
        (List<FileSearchResult> all, _) = await RunAsync(Query(temp.Path, "needle") with { UseIgnoreFiles = false, ExcludedDirectoryNames = [] });

        Assert.Equal(["a.md"], files.Select(f => f.RelativePath));
        Assert.Equal(1, summary.IgnoredDirectories);
        Assert.Equal(2, summary.ExcludedDirectories); // drafts (glob), node_modules (default name)
        Assert.Equal(["a.md", "a.txt", "drafts/b.md", "generated/c.md", "node_modules/d.md"], all.Select(f => f.RelativePath));
    }

    [Theory]
    [InlineData("(unclosed", true)]
    [InlineData("a{2,1}", true)]
    [InlineData("", false)]
    public async Task InvalidQueries_AreReported_NotThrown(string pattern, bool isRegex)
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md", "x");

        (List<FileSearchResult> files, FindInFilesSummary summary) = await RunAsync(Query(temp.Path, pattern) with { IsRegex = isRegex });

        Assert.Empty(files);
        Assert.Equal(FindInFilesStatus.InvalidQuery, summary.Status);
        Assert.False(string.IsNullOrWhiteSpace(summary.ErrorMessage));
    }

    [Fact]
    public async Task MissingFolder_IsAnInvalidQuery()
    {
        using var temp = new TempDirectory();

        (_, FindInFilesSummary summary) = await RunAsync(Query(Path.Combine(temp.Path, "gone"), "x"));

        Assert.Equal(FindInFilesStatus.InvalidQuery, summary.Status);
        Assert.Contains("does not exist", summary.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CatastrophicRegex_TimesOutInThatFile_AndTheSearchContinues()
    {
        using var temp = new TempDirectory();
        // Nested quantifiers on a long run with no match: exponential backtracking (each attempt far beyond the timeout).
        Write(temp.Path, "evil.txt", "early aaaa match\n" + new string('a', 40) + "!\n");
        Write(temp.Path, "fine.txt", "aaaa\n");
        var engine = new FindInFilesEngine(limits: new FindInFilesLimits { RegexMatchTimeout = TimeSpan.FromMilliseconds(100) });

        (List<FileSearchResult> files, FindInFilesSummary summary) = await RunAsync(Query(temp.Path, "(a+)+$") with { IsRegex = true }, engine);

        Assert.Equal(FindInFilesStatus.Completed, summary.Status);
        Assert.Equal(["evil.txt"], summary.TimedOutFiles);
        Assert.Equal(["fine.txt"], files.Where(f => !f.TimedOut).Select(f => f.RelativePath));
        Assert.Equal(2, summary.FilesSearched);
    }

    [Fact]
    public async Task MatchCap_StopsTheSearch_AndReportsTruncation()
    {
        using var temp = new TempDirectory();
        for (int i = 0; i < 20; i++)
        {
            Write(temp.Path, $"f{i:00}.md", string.Concat(Enumerable.Repeat("hit\n", 10)));
        }

        var engine = new FindInFilesEngine(limits: new FindInFilesLimits { MaxMatches = 25 });
        (List<FileSearchResult> files, FindInFilesSummary summary) = await RunAsync(Query(temp.Path, "hit"), engine);

        Assert.Equal(FindInFilesStatus.Completed, summary.Status);
        Assert.True(summary.Truncated);
        Assert.Equal(25, summary.MatchCount);
        Assert.Equal(25, files.Sum(f => f.Matches.Count));
    }

    [Fact]
    public async Task MatchCap_InOneFile_ReportsTruncation()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md", string.Concat(Enumerable.Repeat("hit ", 50)));
        Write(temp.Path, "b.md", "exactly hit hit\n");

        var engine = new FindInFilesEngine(limits: new FindInFilesLimits { MaxMatches = 10 });
        (List<FileSearchResult> files, FindInFilesSummary summary) = await RunAsync(Query(temp.Path, "hit") with { Include = "a.md" }, engine);
        (_, FindInFilesSummary exact) = await RunAsync(Query(temp.Path, "hit") with { Include = "b.md" }, new FindInFilesEngine(limits: new FindInFilesLimits { MaxMatches = 2 }));

        Assert.True(summary.Truncated);
        Assert.Equal(10, Assert.Single(files).Matches.Count);
        Assert.False(exact.Truncated, "exactly the cap is not truncation");
        Assert.Equal(2, exact.MatchCount);
    }

    [Fact]
    public async Task Streaming_TheFirstResultArrivesBeforeTheSearchEnds()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md", "needle");
        Write(temp.Path, "z.md", "needle");
        using var release = new ManualResetEventSlim();
        var fs = new CountingFileSystem
        {
            BeforeRead = path =>
            {
                if (path.EndsWith("z.md", StringComparison.Ordinal))
                {
                    release.Wait(Timeout);
                }
            },
        };

        using FindInFilesRun run = new FindInFilesEngine(fs).Start(Query(temp.Path, "needle"), TestContext.Current.CancellationToken);
        await using IAsyncEnumerator<FileSearchResult> results = run.Results.GetAsyncEnumerator(TestContext.Current.CancellationToken);

        Assert.True(await results.MoveNextAsync().AsTask().WaitAsync(Timeout, TestContext.Current.CancellationToken));
        Assert.Equal("a.md", results.Current.RelativePath);
        Assert.False(run.Completion.IsCompleted, "z.md is still being read");

        release.Set();
        Assert.True(await results.MoveNextAsync());
        Assert.Equal("z.md", results.Current.RelativePath);
        Assert.False(await results.MoveNextAsync());
        Assert.Equal(2, (await run.Completion).MatchCount);
    }

    [Fact]
    public async Task Cancellation_MidSearch_EndsTheRun_AndReadsNoFurtherFiles()
    {
        using var temp = new TempDirectory();
        for (int i = 0; i < 200; i++)
        {
            Write(temp.Path, $"f{i:000}.md", "needle");
        }

        using var blocked = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var fs = new CountingFileSystem
        {
            BeforeRead = path =>
            {
                if (path.EndsWith("f010.md", StringComparison.Ordinal))
                {
                    blocked.Set();
                    release.Wait(Timeout);
                }
            },
        };
        var engine = new FindInFilesEngine(fs, new FindInFilesLimits { MaxDegreeOfParallelism = 1 });

        FindInFilesRun run = engine.Start(Query(temp.Path, "needle"), TestContext.Current.CancellationToken);
        Assert.True(blocked.Wait(Timeout, TestContext.Current.CancellationToken));
        run.Cancel();
        release.Set();
        FindInFilesSummary summary = await run.Completion.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        var delivered = new List<FileSearchResult>();
        await foreach (FileSearchResult file in run.Results)
        {
            delivered.Add(file);
        }

        Assert.Equal(FindInFilesStatus.Cancelled, summary.Status);
        Assert.InRange(fs.Read.Count, 11, 12); // f000..f010 (one worker); no file after the cancel is read
        Assert.InRange(delivered.Count, 10, 11);
        run.Cancel(); // safe after completion
    }

    [Fact]
    public async Task CallerToken_CancelsTheRun()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md", "needle");
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        FindInFilesRun run = new FindInFilesEngine().Start(Query(temp.Path, "needle"), cts.Token);
        FindInFilesSummary summary = await run.Completion.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        Assert.Equal(FindInFilesStatus.Cancelled, summary.Status);
    }

    [Fact]
    public async Task Session_ANewSearchCancelsTheOldOne()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md", "old new");
        using var release = new ManualResetEventSlim();
        using var firstReadStarted = new ManualResetEventSlim();
        int reads = 0;
        var fs = new CountingFileSystem
        {
            BeforeRead = _ =>
            {
                if (Interlocked.Increment(ref reads) == 1)
                {
                    firstReadStarted.Set();
                    release.Wait(Timeout);
                }
            },
        };
        using var session = new FindInFilesSession(new FindInFilesEngine(fs));

        FindInFilesRun first = session.Start(Query(temp.Path, "old"));
        Assert.True(firstReadStarted.Wait(Timeout, TestContext.Current.CancellationToken));
        FindInFilesRun second = session.Start(Query(temp.Path, "new"));
        release.Set();

        Assert.Equal(FindInFilesStatus.Cancelled, (await first.Completion.WaitAsync(Timeout, TestContext.Current.CancellationToken)).Status);
        FindInFilesSummary summary = await second.Completion.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Assert.Equal(FindInFilesStatus.Completed, summary.Status);
        Assert.Equal(1, summary.MatchCount);
        Assert.Same(second, session.Current);
    }

    [Fact]
    public async Task Start_ReturnsAtOnce_AndNeverRunsOnTheCallersThread()
    {
        using var temp = new TempDirectory();
        Write(temp.Path, "a.md", "needle");
        var threads = new System.Collections.Concurrent.ConcurrentBag<int>();
        using var reading = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var fs = new CountingFileSystem
        {
            BeforeRead = _ =>
            {
                threads.Add(Environment.CurrentManagedThreadId);
                reading.Set();
                release.Wait(Timeout);
            },
        };
        var engine = new FindInFilesEngine(fs);

        // A dedicated (non-pool) caller thread: if any work ran inline on it, its id would show up in the reads.
        FindInFilesRun? run = null;
        int callerThread = 0;
        var caller = new Thread(() =>
        {
            callerThread = Environment.CurrentManagedThreadId;
            run = engine.Start(Query(temp.Path, "needle"), TestContext.Current.CancellationToken);
        });
        caller.Start();
        Assert.True(caller.Join(Timeout), "Start must return while the file read is still held");
        Assert.True(reading.Wait(Timeout, TestContext.Current.CancellationToken));
        Assert.False(run!.Completion.IsCompleted);
        release.Set();
        FindInFilesSummary summary = await run.Completion.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        Assert.Equal(1, summary.MatchCount);
        Assert.NotEmpty(threads);
        Assert.DoesNotContain(callerThread, threads);
        run.Dispose();
    }
}
