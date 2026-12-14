using System.Text;
using Folio.Core.Documents;
using Folio.Core.Search;
using Folio.Core.Tests.Documents;
using Folio.Core.Text;
using Xunit;

namespace Folio.Core.Tests.Search;

/// <summary>
/// Replace in Files in Core (folio-5al, ADR 0825): planning, the byte-exact write (SPEC 5.3), stale refusal, skipped files,
/// partial failure and Undo. Fixtures are copied to a temp folder first and never written (ADR 0006).
/// </summary>
public sealed class ReplaceInFilesTests
{
    private static readonly string[] EncodingFixtures =
    [
        "utf8-nobom-lf.md", "utf8-nobom-crlf.md", "utf8-bom-lf.md", "utf8-bom-crlf.md",
        "utf16le-bom-lf.md", "utf16le-bom-crlf.md", "utf16be-bom-lf.md", "utf16be-bom-crlf.md",
        "utf16le-bom-no-trailing-newline-crlf.md", "mixed-line-endings.md", "no-trailing-newline-lf.md", "no-trailing-newline-crlf.md",
    ];

    private static ReplacePlanner Planner(string root, string pattern, string replacement, bool regex = false, bool matchCase = false, bool wholeWord = false)
    {
        var query = new FindInFilesQuery { Root = root, Pattern = pattern, IsRegex = regex, MatchCase = matchCase, WholeWord = wholeWord };
        Assert.True(ReplacePlanner.TryCreate(query, replacement, null, out ReplacePlanner? planner, out string? error), error);
        return planner!;
    }

    private static FileReplacePlan Plan(ReplacePlanner planner, string path, string? searchedSha = null) =>
        planner.PlanFile(path, Path.GetFileName(path), searchedSha, TestContext.Current.CancellationToken);

    private static FileReplaceOutcome ApplyAll(FileReplacePlan plan, ReplaceUndoRun? undo = null) =>
        ReplaceInFilesApplier.Apply(plan, plan.Edits, undo);

