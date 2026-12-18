using Xunit;
using Folio.ViewModels.Search;

namespace Folio.ViewModels.Tests;

public sealed class ReplacePreviewWindowTests
{
    private static int Total(ReplacePreviewWindow w) => (w.Prefix + w.Removed + w.Inserted + w.Suffix).Length;

    [Fact]
    public void A_short_line_is_shown_whole()
    {
        ReplacePreviewWindow w = ReplacePreviewWindow.Create("one ", "fox", "cat", " ran");
        Assert.Equal(("one ", "fox", "cat", " ran"), (w.Prefix, w.Removed, w.Inserted, w.Suffix));
    }

    [Fact]
    public void A_match_at_the_start_has_no_prefix_and_a_cut_suffix()
    {
        ReplacePreviewWindow w = ReplacePreviewWindow.Create("", "fox", "cat", new string('x', 80));
        Assert.Equal(string.Empty, w.Prefix);
        Assert.EndsWith("…", w.Suffix, StringComparison.Ordinal);
        Assert.InRange(Total(w), 1, ReplacePreviewWindow.Budget + 1);
    }

    [Fact]
    public void A_match_at_the_end_has_an_empty_suffix_and_a_prefix_from_a_word_start()
    {
        string prefix = string.Join(' ', Enumerable.Repeat("lorem", 12)) + " ";
        ReplacePreviewWindow w = ReplacePreviewWindow.Create(prefix, "fox", "cat", "");
        Assert.StartsWith("…lorem", w.Prefix, StringComparison.Ordinal);
        Assert.EndsWith("lorem ", w.Prefix, StringComparison.Ordinal);
        Assert.InRange(w.Prefix.Length, 2, FindInFilesMatchViewModel.KeptContextBefore + 1);
        Assert.Equal((string.Empty, "fox", "cat"), (w.Suffix, w.Removed, w.Inserted));
    }

    [Fact]
    public void A_match_in_the_middle_of_a_very_long_line_keeps_the_change_in_view()
    {
        ReplacePreviewWindow w = ReplacePreviewWindow.Create(
            "…" + new string('a', 39), "needle", "pin", new string('b', 80));
        Assert.StartsWith("…", w.Prefix, StringComparison.Ordinal);
        Assert.Equal(("needle", "pin"), (w.Removed, w.Inserted));
        Assert.EndsWith("…", w.Suffix, StringComparison.Ordinal);
        Assert.InRange(Total(w), 1, ReplacePreviewWindow.Budget + 1);
    }

    [Fact]
    public void Indentation_is_dropped_from_the_prefix()
    {
        Assert.Equal("x ", ReplacePreviewWindow.Create("    x ", "a", "b", "").Prefix);
    }

    [Fact]
    public void A_match_longer_than_the_window_is_cut_and_the_replacement_is_still_visible()
    {
        ReplacePreviewWindow w = ReplacePreviewWindow.Create("p ", new string('m', 120), "NEW", " tail");
        Assert.Equal(ReplacePreviewWindow.MaxSpan, w.Removed.Length);
        Assert.EndsWith("…", w.Removed, StringComparison.Ordinal);
        Assert.Equal("NEW", w.Inserted);
        Assert.NotEmpty(w.Suffix);
    }

    [Fact]
    public void A_long_replacement_is_cut_too_and_both_sides_stay_visible()
    {
        ReplacePreviewWindow w = ReplacePreviewWindow.Create("", "old", new string('r', 120), new string('s', 80));
        Assert.Equal("old", w.Removed);
        Assert.Equal(ReplacePreviewWindow.MaxSpan, w.Inserted.Length);
        Assert.True(w.Suffix.Length >= ReplacePreviewWindow.MinSuffix);
    }

    [Fact]
    public void Two_matches_on_one_line_each_get_their_own_window()
    {
        // the line "fox fox" planned as two edits: the second row's prefix holds the first match's original text
        ReplacePreviewWindow first = ReplacePreviewWindow.Create("", "fox", "cat", " fox");
        ReplacePreviewWindow second = ReplacePreviewWindow.Create("fox ", "fox", "cat", "");
        Assert.Equal(("", "fox", "cat", " fox"), (first.Prefix, first.Removed, first.Inserted, first.Suffix));
        Assert.Equal(("fox ", "fox", "cat", ""), (second.Prefix, second.Removed, second.Inserted, second.Suffix));
    }

    [Fact]
    public void Surrogate_pairs_are_never_split_by_a_cut()
    {
        string pair = "\U0001F98A"; // fox emoji, two UTF-16 units
        // every offset of the cut point: the cut parts must hold no lone surrogate
        for (int pad = 0; pad < 3; pad++)
        {
            string text = new string('a', pad) + string.Concat(Enumerable.Repeat(pair, 60));
            ReplacePreviewWindow w = ReplacePreviewWindow.Create(text, text, text, text);
            foreach (string part in new[] { w.Prefix, w.Removed, w.Inserted, w.Suffix })
            {
                AssertNoLoneSurrogate(part);
            }
        }
    }

    [Fact]
    public void Tabs_are_shown_as_single_spaces()
    {
        ReplacePreviewWindow w = ReplacePreviewWindow.Create("\t\ta\tb", "x\ty", "p\tq", "\tz");
        Assert.Equal(("a b", "x y", "p q", " z"), (w.Prefix, w.Removed, w.Inserted, w.Suffix));
    }

    private static void AssertNoLoneSurrogate(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]))
            {
                Assert.True(i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]), "lone high surrogate");
                i++;
            }
            else
            {
                Assert.False(char.IsLowSurrogate(text[i]), "lone low surrogate");
            }
        }
    }
}
