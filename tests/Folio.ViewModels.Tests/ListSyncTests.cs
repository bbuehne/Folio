using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// Bringing a bound list to a new listing in place (<see cref="ListSync"/>, ADR 0861): the result equals a list built anew, rows
/// that are still there keep their object, each change is one collection change, equal entries are told apart, and the selection
/// finds its row or a neighbour.
/// </summary>
public sealed class ListSyncTests
{
    /// <summary>An entry: what it says and where it is.</summary>
    private sealed record Entry(string Text, int Line);

    private sealed class Row(Entry entry)
    {
        public Entry Entry { get; set; } = entry;
    }

    private static readonly ListSyncKey<Row, Entry>[] ByText = [new(r => r.Entry.Text, e => e.Text)];

    private static ObservableCollection<Row> Rows(params (string Text, int Line)[] entries) =>
        [.. entries.Select(e => new Row(new Entry(e.Text, e.Line)))];

    private static (List<NotifyCollectionChangedAction> Changes, Row? Selected) Sync(ObservableCollection<Row> rows, Row? selected, params (string Text, int Line)[] entries)
    {
        var changes = new List<NotifyCollectionChangedAction>();
        void Count(object? sender, NotifyCollectionChangedEventArgs e) => changes.Add(e.Action);
        rows.CollectionChanged += Count;
        Entry[] items = [.. entries.Select(e => new Entry(e.Text, e.Line))];
        Row? now = ListSync.Update(rows, items, ByText, (r, e) => r.Entry.Line == e.Line, e => new Row(e), (r, e) => r.Entry = e, selected: selected);
        rows.CollectionChanged -= Count;
        Assert.Equal(items, rows.Select(r => r.Entry));
        return (changes, now);
    }

    [Fact]
    public void The_same_listing_changes_nothing()
    {
        ObservableCollection<Row> rows = Rows(("a", 1), ("b", 2), ("b", 3));
        Row[] before = [.. rows];

        Assert.Empty(Sync(rows, null, ("a", 1), ("b", 2), ("b", 3)).Changes);
        Assert.Equal(before, rows);
    }

    [Fact]
    public void Lines_that_moved_keep_their_rows_without_a_collection_change()
    {
        ObservableCollection<Row> rows = Rows(("a", 1), ("b", 5), ("c", 9));
        Row[] before = [.. rows];

        Assert.Empty(Sync(rows, null, ("a", 11), ("b", 15), ("c", 19)).Changes);
        Assert.Equal(before, rows);
    }

    [Fact]
    public void One_entry_that_goes_to_the_other_end_is_one_move()
    {
        ObservableCollection<Row> rows = Rows(("a", 1), ("b", 2), ("c", 3), ("d", 4));
        Row a = rows[0];
        Assert.Equal([NotifyCollectionChangedAction.Move], Sync(rows, null, ("b", 1), ("c", 2), ("d", 3), ("a", 4)).Changes);
        Assert.Same(a, rows[3]);
        Assert.Equal([NotifyCollectionChangedAction.Move], Sync(rows, null, ("a", 1), ("b", 2), ("c", 3), ("d", 4)).Changes);
        Assert.Same(a, rows[0]);
    }

    [Fact]
    public void A_list_of_which_nothing_stays_is_cleared_once()
    {
        ObservableCollection<Row> rows = Rows(("a", 1), ("b", 2), ("c", 3));
        Assert.Equal([NotifyCollectionChangedAction.Reset, NotifyCollectionChangedAction.Add], Sync(rows, rows[1], ("x", 1)).Changes);
        Assert.Equal([NotifyCollectionChangedAction.Remove], Sync(rows, null).Changes);
    }

