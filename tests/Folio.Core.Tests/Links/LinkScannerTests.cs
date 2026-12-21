using System.Text.Json;
using Folio.Core.Links;
using Folio.Core.Tests.Bridge;
using Xunit;

namespace Folio.Core.Tests.Links;

/// <summary>
/// The Markdown and HTML link scanners and the heading slugger of the link checker (folio-d64.10, ADR 0845). The slug vectors are shared
/// with the web layer's Vitest suite, which checks the same file against the preview's own parser and github-slugger.
/// </summary>
public sealed class LinkScannerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record SlugCase(string Name, string Markdown, string[] Slugs);

    public static TheoryData<string> SlugCaseNames()
    {
        var data = new TheoryData<string>();
        foreach (SlugCase c in LoadCases())
        {
            data.Add(c.Name);
        }

        return data;
    }

    private static List<SlugCase> LoadCases()
    {
        string path = Path.Combine(BridgeFixtures.RepoRoot(), "tests", "link-parity", "heading-slugs.json");
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
        var cases = new List<SlugCase>();
        foreach (JsonElement c in doc.RootElement.GetProperty("cases").EnumerateArray())
        {
            cases.Add(new SlugCase(
                c.GetProperty("name").GetString()!,
                c.GetProperty("markdown").GetString()!,
                [.. c.GetProperty("slugs").EnumerateArray().Select(s => s.GetString()!)]));
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(SlugCaseNames))]
    public void Heading_slugs_match_the_preview_for_the_shared_vectors(string name)
    {
        SlugCase c = LoadCases().Single(x => x.Name == name);
        Assert.Equal(c.Slugs, MarkdownLinkScanner.Scan(c.Markdown, cancellationToken: Ct).HeadingSlugs);
    }

    [Fact]
    public void The_slugger_numbers_duplicates_and_lowercases_like_JavaScript()
    {
        var slugger = new HeadingSlugger();
        Assert.Equal(["intro", "intro-1", "intro-2"], new[] { slugger.Slug("Intro"), slugger.Slug("Intro"), slugger.Slug("intro") });
        Assert.Equal("\u03BF\u03B4\u03BF\u03C2", HeadingSlugger.SlugOf("ΟΔΟΣ")); // a capital sigma that ends a word becomes ς
        Assert.Equal('\u03C2', HeadingSlugger.SlugOf("ΟΔΟΣ")[^1]);
        Assert.Equal('\u03C3', HeadingSlugger.SlugOf("ΣΟΦΟ")[0]); // a sigma that starts a word is not final
        Assert.Equal("i\u0307stanbul", HeadingSlugger.SlugOf("İstanbul"));
        Assert.Equal("café-日本語", HeadingSlugger.SlugOf("Café 日本語!"));
    }

    [Fact]
    public void Markdown_links_images_and_references_are_found_with_their_positions()
    {
        const string text = "# Title\n"
            + "See [the guide](docs/guide.md#setup \"Guide\") and ![logo](img/logo.png).\n"
            + "  - Item with [ref link][r] and [Shortcut] and [collapsed][].\n"
            + "\n"
            + "[r]: other.md\n"
            + "[shortcut]: <space name.md>\n"
            + "[collapsed]: ./c.md 'title'\n";
        ScannedLinks scan = MarkdownLinkScanner.Scan(text, cancellationToken: Ct);

        Assert.Equal(
            [
                (2, 5, "docs/guide.md#setup", LinkReferenceKind.Link),
                (2, 50, "img/logo.png", LinkReferenceKind.Image),
                (3, 15, "other.md", LinkReferenceKind.Link),
                (3, 33, "space name.md", LinkReferenceKind.Link),
                (3, 48, "./c.md", LinkReferenceKind.Link),
            ],
            scan.Links.Select(l => (l.Line, l.Column, l.Target, l.Kind)));
        Assert.Equal("See [the guide](docs/guide.md#setup \"Guide\") and ![logo](img/logo.png).", scan.Links[0].Context);
    }

    [Fact]
    public void Code_comments_autolinks_and_footnotes_are_not_links()
    {
        const string text = "```md\n[in fence](a.md)\n```\n\n"
            + "Inline `[code](b.md)` and <https://example.com/x> and <me@example.com>.\n\n"
            + "    [indented](c.md)\n\n"
            + "<!--\n[commented](d.md)\n-->\n\n"
            + "Note[^1] and escaped \\[not](e.md).\n\n"
            + "[^1]: Footnote with [a link](f.md).\n";
        ScannedLinks scan = MarkdownLinkScanner.Scan(text, cancellationToken: Ct);
        Assert.Equal(["f.md"], scan.Links.Select(l => l.Target));
    }

    [Fact]
    public void Raw_HTML_in_Markdown_contributes_links_images_and_ids()
    {
        const string text = "# Top\n\n<a id=\"custom\" href=\"x.md\">x</a> <img src='pic.png'> <a name=old></a>\n\n<div id=\"block\">\n<a href=\"in-block.md\">y</a>\n</div>\n";
        ScannedLinks scan = MarkdownLinkScanner.Scan(text, cancellationToken: Ct);
        Assert.Equal(
            [("x.md", LinkReferenceKind.Link), ("pic.png", LinkReferenceKind.Image), ("in-block.md", LinkReferenceKind.Link)],
            scan.Links.Select(l => (l.Target, l.Kind)));
        Assert.Equal(["block", "custom", "old"], scan.ExplicitIds.Order(StringComparer.Ordinal));
        Assert.Equal(["top"], scan.HeadingSlugs);
    }

    [Fact]
    public void A_badge_image_inside_a_link_and_escapes_and_entities_in_destinations_are_read()
    {
        const string text = "[![build](badge.svg)](ci/status.md) [paren](a_(b).md) [esc](my\\_file.md) [ent](caf&eacute;.md)\n";
        ScannedLinks scan = MarkdownLinkScanner.Scan(text, cancellationToken: Ct);
        Assert.Equal(["ci/status.md", "badge.svg", "a_(b).md", "my_file.md", "café.md"], scan.Links.Select(l => l.Target));
        Assert.Equal(LinkReferenceKind.Image, scan.Links[1].Kind);
    }

    [Fact]
    public void The_link_cap_truncates_and_says_so()
    {
        string text = string.Concat(Enumerable.Range(0, 10).Select(i => $"[l{i}](f{i}.md)\n"));
        ScannedLinks scan = MarkdownLinkScanner.Scan(text, maxLinks: 3, cancellationToken: Ct);
        Assert.Equal(3, scan.Links.Count);
        Assert.True(scan.LinksTruncated);
        Assert.False(MarkdownLinkScanner.Scan(text, cancellationToken: Ct).LinksTruncated);
    }

    [Fact]
    public void HTML_documents_give_hrefs_sources_ids_names_and_base()
    {
        const string html = "<!doctype html>\n<html><head><link href=\"style.css\" rel=\"stylesheet\"></head>\n<body>\n"
            + "<h1 id=\"intro\">Intro</h1>\n<a name=\"legacy\"></a>\n  <a href=\"other.html#part\">o</a>\n<img src=\"pic.png\">\n"
            + "<video src=\"clip.mp4\" poster=\"poster.jpg\"></video>\n</body></html>\n";
        ScannedLinks scan = HtmlLinkScanner.Scan(html, cancellationToken: Ct);
        Assert.Equal(
            [
                ("style.css", LinkReferenceKind.Link),
                ("other.html#part", LinkReferenceKind.Link),
                ("pic.png", LinkReferenceKind.Image),
                ("clip.mp4", LinkReferenceKind.Link),
                ("poster.jpg", LinkReferenceKind.Image),
            ],
            scan.Links.Select(l => (l.Target, l.Kind)));
        LinkReference other = scan.Links[1];
        Assert.Equal(6, other.Line);
        Assert.Equal("<a href=\"other.html#part\">o</a>", other.Context);
        Assert.Equal(["intro", "legacy"], scan.ExplicitIds.Order(StringComparer.Ordinal));
        Assert.False(scan.HasBaseElement);
        Assert.True(HtmlLinkScanner.Scan("<html><head><base href=\"https://example.com/\"></head><body><a href=\"x.html\">x</a></body></html>", cancellationToken: Ct).HasBaseElement);
    }
}
