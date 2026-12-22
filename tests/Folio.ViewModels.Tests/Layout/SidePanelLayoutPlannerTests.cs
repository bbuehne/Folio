using Folio.ViewModels.Layout;
using Xunit;

namespace Folio.ViewModels.Tests.Layout;

/// <summary>
/// The rule that keeps the document readable while side panels are open (folio-5xd.4, ADR 0859): pure arithmetic, so every
/// width and every outcome is checked here without a window.
/// </summary>
public sealed class SidePanelLayoutPlannerTests
{
    private const double Doc = SidePanelLayoutPlanner.DocumentMinWidth;

    private static SidePanelRequest Panel(SidePanelKind kind, double preferred = 320, bool keep = false) =>
        new(kind, preferred, SidePanelLayoutPlanner.PanelMinWidth, keep);

    private static SidePanelPlan Plan(double available, double left, params SidePanelRequest[] oldestFirst) =>
        SidePanelLayoutPlanner.Plan(available, Doc, left, SidePanelLayoutPlanner.LeftPaneMinWidth, oldestFirst);

    [Fact]
    public void Everything_keeps_its_preferred_width_when_it_all_fits()
    {
        SidePanelPlan plan = Plan(1600, 260, Panel(SidePanelKind.Activity, 320), Panel(SidePanelKind.Inbox, 340));

        Assert.Equal(260, plan.LeftPaneWidth);
        Assert.Equal(320, plan.Widths[SidePanelKind.Activity]);
        Assert.Equal(340, plan.Widths[SidePanelKind.Inbox]);
        Assert.Empty(plan.Close);
        Assert.Equal(1600 - 260 - 320 - 340, plan.DocumentWidth);
    }

    [Fact]
    public void With_no_panels_the_left_pane_is_not_touched_and_the_document_gets_the_rest()
    {
        SidePanelPlan plan = Plan(900, 260);

        Assert.Equal(260, plan.LeftPaneWidth);
        Assert.Empty(plan.Widths);
        Assert.Equal(640, plan.DocumentWidth);
    }

    [Fact]
    public void The_folder_tree_gives_way_first_but_never_below_its_minimum()
    {
        // 260 + 320 + document 320 = 900 needed; 800 available: the tree shrinks by 100, the panel keeps its width.
        SidePanelPlan plan = Plan(800, 260, Panel(SidePanelKind.Activity, 320));

        Assert.Equal(160, plan.LeftPaneWidth);
        Assert.Equal(320, plan.Widths[SidePanelKind.Activity]);
        Assert.Equal(Doc, plan.DocumentWidth);

        // 700: the tree is at its minimum (140), the rest comes out of the panel.
        SidePanelPlan narrower = Plan(700, 260, Panel(SidePanelKind.Activity, 320));
        Assert.Equal(SidePanelLayoutPlanner.LeftPaneMinWidth, narrower.LeftPaneWidth);
        Assert.Equal(240, narrower.Widths[SidePanelKind.Activity]);
        Assert.Equal(Doc, narrower.DocumentWidth);
    }

    [Fact]
    public void Panels_shrink_together_towards_their_minimum_before_any_closes()
    {
        // No tree. Two panels 320 + 340 = 660, document 320: 980 needed; 800 available: 180 to take, shared by how much each can give.
        SidePanelPlan plan = Plan(800, 0, Panel(SidePanelKind.Activity, 320), Panel(SidePanelKind.Inbox, 340));

        Assert.Empty(plan.Close);
        double activity = plan.Widths[SidePanelKind.Activity];
        double inbox = plan.Widths[SidePanelKind.Inbox];
        Assert.InRange(activity, 200, 320);
        Assert.InRange(inbox, 200, 340);
        Assert.True(activity + inbox <= 800 - Doc);
        Assert.True(plan.DocumentWidth >= Doc);
        Assert.True(inbox > activity, "the wider panel stays wider");
    }

