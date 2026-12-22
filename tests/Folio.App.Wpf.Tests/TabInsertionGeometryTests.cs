using System.Windows;
using Folio.App.Wpf.Controls;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Where a dragged tab lands when the tab strip wraps onto several rows (folio-5xd.5, ADR 0140 addendum): pure geometry on
/// rectangles, so rows of different tab widths, gaps after the last tab of a row and a pointer above, below or between rows are
/// all checked without a window.
/// </summary>
public sealed class TabInsertionGeometryTests
{
    // Row 1 (y 0..30): A 0..100, B 100..220, C 220..300.  Row 2 (y 30..60): D 0..150, E 150..200.  The strip is 600 wide.
    private static readonly Rect[] TwoRows =
    [
        new(0, 0, 100, 30), new(100, 0, 120, 30), new(220, 0, 80, 30),
        new(0, 30, 150, 30), new(150, 30, 50, 30),
    ];

    [Theory]
    [InlineData(10, 15, 0, 0, false)]    // left half of A
    [InlineData(60, 15, 1, 1, false)]    // right half of A: before B
    [InlineData(150, 15, 1, 1, false)]   // right of A's centre, left of B's: before B
    [InlineData(280, 15, 3, 2, true)]    // right half of C: after C, on row 1
    [InlineData(550, 15, 3, 2, true)]    // the gap after the last tab of row 1: after C, still row 1
    [InlineData(10, 45, 3, 3, false)]    // left half of D: before D, on row 2
    [InlineData(100, 45, 4, 4, false)]   // right half of D: before E
    [InlineData(190, 45, 5, 4, true)]    // right half of E: after E
    [InlineData(550, 45, 5, 4, true)]    // the gap after the last tab of row 2
    public void The_slot_and_the_mark_follow_the_row_under_the_pointer(double x, double y, int slot, int markTab, bool after)
    {
        TabInsertion at = TabInsertionGeometry.Locate(TwoRows, new Point(x, y));

        Assert.Equal(new TabInsertion(slot, markTab, after), at);
    }

    [Fact]
    public void A_point_x_alone_cannot_tell_the_rows_apart_but_y_can()
    {
        Point row1 = new(60, 10);
        Point row2 = new(60, 50);

        Assert.Equal(1, TabInsertionGeometry.Locate(TwoRows, row1).Slot);
        Assert.Equal(3, TabInsertionGeometry.Locate(TwoRows, row2).Slot); // left of D's centre: before D, on row 2
    }

    [Fact]
    public void A_pointer_above_the_rows_uses_the_first_row_and_below_them_the_last()
    {
        Assert.Equal(new TabInsertion(0, 0, false), TabInsertionGeometry.Locate(TwoRows, new Point(5, -50)));
        Assert.Equal(new TabInsertion(5, 4, true), TabInsertionGeometry.Locate(TwoRows, new Point(500, 500)));
        Assert.Equal(new TabInsertion(3, 3, false), TabInsertionGeometry.Locate(TwoRows, new Point(5, 500)));
    }

    [Fact]
    public void A_pointer_in_the_gap_between_rows_picks_the_nearer_row_and_the_upper_one_on_a_tie()
    {
        // Rows 10 apart: row 1 y 0..30, row 2 y 40..70.
        Rect[] spaced = [new(0, 0, 100, 30), new(100, 0, 100, 30), new(0, 40, 100, 30), new(100, 40, 100, 30)];

        Assert.Equal(new TabInsertion(0, 0, false), TabInsertionGeometry.Locate(spaced, new Point(10, 33))); // nearer row 1
        Assert.Equal(new TabInsertion(2, 2, false), TabInsertionGeometry.Locate(spaced, new Point(10, 37))); // nearer row 2
        Assert.Equal(new TabInsertion(0, 0, false), TabInsertionGeometry.Locate(spaced, new Point(10, 35))); // tie: upper
    }