    /// <summary>An independent oracle: the .NET encoding for the fixture, BOM handled by hand, then string replace, then encode back.</summary>
    private static byte[] Oracle(byte[] original, string find, string replacement, out int[] changedByteRanges)
    {
        (Encoding encoding, int bom) = original switch
        {
            [0xEF, 0xBB, 0xBF, ..] => ((Encoding)new UTF8Encoding(false, true), 3),
            [0xFF, 0xFE, ..] => (new UnicodeEncoding(false, false, true), 2),
            [0xFE, 0xFF, ..] => (new UnicodeEncoding(true, false, true), 2),
            _ => (new UTF8Encoding(false, true), 0),
        };

        string text = encoding.GetString(original, bom, original.Length - bom);
        var ranges = new List<int>();
        int at = 0;
        while ((at = text.IndexOf(find, at, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            int byteStart = bom + encoding.GetByteCount(text.AsSpan(0, at));
            ranges.Add(byteStart);
            ranges.Add(byteStart + encoding.GetByteCount(find));
            at += find.Length;
        }

        changedByteRanges = [.. ranges];
        string replaced = System.Text.RegularExpressions.Regex.Replace(text, System.Text.RegularExpressions.Regex.Escape(find), replacement.Replace("$", "$$", StringComparison.Ordinal), System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return [.. original.AsSpan(0, bom), .. encoding.GetBytes(replaced)];
    }

    [Fact]
    public void EveryEncodingFixture_ChangesOnlyTheMatchedBytes()
    {
        using var temp = new TempDirectory();
        ReplacePlanner planner = Planner(temp.Path, "fox", "cat");
        foreach (string name in EncodingFixtures)
        {
            string path = temp.CopyFixture(TestFiles.Fixture("encoding", name));
            byte[] before = File.ReadAllBytes(path);

            FileReplacePlan plan = Plan(planner, path, ContentHash.Compute(before));
            Assert.True(plan.Status == ReplaceFileStatus.Ready, $"{name}: {plan.Status} {plan.Reason}");
            FileReplaceOutcome outcome = ApplyAll(plan);
            Assert.True(outcome.Result == FileReplaceResult.Replaced, $"{name}: {outcome.Reason}");

            byte[] after = File.ReadAllBytes(path);
            byte[] expected = Oracle(before, "fox", "cat", out int[] ranges);
            Assert.True(expected.AsSpan().SequenceEqual(after), name);

            // Same-length replacement: the file has the same length and every byte that differs lies inside a matched span.
            Assert.Equal(before.Length, after.Length);
            Assert.NotEmpty(ranges);
            for (int i = 0; i < before.Length; i++)
            {
                if (before[i] != after[i])
                {
                    bool inside = false;
                    for (int r = 0; r < ranges.Length; r += 2)
                    {
                        inside |= i >= ranges[r] && i < ranges[r + 1];
                    }

                    Assert.True(inside, $"{name}: byte {i} changed outside a match");
                }
            }
        }
    }

    [Fact]
    public void LongerReplacement_KeepsBomLineEndingsAndTrailingNewlineState()
    {
        using var temp = new TempDirectory();
        ReplacePlanner planner = Planner(temp.Path, "fox", "very quick red fox");
        foreach (string name in EncodingFixtures)
        {
            string path = temp.CopyFixture(TestFiles.Fixture("encoding", name));
            byte[] before = File.ReadAllBytes(path);
            TextDocument original = DocumentCodec.Decode(before, cancellationToken: TestContext.Current.CancellationToken).Document!;

            Assert.Equal(FileReplaceResult.Replaced, ApplyAll(Plan(planner, path)).Result);

            byte[] after = File.ReadAllBytes(path);
            Assert.True(Oracle(before, "fox", "very quick red fox", out _).AsSpan().SequenceEqual(after), name);
            TextDocument changed = DocumentCodec.Decode(after, cancellationToken: TestContext.Current.CancellationToken).Document!;
            Assert.Equal(original.Encoding, changed.Encoding);
            Assert.Equal(original.LineEndingCounts, changed.LineEndingCounts);
            Assert.Equal(original.HasTrailingNewline, changed.HasTrailingNewline);
            Assert.False(changed.IsReadOnly);
        }
    }

    [Fact]
    public void Windows1252_IsWrittenInWindows1252_AndAnUnrepresentableReplacementIsRefused()
    {
        using var temp = new TempDirectory();
        string path = temp.File("legacy.txt");
        byte[] bytes = [.. "caf"u8, 0xE9, .. " fox\r\nna"u8, 0xEF, .. "ve fox"u8]; // "café fox\r\nnaïve fox" in Windows-1252
        File.WriteAllBytes(path, bytes);

        FileReplacePlan refused = Plan(Planner(temp.Path, "fox", "猫"), path);
        Assert.Equal(ReplaceFileStatus.Ready, refused.Status);
        Assert.Equal(TextEncodingKind.Windows1252, refused.Encoding!.Kind);
        FileReplaceOutcome skipped = ApplyAll(refused);
        Assert.Equal(FileReplaceResult.Skipped, skipped.Result);
        Assert.Contains("cannot represent", skipped.Reason, StringComparison.Ordinal);
        Assert.Equal(bytes, File.ReadAllBytes(path));

        Assert.Equal(FileReplaceResult.Replaced, ApplyAll(Plan(Planner(temp.Path, "fox", "éé"), path)).Result);
        Assert.Equal([.. "caf"u8, 0xE9, .. " "u8, 0xE9, 0xE9, .. "\r\nna"u8, 0xEF, .. "ve "u8, 0xE9, 0xE9], File.ReadAllBytes(path));
    }

    [Fact]
    public void UntickedMatches_StayByteForByte()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        File.WriteAllBytes(path, "one fox\r\ntwo fox\nthree fox"u8.ToArray());
        FileReplacePlan plan = Plan(Planner(temp.Path, "fox", "cat"), path);
        Assert.Equal(3, plan.Edits.Count);

        FileReplaceOutcome outcome = ReplaceInFilesApplier.Apply(plan, [plan.Edits[0], plan.Edits[2]], undo: null);

        Assert.Equal(2, outcome.Replacements);
        Assert.Equal("one cat\r\ntwo fox\nthree cat"u8.ToArray(), File.ReadAllBytes(path));
    }

    [Fact]
    public void RegexGroups_AreExpandedPerMatch_AndThePreviewShowsBeforeAndAfter()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        File.WriteAllText(path, "date: 2026-12-14\nand 1999-01-02, $5\n");
        FileReplacePlan plan = Plan(Planner(temp.Path, @"(\d{4})-(\d{2})-(?<day>\d{2})", "${day}.$2.$1 ($$)", regex: true), path);

        Assert.Equal(ReplaceFileStatus.Ready, plan.Status);
        Assert.Equal(["14.12.2026 ($)", "02.01.1999 ($)"], plan.Edits.Select(e => e.Replacement));
        ReplaceEdit first = plan.Edits[0];
        Assert.Equal((1, 7, 1, 17), (first.Line, first.Column, first.EndLine, first.EndColumn));
        Assert.Equal("date: 2026-12-14", first.Preview.Before);
        Assert.Equal("date: 14.12.2026 ($)", first.Preview.After);
        Assert.Equal("2026-12-14", first.Preview.Removed);

        Assert.Equal(FileReplaceResult.Replaced, ApplyAll(plan).Result);
        Assert.Equal("date: 14.12.2026 ($)\nand 02.01.1999 ($), $5\n", File.ReadAllText(path));
    }

    [Fact]
    public void LiteralReplacement_IsNotExpanded_AndCaseAndWholeWordFollowFindInFiles()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        File.WriteAllText(path, "Cat cat category cat.\n");

        FileReplacePlan plan = Plan(Planner(temp.Path, "cat", "$1 dog", matchCase: true, wholeWord: true), path);

        Assert.Equal(2, plan.Edits.Count);
        Assert.Equal(FileReplaceResult.Replaced, ApplyAll(plan).Result);
        Assert.Equal("Cat $1 dog category $1 dog.\n", File.ReadAllText(path));
    }

