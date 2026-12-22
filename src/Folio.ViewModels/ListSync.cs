using System.Collections.ObjectModel;
using System.Runtime.InteropServices;

namespace Folio.ViewModels;

/// <summary>One way to recognise the row of an entry: equal keys mean the same thing in the world (a file, a broken link).</summary>
internal sealed record ListSyncKey<TRow, TItem>(Func<TRow, object> OfRow, Func<TItem, object> OfItem);

/// <summary>
/// Brings a bound list to a new listing in place (ADR 0861): rows whose entry is still there are kept and told the new facts, so
/// the selection, the keyboard focus, the expansion and the scroll position that a view holds on to survive; only what really
/// changed is removed, inserted or moved, each with one collection change. Used by the folder tree (folio-927.4), Problems,
/// Backlinks and the LaTeX problems (folio-927.5).
/// </summary>
/// <remarks>UI thread only, like the collections it changes. About n log n in the number of rows.</remarks>
internal static class ListSync
{
    /// <summary>
    /// Makes <paramref name="rows"/> show <paramref name="items"/> in their order.
    /// </summary>
    /// <param name="rows">The list the view is bound to.</param>
    /// <param name="items">The new listing.</param>
    /// <param name="keys">How a row is matched to an entry, strictest first; a later key is tried only for what is left over.</param>
    /// <param name="samePlace">
    /// Tells entries with equal keys apart: true when the entry is where the row was (the same line). Equal entries are matched
    /// as one edit would leave them: those before the edit are where they were, the rest are counted from the end.
    /// </param>
    /// <param name="create">Makes the row of a new entry.</param>
    /// <param name="update">Gives a kept row its entry's new facts.</param>
    /// <param name="removed">Called after a row left the list.</param>
    /// <param name="selected">The selected row, or null.</param>
    /// <returns>
    /// The row to select: <paramref name="selected"/> when it is still there; else the row that took its place (the one after the
    /// nearest earlier row that stayed), the last row when there is none after it; null when nothing was selected or no row is left.
    /// </returns>
    public static TRow? Update<TRow, TItem>(
        ObservableCollection<TRow> rows,
        IReadOnlyList<TItem> items,
        IReadOnlyList<ListSyncKey<TRow, TItem>> keys,
        Func<TRow, TItem, bool> samePlace,
        Func<TItem, TRow> create,
        Action<TRow, TItem> update,
        Action<TRow>? removed = null,
        TRow? selected = null)
        where TRow : class
    {
        TRow[] before = [.. rows];
        int[] kept = Match(before, items, keys, samePlace);
        var stays = new bool[before.Length];
        foreach (int old in kept)
        {
            if (old >= 0)
            {
                stays[old] = true;
            }
        }

        RemoveOthers(rows, before, stays, removed);

        // Walk the new order. `last` is where the previous entry's row is now; everything up to it is final. A row out of order
        // (not in the longest run that already is in order) is moved; the others are passed over where they are.
        bool[] inOrder = LongestRunInOrder(kept);
        int last = -1;
        for (int i = 0; i < items.Count; i++)
        {
            if (kept[i] < 0)
            {
                rows.Insert(++last, create(items[i]));
                continue;
            }

            TRow row = before[kept[i]];
            if (inOrder[i])
            {
                // Only rows still waiting to be moved can stand in between.
                do
                {
                    last++;
                }
                while (!ReferenceEquals(rows[last], row));
            }
            else
            {
                int from = rows.IndexOf(row);
                if (from > last)
                {
                    last++;
                }

                if (from != last)
                {
                    rows.Move(from, last);
                }
            }

            update(row, items[i]);
        }

        return selected is null ? null : Survivor(before, stays, rows, selected);
    }

