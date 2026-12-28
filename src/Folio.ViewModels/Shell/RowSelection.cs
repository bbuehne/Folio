namespace Folio.ViewModels.Shell;

/// <summary>
/// What clicks and the arrow keys select in a list that lets the user choose several rows, for a shell whose toolkit leaves that to the
/// app (ADR 0890). A click or an arrow chooses one row; with Shift everything from the row chosen before; a click with Command adds or
/// takes away one. UI thread.
/// </summary>
/// <typeparam name="T">The rows' type. A row stays selected while the same object is in the list.</typeparam>
/// <param name="rows">The rows as they are now, from top to bottom.</param>
public sealed class RowSelection<T>(Func<IReadOnlyList<T>> rows)
    where T : class
{
    private readonly Func<IReadOnlyList<T>> _rows = rows ?? throw new ArgumentNullException(nameof(rows));
    private readonly HashSet<T> _selected = new(ReferenceEqualityComparer.Instance);
    private T? _anchor;

    /// <summary>The user selected something else.</summary>
    public event EventHandler? Changed;

    /// <summary>The selected rows from top to bottom.</summary>
    public IReadOnlyList<T> Selected => [.. _rows().Where(_selected.Contains)];

    /// <summary>The row the arrow keys go on from: the one chosen last. Null when there is none.</summary>
    public T? Current { get; private set; }

    /// <summary>Whether <paramref name="row"/> is selected.</summary>
    public bool Contains(T row) => _selected.Contains(row);

    /// <summary>Takes over what is selected already, for a list that is drawn anew. Not a choice of the user, so without <see cref="Changed"/>.</summary>
    /// <param name="selected">The selected rows from top to bottom.</param>
    public void Adopt(IReadOnlyList<T> selected)
    {
        ArgumentNullException.ThrowIfNull(selected);
        _selected.Clear();
        _selected.UnionWith(selected);
        _anchor = Current = selected.Count > 0 ? selected[0] : null;
    }

    /// <summary>A click: this row only.</summary>
    public void Choose(T row)
    {
        ArgumentNullException.ThrowIfNull(row);
        _anchor = row;
        Current = row;
        Set([row]);
    }

    /// <summary>A click with Command: adds the row, or takes it away.</summary>
    public void Toggle(T row)
    {
        ArgumentNullException.ThrowIfNull(row);
        _anchor = row;
        Current = row;
        Set(_selected.Contains(row) ? _selected.Where(r => !ReferenceEquals(r, row)) : _selected.Append(row));
    }

    /// <summary>A click with Shift: everything from the row chosen last without Shift.</summary>
    public void ExtendTo(T row)
    {
        ArgumentNullException.ThrowIfNull(row);
        IReadOnlyList<T> all = _rows();
        int from = _anchor is null ? -1 : IndexOf(all, _anchor);
        int to = IndexOf(all, row);
        if (from < 0 || to < 0)
        {
            Choose(row);
            return;
        }

        Current = row;
        Set(all.Skip(Math.Min(from, to)).Take(Math.Abs(from - to) + 1));
    }

    /// <summary>
    /// An arrow or page key: <paramref name="by"/> rows down, or up when negative, up to the end of the list. With nothing chosen yet the
    /// first row is chosen.
    /// </summary>
    public void Move(int by, bool extend)
    {
        IReadOnlyList<T> all = _rows();
        if (all.Count == 0) return;
        int at = Current is null ? -1 : IndexOf(all, Current);
        T row = all[at < 0 ? 0 : (int)Math.Clamp((long)at + by, 0, all.Count - 1)];
        if (extend) ExtendTo(row);
        else Choose(row);
    }

    /// <summary>Home or End.</summary>
    public void MoveToEdge(bool last, bool extend)
    {
        IReadOnlyList<T> all = _rows();
        if (all.Count == 0) return;
        T row = all[last ? all.Count - 1 : 0];
        if (extend) ExtendTo(row);
        else Choose(row);
    }

    /// <summary>The rows changed: forgets those that are gone. Not a choice of the user, so without <see cref="Changed"/>.</summary>
    public void Prune()
    {
        IReadOnlyList<T> all = _rows();
        _selected.RemoveWhere(r => IndexOf(all, r) < 0);
        if (_anchor is not null && IndexOf(all, _anchor) < 0) _anchor = null;
        if (Current is not null && IndexOf(all, Current) < 0) Current = _anchor;
    }

    private static int IndexOf(IReadOnlyList<T> all, T row)
    {
        for (int i = 0; i < all.Count; i++)
        {
            if (ReferenceEquals(all[i], row)) return i;
        }

        return -1;
    }

    private void Set(IEnumerable<T> rows)
    {
        T[] wanted = [.. rows];
        if (_selected.SetEquals(wanted)) return;
        _selected.Clear();
        _selected.UnionWith(wanted);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
