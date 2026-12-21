using System.Diagnostics;
using Folio.Core.Links;
using Folio.Core.Tests.Documents;
using Folio.Core.Tests.Workspace;
using Xunit;

namespace Folio.Core.Tests.Links;

/// <summary>
/// The link scanners on input no person writes (folio-yzu.2, ADR 0845 addendum): any text up to the index's 1 MiB cap is scanned in
/// bounded time and stack, on an ordinary thread, and a scan stops when its token is cancelled. The time bound is generous on purpose:
/// it separates "bounded" from "minutes", not fast from slow.
/// </summary>
public sealed class LinkScannerBoundsTests
{
    private const int MaxChars = 1024 * 1024;
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Fill(string unit, int chars = MaxChars) => string.Concat(Enumerable.Repeat(unit, chars / unit.Length));

    private static string Nested(int depth) => Fill("[", depth) + "a" + Fill("](x)", depth * 4);

    public static TheoryData<string, string> Repeated => new()
    {
        { "unmatched brackets", "[" },
        { "unmatched image brackets", "![" },
        { "footnote starts", "[^" },
        { "open destinations", "[a](b" },
        { "open angle destinations", "[a](<b " },
        { "open titles", "[a](b \"" },
        { "open parenthesis titles", "[a](b (" },
        { "open references", "[a][" },
        { "comment starts", "<!--" },
        { "processing instruction starts", "<?a " },
        { "declaration starts", "<!a " },
        { "CDATA starts", "<![CDATA[" },
        { "tag starts", "<a b " },
        { "one tag that never ends", "a " },
        { "open attribute values", "<a b=\"" },
        { "backticks and brackets", "[`" },
        { "underscores", "_a" },
        { "block quotes", "> " },
    };

    [Theory]
    [MemberData(nameof(Repeated))]
    public void A_megabyte_of_unfinished_syntax_on_one_line_is_scanned_in_bounded_time(string name, string unit)
    {
        string body = name == "one tag that never ends" ? "x <a " + Fill(unit) : "x " + Fill(unit);
        var clock = Stopwatch.StartNew();
        MarkdownLinkScanner.Scan(body, cancellationToken: Ct);
        MarkdownLinkScanner.Scan("# " + body, cancellationToken: Ct); // a heading is also turned into plain text for its slug
        Assert.True(clock.Elapsed < Generous, $"{name}: {clock.Elapsed}");
    }

    [Fact]
    public void Backtick_runs_of_ever_different_lengths_are_scanned_in_bounded_time()
    {
        string body = "x " + string.Concat(Enumerable.Range(1, 1400).Select(i => "[" + new string('`', i)));
        var clock = Stopwatch.StartNew();
        MarkdownLinkScanner.Scan(body, cancellationToken: Ct);
        MarkdownLinkScanner.Scan("# " + body, cancellationToken: Ct);
        Assert.True(clock.Elapsed < Generous, clock.Elapsed.ToString());
    }

    [Theory]
    [InlineData(5_000)]
    [InlineData(200_000)]
    public void Deeply_nested_links_are_scanned_on_an_ordinary_thread(int depth)
    {
        string nested = Nested(depth);
        var clock = Stopwatch.StartNew();
        ScannedLinks scan = MarkdownLinkScanner.Scan($"# {nested}\n\n{nested}\n\n[after](after.md)\n", cancellationToken: Ct);

        Assert.True(clock.Elapsed < Generous, clock.Elapsed.ToString());
        Assert.True(scan.LinksTruncated);
        Assert.Contains(scan.Links, l => l.Target == "after.md"); // the rest of the document is still read
        Assert.Single(scan.HeadingSlugs);
    }

    [Fact]
    public void Links_nested_as_deep_as_anyone_writes_them_are_all_found()
    {
        ScannedLinks scan = MarkdownLinkScanner.Scan("# " + Nested(10) + "\n", cancellationToken: Ct);
        Assert.Equal(10, scan.Links.Count);
        Assert.False(scan.LinksTruncated);
        Assert.Equal(["a"], scan.HeadingSlugs);
    }

