using Folio.Core.Workspace;
using Xunit;

namespace Folio.Core.Tests.Workspace;

/// <summary>Quick Open's fuzzy scoring (ADR 0540): what matches, what ranks first, and where the highlight goes.</summary>
public sealed class FuzzyMatcherTests
{
    private static int Score(string query, string path) =>
        FuzzyMatcher.Match(query, path)?.Score ?? throw new Xunit.Sdk.XunitException($"'{query}' should match '{path}'");

    private static string Highlighted(string query, string path)
    {
        FuzzyMatch match = FuzzyMatcher.Match(query, path) ?? throw new Xunit.Sdk.XunitException($"'{query}' should match '{path}'");
        return string.Concat(match.Ranges.Select(r => path.Substring(r.Start, r.Length) + "|"));
    }

    private static List<string> Ranked(string query, params string[] paths) =>
        [.. FuzzyMatcher.Rank(paths, p => p, query, 100, TestContext.Current.CancellationToken).Hits.Select(h => paths[h.Index])];

    [Fact]
    public void A_query_must_be_a_subsequence_of_the_path()
    {
        Assert.Null(FuzzyMatcher.Match("xyz", "docs/readme.md"));
        Assert.Null(FuzzyMatcher.Match("mdr", "docs/readme.md")); // letters in the wrong order
        Assert.Null(FuzzyMatcher.Match("readmee", "docs/readme.md")); // more of a letter than the path has
        Assert.Null(FuzzyMatcher.Match("longer than the path", "a.md"));
        Assert.NotNull(FuzzyMatcher.Match("drm", "docs/readme.md"));
    }

    [Fact]
    public void A_blank_query_matches_everything_with_no_highlight()
    {
        FuzzyMatch match = FuzzyMatcher.Match("  ", "a/b.md")!;

        Assert.Equal(0, match.Score);
        Assert.Empty(match.Ranges);
    }

    [Fact]
    public void Contiguous_matches_beat_scattered_ones()
    {
        Assert.True(Score("read", "docs/read.md") > Score("read", "docs/rxexaxd.md"));
        Assert.Equal(["a/readme.md", "a/r-e-a-d.md"], Ranked("read", "a/r-e-a-d.md", "a/readme.md"));
    }

    [Fact]
    public void Word_start_and_path_separator_matches_beat_matches_in_the_middle_of_a_word()
    {
        Assert.True(Score("fb", "src/foo-bar.ts") > Score("fb", "src/xfxbx.ts"));
        Assert.True(Score("fb", "src/foo_bar.ts") > Score("fb", "src/xfxbx.ts"));
        Assert.True(Score("fb", "src/fooBar.ts") > Score("fb", "src/xfxbx.ts")); // camelCase step
        Assert.True(Score("db", "docs/build.md") > Score("db", "xdoxbuild.md")); // folder start then file start beats the middle of one word
        Assert.True(Score("m", "src/main.cs") > Score("m", "src/xmain.cs")); // after '/' beats mid-word
    }

    [Fact]
    public void A_match_in_the_file_name_beats_the_same_match_in_a_folder()
    {
        Assert.Equal(
            ["docs/README.md", "readme-assets/a/b.md"],
            Ranked("readme", "readme-assets/a/b.md", "docs/README.md"));
        Assert.True(Score("util", "src/util.cs") > Score("util", "util/src.cs"));
    }

    [Fact]
    public void A_file_name_equal_to_the_query_ranks_first_whatever_the_extension()
    {
        Assert.Equal(
            ["x/main.cs", "main/helper-main-thing.cs", "src/domain.cs"],
            Ranked("main", "src/domain.cs", "main/helper-main-thing.cs", "x/main.cs"));
    }

    [Fact]
    public void Lowercase_queries_ignore_case_and_uppercase_queries_are_case_sensitive()
    {
        Assert.NotNull(FuzzyMatcher.Match("readme", "docs/README.md"));
        Assert.NotNull(FuzzyMatcher.Match("README", "docs/README.md"));
        Assert.Null(FuzzyMatcher.Match("README", "docs/readme.md")); // an uppercase letter in the query asks for uppercase
        Assert.NotNull(FuzzyMatcher.Match("Readme", "docs/Readme.md"));
        Assert.Null(FuzzyMatcher.Match("Readme", "docs/readme.md"));
        Assert.True(Score("readme", "docs/readme.md") > Score("readme", "docs/README.md")); // exact case is a small bonus
    }