    [Fact]
    public void When_the_panels_cannot_fit_even_at_their_minimum_the_one_opened_longest_ago_closes()
    {
        // Three panels at minimum need 600 + document 320 = 920; 800 available.
        SidePanelPlan plan = Plan(800, 0,
            Panel(SidePanelKind.Activity), Panel(SidePanelKind.Problems), Panel(SidePanelKind.Inbox));

        Assert.Equal([SidePanelKind.Activity], plan.Close);
        Assert.False(plan.Widths.ContainsKey(SidePanelKind.Activity));
        Assert.True(plan.Widths.ContainsKey(SidePanelKind.Problems));
        Assert.True(plan.Widths.ContainsKey(SidePanelKind.Inbox));
        Assert.True(plan.DocumentWidth >= Doc);
    }

    [Fact]
    public void The_newest_panel_is_never_the_one_that_closes_so_opening_always_shows_it()
    {
        SidePanelPlan plan = Plan(500, 0, Panel(SidePanelKind.Inbox), Panel(SidePanelKind.History));

        Assert.Equal([SidePanelKind.Inbox], plan.Close);
        Assert.Equal(200, plan.Widths[SidePanelKind.History]);
    }

    [Fact]
    public void A_panel_the_person_is_using_closes_after_the_ones_they_are_not()
    {
        // Activity is oldest but has the keyboard; Problems goes first.
        SidePanelPlan plan = Plan(800, 0,
            Panel(SidePanelKind.Activity, keep: true), Panel(SidePanelKind.Problems), Panel(SidePanelKind.Inbox));

        Assert.Equal([SidePanelKind.Problems], plan.Close);
    }

    [Fact]
    public void Keep_only_orders_the_closing_it_does_not_stop_it()
    {
        SidePanelPlan plan = Plan(500, 0,
            Panel(SidePanelKind.Activity, keep: true), Panel(SidePanelKind.Problems, keep: true), Panel(SidePanelKind.Inbox));

        Assert.Equal([SidePanelKind.Activity, SidePanelKind.Problems], plan.Close);
        Assert.Equal(SidePanelLayoutPlanner.PanelMinWidth, plan.Widths[SidePanelKind.Inbox]);
    }

    [Fact]
    public void A_window_too_narrow_for_even_the_newest_panel_keeps_it_at_its_minimum_and_the_document_takes_the_rest()
    {
        SidePanelPlan plan = Plan(480, 140, Panel(SidePanelKind.Activity));

        Assert.Empty(plan.Close);
        Assert.Equal(SidePanelLayoutPlanner.PanelMinWidth, plan.Widths[SidePanelKind.Activity]);
        Assert.Equal(SidePanelLayoutPlanner.LeftPaneMinWidth, plan.LeftPaneWidth);
        Assert.Equal(480 - 140 - 200, plan.DocumentWidth);
    }

    [Fact]
    public void Split_view_asks_for_a_wider_document()
    {
        SidePanelPlan single = SidePanelLayoutPlanner.Plan(1100, SidePanelLayoutPlanner.DocumentMinWidth, 0, 0, [Panel(SidePanelKind.Activity), Panel(SidePanelKind.Inbox)]);
        SidePanelPlan split = SidePanelLayoutPlanner.Plan(1100, SidePanelLayoutPlanner.SplitDocumentMinWidth, 0, 0, [Panel(SidePanelKind.Activity), Panel(SidePanelKind.Inbox)]);

        Assert.Empty(single.Close);
        Assert.True(single.DocumentWidth >= SidePanelLayoutPlanner.DocumentMinWidth);
        Assert.True(split.DocumentWidth >= SidePanelLayoutPlanner.SplitDocumentMinWidth || split.Close.Count > 0);
        Assert.True(split.Widths[SidePanelKind.Inbox] <= 580);
    }

