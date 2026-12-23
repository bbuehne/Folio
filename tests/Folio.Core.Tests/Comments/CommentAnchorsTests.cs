using System.Diagnostics;
using System.Text;
using Folio.Core.Comments;
using Folio.Core.Documents;
using Xunit;

namespace Folio.Core.Tests.Comments;

/// <summary>Finding a commented passage again after the text around it, or the passage, was rewritten (ADR 0869).</summary>
public sealed class CommentAnchorsTests
{
    private const string Guide =
        """
        # Deployment guide

        This guide explains how the service is installed on a new machine and what to check afterwards.

        ## Requirements

        - A machine with 8 GB of memory
        - Docker 25 or newer
        - TODO

        ## Installation

        The installer downloads the images, creates the database and starts the service. It takes about ten minutes on a normal connection, longer on a slow one.

        When the installer ends, open the status page and check that every line is green.

        ## Backups

        Backups run every night at two and are kept for thirty days in the storage account of the team.

        - TODO

        ## Support

        Write to the operations channel when something fails, and add the log of the last run.

        """;

    private const string Installer =
        "The installer downloads the images, creates the database and starts the service. It takes about ten minutes on a normal connection, longer on a slow one.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Lf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string Doc => Lf(Guide);

    /// <summary>The anchor of an occurrence of <paramref name="passage"/> (the first by default).</summary>
    private static CommentAnchor On(string text, string passage, int occurrence = 1)
    {
        int at = -1;
        for (int i = 0; i < occurrence; i++)
        {
            at = text.IndexOf(passage, at + 1, StringComparison.Ordinal);
            Assert.True(at >= 0, "the test's passage is not in its text");
        }

        return At(text, at, at + passage.Length);
    }

    private static CommentAnchor At(string text, int start, int end)
    {
        CommentAnchor? anchor = CommentAnchors.Create(text, RangeOf(text, start, end));
        Assert.NotNull(anchor);
        return anchor;
    }

    private static CommentRange RangeOf(string text, int start, int end)
    {
        (int startLine, int startColumn) = PositionOf(text, start);
        (int endLine, int endColumn) = PositionOf(text, end);
        return new CommentRange(startLine, startColumn, endLine, endColumn);
    }

    // Independent of the code under test: walks the text.
    private static (int Line, int Column) PositionOf(string text, int offset)
    {
        int line = 1, column = 1;
        for (int i = 0; i < offset; i++)
        {
            bool end = text[i] == '\n' || (text[i] == '\r' && !(i + 1 < text.Length && text[i + 1] == '\n'));
            (line, column) = end ? (line + 1, 1) : (line, column + 1);
        }

        return (line, column);
    }

    private static string Slice(string text, AnchorMatch match) => text[match.Start..match.End];

    private static AnchorMatch Expect(AnchorState state, string text, CommentAnchor anchor, string? passage, bool uncertain = false)
    {
        AnchorMatch match = CommentAnchors.Find(text, anchor, Ct);
        Assert.Equal(state, match.State);
        Assert.Equal(uncertain, match.Uncertain);
        if (state == AnchorState.Lost)
        {
            Assert.Null(match.Range);
            Assert.Equal((-1, -1), (match.Start, match.End));
        }
        else
        {
            Assert.Equal(RangeOf(text, match.Start, match.End), match.Range);
            if (passage is not null)
            {
                Assert.Equal(passage, Slice(text, match));
            }
        }

        return match;
    }

    // ---- making an anchor --------------------------------------------------------------------------------------------

    [Fact]
    public void Create_keeps_the_passage_its_surroundings_and_its_lines()
    {
        CommentAnchor anchor = On(Doc, Installer);
        int at = Doc.IndexOf(Installer, StringComparison.Ordinal);

        Assert.Equal(Installer, anchor.Quote);
        Assert.Equal(Installer.Length, anchor.Length);
        Assert.False(anchor.IsShortened);
        Assert.Equal(Doc.Substring(at - 200, 200), anchor.Before);
        Assert.Equal(Doc.Substring(at + Installer.Length, 200), anchor.After);
        Assert.Equal((13, 13), (anchor.StartLine, anchor.EndLine));
    }