    [Fact]
    public void Backslashes_and_spaces_in_the_query_are_forgiven()
    {
        Assert.Equal("docs/guide|", Highlighted("docs\\guide", "docs/guide.md"));
        Assert.Equal("docs/guide|", Highlighted("docs/ guide", "docs/guide.md"));
        Assert.Equal("docs/guide|", Highlighted(" docs/guide ", "docs/guide.md"));
    }

    [Fact]
    public void Highlight_ranges_cover_exactly_the_matched_characters_and_merge_adjacent_ones()
    {
        FuzzyMatch match = FuzzyMatcher.Match("readme", "docs/readme.md")!;
        Assert.Equal([new MatchRange(5, 6)], match.Ranges);

        Assert.Equal("d|r|", Highlighted("dr", "docs/readme.md")); // 'd' of docs, 'r' at the start of the file name
        Assert.Equal("src/mai|", Highlighted("src/mai", "src/main.cs")); // a separator in the query matches the separator
    }

    [Fact]
    public void The_highlight_is_the_alignment_that_scored_best_not_the_first_one_found()
    {
        // 'ab' occurs early in the folder name "abc" but contiguously, at a word start, in the file name: the file wins.
        FuzzyMatch match = FuzzyMatcher.Match("ab", "a-long-folder-b/ab.txt")!;

        Assert.Equal([new MatchRange(16, 2)], match.Ranges);
    }

    [Fact]
    public void Ranges_are_ascending_inside_the_text_and_never_overlap()
    {
        string[] paths = ["src/Folio.Core/Workspace/FuzzyMatcher.cs", "tests/a/b/c.md", "x.md", "a/b/c/d/e/f/g.txt"];
        foreach (string query in new[] { "fz", "src", "tcm", "a/b", "e" })
        {
            foreach (string path in paths)
            {
                if (FuzzyMatcher.Match(query, path) is not { } match)
                {
                    continue;
                }

                int end = -1;
                int matched = 0;
                foreach (MatchRange range in match.Ranges)
                {
                    Assert.True(range.Start > end, $"{query} in {path}: ranges must ascend without touching");
                    Assert.True(range.Length > 0 && range.Start + range.Length <= path.Length);
                    end = range.Start + range.Length;
                    matched += range.Length;
                }

                Assert.Equal(FuzzyMatcher.NormalizeQuery(query).Length, matched); // every query character is highlighted once
            }
        }
    }

    [Fact]
    public void Equal_scores_keep_input_order_after_preferring_the_shorter_path()
    {
        // Identical names in different folders score the same; the shorter path comes first, then the earlier one.
        List<string> ranked = Ranked("a.md", "x1/a.md", "x2/a.md", "a.md", "x3/a.md");

        Assert.Equal(["a.md", "x1/a.md", "x2/a.md", "x3/a.md"], ranked);
    }

    [Fact]
    public void Rank_reports_the_total_and_limits_the_hits_and_a_blank_query_keeps_input_order()
    {
        string[] paths = [.. Enumerable.Range(0, 50).Select(i => $"f/file{i:D2}.md"), "other.txt"];

        FuzzyRanking ranking = FuzzyMatcher.Rank(paths, p => p, "file", 10, TestContext.Current.CancellationToken);
        FuzzyRanking blank = FuzzyMatcher.Rank(paths, p => p, "", 3, TestContext.Current.CancellationToken);

        Assert.Equal(10, ranking.Hits.Count);
        Assert.Equal(50, ranking.TotalMatches);
        Assert.Equal([0, 1, 2], blank.Hits.Select(h => h.Index));
        Assert.Equal(51, blank.TotalMatches);
    }

    [Fact]
    public void Rank_can_be_cancelled()
    {
        string[] paths = [.. Enumerable.Range(0, 5000).Select(i => $"folder/file{i}.md")];
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => FuzzyMatcher.Rank(paths, p => p, "fl", 10, cts.Token));
    }
}
