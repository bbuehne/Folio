using System.Collections;
using System.Collections.Specialized;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Search;

/// <summary>
/// The results of Find in Files, or the preview or summary of Replace in Files, as the list of the visible rows, for a shell whose toolkit
/// has a list and no tree (ADR 0896): the files, and under each open one its matches. What is selected, folded and ticked here changes
/// through this class, so it knows when a row looks different. Many changes in one turn of the UI thread give one <see cref="Changed"/>.
/// UI thread.
/// </summary>
public sealed class SearchRows : IDisposable
{
    private readonly IEnumerable _files;
    private readonly IUiDispatcher _dispatcher;
    private List<object> _rows = [];
    private object? _selected;
    private bool _outdated;
    private bool _announced;
    private bool _disposed;

    /// <summary>Lists <paramref name="files"/>, which must be an observable collection, and follows it.</summary>
    public SearchRows(IEnumerable files, IUiDispatcher dispatcher)
    {
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        ((INotifyCollectionChanged)files).CollectionChanged += OnListChanged;
        Build();
    }

    /// <summary>Rows came or went, or one of them looks different.</summary>
    public event EventHandler? Changed;

    /// <summary>Another row is selected, or none.</summary>
    public event EventHandler? SelectionChanged;

    /// <summary>The visible rows from top to bottom.</summary>
    public IReadOnlyList<object> Rows
    {
        get
        {
            if (_outdated) Build();
            return _rows;
        }
    }

    /// <summary>The selected row, or null. It goes when its file leaves the list.</summary>
    public object? Selected
    {
        get
        {
            if (_outdated) Build();
            return _selected;
        }
    }

    /// <summary>The place of the selected row, or -1.</summary>
    public int SelectedIndex => Selected is { } row ? IndexOf(row) : -1;

    /// <summary>The matches of a file row; none for every other row.</summary>
    public static IReadOnlyList<object> MatchesOf(object row) => row switch
    {
        FindInFilesFileViewModel file => file.Matches,
        ReplacePreviewFileViewModel file => file.Matches,
        _ => [],
    };

    /// <summary>The file a match belongs to; null for every other row.</summary>
    public static object? FileOf(object row) => row switch
    {
        FindInFilesMatchViewModel match => match.File,
        ReplacePreviewMatchViewModel match => match.File,
        _ => null,
    };

    /// <summary>Whether the matches of a file row are shown.</summary>
    public static bool IsOpen(object row) => row switch
    {
        FindInFilesFileViewModel file => file.IsExpanded,
        ReplacePreviewFileViewModel file => file.IsExpanded,
        _ => false,
    };

    /// <summary>Selects a visible row. Any other object is ignored.</summary>
    public void Select(object row)
    {
        if (IndexOf(row) >= 0) SetSelected(row);
    }

    /// <summary>Up, Down, Page Up and Page Down: selects the row <paramref name="delta"/> further down, and stops at the ends.</summary>
    public void Move(int delta)
    {
        IReadOnlyList<object> rows = Rows;
        if (rows.Count == 0) return;
        int from = SelectedIndex;
        SetSelected(rows[from < 0 ? (delta >= 0 ? 0 : rows.Count - 1) : Math.Clamp(from + delta, 0, rows.Count - 1)]);
    }

    /// <summary>Home and End.</summary>
    public void MoveToEdge(bool last)
    {
        IReadOnlyList<object> rows = Rows;
        if (rows.Count > 0) SetSelected(last ? rows[^1] : rows[0]);
    }

    /// <summary>Right: opens the selected file; in an open one goes to its first match.</summary>
    public void StepIn()
    {
        if (Selected is not { } row || MatchesOf(row) is not { Count: > 0 } matches) return;
        if (IsOpen(row)) SetSelected(matches[0]);
        else SetOpen(row, true);
    }

    /// <summary>Left: closes the selected file; from a match goes to its file.</summary>
    public void StepOut()
    {
        if (Selected is not { } row) return;
        if (FileOf(row) is { } file) SetSelected(file);
        else if (IsOpen(row) && MatchesOf(row).Count > 0) SetOpen(row, false);
    }

    /// <summary>Opens or closes a file row. When the selected match goes out of sight, its file is selected.</summary>
    public void Fold(object row)
    {
        if (MatchesOf(row).Count == 0) return;
        if (IsOpen(row) && _selected is { } selected && ReferenceEquals(FileOf(selected), row)) SetSelected(row);
        SetOpen(row, !IsOpen(row));
    }

    /// <summary>Space, or a click on the box: ticks or unticks a file or a replacement of the preview.</summary>
    public void Tick(object row)
    {
        ReplaceInFilesViewModel.Toggle(row);
        Outdate();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ((INotifyCollectionChanged)_files).CollectionChanged -= OnListChanged;
    }

    private int IndexOf(object row)
    {
        IReadOnlyList<object> rows = Rows;
        for (int i = 0; i < rows.Count; i++)
        {
            if (ReferenceEquals(rows[i], row)) return i;
        }

        return -1;
    }

    private void Build()
    {
        _outdated = false;
        var rows = new List<object>(_rows.Count);
        bool found = false;
        foreach (object file in _files)
        {
            rows.Add(file);
            found |= ReferenceEquals(file, _selected);
            if (!IsOpen(file)) continue;
            foreach (object match in MatchesOf(file))
            {
                rows.Add(match);
                found |= ReferenceEquals(match, _selected);
            }
        }

        _rows = rows;
        if (!found) SetSelected(null);
    }

    private void SetOpen(object row, bool open)
    {
        if (row is FindInFilesFileViewModel found) found.IsExpanded = open;
        else if (row is ReplacePreviewFileViewModel planned) planned.IsExpanded = open;
        Outdate();
    }

    private void SetSelected(object? row)
    {
        if (ReferenceEquals(_selected, row)) return;
        _selected = row;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnListChanged(object? sender, NotifyCollectionChangedEventArgs e) => Outdate();

    private void Outdate()
    {
        _outdated = true;
        if (_disposed || _announced) return;
        _announced = true;
        _dispatcher.Post(() =>
        {
            _announced = false;
            if (!_disposed) Changed?.Invoke(this, EventArgs.Empty);
        });
    }
}