    /// <summary>For each entry the index of the row that is kept for it, or -1 for a new one. A row is used once.</summary>
    private static int[] Match<TRow, TItem>(
        TRow[] rows, IReadOnlyList<TItem> items, IReadOnlyList<ListSyncKey<TRow, TItem>> keys, Func<TRow, TItem, bool> samePlace)
    {
        var kept = new int[items.Count];
        Array.Fill(kept, -1);
        var used = new bool[rows.Length];
        foreach (ListSyncKey<TRow, TItem> key in keys)
        {
            var groups = new Dictionary<object, (List<int> Rows, List<int> Items)>();
            for (int r = 0; r < rows.Length; r++)
            {
                if (!used[r])
                {
                    Group(groups, key.OfRow(rows[r])).Rows.Add(r);
                }
            }

            if (groups.Count == 0)
            {
                break;
            }

            for (int i = 0; i < kept.Length; i++)
            {
                if (kept[i] < 0 && groups.TryGetValue(key.OfItem(items[i]), out (List<int> Rows, List<int> Items) group))
                {
                    group.Items.Add(i);
                }
            }

            foreach ((List<int> oldOnes, List<int> newOnes) in groups.Values)
            {
                int count = Math.Min(oldOnes.Count, newOnes.Count);
                int head = 0;
                while (head < count && samePlace(rows[oldOnes[head]], items[newOnes[head]]))
                {
                    Keep(oldOnes[head], newOnes[head]);
                    head++;
                }

                for (int tail = 1; tail <= count - head; tail++)
                {
                    Keep(oldOnes[^tail], newOnes[^tail]);
                }
            }
        }

        return kept;

        void Keep(int row, int item)
        {
            kept[item] = row;
            used[row] = true;
        }

        static (List<int> Rows, List<int> Items) Group(Dictionary<object, (List<int> Rows, List<int> Items)> groups, object key)
        {
            ref (List<int> Rows, List<int> Items) group = ref CollectionsMarshal.GetValueRefOrAddDefault(groups, key, out bool exists);
            if (!exists)
            {
                group = ([], []);
            }

            return group;
        }
    }

    private static void RemoveOthers<TRow>(ObservableCollection<TRow> rows, TRow[] before, bool[] stays, Action<TRow>? removed)
    {
        if (before.Length > 1 && !stays.Contains(true))
        {
            rows.Clear(); // nothing stays: one change instead of one per row
            foreach (TRow row in before)
            {
                removed?.Invoke(row);
            }

            return;
        }

        for (int i = before.Length - 1; i >= 0; i--)
        {
            if (!stays[i])
            {
                rows.RemoveAt(i);
                removed?.Invoke(before[i]);
            }
        }
    }

    /// <summary>Marks the entries whose rows form a longest increasing run of old positions: these need not move.</summary>
    private static bool[] LongestRunInOrder(int[] kept)
    {
        var ends = new List<int>(); // ends[n]: the entry that ends the best run of length n + 1 so far
        var previous = new int[kept.Length];
        for (int i = 0; i < kept.Length; i++)
        {
            if (kept[i] < 0)
            {
                continue;
            }

            int low = 0;
            int high = ends.Count;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (kept[ends[middle]] < kept[i])
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            previous[i] = low == 0 ? -1 : ends[low - 1];
            if (low == ends.Count)
            {
                ends.Add(i);
            }
            else
            {
                ends[low] = i;
            }
        }

        var inOrder = new bool[kept.Length];
        for (int i = ends.Count == 0 ? -1 : ends[^1]; i >= 0; i = previous[i])
        {
            inOrder[i] = true;
        }

        return inOrder;
    }

    private static TRow? Survivor<TRow>(TRow[] before, bool[] stays, ObservableCollection<TRow> rows, TRow selected)
        where TRow : class
    {
        int at = Array.IndexOf(before, selected);
        if (at < 0 || rows.Count == 0)
        {
            return null;
        }

        if (stays[at])
        {
            return selected;
        }

        do
        {
            at--;
        }
        while (at >= 0 && !stays[at]);
        int place = at < 0 ? 0 : rows.IndexOf(before[at]) + 1;
        return rows[Math.Min(place, rows.Count - 1)];
    }
}