    /// <summary>Three entries that say the same at lines 5, 10 and 15; <paramref name="kept"/> is the old row each new one must be.</summary>
    [Theory]
    [InlineData(new[] { 10, 15, 20 }, new[] { 0, 1, 2 })] // five lines inserted above all: line 10 is still the first one's row
    [InlineData(new[] { 10, 15 }, new[] { 1, 2 })] // the first one was fixed on its line
    [InlineData(new[] { 9, 14 }, new[] { 1, 2 })] // the first one's line was deleted
    [InlineData(new[] { 5, 14 }, new[] { 0, 2 })] // the middle one's line was deleted
    [InlineData(new[] { 5, 10 }, new[] { 0, 1 })] // the last one was fixed
    [InlineData(new[] { 5, 10, 15, 20 }, new[] { 0, 1, 2, -1 })] // the agent appended one
    [InlineData(new[] { 5, 8, 11, 16 }, new[] { 0, -1, 1, 2 })] // one was inserted after the first
    [InlineData(new[] { 2, 6, 11, 16 }, new[] { -1, 0, 1, 2 })] // one was inserted before all
    public void Equal_entries_are_matched_as_one_edit_leaves_them(int[] lines, int[] kept)
    {
        ObservableCollection<Row> rows = Rows(("same", 5), ("same", 10), ("same", 15));
        Row[] before = [.. rows];

        Sync(rows, null, [.. lines.Select(l => ("same", l))]);

        Assert.Equal(kept, rows.Select(r => Array.IndexOf(before, r)));
    }

    [Fact]
    public void A_later_key_is_tried_only_for_what_the_stricter_one_left()
    {
        ObservableCollection<Row> rows = Rows(("a.md", 0), ("A.md", 0));
        Row lower = rows[0];
        Row upper = rows[1];
        ListSyncKey<Row, Entry>[] keys = [.. ByText, new(r => r.Entry.Text.ToUpperInvariant(), e => e.Text.ToUpperInvariant())];

        ListSync.Update(rows, [new Entry("A.md", 0), new Entry("A.MD", 0)], keys, (_, _) => true, e => new Row(e), (r, e) => r.Entry = e);

        Assert.Same(upper, rows[0]);
        Assert.Same(lower, rows[1]); // renamed in letter case only
    }

    [Theory]
    [InlineData("b", new[] { "a", "b", "c" }, "b")] // still there
    [InlineData("b", new[] { "a", "c", "d" }, "c")] // gone: the next one
    [InlineData("b", new[] { "a", "x", "c" }, "x")] // the row that took its place
    [InlineData("d", new[] { "a", "b", "c" }, "c")] // the last one went: the one before
    [InlineData("a", new[] { "c", "d" }, "c")]
    [InlineData("b", new[] { "z" }, "z")]
    [InlineData("b", new string[0], null)]
    [InlineData(null, new[] { "a" }, null)] // nothing was selected: nothing is
    public void The_selection_stays_or_goes_to_a_neighbour(string? selected, string[] after, string? expected)
    {
        ObservableCollection<Row> rows = Rows(("a", 1), ("b", 2), ("c", 3), ("d", 4));
        Row? row = rows.FirstOrDefault(r => r.Entry.Text == selected);

        Assert.Equal(expected, Sync(rows, row, [.. after.Select((t, i) => (t, i + 1))]).Selected?.Entry.Text);
    }

    [Fact]
    public void Random_changes_give_the_list_a_fresh_build_gives_with_no_more_changes_than_needed()
    {
        var random = new Random(927);
        ObservableCollection<Row> rows = [];
        for (int round = 0; round < 500; round++)
        {
            (string Text, int Line)[] next = [.. Enumerable.Range(0, random.Next(0, 14)).Select(i => (((char)('a' + random.Next(0, 8))).ToString(), i))];
            Row[] before = [.. rows];

            int changes = Sync(rows, null, next).Changes.Count; // asserts the result

            // As many rows are kept as the two lists have texts in common, and only those out of order move.
            int common = before.GroupBy(r => r.Entry.Text).Sum(g => Math.Min(g.Count(), next.Count(n => n.Text == g.Key)));
            int[] old = [.. rows.Select(r => Array.IndexOf(before, r)).Where(i => i >= 0)];
            Assert.Equal(common, old.Length);
            int removals = common == 0 && before.Length > 0 ? 1 : before.Length - common;
            Assert.Equal(removals + (next.Length - common) + (old.Length - Longest(old)), changes);
        }
    }

    private static int Longest(int[] values)
    {
        var best = new int[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            best[i] = 1 + Enumerable.Range(0, i).Where(j => values[j] < values[i]).Select(j => best[j]).DefaultIfEmpty(0).Max();
        }

        return best.DefaultIfEmpty(0).Max();
    }
}
