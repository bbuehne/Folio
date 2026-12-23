namespace Folio.ViewModels.Layout;

/// <summary>The side panels that share the width of the window with the document (ADR 0859), in the order they are drawn, left to right.</summary>
public enum SidePanelKind
{
    /// <summary>The active tab's History panel (inside the document area, at its right edge).</summary>
    History = 0,

    /// <summary>The Comments panel, right of the document area.</summary>
    Comments,

    /// <summary>Activity.</summary>
    Activity,

    /// <summary>Problems and Backlinks.</summary>
    Problems,

    /// <summary>The Inbox.</summary>
    Inbox,
}

/// <summary>An open panel: the width it likes, the least it can be drawn at, and whether the person is using it right now.</summary>
/// <param name="Kind">Which panel.</param>
/// <param name="PreferredWidth">The width it has when there is room (layout units).</param>
/// <param name="MinWidth">The narrowest it is drawn.</param>
/// <param name="Keep">True while the person is working in it (it has the keyboard): it closes after the others.</param>
public sealed record SidePanelRequest(SidePanelKind Kind, double PreferredWidth, double MinWidth, bool Keep = false);

/// <summary>What the window does with its width.</summary>
/// <param name="LeftPaneWidth">The width of the folder tree / Find in Files pane (0 when none is shown).</param>
/// <param name="Widths">The width of every panel that stays open.</param>
/// <param name="Close">The panels that do not fit and are closed, oldest first. Their state (typed text included) stays in their view models.</param>
/// <param name="DocumentWidth">What is left for the document.</param>
public sealed record SidePanelPlan(double LeftPaneWidth, IReadOnlyDictionary<SidePanelKind, double> Widths, IReadOnlyList<SidePanelKind> Close, double DocumentWidth);

/// <summary>
/// Keeps the document readable while panels are open (folio-5xd.4, ADR 0859). A pure function of the window width, so the same
/// width and the same open panels always give the same layout, whatever happened before:
/// <list type="number">
/// <item>Everything has its preferred width when the document still has its minimum.</item>
/// <item>Otherwise the folder tree / Find pane shrinks, down to <see cref="LeftPaneMinWidth"/>.</item>
/// <item>Then the open panels shrink together, each down to its minimum, the wider one keeping more.</item>
/// <item>Then the panel opened longest ago closes (one the person is using closes after the others) and the steps repeat. The
/// panel opened last never closes, so opening a panel always shows it.</item>
/// <item>If even the newest panel at its minimum leaves the document too little (a very narrow window), the document takes what is
/// left.</item>
/// </list>
/// Widening the window gives the preferred widths back; a panel that was closed stays closed.
/// </summary>
public static class SidePanelLayoutPlanner
{
    /// <summary>The least width (layout units) the document keeps, with one pane in view.</summary>
    public const double DocumentMinWidth = 320;

    /// <summary>The least width the document keeps in split view: two panes, each about as wide as <see cref="DocumentMinWidth"/> allows.</summary>
    public const double SplitDocumentMinWidth = 520;

    /// <summary>The least width of a side panel.</summary>
    public const double PanelMinWidth = 200;

    /// <summary>The least width of the folder tree / Find pane.</summary>
    public const double LeftPaneMinWidth = 140;

    /// <summary>Plans the layout.</summary>
    /// <param name="availableWidth">The width shared by the left pane, the document and the panels (layout units; the splitter is not part of it).</param>
    /// <param name="documentMinWidth">What the document keeps: <see cref="DocumentMinWidth"/> or <see cref="SplitDocumentMinWidth"/>.</param>
    /// <param name="leftPaneWidth">The width the person gave the left pane, or 0 when none is shown.</param>
    /// <param name="leftPaneMinWidth">The narrowest the left pane gets (ignored when <paramref name="leftPaneWidth"/> is 0).</param>
    /// <param name="openOldestFirst">The open panels, the one opened longest ago first.</param>
    public static SidePanelPlan Plan(double availableWidth, double documentMinWidth, double leftPaneWidth, double leftPaneMinWidth, IReadOnlyList<SidePanelRequest> openOldestFirst)
    {
        ArgumentNullException.ThrowIfNull(openOldestFirst);
        var open = new List<SidePanelRequest>(openOldestFirst);
        var closed = new List<SidePanelKind>();
        double leftMin = leftPaneWidth > 0 ? Math.Min(leftPaneMinWidth, leftPaneWidth) : 0;

        while (true)
        {
            double budget = availableWidth - documentMinWidth;
            double preferred = leftPaneWidth + open.Sum(p => p.PreferredWidth);
            double deficit = preferred - budget;
            if (deficit <= 0)
            {
                return Result(availableWidth, leftPaneWidth, open.ToDictionary(p => p.Kind, p => p.PreferredWidth), closed);
            }

            // 1. The left pane gives first.
            double fromLeft = Math.Min(deficit, leftPaneWidth - leftMin);
            double left = leftPaneWidth - fromLeft;
            deficit -= fromLeft;

            // 2. Then the panels, together, in proportion to how much each can give.
            double shrinkable = open.Sum(p => Math.Max(0, p.PreferredWidth - p.MinWidth));
            if (deficit <= shrinkable + 1e-9)
            {
                var widths = new Dictionary<SidePanelKind, double>();
                foreach (SidePanelRequest p in open)
                {
                    double give = shrinkable > 0 ? deficit * (Math.Max(0, p.PreferredWidth - p.MinWidth) / shrinkable) : 0;
                    // Whole units, rounded so the total never exceeds the budget; never below the minimum.
                    widths[p.Kind] = Math.Max(p.MinWidth, Math.Floor(p.PreferredWidth - give));
                }

                return Result(availableWidth, left, widths, closed);
            }

            // 3. One panel closes, unless only the newest is left.
            if (open.Count <= 1)
            {
                var widths = open.ToDictionary(p => p.Kind, p => p.MinWidth);
                return Result(availableWidth, leftMin > 0 ? leftMin : 0, widths, closed);
            }

            SidePanelRequest victim = open.Take(open.Count - 1).FirstOrDefault(p => !p.Keep) ?? open[0];
            open.Remove(victim);
            closed.Add(victim.Kind);
        }
    }

    private static SidePanelPlan Result(double available, double left, Dictionary<SidePanelKind, double> widths, List<SidePanelKind> closed) =>
        new(left, widths, closed, available - left - widths.Values.Sum());
}

/// <summary>Remembers which side panels were opened when, so the one opened longest ago is the first to close when they do not all fit.</summary>
public sealed class SidePanelOpenOrder
{
    private readonly List<SidePanelKind> _order = [];

    /// <summary>
    /// Takes the panels open now: those closed since the last call are forgotten, those newly open go last (in the order they are
    /// drawn when several appear together). Returns the open panels, the one opened longest ago first.
    /// </summary>
    /// <param name="openNow">The panels open now.</param>
    /// <param name="cameWithTab">
    /// A panel that shows because another tab was selected. When it is new it goes first, not last: nobody just opened it, so switching
    /// tabs never closes a panel of the window for it.
    /// </param>
    public IReadOnlyList<SidePanelKind> Update(IEnumerable<SidePanelKind> openNow, SidePanelKind? cameWithTab = null)
    {
        ArgumentNullException.ThrowIfNull(openNow);
        HashSet<SidePanelKind> open = [.. openNow];
        _order.RemoveAll(k => !open.Contains(k));
        foreach (SidePanelKind kind in open.OrderBy(k => k))
        {
            if (!_order.Contains(kind))
            {
                _order.Insert(kind == cameWithTab ? 0 : _order.Count, kind);
            }
        }

        return [.. _order];
    }
}