    [Fact]
    public void Planning_MatchesTheSameSpansAsFindInFiles()
    {
        using var temp = new TempDirectory();
        string text = "^a line\r\nfoo bar foo\rlast foo\n";
        string path = temp.File("a.md");
        File.WriteAllText(path, text);
        var query = new FindInFilesQuery { Root = temp.Path, Pattern = "^foo|foo$", IsRegex = true };

        Assert.True(TextSearcher.TryCreate(query, new FindInFilesLimits(), out TextSearcher? searcher, out _));
        var matches = new List<SearchMatch>();
        searcher!.Search(text, matches, 100, TestContext.Current.CancellationToken);
        Assert.True(ReplacePlanner.TryCreate(query, "X", null, out ReplacePlanner? planner, out _));
        FileReplacePlan plan = planner!.PlanFile(path, "a.md", null, TestContext.Current.CancellationToken);

        Assert.Equal(
            matches.Select(m => (m.Line, m.Column, m.EndLine, m.EndColumn)),
            plan.Edits.Select(e => (e.Line, e.Column, e.EndLine, e.EndColumn)));
    }

    [Fact]
    public void FileChangedAfterTheSearch_IsChangedSinceSearch()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        File.WriteAllText(path, "fox\n");
        string searched = ContentHash.Compute(File.ReadAllBytes(path));
        File.WriteAllText(path, "fox fox\n"); // an agent rewrote it after the search

        FileReplacePlan plan = Plan(Planner(temp.Path, "fox", "cat"), path, searched);

