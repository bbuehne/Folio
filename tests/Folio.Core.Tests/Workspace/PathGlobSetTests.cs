using Folio.Core.Workspace;
using Xunit;

namespace Folio.Core.Tests.Workspace;

public sealed class PathGlobSetTests
{
    [Theory]
    [InlineData("*.md", "a.md", true)]
    [InlineData("*.md", "docs/deep/a.md", true)]
    [InlineData("*.md", "a.markdown", false)]
    [InlineData("*.MD", "a.md", true)]
    [InlineData("*.{md,html}", "x/page.html", true)]
    [InlineData("*.{md, html}", "x/page.html", true)]
    [InlineData("*.{md,html}", "x/page.txt", false)]
    [InlineData("docs", "docs/a.txt", true)]
    [InlineData("docs", "src/docs/a.txt", true)]
    [InlineData("docs", "docsx/a.txt", false)]
    [InlineData("docs/*.md", "docs/a.md", true)]
    [InlineData("docs/*.md", "x/docs/a.md", false)]
    [InlineData("/notes", "notes/a.md", true)]
    [InlineData("./notes", "notes/a.md", true)]
    [InlineData("notes/", "x/notes/a.md", true)]
    [InlineData("src\\app", "src/app/x.cs", true)]
    [InlineData("**/test/**", "a/test/b/c.cs", true)]
    [InlineData("src/**/*.cs", "src/a/b/c.cs", true)]
    [InlineData("src/**/*.cs", "src/c.cs", true)]
    [InlineData("a.md, b.md", "b.md", true)]
    [InlineData(" , ,", "b.md", false)]
    [InlineData("", "b.md", false)]
    public void MatchesPathOrAncestor(string globs, string path, bool expected)
    {
        Assert.Equal(expected, PathGlobSet.Parse(globs).MatchesPathOrAncestor(path));
    }

    [Fact]
    public void Parse_SplitsTrimsAndExpands()
    {
        PathGlobSet set = PathGlobSet.Parse(" *.md ,docs/ , {a,b}/{x,y}.txt,,");

        Assert.Equal(["*.md", "docs", "a/x.txt", "a/y.txt", "b/x.txt", "b/y.txt"], set.Patterns);
        Assert.False(set.IsEmpty);
        Assert.True(PathGlobSet.Parse(null).IsEmpty);
    }

    [Fact]
    public void Parse_CapsRunawayExpansion()
    {
        PathGlobSet set = PathGlobSet.Parse("{a,b,c,d}{a,b,c,d}{a,b,c,d}{a,b,c,d}{a,b,c,d}");

        Assert.Equal(PathGlobSet.MaxPatterns, set.Patterns.Count);
    }
}
