namespace Folio.Core.Issues;

/// <summary>The state of an issue, as far as Folio tells states apart.</summary>
public enum IssueState
{
    /// <summary>A state Folio does not know; no state is shown.</summary>
    Other,
    Open,
    InProgress,
    Blocked,
    Deferred,
    Closed,
}

/// <summary>One issue of an <see cref="IssueList"/>. Its texts are untrusted: they are shown as plain text only.</summary>
/// <param name="Id">The id as it is written in documents, for example <c>folio-d64.6</c>.</param>
/// <param name="Title">The title on one line, without control characters.</param>
/// <param name="State">The state.</param>
public sealed record Issue(string Id, string Title, IssueState State)
{
    /// <summary>The source's own word for a state Folio does not know (<see cref="IssueState.Other"/>), or null.</summary>
    public string? StateText { get; init; }
}

/// <summary>
/// The issues of one project, from whatever source (ADR 0880): nothing here knows where they come from.
/// </summary>
public sealed class IssueList
{
    /// <summary>The longest id that is recognised.</summary>
    public const int MaxIdLength = 100;

    /// <summary>The most different ids one document gets marks for.</summary>
    public const int MaxFound = 500;

    /// <summary>The most characters of a document that are searched.</summary>
    public const int MaxTextLength = 10 * 1024 * 1024;

    private readonly Dictionary<string, Issue> _issues;

    /// <param name="issues">The issues; of two with one id the later counts. Those whose id cannot stand in a text are left out.</param>
    /// <param name="asOf">When the list was written.</param>
    public IssueList(IEnumerable<Issue> issues, DateTimeOffset asOf)
    {
        ArgumentNullException.ThrowIfNull(issues);
        _issues = new Dictionary<string, Issue>(StringComparer.Ordinal);
        foreach (Issue issue in issues)
        {
            if (IsId(issue.Id))
            {
                _issues[issue.Id] = issue;
            }
        }

        AsOf = asOf;
    }

    public DateTimeOffset AsOf { get; }

    public int Count => _issues.Count;

    /// <summary>
    /// True for text that can be an issue id: a prefix, a hyphen and a name, with parts after dots (<c>folio-d64.6.3</c>). Only ASCII
    /// letters, digits, <c>_</c>, <c>-</c> and <c>.</c>.
    /// </summary>
    public static bool IsId(string? id) =>
        id is { Length: >= 3 and <= MaxIdLength } && id.IndexOf('-', StringComparison.Ordinal) is > 0 and var hyphen && hyphen < id.Length - 1 && TokenEnd(id, 0) == id.Length;

    /// <summary>
    /// The issues whose ids stand in <paramref name="text"/> as words of their own, in the order they first appear, at most
    /// <see cref="MaxFound"/>. <c>folio-d64.6</c> is not found in <c>folio-d64.61</c>, nor <c>folio-d64</c> in <c>folio-d64.md</c>.
    /// </summary>
    public IReadOnlyList<Issue> FindIn(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var found = new List<Issue>();
        if (_issues.Count == 0)
        {
            return found;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, Issue>.AlternateLookup<ReadOnlySpan<char>> issues = _issues.GetAlternateLookup<ReadOnlySpan<char>>();
        ReadOnlySpan<char> all = text.AsSpan(0, Math.Min(text.Length, MaxTextLength));
        for (int at = 0; at < all.Length && found.Count < MaxFound;)
        {
            int end = TokenEnd(all, at);
            if (end == at)
            {
                at++;
                continue;
            }

            if (end - at <= MaxIdLength && issues.TryGetValue(all[at..end], out Issue? issue) && seen.Add(issue.Id))
            {
                found.Add(issue);
            }

            at = end;
        }

        return found;
    }

    // Words of letters, digits, '_' and '-', joined by single dots; a dot that ends a sentence is not part of one. The page has the same
    // rule (issueMarks.ts).
    private static int TokenEnd(ReadOnlySpan<char> text, int start)
    {
        int at = start;
        while (at < text.Length && (IsWord(text[at]) || (text[at] == '.' && at > start && text[at - 1] != '.' && at + 1 < text.Length && IsWord(text[at + 1]))))
        {
            at++;
        }

        return at;
    }

    private static bool IsWord(char c) => char.IsAsciiLetterOrDigit(c) || c is '_' or '-';
}
