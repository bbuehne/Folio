using System.Text;
using Folio.Core.Issues;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Issues;

public sealed class IssueListFileTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "folio-issue-tests-" + Guid.NewGuid().ToString("N"));
    private readonly IssueListFile _file = new();

    public IssueListFileTests() => Directory.CreateDirectory(Path.Join(_root, "repo", "docs"));

    private string Document => Path.Join(_root, "repo", "docs", "plan.md");

    private string Beads => Path.Join(_root, "repo", ".beads");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void The_list_of_the_nearest_folder_upwards_is_read()
    {
        Write(Beads, """{"_type":"issue","id":"p-1.2","title":"A title","status":"in_progress","dependencies":[{"id":"p-9"}]}""");
        IssueListFileContent content = _file.Read(Document)!;
        Assert.Equal(Beads, content.Folder);
        Assert.Equal(new Issue("p-1.2", "A title", IssueState.InProgress), Assert.Single(content.Issues!.FindIn("p-1.2 p-9")));
        Assert.Equal(File.GetLastWriteTimeUtc(Path.Join(Beads, "issues.jsonl")), content.Issues.AsOf.UtcDateTime);
    }

    [Fact]
    public void A_list_above_the_documents_repository_is_not_its_list()
    {
        Write(Path.Join(_root, ".beads"), """{"id":"p-1","title":"t","status":"open"}""");
        Assert.NotNull(_file.Read(Document));
        Directory.CreateDirectory(Path.Join(_root, "repo", ".git"));
        Assert.Null(_file.Read(Document));
    }

    [Fact]
    public void Without_a_list_or_a_drive_of_this_computer_there_is_nothing()
    {
        File.WriteAllText(Path.Join(_root, "repo", ".git"), "gitdir: elsewhere"); // the top of a linked worktree
        Assert.Null(_file.Read(Document));
        Assert.Null(_file.Read(Here(@"\\server.invalid\share\plan.md")));
    }

    [Fact]
    public void A_change_of_the_file_is_read()
    {
        Write(Beads, """{"id":"p-1","title":"one","status":"open"}""");
        Assert.Equal("one", Only().Title);
        Write(Beads, """{"id":"p-1","title":"one, done","status":"closed"}""");
        Assert.Equal(new Issue("p-1", "one, done", IssueState.Closed), Only());

        Issue Only() => Assert.Single(_file.Read(Document)!.Issues!.FindIn("p-1"));
    }

    [Fact]
    public void A_file_that_is_held_is_there_but_not_readable()
    {
        Write(Beads, """{"id":"p-1","title":"one","status":"open"}""");
        using (new FileStream(Path.Join(Beads, "issues.jsonl"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Null(_file.Read(Document)!.Issues);
        }

        Assert.NotNull(_file.Read(Document)!.Issues);
    }

    [Fact]
    public void Damaged_lines_and_records_of_other_kinds_are_left_out()
    {
        string text = string.Join('\n',
            """{"id":"p-1","title":"one","status":"open"}""",
            "not json", "[]", "7", "", "{}",
            """{"id":"p-2","title":"half""",
            """{"id":"p-3","title":"two objects"} {"id":"p-4","title":"x"}""",
            """{"id":7,"title":"a number"}""",
            """{"id":"p-5","title":null}""",
            """{"id":"<img src=x>","title":"no id"}""",
            """{"_type":"memory","id":"p-6","title":"another kind"}""",
            """{"id":"p-7","title":"deleted","status":"tombstone"}""",
            """{"id":"p-8","title":"\ud800 half a character"}""",
            """{"id":"p-9","title":"a state of its own","status":"hooked"}""") + "\r\n";
        Assert.Equal([new Issue("p-1", "one", IssueState.Open), new Issue("p-9", "a state of its own", IssueState.Other)], IssueListFile.Parse(Encoding.UTF8.GetBytes(text)));
    }

    [Theory]
    [InlineData("closed", IssueState.Closed)]
    [InlineData("blocked", IssueState.Blocked)]
    [InlineData("deferred", IssueState.Deferred)]
    public void States_are_known(string status, IssueState expected) =>
        Assert.Equal(expected, Assert.Single(IssueListFile.Parse(Encoding.UTF8.GetBytes($$"""{"id":"p-1","title":"t","status":"{{status}}"}"""))).State);

    [Fact]
    public void A_title_is_one_line_of_limited_length_that_hides_nothing()
    {
        Assert.Equal("a b c d", TitleOf("""a\r\n\tb\u202ec\u2028d\u0007"""));
        string title = TitleOf(new string('x', 5000));
        Assert.Equal(IssueListFile.MaxTitleLength + 1, title.Length);
        Assert.EndsWith("…", title, StringComparison.Ordinal);

        static string TitleOf(string json) => Assert.Single(IssueListFile.Parse(Encoding.UTF8.GetBytes("{\"id\":\"p-1\",\"title\":\"" + json + "\"}"))).Title;
    }

    private static void Write(string folder, string text)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Join(folder, "issues.jsonl"), text);
    }
}
