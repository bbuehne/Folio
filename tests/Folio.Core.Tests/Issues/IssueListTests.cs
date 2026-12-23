using Folio.Core.Issues;
using Xunit;

namespace Folio.Core.Tests.Issues;

public sealed class IssueListTests
{
    private static IssueList List(params string[] ids) => new(ids.Select(id => new Issue(id, "Title of " + id, IssueState.Open)), DateTimeOffset.UnixEpoch);

    private static string[] Found(IssueList list, string text) => [.. list.FindIn(text).Select(i => i.Id)];

    [Theory]
    [InlineData("See folio-d64.6.", "folio-d64.6")]
    [InlineData("(folio-d64.6)", "folio-d64.6")]
    [InlineData("`folio-d64.6`, **folio-abc**", "folio-d64.6,folio-abc")]
    [InlineData("folio-abc/folio-d64", "folio-abc,folio-d64")]
    [InlineData("folio-d64... and folio-d64: yes", "folio-d64")]
    [InlineData("folio-d64.61 folio-d64.6.1 folio-d64x folio-d64-x xfolio-d64", "")]
    [InlineData("docs/folio-d64.md", "")]
    [InlineData("Folio-D64", "")]
    [InlineData("folio-d64\nfolio-abc\r\nfolio-d64", "folio-d64,folio-abc")]
    [InlineData("", "")]
    public void An_id_is_found_as_a_word_of_its_own(string text, string expected) =>
        Assert.Equal(expected.Split(',', StringSplitOptions.RemoveEmptyEntries), Found(List("folio-d64", "folio-d64.6", "folio-abc"), text));

    [Theory]
    [InlineData("folio-d64.6.3", true)]
    [InlineData("a_b-c-1", true)]
    [InlineData("folio", false)]
    [InlineData("-a", false)]
    [InlineData("a-", false)]
    [InlineData("a-b.", false)]
    [InlineData("a-b..c", false)]
    [InlineData("a-b c", false)]
    [InlineData("a-<b>", false)]
    [InlineData("a-é", false)]
    [InlineData(null, false)]
    public void Only_a_plain_word_with_a_hyphen_is_an_id(string? id, bool expected) => Assert.Equal(expected, IssueList.IsId(id));

    [Fact]
    public void At_most_500_ids_are_found()
    {
        string[] ids = [.. Enumerable.Range(0, 600).Select(n => $"p-{n}")];
        Assert.Equal(ids.Take(IssueList.MaxFound), Found(List(ids), string.Join(' ', ids)));
    }

    [Fact]
    public void Of_two_issues_with_one_id_the_later_counts()
    {
        var list = new IssueList([new Issue("p-1", "old", IssueState.Open), new Issue("p-1", "new", IssueState.Closed)], DateTimeOffset.UnixEpoch);
        Assert.Equal(new Issue("p-1", "new", IssueState.Closed), Assert.Single(list.FindIn("p-1")));
    }
}