    [Fact]
    public void The_selected_tab_standing_a_little_taller_stays_in_its_row()
    {
        // The selected tab is drawn 2 px higher than the others of its row.
        Rect[] tabs = [new(0, 2, 100, 28), new(100, 4, 100, 26), new(200, 4, 100, 26), new(0, 34, 100, 26)];

        Assert.Equal(new TabInsertion(3, 2, true), TabInsertionGeometry.Locate(tabs, new Point(290, 15))); // after the third tab of row 1
        Assert.Equal(new TabInsertion(3, 3, false), TabInsertionGeometry.Locate(tabs, new Point(10, 45)));
    }

    [Fact]
    public void The_row_of_the_selected_tab_may_be_drawn_below_the_other_rows_and_the_rows_are_still_found_by_height()
    {
        // WPF's tab panel puts the row with the selected tab next to the content: here the first run of tabs (A..C) is the lower row.
        Rect[] swapped =
        [
            new(0, 30, 100, 30), new(100, 30, 120, 30), new(220, 30, 80, 30),
            new(0, 0, 150, 30), new(150, 0, 50, 30),
        ];

        Assert.Equal(new TabInsertion(3, 3, false), TabInsertionGeometry.Locate(swapped, new Point(10, 15)));  // top row: D, E
        Assert.Equal(new TabInsertion(5, 4, true), TabInsertionGeometry.Locate(swapped, new Point(400, 15)));
        Assert.Equal(new TabInsertion(1, 1, false), TabInsertionGeometry.Locate(swapped, new Point(60, 45)));  // bottom row: A, B, C
        Assert.Equal(new TabInsertion(3, 2, true), TabInsertionGeometry.Locate(swapped, new Point(400, 45)));
        Assert.Equal(new TabInsertion(3, 3, false), TabInsertionGeometry.Locate(swapped, new Point(10, -40)));  // above everything: the top row
        Assert.Equal(new TabInsertion(3, 2, true), TabInsertionGeometry.Locate(swapped, new Point(400, 400)));  // below everything: the lowest row
    }

    [Fact]
    public void One_row_behaves_as_before_for_any_y()
    {
        Rect[] one = [new(0, 100, 100, 30), new(100, 100, 100, 30), new(200, 100, 100, 30)];

        foreach (double y in new[] { 0.0, 99, 115, 131, 900 })
        {
            Assert.Equal(0, TabInsertionGeometry.Locate(one, new Point(10, y)).Slot);
            Assert.Equal(1, TabInsertionGeometry.Locate(one, new Point(60, y)).Slot);
            Assert.Equal(3, TabInsertionGeometry.Locate(one, new Point(900, y)).Slot);
            Assert.Equal(0, TabInsertionGeometry.Locate(one, new Point(-30, y)).Slot);
        }

        Assert.Equal(new TabInsertion(3, 2, true), TabInsertionGeometry.Locate(one, new Point(900, 115)));
    }

    [Fact]
    public void No_tabs_means_slot_zero_and_no_mark()
    {
        Assert.Equal(new TabInsertion(0, -1, false), TabInsertionGeometry.Locate([], new Point(5, 5)));
    }

    [Fact]
    public void Right_to_left_counts_from_the_right_edge()
    {
        // One row laid out right to left: A 200..300, B 100..200, C 0..100.
        Rect[] rtl = [new(200, 0, 100, 30), new(100, 0, 100, 30), new(0, 0, 100, 30)];

        Assert.Equal(new TabInsertion(0, 0, false), TabInsertionGeometry.Locate(rtl, new Point(290, 15), rightToLeft: true));
        Assert.Equal(new TabInsertion(1, 1, false), TabInsertionGeometry.Locate(rtl, new Point(240, 15), rightToLeft: true));
        Assert.Equal(new TabInsertion(3, 2, true), TabInsertionGeometry.Locate(rtl, new Point(-10, 15), rightToLeft: true));
    }

    [Theory]
    [InlineData(0, false, false, 0)]   // before A, left to right: A's left edge
    [InlineData(2, true, false, 300)]  // after C: C's right edge
    [InlineData(0, false, true, 300)]  // right to left: before the first tab is its right edge
    [InlineData(2, true, true, 0)]     // right to left: after the last tab is its left edge
    public void The_bar_sits_on_the_edge_of_the_tab_it_is_marked_against(int markTab, bool after, bool rtl, double x)
    {
        Rect[] tabs = [new(0, 0, 100, 30), new(100, 0, 120, 30), new(220, 0, 80, 30)];
        Rect[] rtlTabs = [new(200, 0, 100, 30), new(80, 0, 120, 30), new(0, 0, 80, 30)];

        Rect bar = TabInsertionGeometry.Bar(rtl ? rtlTabs : tabs, markTab, after, rtl);

        Assert.Equal(x, bar.X);
        Assert.Equal(0, bar.Y);
        Assert.Equal(30, bar.Height);
    }