    [Fact]
    public void Create_at_the_edges_of_the_text_has_empty_surroundings()
    {
        CommentAnchor whole = At("one\r\ntwo", 0, 8);
        Assert.Equal(("one\ntwo", "", "", 1, 2), (whole.Quote, whole.Before, whole.After, whole.StartLine, whole.EndLine));
        Assert.Equal("", At("one two", 0, 3).Before);
        Assert.Equal("", At("one two", 4, 7).After);
    }

    [Theory]
    [InlineData(1, 1, 1, 1)] // empty
    [InlineData(1, 3, 1, 2)] // backwards
    [InlineData(0, 1, 1, 2)]
    [InlineData(1, 0, 1, 2)]
    [InlineData(1, 1, 1, 5)] // past the end of the line
    [InlineData(1, 1, 3, 1)] // past the last line
    public void Create_refuses_a_range_that_is_not_a_passage(int startLine, int startColumn, int endLine, int endColumn) =>
        Assert.Null(CommentAnchors.Create("abc\r\nde", new CommentRange(startLine, startColumn, endLine, endColumn)));

    [Fact]
    public void Create_never_cuts_a_character_in_two()
    {
        const string text = "a😀b";
        Assert.Equal("😀", CommentAnchors.Create(text, new CommentRange(1, 3, 1, 4))!.Quote);
        Assert.Equal("a😀", CommentAnchors.Create(text, new CommentRange(1, 1, 1, 3))!.Quote);
        Assert.Null(CommentAnchors.Create("a\ud83dbc", new CommentRange(1, 1, 1, 4)));

        string emoji = string.Concat(Enumerable.Repeat("😀", 1500));
        CommentAnchor middle = At("x" + emoji + "yy" + emoji, 3001, 3003);
        Assert.Equal((200, 200), (middle.Before.Length, middle.After.Length));
        CommentAnchor odd = At("x" + emoji + "y😀" + emoji, 3001, 3002);
        Assert.True(CommentAnchors.IsValid(odd));
        CommentAnchor cut = CommentAnchors.Create(emoji + "yyy", new CommentRange(1, 3002, 1, 3003))!;
        Assert.Equal(199, cut.Before.Length); // 200 would start in the middle of a character
        Assert.True(CommentAnchors.IsValid(cut));
    }

    // ---- found -------------------------------------------------------------------------------------------------------

    [Fact]
    public void Found_when_nothing_changed_for_every_passage_kind()
    {
        Expect(AnchorState.Found, Doc, On(Doc, Installer), Installer);
        Expect(AnchorState.Found, Doc, On(Doc, "# Deployment guide"), "# Deployment guide");
        Expect(AnchorState.Found, Doc, At(Doc, 0, Doc.Length), Doc);
        Expect(AnchorState.Found, Doc, At(Doc, Doc.Length - 5, Doc.Length), Doc[^5..]);
        Expect(AnchorState.Found, "x", At("x", 0, 1), "x");
        Assert.Equal(9, Expect(AnchorState.Found, Doc, On(Doc, "- TODO", 1), "- TODO").Range!.Value.StartLine);
        Assert.Equal(21, Expect(AnchorState.Found, Doc, On(Doc, "- TODO", 2), "- TODO").Range!.Value.StartLine);
    }

    [Fact]
    public void Found_after_text_was_inserted_above_or_right_at_an_edge()
    {
        CommentAnchor anchor = On(Doc, Installer);
        Expect(AnchorState.Found, "---\ntitle: x\n---\n\n" + Doc, anchor, Installer);
        Expect(AnchorState.Found, Doc.Replace(Installer, "**Note:** " + Installer, StringComparison.Ordinal), anchor, Installer);
        Expect(AnchorState.Found, Doc.Replace(Installer, Installer + " Be patient.", StringComparison.Ordinal), anchor, Installer);
        Expect(AnchorState.Found, Doc.Replace(Installer, "A." + Installer + "B.", StringComparison.Ordinal), anchor, Installer);
    }

