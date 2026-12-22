using System.Diagnostics;
using Folio.Core.SessionBridge;
using Xunit;

namespace Folio.Core.Tests.SessionBridge;

/// <summary>
/// Which addresses an Inbox item offers as links and which snippets as text to copy (ADR 0844 decision 2, amended, folio-zsd). The
/// text is a model's, so most of these are about what is NOT offered: an address is a link only when what is written is what opens.
/// </summary>
public sealed class InboxTextPartsTests
{
    private static string[] Addresses(string text) => Of(text).Where(p => p.Kind == InboxTextPartKind.Address).Select(p => p.Text).ToArray();

    private static string[] Snippets(string text) => Of(text).Where(p => p.Kind == InboxTextPartKind.Snippet).Select(p => p.Text).ToArray();

    private static InboxTextPart[] Of(params string?[] texts) => [.. InboxTextParts.Find(texts).Parts];

    // ---- Addresses -----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Open https://example.com/page now", "https://example.com/page")]
    [InlineData("Open http://example.com/page now", "http://example.com/page")]
    [InlineData("see (https://example.com/a).", "https://example.com/a")]
    [InlineData("Is it https://example.com/a?", "https://example.com/a")]
    [InlineData("a, https://example.com/a; b", "https://example.com/a")]
    [InlineData("**https://example.com/a**", "https://example.com/a")]
    [InlineData("_https://example.com/a_", "https://example.com/a")]
    [InlineData("\"https://example.com/a\"", "https://example.com/a")]
    [InlineData("'https://example.com/a'", "https://example.com/a")]
    [InlineData("`https://example.com/a`", "https://example.com/a")]
    [InlineData("<https://example.com/a>", "https://example.com/a")]
    [InlineData("[https://example.com/a]", "https://example.com/a")]
    [InlineData("\u201Chttps://example.com/a\u201D", "https://example.com/a")]
    [InlineData("http://localhost:3000/x", "http://localhost:3000/x")]
    [InlineData("https://[::1]:8443/x", "https://[::1]:8443/x")]
    [InlineData("https://example.com/a?b=1&c=2#frag.", "https://example.com/a?b=1&c=2#frag")]
    public void An_address_is_listed_without_what_surrounds_it(string text, string expected) =>
        Assert.Equal([expected], Addresses(text));

    [Fact]
    public void A_markdown_link_offers_the_address_and_not_the_words()
    {
        Assert.Equal(["https://docs.example.com/a/b"], Addresses("Read [the docs](https://docs.example.com/a/b) first."));
        Assert.Equal(["https://docs.example.com/a/b"], Addresses("[https://docs.example.com/a/b](https://docs.example.com/a/b)"));
    }

    [Theory]
    [InlineData("https://en.wikipedia.org/wiki/Foo_(bar)", "https://en.wikipedia.org/wiki/Foo_(bar)")]
    [InlineData("(see https://en.wikipedia.org/wiki/Foo_(bar))", "https://en.wikipedia.org/wiki/Foo_(bar)")]
    [InlineData("https://example.com/a_(b)_c", "https://example.com/a_(b)_c")]
    [InlineData("(https://example.com/a)", "https://example.com/a")]
    [InlineData("https://example.com/a[0]", "https://example.com/a[0]")]
    public void A_bracket_opened_inside_the_address_stays_and_one_opened_before_it_does_not(string text, string expected) =>
        Assert.Equal([expected], Addresses(text));

    [Theory]
    [InlineData("HTTPS://EXAMPLE.COM/Path", "https://example.com/Path")]
    [InlineData("https://example.com:443/a", "https://example.com/a")]
    [InlineData("http://example.com:80/a", "http://example.com/a")]
    [InlineData("https://example.com", "https://example.com/")]
    [InlineData("https://example.com/dir", "https://example.com/dir")]
    [InlineData("https://example.com/dir/", "https://example.com/dir/")]
    [InlineData("https://example.com?q=1", "https://example.com/?q=1")]
    public void What_is_shown_is_the_address_that_opens_the_differences_being_case_a_default_port_and_the_slash(string text, string shown)
    {
        InboxTextPart part = Assert.Single(Of(text));
        Assert.Equal(shown, part.Text);
        Assert.Equal(shown, part.Target!.AbsoluteUri);
        Assert.Equal(InboxTextPartKind.Address, part.Kind);
    }

