using System.Diagnostics;
using Folio.Core.Workspace;
using Xunit;

namespace Folio.Core.Tests.Workspace;

/// <summary>
/// The ignore-file wildcard matcher on patterns the gitignore documentation leaves out (folio-yzu.2, ADR 0500 addendum). The expected
/// values are what <c>git check-ignore --no-index</c> (2.45.1, core.ignorecase=true) answered for the same pattern and path, except the
/// ones under "Folio's own". No pattern throws, and none is slow.
/// </summary>
public sealed class GlobPatternTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(20);

    public static TheoryData<string, string, bool> SameAsGit => new()
    {
        // A range written backwards holds only its first character.
        { "[z-a]*.log", "x.log", false },
        { "[z-a]*.log", "z.log", true },
        { "[z-a]x", "mx", false },
        { "[!z-a]x", "bx", true },
        { "[!z-a]x", "zx", false },
        // '-' first or last is itself.
        { "[!-x]b", "-b", false },
        { "[!-x]b", "xb", false },
        { "[!-x]b", "ab", true },
        { "[!-x]b", "mb", true },
        { "[-x]b", "-b", true },
        { "[-x]b", "xb", true },
        { "[a-]b", "-b", true },
        { "[a-]b", "ab", true },
        { "[a-c-e]x", "-x", true },
        { "[a-c-e]x", "dx", false },
        { "[a-c-e]x", "ex", true },
        // ']' first is itself.
        { "[]a]b", "]b", true },
        { "[]a]b", "ab", true },
        { "[!]a]b", "]b", false },
        { "[!]a]b", "cb", true },
        { "[]-a]b", "^b", true },
        // Escapes in a class.
        { "[\\]]x", "]x", true },
        { "[\\a-\\c]x", "bx", true },
        { "[a-\\c]x", "bx", true },
        { "[a\\-c]x", "-x", true },
        { "[a\\-c]x", "bx", false },
        // Letter case.
        { "[A-C]x", "bx", true },
        { "[a-c]x", "Bx", true },
        { "[!a]x", "Ax", false },
        // Named classes; an unknown one makes the pattern match nothing.
        { "[[:alpha:]]x", "bx", true },
        { "[[:digit:]]x", "bx", false },
        { "[[:digit:]]x", "1x", true },
        { "[[:upper:]]x", "bx", true },
        { "[[:nope:]]x", "nx", false },
        { "[[:alpha]x", "ax", true },
        { "[[a]x", "[x", true },
        // Stars.
        { "***/foo", "a/b/foo", true },
        { "***/foo", "foo", true },
        { "a/***/b", "a/x/y/b", true },
        { "a/***", "a/x/y", true },
        { "**foo", "afoo", true },
        { "a**/b", "axx/b", true },
        { "x/**a", "x/ya", true },
        { "x/**a", "x/y/a", false },
        { "**/a**/b", "ax/y/b", false },
        { "a/**/b/**/c", "a/b/x/b/c", true },
        { "a/**/b/**/c", "a/x/b/y/z/c", true },
        { "a/**/b/**/c", "a/x/b/y/z/d", false },
        { "**/*.min.js", "a/b.min.js", true },
        { "/*a*/b*", "xay/bz", true },
        { "*a*b", "aXbXb", true },
        { "*.a.b", "x.a.a.b", true },
        { "[a-c]*[!0-9]", "a1x", true },
        { "[a-c]*[!0-9]", "a11", false },
        { "x[!/]y", "x/y", false },
        { "/x[.-0]y", "x/y", false },
        // Escapes.
        { "a\\*b", "a*b", true },
        { "a\\*b", "axb", false },
        { "a\\", "a", false },
        { "?", "ab", false },
    };

    [Theory]
    [MemberData(nameof(SameAsGit))]
    public void A_pattern_means_what_it_means_to_git(string pattern, string path, bool expected)
    {
        IgnoreRules rules = IgnoreRules.Empty.Push(GitIgnoreFile.Parse(pattern, string.Empty));
        Assert.Equal(expected, rules.IsIgnored(path, isDirectory: false));
    }

    /// <summary>Folio's own, unchanged: an unclosed bracket is literal, single characters in a class ignore case, other '**' stay in a folder.</summary>
    [Theory]
    [InlineData("[abc", "[abc", true)]
    [InlineData("[[.txt", "[[.txt", true)]
    [InlineData("[A]x", "ax", true)]
    [InlineData("a**/b", "ax/y/b", false)]
    public void What_Folio_reads_differently_stays_as_it_was(string pattern, string path, bool expected) =>
        A_pattern_means_what_it_means_to_git(pattern, path, expected);

    [Fact]
    public void One_unusable_rule_leaves_the_others_working()
    {
        IgnoreRules rules = IgnoreRules.Empty.Push(GitIgnoreFile.Parse("*.tmp\n[z-a]*.log\n[[:nope:]]\n*.bak\n", string.Empty));
        Assert.True(rules.IsIgnored("a.tmp", false));
        Assert.True(rules.IsIgnored("a.bak", false));
        Assert.False(rules.IsIgnored("a.log", false));
        Assert.True(PathGlobSet.Parse("[z-a]*.log, *.md").MatchesPathOrAncestor("docs/a.md"));
    }

    [Theory]
    [InlineData("*a*a*a*a*a*a*a*a*a*a*b", "a", 5_000)]
    [InlineData("**/a/**/a/**/a/**/a/**/a/**/a/**/b", "a/", 5_000)]
    [InlineData("**/*a*a*a*a/*a*a*a*a/**/*a*a*b", "aaaaaaaa/", 2_000)]
    public void Patterns_with_many_stars_do_not_multiply_the_work(string pattern, string unit, int repeat)
    {
        IgnoreRules rules = IgnoreRules.Empty.Push(GitIgnoreFile.Parse(pattern, string.Empty));
        string path = string.Concat(Enumerable.Repeat(unit, repeat)) + "c";
        var clock = Stopwatch.StartNew();
        Assert.False(rules.IsIgnored(path, false));
        Assert.True(clock.Elapsed < Generous, clock.Elapsed.ToString());
    }

    [Theory]
    [InlineData("[")]
    [InlineData("[[:")]
    [InlineData("*")]
    [InlineData("**/")]
    [InlineData("\\")]
    [InlineData("[a-")]
    public void A_very_long_line_is_read_and_matched_in_bounded_time(string unit)
    {
        string line = string.Concat(Enumerable.Repeat(unit, 500_000 / unit.Length));
        var clock = Stopwatch.StartNew();
        foreach (string pattern in new[] { line, line + "]", "[" + line + "]x" })
        {
            IgnoreRules.Empty.Push(GitIgnoreFile.Parse(pattern, string.Empty)).IsIgnored("some/ordinary/path.txt", false);
        }

        Assert.True(clock.Elapsed < Generous, clock.Elapsed.ToString());
    }

    [Fact]
    public void Random_patterns_never_throw_and_agree_with_a_plain_recursive_matcher()
    {
        const string alphabet = "aab/**?";
        var random = new Random(20261221);
        for (int i = 0; i < 100_000; i++)
        {
            string pattern = Make(random.Next(1, 9), alphabet);
            string input = Make(random.Next(1, 10), "aab/");
            Assert.True(Reference(pattern, 0, input, 0) == GlobPattern.Compile(pattern).IsMatch(input), $"'{pattern}' vs '{input}'");
        }

        string Make(int length, string from) => string.Concat(Enumerable.Range(0, length).Select(_ => from[random.Next(from.Length)]));
    }

    /// <summary>The documented rules written the obvious, slow way.</summary>
    private static bool Reference(string p, int i, string s, int j)
    {
        if (i == p.Length)
        {
            return j == s.Length;
        }

        if (p[i] == '*')
        {
            int run = i;
            while (run < p.Length && p[run] == '*')
            {
                run++;
            }

            bool folders = run - i >= 2 && (i == 0 || p[i - 1] == '/') && (run == p.Length || p[run] == '/');
            if (folders && run == p.Length)
            {
                return true;
            }

            if (folders)
            {
                return Reference(p, run + 1, s, j) || Enumerable.Range(j, s.Length - j).Any(k => s[k] == '/' && Reference(p, run + 1, s, k + 1));
            }

            for (int k = j; ; k++)
            {
                if (Reference(p, run, s, k))
                {
                    return true;
                }

                if (k == s.Length || s[k] == '/')
                {
                    return false;
                }
            }
        }

        return j < s.Length && (p[i] == '?' ? s[j] != '/' : p[i] == s[j]) && Reference(p, i + 1, s, j + 1);
    }
}
