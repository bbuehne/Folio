using Folio.Core.Comments;
using Folio.Core.Ipc;
using Xunit;

namespace Folio.Core.Tests.Comments;

/// <summary>What a person and an agent may write in a comment (ADR 0869): the agent's text is untrusted.</summary>
public sealed class CommentTextTests
{
    [Theory]
    [InlineData("Done: section 2 now has a table.\n\tIndented <b>not bold</b> [no](https://link.example)")]
    [InlineData("Größe geändert, 完成しました, Готово")]
    [InlineData("❤️ 1️⃣ 👩‍💻 ❤️‍🔥 👍🏽")] // variation selectors and joiners inside emoji
    [InlineData("می‌خواهم")] // Persian needs the zero-width non-joiner
    [InlineData("क्‍ष")] // a joiner after a combining sign
    public void Ordinary_text_is_accepted_from_both(string text)
    {
        Assert.Null(CommentText.ProblemWithPersonText(text));
        Assert.Null(CommentText.ProblemWithAgentText(text));
    }

    [Theory]
    [InlineData("a\u200Bb")] // zero-width space
    [InlineData("a\u200Db")] // a joiner that joins nothing
    [InlineData("\u200Dx")]
    [InlineData("я\u200D\u200Dя")]
    [InlineData("a\u202Eb")] // direction override
    [InlineData("a\u2066b\u2069")]
    [InlineData("a\u200Fb")]
    [InlineData("a\u061Cb")]
    [InlineData("a\u00ADb")] // soft hyphen
    [InlineData("\uFEFFa")]
    [InlineData("a\U000E0041b")] // tag
    [InlineData("a\U000E0101b")] // variation selector supplement
    [InlineData("❤\uFE0F\uFE0E")] // a run of selectors
    [InlineData("a \uFE0F")]
    [InlineData("a\u2028b")]
    [InlineData("a\u3164b")] // an empty letter
    public void An_agent_cannot_write_what_cannot_be_seen_but_a_person_may_paste_it(string text)
    {
        Assert.Contains("cannot be seen", CommentText.ProblemWithAgentText(text), StringComparison.Ordinal);
        Assert.Null(CommentText.ProblemWithPersonText(text));
    }

    [Theory]
    [InlineData("a\0b")]
    [InlineData("a\u001B[31mb")]
    [InlineData("a\u0085b")]
    [InlineData("a\rb")] // line ends are normalized before the check
    [InlineData("")]
    [InlineData(" \n\t ")]
    [InlineData(null)]
    public void Control_characters_broken_and_empty_text_are_refused_from_both(string? text)
    {
        Assert.NotNull(CommentText.ProblemWithPersonText(text));
        Assert.NotNull(CommentText.ProblemWithAgentText(text));
    }

    [Fact]
    public void Half_a_character_is_refused_from_both() // not theory data: the runner writes those as UTF-8, which cannot hold them
    {
        foreach (string text in (string[])["a\ud83d", "\ude00a", "a\ude00\ud83db"])
        {
            Assert.NotNull(CommentText.ProblemWithPersonText(text));
            Assert.NotNull(CommentText.ProblemWithAgentText(text));
        }
    }

    [Fact]
    public void Length_limit_counts_a_line_end_once()
    {
        string longest = string.Concat(Enumerable.Repeat("a\r\n", 1999)) + "ab";
        Assert.Null(CommentText.ProblemWithPersonText(CommentText.NormalizeLineEnds(longest)));
        Assert.NotNull(CommentText.ProblemWithPersonText(CommentText.NormalizeLineEnds(longest) + "\nab"));
    }

    [Fact]
    public void Names_are_one_visible_line_and_the_cleaned_client_name_always_fits()
    {
        Assert.Null(CommentText.ProblemWithAgentName("claude-code 2.1.0"));
        Assert.NotNull(CommentText.ProblemWithAgentName("a\nb"));
        Assert.NotNull(CommentText.ProblemWithAgentName("a\u202Eb"));
        Assert.NotNull(CommentText.ProblemWithAgentName(" "));
        foreach (string? raw in (string?[])[null, "", "\u202Eevil\u0007", new string('x', 500), "a\nb\u200Bc", "😀"])
        {
            Assert.Null(CommentText.ProblemWithAgentName(ScreenshotConsent.CleanClientName(raw)));
        }
    }
}
