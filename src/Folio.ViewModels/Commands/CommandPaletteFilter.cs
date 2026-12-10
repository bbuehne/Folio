namespace Folio.ViewModels.Commands;

/// <summary>
/// Ranks commands against what the user typed in the palette (ADR 0165). Matching is case-insensitive and
/// ordinal, and every whitespace-separated word of the query must match. A word matches in this order of
/// preference: the start of the display name, the start of a word in it, anywhere inside it, a subsequence of
/// its letters ("svas" finds "Save As..."), then the same tests against "category name", and last the id
/// ("file.save"). Earlier kinds score higher, so the exact things people type come first and sloppy
/// abbreviations still find something. The score is a plain integer; the caller keeps registry order for ties.
/// </summary>
public static class CommandPaletteFilter
{
    private const int NamePrefix = 1000;
    private const int NameWordStart = 800;
    private const int NameSubstring = 600;
    private const int NameSubsequence = 300;
    private const int CategoryPenalty = 150;
    private const int IdSubstring = 100;

    /// <summary>
    /// The score of a command with the given names for <paramref name="query"/>, or null when it does not match.
    /// A blank query matches everything with score 0.
    /// </summary>
    public static int? Score(string query, string displayName, string category, string id)
    {
        ArgumentNullException.ThrowIfNull(displayName);
        ArgumentNullException.ThrowIfNull(category);
        ArgumentNullException.ThrowIfNull(id);
        if (string.IsNullOrWhiteSpace(query))
        {
            return 0;
        }

        string combined = category + " " + displayName;
        int total = 0;
        foreach (string word in query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            int? best = ScoreIn(word, displayName);
            if (ScoreIn(word, combined) is { } inCombined && (best is null || inCombined - CategoryPenalty > best))
            {
                best = inCombined - CategoryPenalty;
            }

            if (best is null && id.Contains(word, StringComparison.OrdinalIgnoreCase))
            {
                best = IdSubstring;
            }

            if (best is not { } wordScore)
            {
                return null;
            }

            total += wordScore;
        }

        return total;
    }

    /// <summary>Filters and orders <paramref name="commands"/> for <paramref name="query"/>: best score first, input order for ties.</summary>
    public static IReadOnlyList<FolioCommand> Filter(string query, IEnumerable<FolioCommand> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        return
        [
            .. commands
                .Select((command, index) => (command, index, score: Score(query, command.DisplayName, command.Category, command.Id)))
                .Where(x => x.score is not null)
                .OrderByDescending(x => x.score)
                .ThenBy(x => x.index)
                .Select(x => x.command),
        ];
    }

    private static int? ScoreIn(string word, string text)
    {
        if (text.StartsWith(word, StringComparison.OrdinalIgnoreCase))
        {
            return NamePrefix;
        }

        for (int i = 1; i + word.Length <= text.Length; i++)
        {
            if (!char.IsLetterOrDigit(text[i - 1]) && string.Compare(text, i, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) == 0)
            {
                return NameWordStart;
            }
        }

        int at = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
        if (at >= 0)
        {
            return NameSubstring - Math.Min(at, 100);
        }

        return IsSubsequence(word, text) ? NameSubsequence : null;
    }

    private static bool IsSubsequence(string word, string text)
    {
        int next = 0;
        foreach (char c in text)
        {
            if (next < word.Length && char.ToUpperInvariant(c) == char.ToUpperInvariant(word[next]))
            {
                next++;
            }
        }

        return next == word.Length;
    }
}
