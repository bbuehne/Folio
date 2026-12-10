namespace Folio.Core.Workspace;

/// <summary>A run of matched characters in the matched text: UTF-16 <see cref="Start"/> and <see cref="Length"/>.</summary>
public readonly record struct MatchRange(int Start, int Length);

/// <summary>The result of a fuzzy match: a score (higher is better) and where the query's characters matched.</summary>
/// <param name="Score">Higher is better. Only comparable between matches of the same query.</param>
/// <param name="Ranges">Matched characters as ascending, non-overlapping, non-adjacent runs (adjacent matches are one run).</param>
public sealed record FuzzyMatch(int Score, IReadOnlyList<MatchRange> Ranges);

/// <summary>The outcome of <see cref="FuzzyMatcher.Rank{T}"/>.</summary>
/// <param name="Hits">The best matches, best first, at most the requested limit.</param>
/// <param name="TotalMatches">How many candidates matched in all (at least <c>Hits.Count</c>).</param>
public sealed record FuzzyRanking(IReadOnlyList<FuzzyHit> Hits, int TotalMatches);

/// <summary>One ranked candidate from <see cref="FuzzyMatcher.Rank{T}"/>.</summary>
/// <param name="Index">Position of the candidate in the input list.</param>
/// <param name="Match">How it matched.</param>
public readonly record struct FuzzyHit(int Index, FuzzyMatch Match);

/// <summary>
/// Fuzzy scoring for Quick Open (SPEC 5.7, ADR 0540). The query's characters must appear in the path in order (a subsequence);
/// among the possible alignments the best-scoring one is chosen by dynamic programming, so the highlight ranges and the score
/// always describe the same alignment. Scoring, from most to least important:
/// <list type="bullet">
/// <item>Characters matched in the file name count more than characters matched in the folders, and a query that matches only
/// inside the file name gets a further bonus, so <c>readme</c> ranks <c>docs/README.md</c> above <c>readme-assets/a/b.md</c>.</item>
/// <item>A match on the first character of a path segment (after <c>/</c>) or of a word (after <c>-</c>, <c>_</c>, <c>.</c>, a space, or
/// a lower-to-upper camelCase step) earns a bonus; every match that directly follows the previous one earns a bonus, so contiguous
/// matches beat scattered ones.</item>
/// <item>Gaps between matches cost a little (more to open than to extend), and characters before the first match cost a little.</item>
/// <item>A file name equal to the query (ignoring case and the extension) ranks first.</item>
/// </list>
/// Case: a lowercase query character matches either case (an exact-case match scores slightly higher); an uppercase query
/// character matches only that uppercase character ("smart case"). Whitespace in the query is ignored and <c>\</c> equals
/// <c>/</c>. The text is expected to use <c>/</c> separators (<see cref="WorkspaceFile.RelativePath"/>).
/// </summary>
public static class FuzzyMatcher
{
    private const int NoScore = int.MinValue / 2;

    private const int MatchBase = 16;
    private const int ConsecutiveBonus = 18;
    private const int SegmentStartBonus = 30;
    private const int WordStartBonus = 20;
    private const int CamelBonus = 18;
    private const int FileNameCharBonus = 8;
    private const int ExactCaseBonus = 2;
    private const int GapOpenPenalty = 5;
    private const int GapExtendPenalty = 1;
    private const int LeadingPenaltyPerChar = 1;
    private const int LeadingPenaltyCap = 8;
    private const int FileNameOnlyBonus = 40;
    private const int FileNameStemEqualsBonus = 200;

    /// <summary>
    /// Matches <paramref name="query"/> against <paramref name="path"/>. Null when the query's characters are not a subsequence
    /// of the path. A blank query matches everything with score 0 and no ranges.
    /// </summary>
    public static FuzzyMatch? Match(string query, string path)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(path);
        string q = NormalizeQuery(query);
        if (q.Length == 0)
        {
            return new FuzzyMatch(0, []);
        }

