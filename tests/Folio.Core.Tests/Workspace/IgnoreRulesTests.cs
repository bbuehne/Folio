using Folio.Core.Workspace;
using Xunit;

namespace Folio.Core.Tests.Workspace;

/// <summary>
/// gitignore semantics, case by case, written from the gitignore documentation (https://git-scm.com/docs/gitignore, sections
/// "PATTERN FORMAT", "NOTES" and "EXAMPLES"; git 2.47). ADR 0500 lists what is supported.
/// </summary>
public sealed class IgnoreRulesTests
{
    /// <summary>(.gitignore text at the root, path, is a folder, expected ignored, the documentation's words or the rule tested).</summary>
    public static TheoryData<string, string, bool, bool, string> RootCases => new()
    {
        // "A blank line matches no files" / "A line starting with # serves as a comment."
        { "\n\n", "anything", false, false, "blank lines" },
        { "#file", "#file", false, false, "comment" },
        // "Put a backslash ("\") in front of the first hash for patterns that begin with a hash."
        { "\\#file", "#file", false, true, "escaped hash" },
        // "Trailing spaces are ignored unless they are quoted with backslash."
        { "trailing   ", "trailing", false, true, "trailing spaces dropped" },
        { "space\\ ", "space ", false, true, "escaped trailing space kept" },
        { "space\\ ", "space", false, false, "escaped trailing space is part of the name" },
        // "An optional prefix "!" which negates the pattern; any matching file excluded by a previous pattern will become included again."
        { "*.log\n!important.log", "important.log", false, false, "negation re-includes" },
        { "*.log\n!important.log", "debug.log", false, true, "negation leaves others" },
        { "!important.log\n*.log", "important.log", false, true, "last matching pattern wins" },
        // "Put a backslash ("\") in front of the first "!" for patterns that begin with a literal "!"."
        { "\\!important", "!important", false, true, "escaped bang" },
        // "If there is a separator at the end of the pattern then the pattern will only match directories."
        { "foo/", "foo", true, true, "trailing slash matches a folder" },
        { "foo/", "foo", false, false, "trailing slash does not match a file" },
        { "foo/", "a/foo", true, true, "trailing slash, no other slash: any level" },
        // "frotz/ matches frotz and a/frotz that is a directory"
        { "frotz/", "a/frotz", true, true, "documentation example frotz/" },
        // "doc/frotz/ matches doc/frotz directory, but not a/doc/frotz directory"
        { "doc/frotz/", "doc/frotz", true, true, "documentation example doc/frotz/" },
        { "doc/frotz/", "a/doc/frotz", true, false, "documentation example doc/frotz/ not deeper" },
        // "If there is a separator at the beginning or middle ... the pattern is relative to the directory level of the .gitignore"
        { "/bar", "bar", false, true, "leading slash anchors" },
        { "/bar", "a/bar", false, false, "leading slash anchors, not deeper" },
        { "doc/*.txt", "doc/a.txt", false, true, "middle slash anchors" },
        { "doc/*.txt", "x/doc/a.txt", false, false, "middle slash anchors, not deeper" },
        // "Otherwise the pattern may also match at any level below the .gitignore level."
        { "hello.*", "hello.txt", false, true, "no slash, top level" },
        { "hello.*", "a/b/hello.c", false, true, "no slash, any level" },
        { "foo", "foo", true, true, "no slash matches folders" },
        { "foo", "x/foo", false, true, "no slash matches files at any level" },
        // "An asterisk "*" matches anything except a slash."
        { "doc/*.txt", "doc/sub/a.txt", false, false, "star does not cross a slash" },
        { "a/*/b", "a/x/y/b", false, false, "star is one segment" },
        { "a/*/b", "a/x/b", false, true, "star is one segment (match)" },
        // "The character "?" matches any one character except "/"."
        { "foo?", "food", false, true, "question mark one char" },
        { "foo?", "foo", false, false, "question mark needs a char" },
        { "a?b", "a/b", false, false, "question mark not a slash" },
        // "The range notation, e.g. [a-zA-Z], can be used to match one of the characters in a range."
        { "[abc].txt", "b.txt", false, true, "bracket set" },
        { "[abc].txt", "d.txt", false, false, "bracket set (no match)" },
        { "[a-c]x", "bx", false, true, "bracket range" },
        { "[!abc].txt", "d.txt", false, true, "negated bracket (!)" },
        { "[!abc].txt", "a.txt", false, false, "negated bracket (!) no match" },
        { "[^abc].txt", "d.txt", false, true, "negated bracket (^)" },
        { "x[/]y", "x/y", false, false, "a bracket never matches a slash" },
        { "[.txt", "[.txt", false, true, "unclosed bracket is literal" },
        // "A leading "**" followed by a slash means match in all directories."
        { "**/foo", "foo", false, true, "leading ** at top" },
        { "**/foo", "a/b/foo", false, true, "leading ** deep" },
        { "**/foo/bar", "foo/bar", false, true, "leading **/foo/bar at top" },
        { "**/foo/bar", "a/foo/bar", false, true, "leading **/foo/bar deep" },
        // "A trailing "/**" matches everything inside."
        { "abc/**", "abc/x", false, true, "trailing ** inside" },
        { "abc/**", "abc/x/y", false, true, "trailing ** deep inside" },
        { "abc/**", "abc", true, false, "trailing ** is not the folder itself" },
        // "A slash followed by two consecutive asterisks then a slash matches zero or more directories."
        { "a/**/b", "a/b", false, true, "middle ** zero folders" },
        { "a/**/b", "a/x/b", false, true, "middle ** one folder" },
        { "a/**/b", "a/x/y/b", false, true, "middle ** two folders" },
        // "Other consecutive asterisks are considered regular asterisks."
        { "a**b", "axyb", false, true, "other ** is a star" },
        { "a**b", "ax/yb", false, false, "other ** does not cross a slash" },
        // Folio: case-insensitive, as git with core.ignorecase=true (the Windows default).
        { "*.LOG", "debug.log", false, true, "case-insensitive" },
        { "Build/", "build", true, true, "case-insensitive folder" },
        // CRLF files.
        { "*.tmp\r\n!keep.tmp\r\n", "keep.tmp", false, false, "CRLF lines" },
        { "*\n!*.md", "readme.md", false, false, "ignore everything but markdown" },
        { "*\n!*.md", "notes.txt", false, true, "ignore everything but markdown (other file)" },
    };