    [Fact]
    public void Widening_the_window_gives_every_panel_its_preferred_width_back_and_closes_nothing()
    {
        SidePanelRequest[] open = [Panel(SidePanelKind.Activity, 320), Panel(SidePanelKind.Inbox, 340)];

        SidePanelPlan narrow = Plan(1000, 260, open);
        SidePanelPlan wide = Plan(1800, 260, open);

        Assert.True(narrow.Widths[SidePanelKind.Activity] < 320);
        Assert.Equal(320, wide.Widths[SidePanelKind.Activity]);
        Assert.Equal(340, wide.Widths[SidePanelKind.Inbox]);
        Assert.Equal(260, wide.LeftPaneWidth);
        Assert.Empty(wide.Close);
    }

    [Fact]
    public void The_plan_is_the_same_every_time_for_the_same_inputs()
    {
        SidePanelRequest[] open = [Panel(SidePanelKind.Activity), Panel(SidePanelKind.Problems, 340), Panel(SidePanelKind.Inbox, 340)];

        SidePanelPlan a = Plan(900, 260, open);
        SidePanelPlan b = Plan(900, 260, open);

        Assert.Equal(a.Close, b.Close);
        Assert.Equal(a.LeftPaneWidth, b.LeftPaneWidth);
        Assert.Equal(a.Widths.OrderBy(p => p.Key), b.Widths.OrderBy(p => p.Key));
    }

    [Theory]
    [InlineData(480)]
    [InlineData(600)]
    [InlineData(800)]
    [InlineData(1000)]
    [InlineData(1280)]
    [InlineData(1920)]
    [InlineData(3840)]
    public void At_every_width_the_plan_fits_and_the_document_keeps_its_minimum_when_the_window_can_hold_one_panel(double width)
    {
        SidePanelRequest[] all =
        [
            Panel(SidePanelKind.History, 300), Panel(SidePanelKind.Activity, 320), Panel(SidePanelKind.Problems, 340), Panel(SidePanelKind.Inbox, 340),
        ];

        SidePanelPlan plan = Plan(width, 260, all);

        Assert.True(plan.Widths.ContainsKey(SidePanelKind.Inbox), "the newest panel is always shown");
        double used = plan.LeftPaneWidth + plan.Widths.Values.Sum();
        Assert.Equal(width - used, plan.DocumentWidth, precision: 6);
        double smallest = SidePanelLayoutPlanner.LeftPaneMinWidth + SidePanelLayoutPlanner.PanelMinWidth + Doc;
        if (width >= smallest)
        {
            Assert.True(plan.DocumentWidth >= Doc, $"document {plan.DocumentWidth} at window {width}");
        }

        foreach ((SidePanelKind kind, double w) in plan.Widths)
        {
            Assert.InRange(w, SidePanelLayoutPlanner.PanelMinWidth, 340);
        }
    }

    [Fact]
    public void Open_order_puts_the_panel_opened_last_last_and_forgets_closed_ones()
    {
        var order = new SidePanelOpenOrder();

        Assert.Equal([SidePanelKind.Activity, SidePanelKind.Inbox], order.Update([SidePanelKind.Inbox, SidePanelKind.Activity]));
        Assert.Equal([SidePanelKind.Activity, SidePanelKind.Inbox, SidePanelKind.Problems],
            order.Update([SidePanelKind.Activity, SidePanelKind.Inbox, SidePanelKind.Problems]));

        // Activity closes and opens again: it is now the newest.
        order.Update([SidePanelKind.Inbox, SidePanelKind.Problems]);
        Assert.Equal([SidePanelKind.Inbox, SidePanelKind.Problems, SidePanelKind.Activity],
            order.Update([SidePanelKind.Inbox, SidePanelKind.Problems, SidePanelKind.Activity]));
    }

    [Fact]
    public void A_panel_that_came_with_another_tab_is_not_the_newest()
    {
        var order = new SidePanelOpenOrder();
        order.Update([SidePanelKind.Activity]);

        Assert.Equal([SidePanelKind.History, SidePanelKind.Activity],
            order.Update([SidePanelKind.History, SidePanelKind.Activity], cameWithTab: SidePanelKind.History));
    }
}
