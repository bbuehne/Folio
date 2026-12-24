using Folio.Core.Paths;

namespace Folio.Core.Workspace;

/// <summary>
/// The "files to include" / "files to exclude" box of Find in Files (and any other user-typed glob list): comma-separated
/// globs in gitignore wildcard syntax plus <c>{a,b}</c> alternatives, case-insensitive (ADR 0500).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>A glob without '/' (for example <c>*.md</c> or <c>drafts</c>) matches a file or folder name at any depth; a folder that
/// matches covers everything inside it.</item>
/// <item>A glob with '/' (for example <c>docs/*.md</c>, <c>/notes</c>, <c>src/**/test</c>) is matched against the path from the
/// workspace root; a leading <c>/</c> or <c>./</c> is dropped. Again a matching folder covers everything inside it.</item>
/// <item>'\' is read as a path separator, not an escape, because users on Windows type paths with it.</item>
/// </list>
/// </remarks>
public sealed class PathGlobSet
{
    /// <summary>At most this many patterns after <c>{a,b}</c> expansion; the rest are dropped (a typo guard, not a feature limit).</summary>
    public const int MaxPatterns = 256;

    private readonly List<(GlobPattern Pattern, bool Anchored)> _patterns;

    private PathGlobSet(List<(GlobPattern Pattern, bool Anchored)> patterns, IReadOnlyList<string> sources)
    {
        _patterns = patterns;
        Patterns = sources;
    }

    /// <summary>The patterns after splitting, trimming and <c>{a,b}</c> expansion.</summary>
    public IReadOnlyList<string> Patterns { get; }

    /// <summary>True when there are no patterns (an empty box).</summary>
    public bool IsEmpty => _patterns.Count == 0;

    /// <summary>Parses a comma-separated list. Null, empty and whitespace-only input give an empty set. Never throws for content.</summary>
    public static PathGlobSet Parse(string? text)
    {
        List<(GlobPattern, bool)> patterns = [];
        List<string> sources = [];
        foreach (string part in SplitTopLevel(text ?? string.Empty))
        {
            foreach (string expanded in ExpandBraces(part.Trim(), 0))
            {
                if (patterns.Count >= MaxPatterns)
                {
                    break;
                }

                string pattern = PathIdentity.Composed(expanded).Replace('\\', '/');
                if (pattern.StartsWith("./", StringComparison.Ordinal))
                {
                    pattern = pattern[2..];
                }

                pattern = pattern.TrimEnd('/');
                bool anchored = pattern.Contains('/', StringComparison.Ordinal);
                pattern = pattern.TrimStart('/');
                if (pattern.Length == 0)
                {
                    continue;
                }

                patterns.Add((GlobPattern.Compile(pattern), anchored));
                sources.Add(pattern);
            }
        }

        return new PathGlobSet(patterns, sources);
    }

    /// <summary>True when a pattern matches <paramref name="relativePath"/> or one of the folders above it.</summary>
    /// <param name="relativePath">'/'-separated path relative to the workspace root.</param>
    public bool MatchesPathOrAncestor(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        if (_patterns.Count == 0)
        {
            return false;
        }

        string path = PathIdentity.Composed(relativePath).Replace('\\', '/').Trim('/');
        int start = 0;
        while (true)
        {
            int slash = path.IndexOf('/', start);
            int end = slash < 0 ? path.Length : slash;
            string prefix = path[..end];
            string name = path[start..end];
            foreach ((GlobPattern pattern, bool anchored) in _patterns)
            {
                if (pattern.IsMatch(anchored ? prefix : name))
                {
                    return true;
                }
            }

            if (slash < 0)
            {
                return false;
            }

            start = slash + 1;
        }
    }

    /// <summary>Splits on commas that are not inside <c>{...}</c>.</summary>
    private static List<string> SplitTopLevel(string text)
    {
        List<string> parts = [];
        int depth = 0;
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '{':
                    depth++;
                    break;
                case '}' when depth > 0:
                    depth--;
                    break;
                case ',' when depth == 0:
                    parts.Add(text[start..i]);
                    start = i + 1;
                    break;
            }
        }

        parts.Add(text[start..]);
        return parts;
    }

    /// <summary>Expands the first <c>{a,b}</c> group (no nesting inside it), then the rest recursively.</summary>
    private static IEnumerable<string> ExpandBraces(string pattern, int depth)
    {
        int open = pattern.IndexOf('{', StringComparison.Ordinal);
        int close = open < 0 ? -1 : pattern.IndexOf('}', open + 1);
        if (open < 0 || close < 0 || depth > 8 || pattern.AsSpan(open + 1, close - open - 1).Contains('{'))
        {
            yield return pattern;
            yield break;
        }

        string head = pattern[..open];
        string tail = pattern[(close + 1)..];
        foreach (string choice in pattern[(open + 1)..close].Split(','))
        {
            foreach (string expanded in ExpandBraces(head + choice.Trim() + tail, depth + 1))
            {
                yield return expanded;
            }
        }
    }
}
