using System.Windows;

namespace Folio.App.Wpf.Controls;

/// <summary>What dropping a dragged tab at the current point would do (ADR 0140).</summary>
internal enum TabDragAction
{
    /// <summary>Not dragging yet (below the drag threshold), or the drop changes nothing.</summary>
    None = 0,

    /// <summary>Move the tab within its own strip to <see cref="TabDragDecision.Index"/>.</summary>
    Reorder,

    /// <summary>Move the tab into another window's strip at <see cref="TabDragDecision.Index"/>.</summary>
    MoveToWindow,

    /// <summary>Tear the tab off into a new window at <see cref="TabDragDecision.ScreenPoint"/>.</summary>
    TearOff,

    /// <summary>The drag was cancelled (Escape, lost capture): nothing changes.</summary>
    Cancel,
}

/// <summary>
/// A tab strip a tab can be dropped on, in screen device pixels: the strip's area and each tab's bounds in display
/// order. <see cref="Owner"/> identifies the window (the shell uses its <c>WindowViewModel</c>); <see cref="Visual"/> is
/// the control that shows the insertion indicator (null in tests).
/// </summary>
internal sealed record TabStripTarget(object Owner, Rect Strip, IReadOnlyList<Rect> Tabs, DocumentTabControl? Visual = null, bool RightToLeft = false);

/// <summary>
/// The outcome at one point of a drag. <see cref="Index"/> is the tab's index after the drop (Reorder, MoveToWindow);
/// <see cref="Slot"/> is the insertion slot in the strip under the pointer (0..tab count), -1 when no strip is under the pointer.
/// The indicator is drawn against <see cref="MarkTab"/>, before it or <see cref="MarkAfter"/> it, so in a strip of several rows it
/// is on the row under the pointer (the end of one row and the start of the next are the same slot).
/// </summary>
internal readonly record struct TabDragDecision(TabDragAction Action, TabStripTarget? Target, int Index, int Slot, Point ScreenPoint, int MarkTab = -1, bool MarkAfter = false)
{
    public static TabDragDecision Nothing(Point point) => new(TabDragAction.None, null, -1, -1, point);
}

/// <summary>Finds the topmost Folio tab strip under a screen point (device pixels), or null.</summary>
internal interface ITabStripLocator
{
    TabStripTarget? StripAt(Point screenPoint);
}

/// <summary>
/// The tab drag state machine (ADR 0140), free of WPF input so it can be driven with synthetic points: a press on a
/// tab, moves, then a drop or a cancel. All points are screen device pixels, so windows on monitors with different DPI
/// compare correctly.
/// </summary>
/// <remarks>
/// Rules, in order, for a point once the drag started:
/// <list type="number">
/// <item>Over another window's strip (its strip area grown by <see cref="StripSlop"/> above and below): move there, at
/// the insertion slot under the pointer.</item>
/// <item>Within <see cref="TearOffDistance"/> of the source strip: reorder (the slot is clamped to the ends when the
/// pointer is beside the strip).</item>
/// <item>Anywhere else: tear off into a new window at the point.</item>
/// </list>
/// Below the drag threshold nothing happens, so a click is never a drag.
/// </remarks>
internal sealed class TabDragTracker
{
    private readonly ITabStripLocator _locator;
    private readonly Point _start;
    private TabDragDecision _current;

    /// <param name="source">The source strip as it was when the button went down (it does not change during the drag).</param>
    /// <param name="sourceIndex">Index of the dragged tab in <paramref name="source"/>.</param>
    /// <param name="start">Where the button went down.</param>
    /// <param name="locator">Hit-tests other windows' strips.</param>
    /// <param name="threshold">Distance the pointer must move (either axis) before the press becomes a drag.</param>
    /// <param name="tearOffDistance">How far outside the source strip the pointer may go and still reorder.</param>
    /// <param name="stripSlop">Extra height above and below another window's strip that still counts as on it.</param>
    public TabDragTracker(TabStripTarget source, int sourceIndex, Point start, ITabStripLocator locator, Size threshold, double tearOffDistance, double stripSlop)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(sourceIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(sourceIndex, source.Tabs.Count);
        Source = source;
        SourceIndex = sourceIndex;
        _start = start;
        _locator = locator ?? throw new ArgumentNullException(nameof(locator));
        Threshold = threshold;
        TearOffDistance = tearOffDistance;
        StripSlop = stripSlop;
        _current = TabDragDecision.Nothing(start);
    }