    [Fact]
    public void The_bar_is_drawn_on_the_row_it_was_marked_on()
    {
        TabInsertion endOfRowOne = TabInsertionGeometry.Locate(TwoRows, new Point(550, 15));
        TabInsertion startOfRowTwo = TabInsertionGeometry.Locate(TwoRows, new Point(10, 45));

        // The same slot (3) on two rows: two different places.
        Assert.Equal(endOfRowOne.Slot, startOfRowTwo.Slot);
        Assert.Equal((300.0, 0.0), (TabInsertionGeometry.Bar(TwoRows, endOfRowOne.MarkTab, endOfRowOne.After, false).X, TabInsertionGeometry.Bar(TwoRows, endOfRowOne.MarkTab, endOfRowOne.After, false).Y));
        Assert.Equal((0.0, 30.0), (TabInsertionGeometry.Bar(TwoRows, startOfRowTwo.MarkTab, startOfRowTwo.After, false).X, TabInsertionGeometry.Bar(TwoRows, startOfRowTwo.MarkTab, startOfRowTwo.After, false).Y));
    }

    [Fact]
    public void A_drag_over_the_second_row_reorders_to_the_slot_in_that_row_and_marks_it_there()
    {
        var strip = new TabStripTarget("A", new Rect(0, 0, 600, 60), TwoRows);
        var drag = new TabDragTracker(strip, sourceIndex: 0, start: new Point(50, 15), new NoStrips(), new Size(4, 4), tearOffDistance: 40, stripSlop: 12);

        TabDragDecision overE = drag.Move(new Point(190, 45)); // right half of E (the last tab, row 2)
        Assert.Equal(TabDragAction.Reorder, overE.Action);
        Assert.Equal(5, overE.Slot);
        Assert.Equal(4, overE.Index);
        Assert.Equal((4, true), (overE.MarkTab, overE.MarkAfter));

        TabDragDecision overD = drag.Move(new Point(10, 45)); // before D, on row 2
        Assert.Equal(3, overD.Slot);
        Assert.Equal(2, overD.Index);
        Assert.Equal((3, false), (overD.MarkTab, overD.MarkAfter));

        TabDragDecision gapRowOne = drag.Move(new Point(550, 15)); // gap after C on row 1: not row 2
        Assert.Equal(3, gapRowOne.Slot);
        Assert.Equal((2, true), (gapRowOne.MarkTab, gapRowOne.MarkAfter));
    }

    [Fact]
    public void Another_windows_wrapped_strip_is_located_by_row_too()
    {
        var b = new TabStripTarget("B", new Rect(1000, 0, 600, 60),
            [new(1000, 0, 100, 30), new(1100, 0, 100, 30), new(1000, 30, 100, 30)]);
        var source = new TabStripTarget("A", new Rect(0, 400, 600, 30), [new(0, 400, 100, 30), new(100, 400, 100, 30)]);
        var drag = new TabDragTracker(source, 0, new Point(50, 415), new OneStrip(b), new Size(4, 4), 40, 12);

        TabDragDecision second = drag.Move(new Point(1010, 45)); // left half of the only tab on B's second row

        Assert.Equal(TabDragAction.MoveToWindow, second.Action);
        Assert.Equal(2, second.Index);
        Assert.Equal((2, false), (second.MarkTab, second.MarkAfter));
    }

    private sealed class NoStrips : ITabStripLocator
    {
        public TabStripTarget? StripAt(Point screenPoint) => null;
    }

    private sealed class OneStrip(TabStripTarget strip) : ITabStripLocator
    {
        public TabStripTarget? StripAt(Point screenPoint) => strip.Strip.Contains(screenPoint) ? strip : null;
    }
}