    [Theory]
    [InlineData("https://a.example@evil.example")]
    [InlineData("https://a.example@evil.example/path")]
    [InlineData("https://user:pass@example.com/")]
    [InlineData("http://@example.com/")]
    [InlineData("https://example.com@evil.example:443")]
    public void An_address_with_user_information_is_not_a_link(string text) => Assert.Empty(Of(text));

    [Theory]
    [InlineData("see https://example.com/very/long/pa\u2026")]
    [InlineData("see https://example.com/very/long/pa\u2026 and more")]
    [InlineData("see https://example.com/very/long/pa...")]
    [InlineData("see https://example.com/very/long/pa... and more")]
    [InlineData("see https://example.com/path.... more")]
    public void An_address_cut_short_is_not_a_link(string text) => Assert.Empty(Addresses(text));

    [Fact]
    public void A_sentence_ending_in_a_full_stop_is_not_an_ellipsis() => Assert.Equal(["https://example.com/a"], Addresses("Go to https://example.com/a. Then stop."));

    [Theory]
    [InlineData("https://ex\u0430mple.com/")] // Cyrillic a: the written host is not the host shown
    [InlineData("https://example\u200B.com/")] // zero width space
    [InlineData("https://example\u202E.com/")] // right-to-left override
    [InlineData("https://example\u2066.com/")] // isolate
    [InlineData("https://example\u2024com/")] // one dot leader
    [InlineData("https://example\uFF0Ecom/")] // full-width full stop
    [InlineData("https://example.com/\u202Eabc")]
    [InlineData("https://example.com/a\u00ADb")] // soft hyphen
    [InlineData("https://\u4F8B\u3048.jp/")] // an internationalised name written in its own script: only the xn-- form is shown
    public void An_address_with_a_character_that_is_not_plain_ASCII_in_it_is_not_a_link(string text) => Assert.Empty(Of(text));

    [Theory]
    [InlineData("https://xn--e1afmkfd.xn--p1ai/")]
    [InlineData("https://xn--80ak6aa92e.com/")]
    public void The_punycode_form_is_shown_as_it_is(string text) => Assert.Equal([text], Addresses(text));

    [Theory]
    [InlineData("https://")]
    [InlineData("http://")]
    [InlineData("https:///path")]
    [InlineData("https://?x")]
    [InlineData("ftp://example.com/")]
    [InlineData("file:///C:/Windows/system.ini")]
    [InlineData("javascript:alert(1)")]
    [InlineData("mailto:a@example.com")]
    [InlineData("https:/example.com")]
    [InlineData("//example.com/a")]
    public void Anything_that_is_not_a_web_address_is_not_a_link(string text) => Assert.Empty(Addresses(text));

    [Theory]
    [InlineData("http://127.1/")] // the shown host would be another address than the one that opens
    [InlineData("http://0x7f.1/")]
    [InlineData("https://example.com/a/../b")]
    [InlineData("https://example.com/a/./b")]
    [InlineData("https://exa%6Dple.com/")]
    [InlineData("https://example.com:0443/")]
    public void An_address_that_the_system_would_open_as_something_else_is_not_a_link(string text) => Assert.Empty(Addresses(text));

    [Fact]
    public void An_address_over_the_length_limit_is_not_a_link_and_one_at_the_limit_is()
    {
        string atLimit = "https://example.com/" + new string('a', InboxTextParts.MaxAddressLength - "https://example.com/".Length);
        Assert.Equal(InboxTextParts.MaxAddressLength, atLimit.Length);
        Assert.Equal([atLimit], Addresses(atLimit));
        Assert.Empty(Addresses(atLimit + "a"));
        Assert.Empty(Addresses("x " + atLimit + "aaaaaaaa y"));
    }

    [Fact]
    public void Each_address_is_listed_once_in_the_order_it_is_written_across_the_texts()
    {
        InboxTextPart[] parts = Of("see https://b.example/", "and https://a.example/ then https://b.example/ again", "https://c.example/");
        Assert.Equal(["https://b.example/", "https://a.example/", "https://c.example/"], parts.Select(p => p.Text));
    }

    [Fact]
    public void An_address_inside_a_rejected_one_can_still_be_a_link() =>
        Assert.Equal(["https://good.example/"], Addresses("https://a.example@evil.example/redirect=https://good.example/"));

