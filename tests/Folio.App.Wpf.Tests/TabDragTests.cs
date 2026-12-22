using System.Windows;
using System.Windows.Controls;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Services;
using Folio.App.Wpf.Tests.Infrastructure;
using Folio.Core.Session;
using Folio.ViewModels;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Tab drag (folio-72m.10, ADR 0140) without real input (ADR 0072): the drag state machine with synthetic screen points
/// and fake window bounds, the tab strip control driven through its drag entry points in a non-activating window, and
/// the drop handler on real view models.
/// </summary>
public sealed class TabDragTests
{
    // Three 100 px tabs in a strip at y 100..130, x 0..600; the source window's id is "A".
    private static readonly Rect[] ThreeTabs = [new(0, 100, 100, 30), new(100, 100, 100, 30), new(200, 100, 100, 30)];
    private static readonly TabStripTarget SourceStrip = new("A", new Rect(0, 100, 600, 30), ThreeTabs);
    private static readonly Size Threshold = new(4, 4);

    private static TabDragTracker Tracker(int sourceIndex, Point start, params TabStripTarget[] others) =>
        new(SourceStrip, sourceIndex, start, new FakeLocator(others), Threshold, tearOffDistance: 40, stripSlop: 12);

    // ---- state machine ----

    [Fact]
    public void Below_the_threshold_nothing_happens_and_a_release_there_is_a_click()
    {
        TabDragTracker drag = Tracker(0, new Point(50, 115));

        Assert.Equal(TabDragAction.None, drag.Move(new Point(53, 117)).Action);
        Assert.False(drag.IsDragging);
        TabDragDecision drop = drag.Drop(new Point(52, 112));

        Assert.Equal(TabDragAction.None, drop.Action);
        Assert.False(drag.IsDragging);
        Assert.True(drag.IsFinished);
    }

    [Fact]
    public void Past_the_threshold_on_either_axis_the_drag_starts_and_stays_started()
    {
        TabDragTracker horizontal = Tracker(0, new Point(50, 115));
        horizontal.Move(new Point(54, 115));
        Assert.True(horizontal.IsDragging);
        horizontal.Move(new Point(50, 115)); // back over the start: still a drag (drop there = no change)
        Assert.True(horizontal.IsDragging);

        TabDragTracker vertical = Tracker(0, new Point(50, 115));
        vertical.Move(new Point(50, 119));
        Assert.True(vertical.IsDragging);
    }