    [Fact]
    public void Found_when_a_paragraph_moved_to_another_place()
    {
        string moved = Doc.Replace(Installer + "\n\n", "", StringComparison.Ordinal) + "\n" + Installer + "\n";
        Expect(AnchorState.Found, moved, On(Doc, Installer), Installer);
    }

    [Fact]
    public void Found_with_line_ends_converted()
    {
        const string passage = "## Installation\n\nThe installer";
        CommentAnchor anchor = On(Doc, passage);
        foreach (string end in (string[])["\r\n", "\r"])
        {
            string converted = Doc.Replace("\n", end, StringComparison.Ordinal);
            AnchorMatch match = Expect(AnchorState.Found, converted, anchor, passage.Replace("\n", end, StringComparison.Ordinal));
            Assert.Equal(new CommentRange(11, 1, 13, 14), match.Range);
            Assert.Equal(anchor, CommentAnchors.Create(converted, match.Range!.Value));
        }
    }

    [Fact]
    public void Of_several_the_one_with_its_surroundings_wins_even_when_another_is_nearer()
    {
        CommentAnchor second = On(Doc, "- TODO", 2);
        string more = Doc.Replace("## Installation\n", "## Installation\n\n- TODO\n\ntext\n\ntext\n\ntext\n", StringComparison.Ordinal);
        AnchorMatch match = Expect(AnchorState.Found, more, second, "- TODO");
        Assert.Equal(more.LastIndexOf("- TODO", StringComparison.Ordinal), match.Start);
    }

    [Fact]
    public void A_tie_is_uncertain_unless_one_is_still_on_its_line()
    {
        string rows = string.Concat(Enumerable.Repeat("| a | b |\n", 200));
        CommentAnchor anchor = CommentAnchors.Create(rows, new CommentRange(100, 1, 100, 10))!;
        Assert.Equal(100, Expect(AnchorState.Found, rows, anchor, "| a | b |").Range!.Value.StartLine);

        // Every row left is as good as the others, and the old line is not one of them: nearest, and it says so.
        string shorter = "x\n" + string.Concat(Enumerable.Repeat("| a | b |\n", 60));
        Assert.Equal(AnchorState.Found, CommentAnchors.Find(shorter, anchor, Ct).State);
        Assert.True(CommentAnchors.Find(shorter, anchor, Ct).Uncertain);

        // All on one line: the line decides nothing.
        string oneLine = string.Concat(Enumerable.Repeat("ha ", 1000));
        Assert.True(CommentAnchors.Find(oneLine, At(oneLine, 1500, 1502), Ct).Uncertain);
    }

    [Fact]
    public void A_copy_of_the_paragraph_elsewhere_does_not_take_the_comment()
    {
        string copied = Installer + "\n\n" + Doc;
        AnchorMatch match = Expect(AnchorState.Found, copied, On(Doc, Installer), Installer);
        Assert.Equal(copied.LastIndexOf(Installer, StringComparison.Ordinal), match.Start);
    }

    // ---- changed -----------------------------------------------------------------------------------------------------

    [Fact]
    public void Changed_when_the_paragraph_was_reworded()
    {
        const string reworded = "Run `install.ps1`. It needs about ten minutes.";
        Expect(AnchorState.Changed, Doc.Replace(Installer, reworded, StringComparison.Ordinal), On(Doc, Installer), reworded);
    }

    [Fact]
    public void Changed_when_a_list_item_was_filled_in_though_the_same_words_stand_elsewhere()
    {
        // The comment is on the first "- TODO"; the agent does it. The second one is another item.
        string done = Doc.Replace("newer\n- TODO", "newer\n- A user with administrator rights", StringComparison.Ordinal);
        Expect(AnchorState.Changed, done, On(Doc, "- TODO", 1), "- A user with administrator rights");
        Expect(AnchorState.Found, done, On(Doc, "- TODO", 2), "- TODO");
    }

