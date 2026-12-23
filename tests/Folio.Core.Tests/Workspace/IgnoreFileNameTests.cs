using Folio.Core.Workspace;
using Xunit;

namespace Folio.Core.Tests.Workspace;

/// <summary>Which files change what git ignores.</summary>
public sealed class IgnoreFileNameTests
{
    [Theory]
    [InlineData(true, "repo", ".gitignore")]
    [InlineData(true, "repo", "docs", ".gitignore")]
    [InlineData(true, "repo", ".git", "info", "exclude")]
    [InlineData(false, "repo", "info", "exclude")]
    [InlineData(false, "repo", "my.git", "info", "exclude")]
    [InlineData(false, "repo", "exclude")]
    [InlineData(false, "repo", ".gitignore.md")]
    public void IsIgnoreFile(bool expected, params string[] names) =>
        Assert.Equal(expected, IgnoreRules.IsIgnoreFile(Path.Combine([Path.GetTempPath(), .. names])));
}
