namespace Folio.Core.Workspace;

/// <summary>
/// The rules of one ignore file (<c>.gitignore</c> or <c>.git/info/exclude</c>), parsed per the gitignore documentation
/// (https://git-scm.com/docs/gitignore, "PATTERN FORMAT"). What is and is not supported is in ADR 0500.
/// </summary>
public sealed class GitIgnoreFile
{
    private readonly IReadOnlyList<IgnoreRule> _rules;

    private GitIgnoreFile(string baseDirectory, IReadOnlyList<IgnoreRule> rules)
    {
        BaseDirectory = baseDirectory;
        _rules = rules;
    }

    /// <summary>
    /// The folder the file applies to, '/'-separated and relative to the root of the <see cref="IgnoreRules"/> it is pushed
    /// onto; empty for that root.
    /// </summary>
    public string BaseDirectory { get; }

    /// <summary>Number of rules (patterns) read; comments and blank lines are not rules.</summary>
    public int RuleCount => _rules.Count;

    /// <summary>Parses the text of an ignore file. Never throws for any content; lines that make no pattern are skipped.</summary>
    /// <param name="content">The file's text (any line endings).</param>
    /// <param name="baseDirectory">See <see cref="BaseDirectory"/>; '\' is accepted and turned into '/'.</param>
    public static GitIgnoreFile Parse(string content, string baseDirectory)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(baseDirectory);
        List<IgnoreRule> rules = [];
        foreach (string rawLine in content.Split('\n'))
        {
            if (TryParseLine(rawLine, out IgnoreRule? rule))
            {
                rules.Add(rule!);
            }
        }

        return new GitIgnoreFile(NormalizeDirectory(baseDirectory), rules);
    }

    /// <summary>
    /// The decision of this file alone for <paramref name="pathFromBase"/> (relative to <see cref="BaseDirectory"/>): the last
    /// matching rule wins. Null when no rule matches.
    /// </summary>
    internal bool? Decide(string pathFromBase, string name, bool isDirectory)
    {
        for (int i = _rules.Count - 1; i >= 0; i--)
        {
            IgnoreRule rule = _rules[i];
            if (rule.Matches(pathFromBase, name, isDirectory))
            {
                return !rule.Negate;
            }
        }

        return null;
    }

    internal static string NormalizeDirectory(string directory) => directory.Replace('\\', '/').Trim('/');

    private static bool TryParseLine(string rawLine, out IgnoreRule? rule)
    {
        rule = null;
        string line = rawLine.EndsWith('\r') ? rawLine[..^1] : rawLine;

        // "A blank line matches no files"; "A line starting with # serves as a comment" (use "\#" for a literal '#').
        if (line.Length == 0 || line[0] == '#')
        {
            return false;
        }

        // "Trailing spaces are ignored unless they are quoted with backslash."
        int end = line.Length;
        while (end > 0 && line[end - 1] == ' ' && !IsEscaped(line, end - 1))
        {
            end--;
        }

        line = line[..end];

        // "An optional prefix "!" which negates the pattern" (use "\!" for a literal leading '!').
        bool negate = false;
        if (line.StartsWith('!'))
        {
            negate = true;
            line = line[1..];
        }

        // "If there is a separator at the end of the pattern then the pattern will only match directories."
        bool directoryOnly = false;
        if (line.EndsWith('/') && !IsEscaped(line, line.Length - 1))
        {
            directoryOnly = true;
            line = line.TrimEnd('/');
        }

        if (line.Length == 0)
        {
            return false;
        }

        // "If there is a separator at the beginning or middle (or both) of the pattern, then the pattern is relative to the
        // directory level of the particular .gitignore file itself. Otherwise the pattern may also match at any level below."
        bool anchored = line.Contains('/', StringComparison.Ordinal);
        if (line.StartsWith('/'))
        {
            line = line.TrimStart('/');
        }

        if (line.Length == 0)
        {
            return false;
        }

        rule = new IgnoreRule(GlobPattern.Compile(line), negate, directoryOnly, anchored);
        return true;
    }

    private static bool IsEscaped(string text, int index)
    {
        int backslashes = 0;
        for (int i = index - 1; i >= 0 && text[i] == '\\'; i--)
        {
            backslashes++;
        }

        return backslashes % 2 == 1;
    }

    private sealed record IgnoreRule(GlobPattern Pattern, bool Negate, bool DirectoryOnly, bool Anchored)
    {
        public bool Matches(string pathFromBase, string name, bool isDirectory)
        {
            if (DirectoryOnly && !isDirectory)
            {
                return false;
            }

            return Pattern.IsMatch(Anchored ? pathFromBase : name);
        }
    }
}