    [Fact]
    public void Texts_that_are_null_or_empty_are_skipped() => Assert.Empty(Of(null, string.Empty, "no links here"));

    // ---- Snippets ------------------------------------------------------------------------------------------------------

    [Fact]
    public void Text_in_single_backticks_is_a_snippet_exactly_as_written()
    {
        Assert.Equal(["dotnet test --filter \"A & B\""], Snippets("Run `dotnet test --filter \"A & B\"` now."));
        Assert.Equal(["  two  spaces  "], Snippets("Run `  two  spaces  ` now."));
        Assert.Equal(["it's \u201Cquoted\u201D"], Snippets("`it's \u201Cquoted\u201D`"));
    }

    [Fact]
    public void A_fenced_block_is_a_snippet_without_its_fences_and_language()
    {
        Assert.Equal(["git status\ngit diff\n"], Snippets("Run:\n```bash\ngit status\ngit diff\n\n```\nthen"));
        Assert.Equal(["a\r\n  b"], Snippets("```\r\na\r\n  b\r\n```"));
        Assert.Equal(["no language"], Snippets("```\nno language\n```"));
        Assert.Equal(["one line"], Snippets("```one line```"));
    }

    [Fact]
    public void A_fence_closes_with_a_run_at_least_as_long_and_keeps_shorter_runs_inside()
    {
        Assert.Equal(["a ``` b\n"], Snippets("````\na ``` b\n\n````"));
        Assert.Equal(["x `y` z"], Snippets("```\nx `y` z\n```"));
    }

    [Fact]
    public void A_blank_snippet_is_not_listed_and_an_unclosed_one_is_not_a_snippet()
    {
        Assert.Empty(Snippets("an `   ` empty"));
        Assert.Empty(Snippets("empty `` here"));
        Assert.Empty(Snippets("unclosed ` backtick"));
        Assert.Empty(Snippets("```\nunclosed fence"));
    }

    [Theory]
    [InlineData("git\u200B status")] // zero-width space
    [InlineData("git \u200Dstatus")] // zero-width joiner
    [InlineData("git \u200Estatus")] // direction mark
    [InlineData("git \u202Estatus")] // right-to-left override
    [InlineData("git \u00ADstatus")] // soft hyphen
    [InlineData("git status\uFEFF")] // byte order mark
    [InlineData("git status\U000E0041")] // tag character, a surrogate pair
    [InlineData("git \u001Bstatus")] // escape
    public void A_snippet_with_a_character_that_cannot_be_seen_is_not_offered_but_the_others_are(string content)
    {
        Assert.Equal(["git diff"], Snippets($"Run `{content}` and `git diff`."));
    }

    [Fact]
    public void Tabs_line_breaks_and_text_of_other_scripts_do_not_keep_a_snippet_from_being_offered()
    {
        Assert.Equal(["a\tb\r\nc", "echo \u65E5\u672C \U0001F600"], Snippets("```\na\tb\r\nc\n``` `echo \u65E5\u672C \U0001F600`"));
    }

    [Fact]
    public void A_snippet_that_is_one_address_gives_only_the_address()
    {
        InboxTextPart part = Assert.Single(Of("Open `https://example.com/a` please"));
        Assert.Equal(InboxTextPartKind.Address, part.Kind);
        part = Assert.Single(Of("```\nhttps://example.com/a\n```"));
        Assert.Equal(InboxTextPartKind.Address, part.Kind);
        Assert.Equal("https://example.com/a", part.Text);
    }

    [Fact]
    public void A_snippet_with_an_address_and_more_gives_both()
    {
        InboxTextPart[] parts = Of("Run `curl -sS https://example.com/x` and `echo hi`");
        Assert.Equal(
            [(InboxTextPartKind.Snippet, "curl -sS https://example.com/x"), (InboxTextPartKind.Address, "https://example.com/x"), (InboxTextPartKind.Snippet, "echo hi")],
            parts.Select(p => (p.Kind, p.Text)));
    }

    [Fact]
    public void Each_snippet_is_listed_once_across_the_texts()
    {
        InboxTextPart[] parts = Of("`a b`", "again `a b` and `c`");
        Assert.Equal(["a b", "c"], parts.Select(p => p.Text));
    }