    [Fact]
    public void Changed_with_an_empty_range_when_the_passage_was_deleted()
    {
        AnchorMatch exact = Expect(AnchorState.Changed, Doc.Replace(Installer, "", StringComparison.Ordinal), On(Doc, Installer), "");
        Assert.Equal(13, exact.Range!.Value.StartLine);

        // As an agent does it, with one of the two blank lines: the place is the start of what follows.
        string tidy = Doc.Replace(Installer + "\n\n", "", StringComparison.Ordinal);
        AnchorMatch match = Expect(AnchorState.Changed, tidy, On(Doc, Installer), "");
        Assert.Equal(tidy.IndexOf("When the installer ends", StringComparison.Ordinal), match.Start);
    }

    [Fact]
    public void Changed_when_a_word_is_replaced_and_the_rest_of_its_paragraph_too()
    {
        // The text right beside the passage changed with it; what is further away still marks the place.
        const string reworded = "Setup fetches everything and is done in five minutes.";
        AnchorMatch match = Expect(
            AnchorState.Changed, Doc.Replace(Installer, reworded, StringComparison.Ordinal), On(Doc, "about ten minutes"), passage: null);
        string between = Slice(Doc.Replace(Installer, reworded, StringComparison.Ordinal), match);
        Assert.Contains(reworded, between, StringComparison.Ordinal);
        Assert.True(between.Length < reworded.Length + 120, between);
    }

    [Fact]
    public void Changed_at_the_start_and_at_the_end_of_the_document()
    {
        string title = Doc.Replace("# Deployment guide", "# How to deploy", StringComparison.Ordinal);
        Expect(AnchorState.Changed, title, On(Doc, "# Deployment guide"), "# How to deploy");

        const string last = "Write to the operations channel when something fails, and add the log of the last run.";
        Expect(AnchorState.Changed, Doc.Replace(last, "Call us.", StringComparison.Ordinal), On(Doc, last), "Call us.");
        Expect(AnchorState.Changed, "something else", At("all of it", 0, 9), "something else");
        Expect(AnchorState.Changed, "", At("all of it", 0, 9), "");
    }

    [Fact]
    public void Changed_when_the_passage_was_reflowed()
    {
        string wrapped = Installer.Replace("starts the", "starts the\n", StringComparison.Ordinal).Replace("\n ", "\n", StringComparison.Ordinal);
        Expect(AnchorState.Changed, Doc.Replace(Installer, wrapped, StringComparison.Ordinal), On(Doc, Installer), wrapped);
    }

    [Fact]
    public void Changed_is_uncertain_when_far_more_stands_there_than_the_passage()
    {
        const string last = "Write to the operations channel when something fails, and add the log of the last run.";
        string grown = Doc.Replace(last, "Call us.", StringComparison.Ordinal) + string.Concat(Enumerable.Repeat("\nAnother section with text.\n", 60));
        Expect(AnchorState.Changed, grown, On(Doc, last), passage: null, uncertain: true);
    }

    // ---- lost --------------------------------------------------------------------------------------------------------

    [Fact]
    public void Lost_when_neither_the_passage_nor_both_sides_are_left()
    {
        CommentAnchor anchor = On(Doc, Installer);
        Expect(AnchorState.Lost, "", anchor, null);
        Expect(AnchorState.Lost, "Something entirely different.\n", anchor, null);
        int at = Doc.IndexOf(Installer, StringComparison.Ordinal);
        Expect(AnchorState.Lost, Doc[..at] + "New ending.\n", anchor, null); // only the text before is left
        Expect(AnchorState.Lost, "New start.\n" + Doc[(at + Installer.Length)..], anchor, null); // only the text after
    }

    [Fact]
    public void Lost_when_the_surroundings_are_ambiguous_or_out_of_order()
    {
        CommentAnchor anchor = On(Doc, Installer);
        string without = Doc.Replace(Installer, "Reworded.", StringComparison.Ordinal);
        Expect(AnchorState.Lost, without + "\n" + without, anchor, null); // two places are equally good

        int at = Doc.IndexOf(Installer, StringComparison.Ordinal);
        string swapped = Doc[(at + Installer.Length)..] + "\nReworded.\n" + Doc[..at];
        Expect(AnchorState.Lost, swapped, anchor, null);
    }