    [Theory]
    [InlineData(10, 0)] // left half of tab 0
    [InlineData(60, 1)] // right half of tab 0
    [InlineData(149, 1)]
    [InlineData(151, 2)]
    [InlineData(260, 3)] // right half of the last tab: after it
    [InlineData(-30, 0)] // beside the strip: clamped to the ends
    [InlineData(900, 3)]
    public void The_insertion_slot_is_the_number_of_tab_centres_left_of_the_pointer(double x, int slot) =>
        Assert.Equal(slot, TabDragTracker.InsertionSlot(ThreeTabs, x));

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(0, 1, 0)] // slot right after the tab itself: no change
    [InlineData(0, 2, 1)]
    [InlineData(0, 3, 2)]
    [InlineData(2, 0, 0)]
    [InlineData(2, 2, 2)]
    [InlineData(2, 3, 2)]
    [InlineData(1, 0, 0)]
    public void Reorder_index_accounts_for_the_tab_leaving_its_old_slot(int source, int slot, int index) =>
        Assert.Equal(index, TabDragTracker.ReorderIndex(source, slot));

    [Fact]
    public void Dragging_along_the_strip_reorders_and_dropping_on_its_own_slot_changes_nothing()
    {
        TabDragTracker drag = Tracker(0, new Point(50, 115));

        TabDragDecision overThird = drag.Move(new Point(260, 115));
        Assert.Equal(TabDragAction.Reorder, overThird.Action);
        Assert.Equal(2, overThird.Index);
        Assert.Equal(3, overThird.Slot);
        Assert.Same(SourceStrip, overThird.Target);

        TabDragDecision back = drag.Move(new Point(30, 115));
        Assert.Equal(TabDragAction.None, back.Action); // own position
        Assert.Equal(0, back.Slot);                     // the indicator still shows where it would land

        TabDragDecision drop = drag.Drop(new Point(160, 120));
        Assert.Equal(TabDragAction.Reorder, drop.Action);
        Assert.Equal(1, drop.Index);
    }

    [Fact]
    public void Within_the_tear_off_distance_of_the_strip_it_reorders_beyond_it_tears_off()
    {
        TabDragTracker drag = Tracker(1, new Point(150, 115));

        Assert.Equal(TabDragAction.Reorder, drag.Move(new Point(10, 165)).Action); // 35 px below the strip
        TabDragDecision far = drag.Move(new Point(10, 175));                       // 45 px below
        Assert.Equal(TabDragAction.TearOff, far.Action);
        Assert.Null(far.Target);
        Assert.Equal(-1, far.Slot);
        Assert.Equal(TabDragAction.TearOff, drag.Move(new Point(150, 40)).Action); // 60 px above
        Assert.Equal(TabDragAction.TearOff, drag.Move(new Point(700, 115)).Action); // 100 px right of the strip

        TabDragDecision drop = drag.Drop(new Point(800, 500));
        Assert.Equal(TabDragAction.TearOff, drop.Action);
        Assert.Equal(new Point(800, 500), drop.ScreenPoint);
    }

    [Fact]
    public void Over_another_windows_strip_the_tab_moves_there_at_the_slot_under_the_pointer()
    {
        // Window B on another monitor area: two tabs at y 400..430 (device pixels, as at 150 % scale).
        var b = new TabStripTarget("B", new Rect(1000, 400, 800, 45), [new(1000, 400, 150, 45), new(1150, 400, 150, 45)]);
        TabDragTracker drag = Tracker(0, new Point(50, 115), b);

        TabDragDecision first = drag.Move(new Point(1010, 420));
        Assert.Equal(TabDragAction.MoveToWindow, first.Action);
        Assert.Same(b, first.Target);
        Assert.Equal(0, first.Index);

        TabDragDecision end = drag.Move(new Point(1500, 395)); // in the slop above B's strip, right of its tabs
        Assert.Equal(TabDragAction.MoveToWindow, end.Action);
        Assert.Equal(2, end.Index);

        // B's body, below the strip and slop: not a drop on B's strip, and far from the source strip: tear off.
        Assert.Equal(TabDragAction.TearOff, drag.Move(new Point(1200, 600)).Action);

        TabDragDecision drop = drag.Drop(new Point(1160, 410));
        Assert.Equal(TabDragAction.MoveToWindow, drop.Action);
        Assert.Equal(1, drop.Index);
    }

    [Fact]
    public void The_locator_reporting_the_source_window_does_not_count_as_another_window()
    {
        var sourceAgain = new TabStripTarget("A", new Rect(0, 100, 600, 30), ThreeTabs);
        TabDragTracker drag = Tracker(2, new Point(250, 115), sourceAgain);

        TabDragDecision decision = drag.Move(new Point(20, 115));

        Assert.Equal(TabDragAction.Reorder, decision.Action);
        Assert.Equal(0, decision.Index);
    }

    [Fact]
    public void An_empty_window_accepts_a_drop_anywhere_in_its_client_area_at_index_0()
    {
        var empty = new TabStripTarget("E", new Rect(2000, 0, 800, 600), []);
        TabDragTracker drag = Tracker(0, new Point(50, 115), empty);

        TabDragDecision decision = drag.Drop(new Point(2400, 300));

        Assert.Equal(TabDragAction.MoveToWindow, decision.Action);
        Assert.Equal(0, decision.Index);
    }

    [Fact]
    public void Cancel_ends_the_drag_and_later_points_change_nothing()
    {
        TabDragTracker drag = Tracker(0, new Point(50, 115));
        drag.Move(new Point(260, 115));

        Assert.Equal(TabDragAction.Cancel, drag.Cancel().Action);
        Assert.True(drag.IsFinished);
        Assert.Equal(TabDragAction.Cancel, drag.Move(new Point(800, 800)).Action);
        Assert.Equal(TabDragAction.Cancel, drag.Drop(new Point(800, 800)).Action);
    }

    // ---- tear-off placement ----

    [Fact]
    public void A_torn_off_window_is_placed_with_the_grab_point_under_the_pointer_in_dips_of_the_drop_monitor()
    {
        // Drop at device pixel (3000, 600) on a 150 % monitor; work areas in DIPs (the second monitor is 1920..3200 x 0..680).
        PlacementRect[] areas = [new(0, 0, 1920, 1040), new(1920, 0, 1280, 680)];
        WindowPlacement placement = TabDropHandler.TearOffPlacement(new Point(3000, 600), 1.5, new Vector(40, 20), new Size(900, 500), areas);

        Assert.Equal(1960, placement.Bounds.Left); // 3000 / 1.5 - 40
        Assert.Equal(900, placement.Bounds.Width);
        // 600 / 1.5 - 20 = 380; 380 + 500 > 680, so FitTo moves it up to stay on the monitor.
        Assert.Equal(180, placement.Bounds.Top);
        Assert.Equal(500, placement.Bounds.Height);
        Assert.False(placement.IsMaximized);
        Assert.Equal(areas[1], placement.WorkArea);
    }

    [Fact]
    public void Tear_off_placement_with_an_unknown_scale_uses_1()
    {
        WindowPlacement placement = TabDropHandler.TearOffPlacement(new Point(500, 300), 0, new Vector(100, 10), new Size(800, 600), []);
        Assert.Equal(new PlacementRect(400, 290, 800, 600), placement.Bounds);
    }

    // ---- drop handler on view models ----

    [Fact]
    public void Reorder_drop_moves_the_tab_and_activates_it()
    {
        using var t = new TestAppViewModel();
        WindowViewModel w = t.App.NewWindow();
        DocumentTabViewModel a = w.NewDocument();
        DocumentTabViewModel b = w.NewDocument();
        DocumentTabViewModel c = w.NewDocument();
        var shell = new FakeDropShell();

        new TabDropHandler(t.App, shell).Execute(w, Drop(a, TabDragAction.Reorder, null, 2));

        Assert.Equal([b, c, a], w.Tabs);
        Assert.Same(a, w.ActiveTab);
        Assert.Empty(shell.Activated);
    }

    [Fact]
    public void Move_drop_moves_the_tab_into_the_target_at_the_index_and_activates_that_window()
    {
        using var t = new TestAppViewModel();
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        DocumentTabViewModel a = w1.NewDocument();
        DocumentTabViewModel b = w1.NewDocument();
        DocumentTabViewModel x = w2.NewDocument();
        DocumentTabViewModel y = w2.NewDocument();
        var shell = new FakeDropShell();

        WindowViewModel result = new TabDropHandler(t.App, shell).Execute(w1, Drop(b, TabDragAction.MoveToWindow, new TabStripTarget(w2, Rect.Empty, []), 1));

        Assert.Same(w2, result);
        Assert.Equal([x, b, y], w2.Tabs);
        Assert.Same(b, w2.ActiveTab);
        Assert.Equal([a], w1.Tabs);
        Assert.Equal([w2], shell.Activated);
    }

    [Fact]
    public void Dragging_a_windows_last_tab_into_another_window_closes_the_source_without_a_prompt()
    {
        using var t = new TestAppViewModel();
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        DocumentTabViewModel a = w1.NewDocument();
        a.ApplyEdits([Folio.Core.Documents.TextEdit.Insert(1, 1, "unsaved")]); // NoDialogs would cancel any prompt
        w2.NewDocument();

        new TabDropHandler(t.App, new FakeDropShell()).Execute(w1, Drop(a, TabDragAction.MoveToWindow, new TabStripTarget(w2, Rect.Empty, []), 0));

        Assert.True(w1.IsClosed);
        Assert.Equal([w2], t.App.Windows);
        Assert.Same(a, w2.Tabs[0]);
        Assert.True(a.IsDirty);
        Assert.Equal("unsaved", a.Document.Text);
    }

    [Fact]
    public void Tear_off_drop_opens_a_new_window_at_the_drop_point()
    {
        using var t = new TestAppViewModel();
        WindowViewModel w1 = t.App.NewWindow();
        DocumentTabViewModel a = w1.NewDocument();
        DocumentTabViewModel b = w1.NewDocument();
        var shell = new FakeDropShell { Scale = 1.25, Size = new Size(1000, 700) };

        WindowViewModel result = new TabDropHandler(t.App, shell).Execute(w1, Drop(b, TabDragAction.TearOff, null, -1, new Point(1250, 500), new Vector(50, 25)));

        Assert.NotSame(w1, result);
        Assert.Equal([b], result.Tabs);
        Assert.Equal([a], w1.Tabs);
        Assert.Equal(new PlacementRect(950, 375, 1000, 700), result.Placement!.Bounds);
        Assert.Equal([result], shell.Activated);
        Assert.Empty(shell.Moved);
    }

    [Fact]
    public void Tearing_off_a_windows_only_tab_moves_that_window_instead()
    {
        using var t = new TestAppViewModel();
        WindowViewModel w1 = t.App.NewWindow();
        DocumentTabViewModel a = w1.NewDocument();
        var shell = new FakeDropShell();

        WindowViewModel result = new TabDropHandler(t.App, shell).Execute(w1, Drop(a, TabDragAction.TearOff, null, -1, new Point(700, 400), new Vector(100, 20)));

        Assert.Same(w1, result);
        Assert.Equal([w1], t.App.Windows);
        (WindowViewModel moved, WindowPlacement placement) = Assert.Single(shell.Moved);
        Assert.Same(w1, moved);
        Assert.Equal(600, placement.Bounds.Left);
        Assert.Equal(380, placement.Bounds.Top);
    }

    [Fact]
    public void A_drop_for_a_tab_that_left_the_window_meanwhile_or_onto_a_closed_window_does_nothing()
    {
        using var t = new TestAppViewModel();
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        DocumentTabViewModel a = w1.NewDocument();
        DocumentTabViewModel b = w1.NewDocument();
        DocumentTabViewModel c = w2.NewDocument();
        var handler = new TabDropHandler(t.App, new FakeDropShell());

        handler.Execute(w1, Drop(c, TabDragAction.Reorder, null, 0)); // c is not in w1
        Assert.Equal([a, b], w1.Tabs);
        Assert.Equal([c], w2.Tabs);

        t.App.MoveTabToWindow(c, w1, 2); // w2 closes
        handler.Execute(w1, Drop(a, TabDragAction.MoveToWindow, new TabStripTarget(w2, Rect.Empty, []), 0));
        Assert.Equal([a, b, c], w1.Tabs);
    }

    // ---- the tab strip control, in a non-activating window ----

    [Fact]
    public void In_a_strip_that_wraps_onto_two_rows_the_drop_and_the_indicator_follow_the_row_under_the_pointer() => Sta.Run(() =>
    {
        using var t = new TestAppViewModel();
        WindowViewModel w = t.App.NewWindow();
        DocumentTabViewModel[] tabs = [.. Enumerable.Range(0, 14).Select(_ => w.NewDocument())];
        (Window host, DocumentTabControl control) = ShowStrip(w);
        try
        {
            TabStripTarget strip = control.GetStripTarget();
            // The tab panel keeps the selected tab's row next to the content, so the rows are not in index order on screen:
            // the second row is the second run of tabs, wherever it is drawn.
            Assert.True(strip.Tabs.Select(r => r.Top).Distinct().Count() >= 2, "the fixture must wrap the strip onto at least two rows");
            int firstOfRow2 = strip.Tabs.Select((r, i) => (r, i)).First(x => Centre(x.r).Y < strip.Tabs[0].Top || Centre(x.r).Y > strip.Tabs[0].Bottom).i;
            Point start = Centre(strip.Tabs[0]);
            Point onSecondRow = new(strip.Tabs[firstOfRow2].Left + 2, Centre(strip.Tabs[firstOfRow2]).Y);
            Point afterLastOfRowOne = new(strip.Strip.Right - 1, Centre(strip.Tabs[0]).Y);

            control.BeginDrag(tabs[0], start);
            TabDragDecision second = control.DragTo(onSecondRow);

            Assert.Equal(TabDragAction.Reorder, second.Action);
            Assert.Equal(firstOfRow2, second.Slot); // before the first tab of the second row, not of the first
            Rect bar = control.IndicatorBar ?? throw new InvalidOperationException("No insertion indicator was shown.");
            Rect firstOnSecond = LocalBounds(control, tabs[firstOfRow2]);
            Assert.Equal(firstOnSecond.Top, bar.Top, 3);      // drawn on the second row
            Assert.Equal(firstOnSecond.Left, bar.Left + (bar.Width / 2), 3);

            TabDragDecision endOfFirst = control.DragTo(afterLastOfRowOne);
            Assert.Equal(firstOfRow2, endOfFirst.Slot); // the same slot as before, one row up
            Rect indicator = control.IndicatorBar ?? throw new InvalidOperationException("No insertion indicator was shown.");
            Rect lastOnFirst = LocalBounds(control, tabs[firstOfRow2 - 1]);
            Assert.Equal(lastOnFirst.Top, indicator.Top, 3);
            Assert.Equal(lastOnFirst.Right, indicator.Left + (indicator.Width / 2), 3);

            control.CancelDrag();
            Assert.Null(control.IndicatorBar);
        }
        finally
        {
            host.Close();
        }
    });

    [Fact]
    public void The_strip_shows_the_insertion_indicator_and_raises_a_reorder_on_drop() => Sta.Run(() =>
    {
        using var t = new TestAppViewModel();
        WindowViewModel w = t.App.NewWindow();
        DocumentTabViewModel a = w.NewDocument();
        DocumentTabViewModel b = w.NewDocument();
        DocumentTabViewModel c = w.NewDocument();
        (Window host, DocumentTabControl control) = ShowStrip(w);
        try
        {
            var completed = new List<TabDragCompletedEventArgs>();
            control.TabDragCompleted += (_, e) => completed.Add(e);
            TabStripTarget strip = control.GetStripTarget();
            Assert.Equal(3, strip.Tabs.Count);
            Assert.Same(w, strip.Owner);
            Point start = Centre(strip.Tabs[0]);
            Point overLast = new(strip.Tabs[2].Right - 2, Centre(strip.Tabs[2]).Y); // on the last tab's own row: the fixture wraps its three tabs onto two rows

            control.BeginDrag(a, start);
            Assert.Equal(TabDragAction.None, control.DragTo(start + new Vector(1, 0)).Action);
            Assert.False(control.IsDragging);
            Assert.Null(control.IndicatorBar);

            TabDragDecision decision = control.DragTo(overLast);
            Assert.Equal(TabDragAction.Reorder, decision.Action);
            Assert.True(control.IsDragging);
            Rect bar = control.IndicatorBar ?? throw new InvalidOperationException("No insertion indicator was shown.");
            Rect lastTab = LocalBounds(control, c);
            Assert.Equal(lastTab.Right, bar.Left + (bar.Width / 2), 3); // after the last tab
            Assert.Equal(lastTab.Top, bar.Top, 3);

            control.DropAt(overLast);
            Assert.Null(control.IndicatorBar);
            Assert.False(control.IsDragging);
            TabDragCompletedEventArgs done = Assert.Single(completed);
            Assert.Same(a, done.Tab);
            Assert.Equal(TabDragAction.Reorder, done.Decision.Action);
            Assert.Equal(2, done.Decision.Index);
            new TabDropHandler(t.App, new FakeDropShell()).Execute(w, done);
            Assert.Equal([b, c, a], w.Tabs);
        }
        finally
        {
            host.Close();
        }
    });

    [Fact]
    public void Dragging_out_of_the_strip_tears_off_and_escape_style_cancel_raises_nothing() => Sta.Run(() =>
    {
        using var t = new TestAppViewModel();
        WindowViewModel w = t.App.NewWindow();
        DocumentTabViewModel a = w.NewDocument();
        w.NewDocument();
        (Window host, DocumentTabControl control) = ShowStrip(w);
        try
        {
            var completed = new List<TabDragCompletedEventArgs>();
            control.TabDragCompleted += (_, e) => completed.Add(e);
            TabStripTarget strip = control.GetStripTarget();
            double scale = System.Windows.Media.VisualTreeHelper.GetDpi(control).DpiScaleY;
            Point start = Centre(strip.Tabs[0]);
            Point far = new(start.X, strip.Strip.Bottom + ((DocumentTabControl.TearOffDistanceDips + 30) * scale));

            // Cancel (Escape, lost capture) after moving far away: nothing.
            control.BeginDrag(a, start);
            Assert.Equal(TabDragAction.TearOff, control.DragTo(far).Action);
            Assert.Null(control.IndicatorBar); // no indicator outside a strip
            control.CancelDrag();
            Assert.False(control.IsDragging);
            Assert.Equal(TabDragAction.None, control.DropAt(far).Action); // no drag in progress any more
            Assert.Empty(completed);

            // A drop far away tears off; the grab offset puts the new window's first tab under the pointer.
            control.BeginDrag(a, start);
            control.DragTo(far);
            control.DropAt(far);
            TabDragCompletedEventArgs done = Assert.Single(completed);
            Assert.Equal(TabDragAction.TearOff, done.Decision.Action);
            Assert.Equal(far, done.Decision.ScreenPoint);
            Assert.Equal((start.Y / scale) - host.Top, done.GrabOffset.Y, 3);

            // Dropping back near the strip (the drag returned before release) reorders or does nothing: no tear-off.
            completed.Clear();
            control.BeginDrag(a, start);
            control.DragTo(far);
            Assert.Equal(TabDragAction.None, control.DropAt(start + new Vector(2 * scale, 6 * scale)).Action);
            Assert.Empty(completed);
        }
        finally
        {
            host.Close();
        }
    });

    [Fact]
    public void Over_another_windows_strip_the_indicator_moves_to_that_strip() => Sta.Run(() =>
    {
        using var t = new TestAppViewModel();
        WindowViewModel w1 = t.App.NewWindow();
        WindowViewModel w2 = t.App.NewWindow();
        DocumentTabViewModel a = w1.NewDocument();
        w1.NewDocument();
        w2.NewDocument();
        DocumentTabViewModel y = w2.NewDocument();
        (Window host1, DocumentTabControl source) = ShowStrip(w1, left: -32000);
        (Window host2, DocumentTabControl target) = ShowStrip(w2, left: -30000);
        try
        {
            source.StripLocator = new LiveLocator(target);
            var completed = new List<TabDragCompletedEventArgs>();
            source.TabDragCompleted += (_, e) => completed.Add(e);
            Point start = Centre(source.GetStripTarget().Tabs[0]);
            TabStripTarget other = target.GetStripTarget();
            Point overSecondRightHalf = new(other.Tabs[1].Right - 3, Centre(other.Tabs[1]).Y);

            source.BeginDrag(a, start);
            TabDragDecision decision = source.DragTo(overSecondRightHalf);

            Assert.Equal(TabDragAction.MoveToWindow, decision.Action);
            Assert.Equal(2, decision.Index);
            Assert.Null(source.IndicatorBar);
            Rect bar = target.IndicatorBar ?? throw new InvalidOperationException("The target strip shows no indicator.");
            Assert.Equal(LocalBounds(target, y).Right, bar.Left + (bar.Width / 2), 3);

            source.DropAt(overSecondRightHalf);
            Assert.Null(target.IndicatorBar);
            TabDragCompletedEventArgs done = Assert.Single(completed);
            new TabDropHandler(t.App, new FakeDropShell()).Execute(w1, done);
            Assert.Same(a, w2.Tabs[2]);
            Assert.Same(a, w2.ActiveTab);
        }
        finally
        {
            host1.Close();
            host2.Close();
        }
    });

    private static TabDragCompletedEventArgs Drop(DocumentTabViewModel tab, TabDragAction action, TabStripTarget? target, int index, Point point = default, Vector grab = default) =>
        new(tab, new TabDragDecision(action, target, index, index, point), grab);

    private static Point Centre(Rect r) => new(r.Left + (r.Width / 2), r.Top + (r.Height / 2));

    private static Rect LocalBounds(DocumentTabControl control, DocumentTabViewModel tab)
    {
        var item = (TabItem)control.ItemContainerGenerator.ContainerFromItem(tab);
        return item.TransformToAncestor(control).TransformBounds(new Rect(item.RenderSize));
    }

    private static (Window Host, DocumentTabControl Control) ShowStrip(WindowViewModel model, double left = -32000)
    {
        var control = new DocumentTabControl { ItemsSource = model.Tabs, StripOwner = model };
        Window host = TestWindows.MakeNonActivating(new Window { Content = control, Width = 600, Height = 200 });
        host.Left = left;
        host.Show();
        control.UpdateLayout();
        return (host, control);
    }

    private sealed class FakeLocator(params TabStripTarget[] targets) : ITabStripLocator
    {
        public TabStripTarget? StripAt(Point screenPoint) =>
            targets.FirstOrDefault(t => Inflate(t.Strip).Contains(screenPoint));

        private static Rect Inflate(Rect r)
        {
            r.Inflate(0, 50);
            return r;
        }
    }

    /// <summary>Stands in for the window manager's WindowFromPoint lookup: the target window's live strip.</summary>
    private sealed class LiveLocator(DocumentTabControl target) : ITabStripLocator
    {
        public TabStripTarget? StripAt(Point screenPoint)
        {
            TabStripTarget strip = target.GetStripTarget();
            Rect r = strip.Strip;
            r.Inflate(0, 50);
            return r.Contains(screenPoint) ? strip : null;
        }
    }

    private sealed class FakeDropShell : ITabDropShell
    {
        public double Scale { get; init; } = 1.0;

        public Size Size { get; init; } = new(800, 600);

        public List<WindowViewModel> Activated { get; } = [];

        public List<(WindowViewModel Window, WindowPlacement Placement)> Moved { get; } = [];

        public double ScaleAt(Point screenPoint) => Scale;

        public IReadOnlyList<PlacementRect> WorkAreas() => [];

        public Size WindowSize(WindowViewModel window) => Size;

        public void Activate(WindowViewModel window) => Activated.Add(window);

        public void MoveWindow(WindowViewModel window, WindowPlacement placement) => Moved.Add((window, placement));
    }
}