    [Theory]
    [MemberData(nameof(RootCases))]
    public void RootFile_MatchesGitDocumentation(string gitignore, string path, bool isDirectory, bool expected, string why)
    {
        IgnoreRules rules = IgnoreRules.Empty.Push(GitIgnoreFile.Parse(gitignore, string.Empty));

        Assert.True(expected == rules.IsIgnored(path, isDirectory), $"{why}: '{gitignore}' vs '{path}' (dir={isDirectory}) should be {expected}");
    }

    [Fact]
    public void NestedFile_OverridesTheRoot_AndAnchorsToItsOwnFolder()
    {
        // "Patterns read from a .gitignore file in the same directory as the path, or in any parent directory ... with patterns
        // in the higher level files being overridden by those in lower level files down to the directory containing the file."
        IgnoreRules rules = IgnoreRules.Empty
            .Push(GitIgnoreFile.Parse("*.tmp\n", string.Empty))
            .Push(GitIgnoreFile.Parse("!keep.tmp\n/only\n", "sub"));

        Assert.True(rules.IsIgnored("keep.tmp", false));
        Assert.False(rules.IsIgnored("sub/keep.tmp", false));
        Assert.True(rules.IsIgnored("sub/deeper/other.tmp", false));
        Assert.False(rules.IsIgnored("sub/deeper/keep.tmp", false));
        Assert.True(rules.IsIgnored("sub/only", false));
        Assert.False(rules.IsIgnored("sub/x/only", false));
        Assert.False(rules.IsIgnored("only", false));
        Assert.True(rules.IsIgnored("subway/keep.tmp", false), "a file in 'subway' is not under 'sub'");
    }

    [Fact]
    public void InfoExclude_HasLowerPrecedenceThanGitignore()
    {
        // Precedence: .gitignore files over $GIT_DIR/info/exclude (gitignore documentation, "DESCRIPTION").
        IgnoreRules rules = IgnoreRules.Empty
            .Push(GitIgnoreFile.Parse("*.bak\nsecret.txt\n", string.Empty))
            .Push(GitIgnoreFile.Parse("!*.bak\n", string.Empty));

        Assert.False(rules.IsIgnored("a.bak", false));
        Assert.True(rules.IsIgnored("secret.txt", false));
    }

    [Fact]
    public void ReIncludingAFileInAnIgnoredFolder_IsNotPossible()
    {
        // "It is not possible to re-include a file if a parent directory of that file is excluded."
        IgnoreRules rules = IgnoreRules.Empty.Push(GitIgnoreFile.Parse("build/\n!build/keep.txt\n", string.Empty));

        Assert.False(rules.IsIgnored("build/keep.txt", false), "the path alone is re-included");
        Assert.True(rules.IsIgnoredOrInIgnoredFolder("build/keep.txt", false), "but its folder is ignored");
        Assert.False(rules.IsIgnoredOrInIgnoredFolder("src/keep.txt", false));
    }

    [Fact]
    public void BackslashesInPaths_AreSeparators_AndEmptyPathsAreNeverIgnored()
    {
        IgnoreRules rules = IgnoreRules.Empty.Push(GitIgnoreFile.Parse("/doc/*.txt\n", string.Empty));

        Assert.True(rules.IsIgnored("doc\\a.txt", false));
        Assert.False(rules.IsIgnored(string.Empty, true));
    }

    [Fact]
    public void Parse_CountsOnlyRealRules()
    {
        GitIgnoreFile file = GitIgnoreFile.Parse("# comment\n\n   \n/\n!\n*.log\nbin/\n", "a\\b\\");

        Assert.Equal(2, file.RuleCount); // "   " (trailing spaces dropped), "/" and "!" leave no pattern.
        Assert.Equal("a/b", file.BaseDirectory);
    }
}
