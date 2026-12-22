using System.Windows;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// Where a dragged tab would go: <see cref="Slot"/> is the number of tabs before it (0 to the tab count), and the mark is drawn
/// against <see cref="MarkTab"/>: before it, or <see cref="After"/> it. The mark says which row: the end of one row and the start of
/// the next are the same slot but two places.
/// </summary>
internal readonly record struct TabInsertion(int Slot, int MarkTab, bool After);

/// <summary>
/// The geometry of dropping a tab on a strip that may wrap onto several rows (folio-5xd.5, ADR 0140 addendum), on rectangles in any
/// one coordinate system, in display order. The row is chosen by the pointer's height, the place in the row by its horizontal
/// position, so a strip of one row behaves as it always did.
/// </summary>
internal static class TabInsertionGeometry
{
    /// <summary>The insertion for <paramref name="point"/> among <paramref name="tabs"/>.</summary>
    /// <param name="tabs">Every tab's bounds, in display order (row by row).</param>
    /// <param name="point">The pointer, in the tabs' coordinate system.</param>
    /// <param name="rightToLeft">The tabs run from the right edge: a tab comes before the pointer when its centre is right of it.</param>
    public static TabInsertion Locate(IReadOnlyList<Rect> tabs, Point point, bool rightToLeft = false)
    {
        ArgumentNullException.ThrowIfNull(tabs);
        if (tabs.Count == 0)
        {
            return new TabInsertion(0, -1, false);
        }

        (int start, int end) = RowAt(tabs, point.Y);
        int before = 0;
        for (int i = start; i < end; i++)
        {
            double centre = tabs[i].Left + (tabs[i].Width / 2);
            if (rightToLeft ? point.X < centre : point.X > centre)
            {
                before++;
            }
        }

        int slot = start + before;
        return before < end - start
            ? new TabInsertion(slot, slot, false)
            : new TabInsertion(slot, slot - 1, true);
    }

    /// <summary>The slot for a pointer at <paramref name="x"/> on a strip of one row (the first tab's row).</summary>
    public static int Slot(IReadOnlyList<Rect> tabs, double x) =>
        tabs.Count == 0 ? 0 : Locate(tabs, new Point(x, tabs[0].Top + (tabs[0].Height / 2))).Slot;

    /// <summary>The bar to draw for a mark: a zero-width rectangle on the edge of <paramref name="markTab"/>, as tall as that tab. Empty when there is no such tab.</summary>
    public static Rect Bar(IReadOnlyList<Rect> tabs, int markTab, bool after, bool rightToLeft = false)
    {
        ArgumentNullException.ThrowIfNull(tabs);
        if (markTab < 0 || markTab >= tabs.Count)
        {
            return Rect.Empty;
        }

        Rect tab = tabs[markTab];
        double x = after != rightToLeft ? tab.Right : tab.Left;
        return new Rect(x, tab.Top, 0, tab.Height);
    }

    /// <summary>
    /// The row under height <paramref name="y"/> as a range of tab indexes. A row is a run of consecutive tabs whose centres lie within
    /// the vertical extent of the run so far, so a selected tab drawn a little taller stays in its row. The rows are not necessarily
    /// in vertical order: WPF's tab panel moves the row of the selected tab next to the content. So the row is chosen by height alone:
    /// the one under the pointer; above all rows the topmost, below all the lowest; between two rows the nearer, the upper on a tie.
    /// </summary>
    private static (int Start, int End) RowAt(IReadOnlyList<Rect> tabs, double y)
    {
        var rows = new List<(int Start, int End, double Top, double Bottom)>();
        int start = 0;
        double top = tabs[0].Top;
        double bottom = tabs[0].Bottom;
        for (int i = 1; i < tabs.Count; i++)
        {
            double centre = tabs[i].Top + (tabs[i].Height / 2);
            if (centre < top || centre > bottom)
            {
                rows.Add((start, i, top, bottom));
                start = i;
                top = tabs[i].Top;
                bottom = tabs[i].Bottom;
            }
            else
            {
                top = Math.Min(top, tabs[i].Top);
                bottom = Math.Max(bottom, tabs[i].Bottom);
            }
        }

        rows.Add((start, tabs.Count, top, bottom));

        (int Start, int End) best = (rows[0].Start, rows[0].End);
        double bestDistance = double.PositiveInfinity;
        double bestTop = double.PositiveInfinity;
        foreach ((int s, int e, double t, double b) in rows)
        {
            double distance = y < t ? t - y : y > b ? y - b : 0;
            if (distance < bestDistance || (distance == bestDistance && t < bestTop))
            {
                best = (s, e);
                bestDistance = distance;
                bestTop = t;
            }
        }

        return best;
    }
}