    [Fact]
    public void A_short_passage_whose_surroundings_are_gone_is_never_certain()
    {
        AnchorMatch match = CommentAnchors.Find("A new text. It says TODO somewhere.", On(Doc, "TODO"), Ct);
        Assert.Equal(AnchorState.Found, match.State);
        Assert.True(match.Uncertain);
    }

    // ---- long passages -----------------------------------------------------------------------------------------------

    [Fact]
    public void A_long_passage_is_found_by_both_ends_and_a_change_in_its_middle_is_noticed()
    {
        string body = string.Join("\n", Enumerable.Range(1, 400).Select(i => $"Line {i} of the long part."));
        string text = Doc + body + "\n\n" + Doc.Replace("e", "E", StringComparison.Ordinal);
        CommentAnchor anchor = On(text, body);

        Assert.True(anchor.IsShortened);
        Assert.Equal((1000, 1000, body.Length), (anchor.Quote.Length, anchor.QuoteEnd!.Length, anchor.Length));
        Expect(AnchorState.Found, "new first line\n" + text, anchor, body);
        Expect(AnchorState.Found, text.Replace("\n", "\r\n", StringComparison.Ordinal), anchor, body.Replace("\n", "\r\n", StringComparison.Ordinal));

        string sameLength = body.Replace("Line 200 of", "Line 999 of", StringComparison.Ordinal);
        Expect(AnchorState.Changed, text.Replace(body, sameLength, StringComparison.Ordinal), anchor, sameLength);
        string shorter = body.Replace("Line 200 of the long part.\n", "", StringComparison.Ordinal);
        Expect(AnchorState.Changed, text.Replace(body, shorter, StringComparison.Ordinal), anchor, shorter);
    }

    // ---- properties --------------------------------------------------------------------------------------------------

    [Fact]
    public void A_found_range_always_holds_exactly_the_passage_in_the_original_line_ends()
    {
        var random = new Random(8690);
        int found = 0, changed = 0, lost = 0;
        for (int round = 0; round < 3000; round++)
        {
            string text = RandomText(random, random.Next(1, 60));
            int start = random.Next(0, text.Length), end = random.Next(start + 1, Math.Min(text.Length, start + 120) + 1);
            if (CutsLineEnd(text, start) || CutsLineEnd(text, end) || CutsPair(text, start) || CutsPair(text, end))
            {
                continue; // no selection of the editor starts or ends inside a line end or a character
            }

            CommentAnchor anchor = At(text, start, end);
            Assert.True(CommentAnchors.IsValid(anchor));
            string quote = Normalize(text[start..end]);
            Assert.Equal(quote, anchor.Quote);

            // The same text: always found, and right here unless it says it is not sure.
            AnchorMatch same = CommentAnchors.Find(text, anchor, Ct);
            Assert.Equal(AnchorState.Found, same.State);
            Assert.True(same.Uncertain || same.Start == start, $"round {round}");

            string edited = RandomEdits(random, text);
            AnchorMatch match = CommentAnchors.Find(edited, anchor, Ct);
            found += match.State == AnchorState.Found ? 1 : 0;
            changed += match.State == AnchorState.Changed ? 1 : 0;
            lost += match.State == AnchorState.Lost ? 1 : 0;
            if (match.State == AnchorState.Lost)
            {
                continue;
            }

            Assert.InRange(match.Start, 0, match.End);
            Assert.InRange(match.End, match.Start, edited.Length);
            Assert.False(CutsLineEnd(edited, match.Start) || CutsLineEnd(edited, match.End), $"round {round}: inside a line end");
            Assert.Equal(RangeOf(edited, match.Start, match.End), match.Range);
            if (match.State == AnchorState.Found)
            {
                Assert.Equal(quote, Normalize(Slice(edited, match)));
            }
        }

        Assert.True(found > 500 && changed > 50 && lost > 5, $"the edits do not cover the three states: {found}, {changed}, {lost}");
    }