        Assert.Equal(ReplaceFileStatus.ChangedSinceSearch, plan.Status);
        Assert.Empty(plan.Edits);
        Assert.Equal(FileReplaceResult.Skipped, ApplyAll(plan).Result);
        Assert.Equal("fox fox\n", File.ReadAllText(path));
    }

    [Fact]
    public void FileChangedBetweenPlanAndApply_IsRefused_AndKeepsTheAgentsBytes()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        File.WriteAllText(path, "fox\n");
        FileReplacePlan plan = Plan(Planner(temp.Path, "fox", "cat"), path);

        byte[] agent = "fox, rewritten by an agent\n"u8.ToArray();
        File.WriteAllBytes(path, agent);
        FileReplaceOutcome outcome = ApplyAll(plan);

        Assert.Equal(FileReplaceResult.Skipped, outcome.Result);
        Assert.Equal(ReplacePlanner.ChangedSinceSearchReason, outcome.Reason);
        Assert.Equal(agent, File.ReadAllBytes(path));
    }

    [Fact]
    public void SameBytesButANewTimestamp_IsRefusedToo()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        File.WriteAllText(path, "fox\n");
        FileReplacePlan plan = Plan(Planner(temp.Path, "fox", "cat"), path);

        File.SetLastWriteTimeUtc(path, plan.Fingerprint!.LastWriteTimeUtc.AddSeconds(5)); // rewritten with the same content

        Assert.Equal(FileReplaceResult.Skipped, ApplyAll(plan).Result);
        Assert.Equal("fox\n", File.ReadAllText(path));
    }

    [Fact]
    public void ReadOnlyFile_IsSkipped_WhetherSetBeforePlanningOrBeforeApplying()
    {
        using var temp = new TempDirectory();
        string early = temp.File("early.md");
        string late = temp.File("late.md");
        File.WriteAllText(early, "fox\n");
        File.WriteAllText(late, "fox\n");
        File.SetAttributes(early, FileAttributes.ReadOnly);
        ReplacePlanner planner = Planner(temp.Path, "fox", "cat");

        FileReplacePlan earlyPlan = Plan(planner, early);
        Assert.Equal(ReplaceFileStatus.ReadOnlyFile, earlyPlan.Status);

        FileReplacePlan latePlan = Plan(planner, late);
        Assert.Equal(ReplaceFileStatus.Ready, latePlan.Status);
        DateTime stamp = File.GetLastWriteTimeUtc(late);
        File.SetAttributes(late, FileAttributes.ReadOnly);
        File.SetLastWriteTimeUtc(late, stamp);
        FileReplaceOutcome outcome = ApplyAll(latePlan);

        Assert.Equal(FileReplaceResult.Skipped, outcome.Result);
        Assert.Equal(ReplacePlanner.ReadOnlyReasonText, outcome.Reason);
        Assert.Equal("fox\n", File.ReadAllText(early));
        Assert.Equal("fox\n", File.ReadAllText(late));
        Assert.True(File.GetAttributes(late).HasFlag(FileAttributes.ReadOnly)); // never cleared (ADR 0180)
    }

    [Fact]
    public void NotRoundTrippableBinaryAndTooLargeFiles_AreNotPlanned()
    {
        using var temp = new TempDirectory();
        string lossy = temp.File("lossy.md");
        File.WriteAllBytes(lossy, [.. "fox "u8, 0xC3, 0xA9, 0xFF, .. " fox"u8]); // valid UTF-8 next to an invalid byte (ADR 0016)
        string binary = temp.File("bin.dat");
        File.WriteAllBytes(binary, [.. "fox"u8, 0, 1, 2, 3, 0, 0, 0, 0, 0x89, 0x50]);
        string large = temp.File("large.md");
        File.WriteAllText(large, "fox " + new string('x', 2000));
        var query = new FindInFilesQuery { Root = temp.Path, Pattern = "fox" };
        Assert.True(ReplacePlanner.TryCreate(query, "cat", new FindInFilesLimits { MaxFileBytes = 1000 }, out ReplacePlanner? planner, out _));

        Assert.Equal(ReplaceFileStatus.NotRoundTrippable, Plan(planner!, lossy).Status);
        Assert.Equal(ReplaceFileStatus.Binary, Plan(planner!, binary).Status);
        Assert.Equal(ReplaceFileStatus.TooLarge, Plan(planner!, large).Status);
    }

    [Fact]
    public void MissingFile_IsUnreadable()
    {
        using var temp = new TempDirectory();
        FileReplacePlan plan = Plan(Planner(temp.Path, "fox", "cat"), temp.File("gone.md"));
        Assert.Equal(ReplaceFileStatus.Unreadable, plan.Status);
        Assert.Equal("No longer exists.", plan.Reason);
    }

    [Fact]
    public void OneFilesFailure_DoesNotStopTheOthers()
    {
        using var temp = new TempDirectory();
        string first = temp.File("1.md");
        string locked = temp.File("2.md");
        string third = temp.File("3.md");
        foreach (string path in new[] { first, locked, third })
        {
            File.WriteAllText(path, "fox\n");
        }

        ReplacePlanner planner = Planner(temp.Path, "fox", "cat");
        FileReplacePlan[] plans = [Plan(planner, first), Plan(planner, locked), Plan(planner, third)];
        var outcomes = new List<FileReplaceOutcome>();
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None)) // another program holds it exclusively
        {
            foreach (FileReplacePlan plan in plans)
            {
                outcomes.Add(ApplyAll(plan));
            }
        }

        Assert.Equal(FileReplaceResult.Replaced, outcomes[0].Result);
        Assert.Equal(FileReplaceResult.Failed, outcomes[1].Result);
        Assert.NotNull(outcomes[1].Reason);
        Assert.Equal(FileReplaceResult.Replaced, outcomes[2].Result);
        Assert.Equal("cat\n", File.ReadAllText(first));
        Assert.Equal("fox\n", File.ReadAllText(locked));
        Assert.Equal("cat\n", File.ReadAllText(third));
        Assert.Equal(["1.md", "2.md", "3.md"], temp.Entries()); // no temp or backup files left
    }

    [Fact]
    public void Undo_RestoresTheExactOriginalBytes_AndRefusesAFileChangedSince()
    {
        using var temp = new TempDirectory();
        using var store = new ReplaceUndoStore(Path.Combine(temp.Path, "cache"));
        string kept = temp.CopyFixture(TestFiles.Fixture("encoding", "utf16le-bom-crlf.md"));
        string changed = temp.CopyFixture(TestFiles.Fixture("encoding", "mixed-line-endings.md"));
        byte[] keptOriginal = File.ReadAllBytes(kept);
        ReplacePlanner planner = Planner(temp.Path, "fox", "wolf");
        ReplaceUndoRun run = store.BeginRun();

        Assert.Equal(FileReplaceResult.Replaced, ApplyAll(Plan(planner, kept), run).Result);
        Assert.Equal(FileReplaceResult.Replaced, ApplyAll(Plan(planner, changed), run).Result);
        Assert.True(run.CanUndo);
        Assert.Equal([kept, changed], run.Files);
        byte[] agent = "an agent wrote this after the replace\n"u8.ToArray();
        File.WriteAllBytes(changed, agent);

        IReadOnlyList<UndoFileOutcome> outcomes = run.Undo();

        Assert.Equal(UndoFileResult.Restored, outcomes.Single(o => o.FullPath == kept).Result);
        Assert.Equal(UndoFileResult.ChangedSince, outcomes.Single(o => o.FullPath == changed).Result);
        Assert.Equal(keptOriginal, File.ReadAllBytes(kept));
        Assert.Equal(agent, File.ReadAllBytes(changed));
        Assert.False(run.CanUndo);
        Assert.False(Directory.Exists(run.Folder)); // the copies are gone once used
        Assert.Empty(run.Undo());
    }

    [Fact]
    public void Undo_KeepsOnlyFilesThatWereWritten()
    {
        using var temp = new TempDirectory();
        using var store = new ReplaceUndoStore(Path.Combine(temp.Path, "cache"));
        string path = temp.File("a.md");
        File.WriteAllText(path, "fox\n");
        FileReplacePlan plan = Plan(Planner(temp.Path, "fox", "cat"), path);
        File.WriteAllText(path, "fox!\n"); // stale: not written, so nothing to undo
        ReplaceUndoRun run = store.BeginRun();

        Assert.Equal(FileReplaceResult.Skipped, ApplyAll(plan, run).Result);

        Assert.False(run.CanUndo);
        Assert.Empty(run.Files);
        Assert.Empty(Directory.Exists(run.Folder) ? Directory.GetFiles(run.Folder) : []);
    }

    [Fact]
    public void DisposingTheStore_DeletesTheCopies_AndANewStoreRemovesLeftoversOfDeadProcesses()
    {
        using var temp = new TempDirectory();
        string cache = Path.Combine(temp.Path, "cache");
        string path = temp.File("a.md");
        File.WriteAllText(path, "fox\n");
        string runFolder;
        using (var store = new ReplaceUndoStore(cache))
        {
            ReplaceUndoRun run = store.BeginRun();
            Assert.Equal(FileReplaceResult.Replaced, ApplyAll(Plan(Planner(temp.Path, "fox", "cat"), path), run).Result);
            runFolder = run.Folder;
            Assert.True(Directory.Exists(runFolder));
        }

        Assert.False(Directory.Exists(runFolder));

        string dead = Path.Combine(cache, "2147483646-0123456789abcdef");
        Directory.CreateDirectory(dead);
        File.WriteAllText(Path.Combine(dead, "0.original"), "old");
        string mine = Path.Combine(cache, $"{Environment.ProcessId}-fedcba9876543210");
        Directory.CreateDirectory(mine);
        using (new ReplaceUndoStore(cache))
        {
            Assert.False(Directory.Exists(dead));
            Assert.True(Directory.Exists(mine)); // a running Folio's copies are never touched
        }
    }

    [Fact]
    public void TryApplyToDocument_AppliesTheTickedEditsAsOneBatch()
    {
        TextDocument document = TextDocument.Create("fox one\r\nfox two\r\n", DocumentEncoding.Utf8, LineEnding.CrLf);
        Assert.True(ReplacePlanner.TryCreate(new FindInFilesQuery { Root = "C:\\", Pattern = "fox" }, "cat", null, out ReplacePlanner? planner, out _));
        IReadOnlyList<ReplaceEdit> edits = planner!.PlanText(document.Text, out ReplaceFileStatus status, TestContext.Current.CancellationToken);
        Assert.Equal(ReplaceFileStatus.Ready, status);

        Assert.True(ReplacePlanner.TryApplyToDocument(document, [edits[1]], out TextDocument? result, out string? reason), reason);

        Assert.Equal("fox one\r\ncat two\r\n", result!.Text);
        Assert.Equal(document.Encoding, result.Encoding);
    }

    [Fact]
    public void TryApplyToDocument_RefusesAReadOnlyDocument_AndAMatchInsideALineBreak()
    {
        Assert.True(ReplacePlanner.TryCreate(new FindInFilesQuery { Root = "C:\\", Pattern = "a\\r", IsRegex = true }, "b", null, out ReplacePlanner? planner, out _));
        TextDocument document = TextDocument.Create("a\r\nb", DocumentEncoding.Utf8, LineEnding.CrLf);
        IReadOnlyList<ReplaceEdit> edits = planner!.PlanText(document.Text, out _, TestContext.Current.CancellationToken);
        Assert.Single(edits);

        Assert.False(ReplacePlanner.TryApplyToDocument(document, edits, out _, out string? reason));
        Assert.Contains("line break", reason, StringComparison.Ordinal);

        TextDocument readOnly = DocumentCodec.Decode([.. "a "u8, 0xC3, 0xA9, 0xFF], cancellationToken: TestContext.Current.CancellationToken).Document!;
        Assert.True(readOnly.IsReadOnly);
        Assert.False(ReplacePlanner.TryApplyToDocument(readOnly, [], out _, out _));
    }

    [Fact]
    public void RegexTimeout_PlansNothingForTheFile()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        File.WriteAllText(path, new string('a', 5000) + "!");
        var query = new FindInFilesQuery { Root = temp.Path, Pattern = "(a+)+b", IsRegex = true };
        Assert.True(ReplacePlanner.TryCreate(query, "x", new FindInFilesLimits { RegexMatchTimeout = TimeSpan.FromMilliseconds(1) }, out ReplacePlanner? planner, out _));

        FileReplacePlan plan = Plan(planner!, path);

        Assert.Equal(ReplaceFileStatus.TimedOut, plan.Status);
        Assert.Empty(plan.Edits);
    }

    [Fact]
    public void InvalidRegex_IsReportedLikeFindInFiles()
    {
        var query = new FindInFilesQuery { Root = "C:\\", Pattern = "(", IsRegex = true };
        Assert.False(ReplacePlanner.TryCreate(query, "x", null, out _, out string? error));
        Assert.StartsWith("The regular expression is not valid", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchResults_CarryTheHashOfTheBytesSearched()
    {
        using var temp = new TempDirectory();
        string path = temp.File("a.md");
        File.WriteAllText(path, "fox\n");
        using FindInFilesRun run = new FindInFilesEngine().Start(new FindInFilesQuery { Root = temp.Path, Pattern = "fox" }, TestContext.Current.CancellationToken);
        List<FileSearchResult> results = [];
        await foreach (FileSearchResult result in run.Results.WithCancellation(TestContext.Current.CancellationToken))
        {
            results.Add(result);
        }

        Assert.Equal(ContentHash.Compute(File.ReadAllBytes(path)), Assert.Single(results).ContentSha256);
    }
}