    [Fact]
    public void A_long_ordinary_paragraph_with_stray_brackets_keeps_every_link()
    {
        // 60 KB on one line, as agents write paragraphs: links, code, a few brackets that never close.
        string line = string.Concat(Enumerable.Range(0, 800).Select(i => $"Text [link {i}](f{i}.md) with `code [x` and an array[{i} of things, see [ref]. "));
        ScannedLinks scan = MarkdownLinkScanner.Scan(line + "\n\n[ref]: target.md\n", cancellationToken: Ct);
        Assert.Equal(1600, scan.Links.Count);
        Assert.False(scan.LinksTruncated);
    }

    [Fact]
    public void A_cancelled_token_stops_a_scan()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => MarkdownLinkScanner.Scan("[a](b.md)", cancellationToken: cts.Token));
        Assert.ThrowsAny<OperationCanceledException>(() => HtmlLinkScanner.Scan("<a href=\"b.md\">a</a>", cancellationToken: cts.Token));
    }

    [Theory]
    [InlineData("<div>")]
    [InlineData("<b>")]
    [InlineData("<table><tr><td>")]
    [InlineData("<svg>")]
    [InlineData("<b a=1><i b=2>")]
    public void Deeply_nested_HTML_is_scanned_in_bounded_time_and_its_links_are_kept(string open)
    {
        string html = Fill(open, 500_000) + "<a href=\"deep.html\" id=\"deep\">x</a>";
        var clock = Stopwatch.StartNew();
        ScannedLinks scan = HtmlLinkScanner.Scan(html, cancellationToken: Ct);
        Assert.True(clock.Elapsed < Generous, clock.Elapsed.ToString());
        Assert.Contains(scan.Links, l => l.Target == "deep.html");
        Assert.Contains("deep", scan.ExplicitIds);
    }

    [Fact]
    public void Unclosed_formatting_before_many_paragraphs_is_scanned_in_bounded_time()
    {
        // HTML5 repeats every unclosed formatting element in each following block.
        string html = string.Concat(Enumerable.Range(0, 500).Select(i => $"<b a={i}>")) + Fill("<p>x", 100_000) + "<a href=\"deep.html\">x</a>";
        var clock = Stopwatch.StartNew();
        ScannedLinks scan = HtmlLinkScanner.Scan(html, cancellationToken: Ct);
        Assert.True(clock.Elapsed < Generous, clock.Elapsed.ToString());
        Assert.Contains(scan.Links, l => l.Target == "deep.html");
    }

    [Fact]
    public async Task Many_headings_and_many_links_to_them_are_checked_in_bounded_time()
    {
        using var temp = new TempDirectory();
        string headings = string.Concat(Enumerable.Range(0, 60_000).Select(i => $"# h{i}\n"));
        string links = string.Concat(Enumerable.Range(0, 5_000).Select(i => $"[a](#gone{i})\n"));
        File.WriteAllText(Path.Combine(temp.Path, "a.md"), headings + "\n" + links);

        using var index = new LinkIndex(temp.Path, new CountingFileSystem());
        index.Start();
        await index.WhenIdleAsync(Ct).WaitAsync(Generous, Ct);
        Assert.Equal(5_000, index.Snapshot.Problems.Count);
    }

    [Fact]
    public async Task Hostile_documents_do_not_keep_the_index_from_checking_the_others()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(Path.Combine(temp.Path, "a.md"), Nested(20_000));
        File.WriteAllText(Path.Combine(temp.Path, "b.html"), Fill("<div>", 500_000));
        File.WriteAllText(Path.Combine(temp.Path, "c.md"), "[gone](nothere.md)\n");

        using var index = new LinkIndex(temp.Path, new CountingFileSystem());
        index.Start();
        await index.WhenIdleAsync(Ct).WaitAsync(Generous, Ct);
        Assert.Null(index.Error);
        Assert.Equal(3, index.Snapshot.DocumentsRead);
        Assert.Contains(index.Snapshot.Problems, p => p.Target == "nothere.md");
    }
}