    private static bool CutsLineEnd(string text, int at) => at > 0 && at < text.Length && text[at - 1] == '\r' && text[at] == '\n';

    private static bool CutsPair(string text, int at) => at > 0 && at < text.Length && char.IsSurrogatePair(text[at - 1], text[at]);

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static string RandomText(Random random, int lines)
    {
        string[] words = ["alpha", "beta", "gamma", "delta", "TODO", "😀", "über", "- item", "|"];
        string[] ends = ["\r\n", "\n", "\r", "\r\n\r\n", "\n\n"];
        var text = new StringBuilder();
        for (int i = 0; i < lines; i++)
        {
            for (int w = random.Next(0, 9); w > 0; w--)
            {
                text.Append(words[random.Next(words.Length)]).Append(random.Next(4) == 0 ? random.Next(100).ToString(System.Globalization.CultureInfo.InvariantCulture) : "").Append(' ');
            }

            text.Append(ends[random.Next(ends.Length)]);
        }

        return text.ToString();
    }

    private static string RandomEdits(Random random, string text)
    {
        for (int edits = random.Next(1, 5); edits > 0; edits--)
        {
            int at = random.Next(0, text.Length + 1);
            int length = Math.Min(random.Next(0, 40), text.Length - at);
            text = random.Next(5) switch
            {
                0 => text.Insert(at, RandomText(random, 2)),
                1 => text.Remove(at, length),
                2 => text.Remove(at, length).Insert(at, "reworded "),
                3 => text.Replace("\r\n", "\n", StringComparison.Ordinal),
                _ => text[at..] + text[..at],
            };
        }

        return text;
    }

    // ---- cost --------------------------------------------------------------------------------------------------------

    [Fact]
    public void Repeated_text_of_megabytes_takes_bounded_time()
    {
        string all = new('a', 5_000_000);
        string tricky = new string('a', 999) + "b" + new string('a', 1000);
        CommentAnchor[] anchors =
        [
            At(all, 2_000_000, 2_002_000),
            At(all, 2_000_000, 2_000_001),
            At(all, 1_000_000, 4_000_000), // kept shortened: every position matches both ends
            At(tricky, 0, tricky.Length),
            On(Doc, Installer),
        ];

        var watch = Stopwatch.StartNew();
        IReadOnlyList<AnchorMatch> matches = CommentAnchors.FindAll(all, anchors, Ct);
        watch.Stop();

        Assert.All(matches.Take(3), m => Assert.True(m is { State: AnchorState.Found, Uncertain: true }));
        Assert.Equal(AnchorState.Lost, matches[4].State);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"took {watch.Elapsed}");
        TestContext.Current.TestOutputHelper?.WriteLine($"5 anchors in 5 MB of one character: {watch.Elapsed}");
    }

    [Fact]
    public void Find_can_be_cancelled()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => CommentAnchors.Find(Doc, On(Doc, Installer), stop.Token));
    }

    [Fact]
    public void Offsets_agree_with_the_document_model()
    {
        string text = File.ReadAllText(TestFilesCopy(), Encoding.UTF8);
        TextDocument document = DocumentCodec.Decode(Encoding.UTF8.GetBytes(text), cancellationToken: Ct).Document!;
        for (int line = 1; line <= document.LineCount; line++)
        {
            string content = document.GetLineText(line);
            if (content.Trim().Length < 4)
            {
                continue;
            }

            CommentAnchor anchor = CommentAnchors.Create(document.Text, new CommentRange(line, 1, line, content.Length + 1))!;
            AnchorMatch match = CommentAnchors.Find(document.Text, anchor, Ct);
            Assert.Equal(content, Slice(document.Text, match));
            Assert.Equal(new CommentRange(line, 1, line, content.Length + 1), match.Range);
        }
    }

    private static string TestFilesCopy() => Folio.Core.Tests.Documents.TestFiles.Fixture("encoding", "mixed-line-endings.md"); // read only
}