    public TabStripTarget Source { get; }

    public int SourceIndex { get; }

    public Size Threshold { get; }

    public double TearOffDistance { get; }

    public double StripSlop { get; }

    /// <summary>True once the pointer moved past the threshold.</summary>
    public bool IsDragging { get; private set; }

    /// <summary>True after <see cref="Drop"/> or <see cref="Cancel"/>.</summary>
    public bool IsFinished { get; private set; }

    /// <summary>The decision at the last point.</summary>
    public TabDragDecision Current => _current;

    /// <summary>The pointer moved to <paramref name="point"/>; returns what a drop there would do.</summary>
    public TabDragDecision Move(Point point)
    {
        if (IsFinished)
        {
            return _current;
        }

        if (!IsDragging)
        {
            if (Math.Abs(point.X - _start.X) < Threshold.Width && Math.Abs(point.Y - _start.Y) < Threshold.Height)
            {
                return _current = TabDragDecision.Nothing(point);
            }

            IsDragging = true;
        }

        return _current = Decide(point);
    }

    /// <summary>The button was released at <paramref name="point"/>; returns the final decision (None if it never became a drag).</summary>
    public TabDragDecision Drop(Point point)
    {
        if (IsFinished)
        {
            return _current;
        }

        TabDragDecision decision = Move(point);
        IsFinished = true;
        return decision;
    }

    /// <summary>Escape or lost capture: the drag ends and nothing changes.</summary>
    public TabDragDecision Cancel()
    {
        IsFinished = true;
        return _current = new TabDragDecision(TabDragAction.Cancel, null, -1, -1, _current.ScreenPoint);
    }

    /// <summary>
    /// The insertion slot for <paramref name="x"/> among the tabs of a strip of one row: the number of tabs whose horizontal
    /// centre is left of it (0 = before the first tab, Count = after the last). Wrapped strips use <see cref="TabInsertionGeometry.Locate"/>.
    /// </summary>
    public static int InsertionSlot(IReadOnlyList<Rect> tabs, double x) => TabInsertionGeometry.Slot(tabs, x);

    /// <summary>The tab's index after moving it from <paramref name="sourceIndex"/> to insertion slot <paramref name="slot"/> of its own strip.</summary>
    public static int ReorderIndex(int sourceIndex, int slot) => slot > sourceIndex ? slot - 1 : slot;

    private TabDragDecision Decide(Point point)
    {
        if (_locator.StripAt(point) is { } other && !ReferenceEquals(other.Owner, Source.Owner) && Grow(other.Strip, 0, StripSlop).Contains(point))
        {
            TabInsertion at = TabInsertionGeometry.Locate(other.Tabs, point, other.RightToLeft);
            return new TabDragDecision(TabDragAction.MoveToWindow, other, at.Slot, at.Slot, point, at.MarkTab, at.After);
        }

        if (Grow(Source.Strip, TearOffDistance, TearOffDistance).Contains(point))
        {
            TabInsertion at = TabInsertionGeometry.Locate(Source.Tabs, point, Source.RightToLeft);
            int index = ReorderIndex(SourceIndex, at.Slot);
            return index == SourceIndex
                ? new TabDragDecision(TabDragAction.None, Source, index, at.Slot, point, at.MarkTab, at.After)
                : new TabDragDecision(TabDragAction.Reorder, Source, index, at.Slot, point, at.MarkTab, at.After);
        }

        return new TabDragDecision(TabDragAction.TearOff, null, -1, -1, point);
    }

    private static Rect Grow(Rect rect, double x, double y)
    {
        if (rect.IsEmpty)
        {
            return rect;
        }

        rect.Inflate(x, y);
        return rect;
    }
}
