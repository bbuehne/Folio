using System.Collections.Specialized;
using System.ComponentModel;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Workspace;

/// <summary>One line of a tree that is drawn as a list.</summary>
/// <param name="Item">The file, folder or message.</param>
/// <param name="Depth">How far it is indented: 0 at the top level.</param>
public readonly record struct WorkspaceTreeRow(WorkspaceItemViewModel Item, int Depth);

/// <summary>
/// The folder tree as the list of its visible rows, for a shell whose toolkit has a list and no tree (ADR 0886), with what the arrow keys
/// do in a tree. Many changes in one turn of the UI thread give one <see cref="Changed"/>. UI thread.
/// </summary>
public sealed class WorkspaceTreeRows : IDisposable
{
    private readonly WorkspaceViewModel _workspace;
    private readonly IUiDispatcher _dispatcher;
    private readonly HashSet<WorkspaceItemViewModel> _followed = [];
    private List<WorkspaceTreeRow> _rows = [];
    private bool _outdated;
    private bool _disposed;

    /// <summary>Lists the visible rows of <paramref name="workspace"/> and follows it.</summary>
    public WorkspaceTreeRows(WorkspaceViewModel workspace, IUiDispatcher dispatcher)
    {
        _workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        ((INotifyCollectionChanged)workspace.Items).CollectionChanged += OnListChanged;
        Build();
    }

    /// <summary>Rows came, went or moved, or one of them looks different.</summary>
    public event EventHandler? Changed;

    /// <summary>The visible rows from top to bottom.</summary>
    public IReadOnlyList<WorkspaceTreeRow> Rows
    {
        get
        {
            if (_outdated) Build();
            return _rows;
        }
    }

    /// <summary>The place of the selected row; -1 when none is selected or it is inside a closed folder.</summary>
    public int SelectedIndex => _workspace.SelectedItem is { } item ? IndexOf(item) : -1;

    /// <summary>The place of <paramref name="item"/>, or -1 when it is not visible.</summary>
    public int IndexOf(WorkspaceItemViewModel item)
    {
        IReadOnlyList<WorkspaceTreeRow> rows = Rows;
        for (int i = 0; i < rows.Count; i++)
        {
            if (ReferenceEquals(rows[i].Item, item)) return i;
        }

        return -1;
    }

    /// <summary>Up and Down: selects the file or folder <paramref name="delta"/> rows away, and stops at the ends.</summary>
    public void MoveSelection(int delta)
    {
        IReadOnlyList<WorkspaceTreeRow> rows = Rows;
        int from = SelectedIndex;
        int target = from < 0 ? (delta >= 0 ? 0 : rows.Count - 1) : Math.Clamp(from + delta, 0, Math.Max(rows.Count - 1, 0));
        int step = delta >= 0 ? 1 : -1;
        while (target >= 0 && target < rows.Count && !rows[target].Item.IsEntry) target += step; // "Loading..." cannot be selected
        if (target >= 0 && target < rows.Count) rows[target].Item.IsSelected = true;
    }

    /// <summary>Home and End.</summary>
    public void SelectEdge(bool last)
    {
        WorkspaceItemViewModel? item = last ? Rows.LastOrDefault(r => r.Item.IsEntry).Item : Rows.FirstOrDefault(r => r.Item.IsEntry).Item;
        if (item is not null) item.IsSelected = true;
    }

    /// <summary>Right: opens the selected folder; in an open one goes to its first entry.</summary>
    public void StepIn()
    {
        if (_workspace.SelectedItem is not { IsFolder: true } folder) return;
        if (!folder.IsExpanded) folder.IsExpanded = true;
        else if (folder.Children.FirstOrDefault(c => c.IsEntry) is { } first) first.IsSelected = true;
    }

    /// <summary>Left: closes the selected folder; from a file or a closed folder goes to the folder it is in.</summary>
    public void StepOut()
    {
        if (_workspace.SelectedItem is not { } item) return;
        if (item is { IsFolder: true, IsExpanded: true }) item.IsExpanded = false;
        else if (item.Parent is { } parent) parent.IsSelected = true;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ((INotifyCollectionChanged)_workspace.Items).CollectionChanged -= OnListChanged;
        foreach (WorkspaceItemViewModel item in _followed) Unfollow(item);
        _followed.Clear();
    }

    private void Build()
    {
        _outdated = false;
        var rows = new List<WorkspaceTreeRow>(_rows.Count);
        Add(_workspace.Items, 0);
        _rows = rows;
        var visible = rows.Select(r => r.Item).ToHashSet();
        foreach (WorkspaceItemViewModel gone in _followed.Where(i => !visible.Contains(i)).ToArray())
        {
            Unfollow(gone);
            _followed.Remove(gone);
        }

        foreach (WorkspaceItemViewModel item in visible)
        {
            if (!_followed.Add(item)) continue;
            item.PropertyChanged += OnItemChanged;
            ((INotifyCollectionChanged)item.Children).CollectionChanged += OnListChanged;
        }

        void Add(IEnumerable<WorkspaceItemViewModel> items, int depth)
        {
            foreach (WorkspaceItemViewModel item in items)
            {
                rows.Add(new WorkspaceTreeRow(item, depth));
                if (item.IsExpanded) Add(item.Children, depth + 1);
            }
        }
    }

    private void Unfollow(WorkspaceItemViewModel item)
    {
        item.PropertyChanged -= OnItemChanged;
        ((INotifyCollectionChanged)item.Children).CollectionChanged -= OnListChanged;
    }

    private void OnListChanged(object? sender, NotifyCollectionChangedEventArgs e) => Outdate();

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WorkspaceItemViewModel.IsSelected)) Outdate(); // the view follows SelectedItem
    }

    private void Outdate()
    {
        if (_disposed || _outdated) return;
        _outdated = true;
        _dispatcher.Post(() =>
        {
            if (!_disposed) Changed?.Invoke(this, EventArgs.Empty);
        });
    }
}