        return MatchNormalized(q, path);
    }

    /// <summary>The query as <see cref="Match"/> uses it: whitespace removed, <c>\</c> turned into <c>/</c>.</summary>
    public static string NormalizeQuery(string query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var chars = new List<char>(query.Length);
        foreach (char c in query)
        {
            if (!char.IsWhiteSpace(c))
            {
                chars.Add(c == '\\' ? '/' : c);
            }
        }

        return new string([.. chars]);
    }

    /// <summary>
    /// Ranks <paramref name="items"/> against <paramref name="query"/>: matches only, best score first, then the shorter path, then
    /// input order (stable). At most <paramref name="limit"/> hits are returned (the total is in the result). A blank query
    /// returns the first <paramref name="limit"/> items in input order with empty ranges.
    /// </summary>
    /// <exception cref="OperationCanceledException">Cancelled.</exception>
    public static FuzzyRanking Rank<T>(
        IReadOnlyList<T> items,
        Func<T, string> pathOf,
        string query,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(pathOf);
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        string q = NormalizeQuery(query ?? throw new ArgumentNullException(nameof(query)));
        if (q.Length == 0)
        {
            var all = new List<FuzzyHit>(Math.Min(limit, items.Count));
            for (int i = 0; i < items.Count && all.Count < limit; i++)
            {
                all.Add(new FuzzyHit(i, new FuzzyMatch(0, [])));
            }

            return new FuzzyRanking(all, items.Count);
        }

        var hits = new List<(int Index, int Length, FuzzyMatch Match)>();
        for (int i = 0; i < items.Count; i++)
        {
            if ((i & 0xFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            string path = pathOf(items[i]);
            if (MatchNormalized(q, path) is { } match)
            {
                hits.Add((i, path.Length, match));
            }
        }

        hits.Sort(static (a, b) =>
        {
            int byScore = b.Match.Score.CompareTo(a.Match.Score);
            if (byScore != 0)
            {
                return byScore;
            }

            int byLength = a.Length.CompareTo(b.Length);
            return byLength != 0 ? byLength : a.Index.CompareTo(b.Index);
        });
        return new FuzzyRanking([.. hits.Take(limit).Select(h => new FuzzyHit(h.Index, h.Match))], hits.Count);
    }

    private static FuzzyMatch? MatchNormalized(string q, string text)
    {
        int m = q.Length;
        int n = text.Length;
        if (m > n || !IsSubsequence(q, text))
        {
            return null;
        }

        int fileStart = text.LastIndexOf('/') + 1;

        // previous[j]: best score with the current query character matched at text[j]; from[i, j]: where query character i-1
        // matched on that best path (kept for the traceback).
        int[] previous = new int[n];
        int[] current = new int[n];
        int[] from = new int[m * n];

        for (int j = 0; j < n; j++)
        {
            previous[j] = CharMatches(q[0], text[j])
                ? CharScore(q[0], text, j, fileStart) - Math.Min(j * LeadingPenaltyPerChar, LeadingPenaltyCap)
                : NoScore;
        }

        for (int i = 1; i < m; i++)
        {
            Array.Fill(current, NoScore);
            int gapBest = NoScore;
            int gapFrom = -1;
            for (int j = 0; j < n; j++)
            {
                // Best earlier match to jump from with at least one skipped character in between.
                if (gapFrom >= 0)
                {
                    gapBest -= GapExtendPenalty;
                }

                if (j >= 2 && previous[j - 2] > NoScore && previous[j - 2] - GapOpenPenalty > gapBest)
                {
                    gapBest = previous[j - 2] - GapOpenPenalty;
                    gapFrom = j - 2;
                }

                if (!CharMatches(q[i], text[j]))
                {
                    continue;
                }

                int best = NoScore;
                int source = -1;
                if (j >= 1 && previous[j - 1] > NoScore)
                {
                    best = previous[j - 1] + ConsecutiveBonus;
                    source = j - 1;
                }

                if (gapFrom >= 0 && gapBest > best)
                {
                    best = gapBest;
                    source = gapFrom;
                }

                if (source >= 0)
                {
                    current[j] = best + CharScore(q[i], text, j, fileStart);
                    from[(i * n) + j] = source;
                }
            }

            (previous, current) = (current, previous);
        }

        int endJ = -1;
        int total = NoScore;
        for (int j = 0; j < n; j++)
        {
            if (previous[j] > total)
            {
                total = previous[j];
                endJ = j;
            }
        }

        if (endJ < 0)
        {
            return null;
        }

        var positions = new int[m];
        int at = endJ;
        for (int i = m - 1; i >= 0; i--)
        {
            positions[i] = at;
            if (i > 0)
            {
                at = from[(i * n) + at];
            }
        }

        if (positions[0] >= fileStart)
        {
            total += FileNameOnlyBonus;
        }

        if (StemEquals(text, fileStart, q))
        {
            total += FileNameStemEqualsBonus;
        }

        return new FuzzyMatch(total, ToRanges(positions));
    }

    private static int CharScore(char queryChar, string text, int j, int fileStart)
    {
        int score = MatchBase;
        if (queryChar == text[j])
        {
            score += ExactCaseBonus;
        }

        if (j >= fileStart)
        {
            score += FileNameCharBonus;
        }

        if (j == 0 || text[j - 1] == '/')
        {
            score += SegmentStartBonus;
        }
        else
        {
            char before = text[j - 1];
            if (before is '-' or '_' or '.' or ' ')
            {
                score += WordStartBonus;
            }
            else if (char.IsLower(before) && char.IsUpper(text[j]))
            {
                score += CamelBonus;
            }
        }

        return score;
    }

    // Smart case: an uppercase query character needs exactly that character; a lowercase one matches either case.
    private static bool CharMatches(char queryChar, char textChar) =>
        char.IsUpper(queryChar) ? queryChar == textChar : queryChar == char.ToLowerInvariant(textChar);

    private static bool IsSubsequence(string q, string text)
    {
        int next = 0;
        foreach (char c in text)
        {
            if (CharMatches(q[next], c) && ++next == q.Length)
            {
                return true;
            }
        }

        return false;
    }

    private static bool StemEquals(string text, int fileStart, string q)
    {
        ReadOnlySpan<char> name = text.AsSpan(fileStart);
        int dot = name.LastIndexOf('.');
        ReadOnlySpan<char> stem = dot > 0 ? name[..dot] : name;
        if (stem.Length != q.Length)
        {
            return false;
        }

        for (int i = 0; i < q.Length; i++)
        {
            if (!CharMatches(q[i], stem[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static List<MatchRange> ToRanges(int[] positions)
    {
        var ranges = new List<MatchRange>();
        int start = positions[0];
        int length = 1;
        for (int i = 1; i < positions.Length; i++)
        {
            if (positions[i] == positions[i - 1] + 1)
            {
                length++;
            }
            else
            {
                ranges.Add(new MatchRange(start, length));
                start = positions[i];
                length = 1;
            }
        }

        ranges.Add(new MatchRange(start, length));
        return ranges;
    }
}