    [Fact]
    public void A_snippet_never_has_an_address_to_open() => Assert.All(Of("`rm -rf x`").Where(p => p.Kind == InboxTextPartKind.Snippet), p => Assert.Null(p.Target));

    // ---- Limits and hostile input --------------------------------------------------------------------------------------

    [Fact]
    public void At_most_twenty_parts_are_listed_and_the_rest_are_reported()
    {
        string text = string.Join(' ', Enumerable.Range(0, InboxTextParts.MaxParts).Select(i => $"https://e{i}.example/"));
        InboxTextPartsResult exact = InboxTextParts.Find([text]);
        Assert.Equal(InboxTextParts.MaxParts, exact.Parts.Count);
        Assert.False(exact.HasMore);

        InboxTextPartsResult more = InboxTextParts.Find([text + " https://extra.example/"]);
        Assert.Equal(InboxTextParts.MaxParts, more.Parts.Count);
        Assert.True(more.HasMore);
        Assert.DoesNotContain(more.Parts, p => p.Text.Contains("extra", StringComparison.Ordinal));

        InboxTextPartsResult moreSnippets = InboxTextParts.Find([text, "`one more`"]);
        Assert.True(moreSnippets.HasMore);
    }

    [Fact]
    public void Repeats_do_not_count_toward_the_limit()
    {
        string text = string.Join(' ', Enumerable.Repeat("https://same.example/", 500));
        InboxTextPartsResult result = InboxTextParts.Find([text]);
        Assert.Single(result.Parts);
        Assert.False(result.HasMore);
    }

    public static TheoryData<string> HostileTexts()
    {
        const int N = 20_000;
        return new TheoryData<string>
        {
            string.Concat(Enumerable.Repeat("http://", N / 7)),
            string.Concat(Enumerable.Repeat("https://a@", N / 10)),
            "https://" + new string('a', N),
            "https://example.com/" + new string(')', N),
            "https://example.com/" + new string('(', N),
            "https://example.com/" + new string('.', N),
            string.Concat(Enumerable.Repeat("https://example.com/a...", N / 24)),
            string.Concat(Enumerable.Repeat("https://e\u202E.com ", N / 18)),
            new string('`', N),
            string.Concat(Enumerable.Repeat("` ", N / 2)),
            string.Concat(Enumerable.Repeat("`` ` ", N / 5)),
            string.Concat(Enumerable.Repeat("```` ``` `` ` ", N / 14)),
            string.Concat(Enumerable.Repeat("```\n", N / 4)),
            string.Concat(Enumerable.Repeat("`a`https://x.example/`b`", N / 24)),
            string.Concat(Enumerable.Repeat("[x](https://x.example/(", N / 23)),
            string.Concat(Enumerable.Repeat("https://", N / 8)) + new string('x', 100),
        };
    }

    [Theory]
    [MemberData(nameof(HostileTexts))]
    public void Hostile_text_of_twenty_thousand_characters_is_handled_quickly_and_in_bounds(string text)
    {
        var watch = Stopwatch.StartNew();
        InboxTextPartsResult result = InboxTextParts.Find([text]);
        watch.Stop();

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"took {watch.Elapsed}");
        Assert.True(result.Parts.Count <= InboxTextParts.MaxParts);
        Assert.All(result.Parts.Where(p => p.Kind == InboxTextPartKind.Address), p =>
        {
            Assert.True(p.Text.Length <= InboxTextParts.MaxAddressLength);
            Assert.Equal(p.Text, p.Target!.AbsoluteUri);
        });
    }

    [Fact]
    public void Doubling_the_text_does_not_more_than_roughly_double_the_work()
    {
        // A guard against a quadratic scan, which the fixed-time check above could miss on a fast machine.
        static TimeSpan Time(string text)
        {
            InboxTextParts.Find([text]); // warm up
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < 5; i++)
            {
                InboxTextParts.Find([text]);
            }

            return watch.Elapsed;
        }

        string unit = "`` ` ```` https://e\u202E.com https://a@b.example/ http://";
        TimeSpan small = Time(string.Concat(Enumerable.Repeat(unit, 400)));
        TimeSpan large = Time(string.Concat(Enumerable.Repeat(unit, 3200)));
        Assert.True(large < small * 40 + TimeSpan.FromMilliseconds(50), $"{small} then {large}");
    }
}
