using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.Workspace;

namespace Folio.ViewModels.Workspace;

/// <summary>What a tree row is.</summary>
public enum WorkspaceItemKind
{
    /// <summary>A file.</summary>
    File = 0,

    /// <summary>A folder; its children are listed when it is first expanded.</summary>
    Folder,

    /// <summary>The "Loading..." row of a folder not listed yet (it gives the tree an expander).</summary>
    Loading,

    /// <summary>A row saying the folder could not be listed.</summary>
    Error,
}

/// <summary>
/// One row of the workspace tree (folio-y2u.1). Folders list their children lazily on first expansion; later listings
/// reconcile the existing rows, so expansion and selection survive a refresh.
/// </summary>
public sealed class WorkspaceItemViewModel : ObservableObject
{
    private readonly WorkspaceViewModel? _workspace;
    private readonly ObservableCollection<WorkspaceItemViewModel> _children = [];
    private string _name;
    private string _fullPath;
    private bool _isHidden;
    private bool _isIgnored;
    private bool _isExpanded;
    private bool _isSelected;

    internal WorkspaceItemViewModel(WorkspaceViewModel workspace, WorkspaceItemViewModel? parent, WorkspaceTreeEntry entry)
    {
        _workspace = workspace;
        Parent = parent;
        Kind = entry.IsDirectory ? WorkspaceItemKind.Folder : WorkspaceItemKind.File;
        _name = entry.Name;
        _fullPath = entry.FullPath;
        _isHidden = entry.IsHidden;
        _isIgnored = entry.IsIgnored;
        IsLink = entry.IsLink;
        Children = new ReadOnlyObservableCollection<WorkspaceItemViewModel>(_children);
        if (Kind == WorkspaceItemKind.Folder)
        {
            _children.Add(Placeholder(this, WorkspaceItemKind.Loading, "Loading..."));
        }
    }

    private WorkspaceItemViewModel(WorkspaceItemViewModel parent, WorkspaceItemKind kind, string text)
    {
        Parent = parent;
        Kind = kind;
        _name = text;
        _fullPath = parent.FullPath;
        Children = new ReadOnlyObservableCollection<WorkspaceItemViewModel>(_children);
    }

    /// <summary>What the row is.</summary>
    public WorkspaceItemKind Kind { get; }

    /// <summary>The folder row this row is in; null at the top level.</summary>
    public WorkspaceItemViewModel? Parent { get; }

    /// <summary>File or folder name (for a placeholder row: its text).</summary>
    public string Name
    {
        get => _name;
        private set => SetProperty(ref _name, value);
    }

    /// <summary>Absolute path (for a placeholder row: its folder).</summary>
    public string FullPath
    {
        get => _fullPath;
        private set => SetProperty(ref _fullPath, value);
    }

    /// <summary>True for a folder.</summary>
    public bool IsFolder => Kind == WorkspaceItemKind.Folder;

    /// <summary>True for a file or folder (not a placeholder row).</summary>
    public bool IsEntry => Kind is WorkspaceItemKind.File or WorkspaceItemKind.Folder;

    /// <summary>Hidden or System attribute, or a name starting with '.' (shown only with "Show Hidden Files").</summary>
    public bool IsHidden
    {
        get => _isHidden;
        private set => SetProperty(ref _isHidden, value);
    }

    /// <summary>Ignored by <c>.gitignore</c> or a skipped folder (node_modules, bin, obj); the tree dims it.</summary>
    public bool IsIgnored
    {
        get => _isIgnored;
        private set => SetProperty(ref _isIgnored, value);
    }

    /// <summary>A symbolic link or junction.</summary>
    public bool IsLink { get; }

    /// <summary>True once the folder's children were listed (successfully or not).</summary>
    public bool IsLoaded { get; private set; }

    /// <summary>Listing generation; a listing that finishes after a newer one started is dropped.</summary>
    internal int LoadVersion { get; set; }

    /// <summary>The child rows (folders only).</summary>
    public ReadOnlyObservableCollection<WorkspaceItemViewModel> Children { get; }

    /// <summary>Expanding a folder for the first time lists it (in the background).</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (!IsFolder || !SetProperty(ref _isExpanded, value))
            {
                return;
            }

            if (value && !IsLoaded)
            {
                _workspace?.LoadFolderInBackground(this);
            }
        }
    }

    /// <summary>Selected in the tree; the workspace's <see cref="WorkspaceViewModel.SelectedItem"/> follows.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                _workspace?.OnItemSelectionChanged(this, value);
            }
        }
    }

    internal ObservableCollection<WorkspaceItemViewModel> MutableChildren => _children;

    internal bool Matches(WorkspaceTreeEntry entry) =>
        (Kind == WorkspaceItemKind.Folder) == entry.IsDirectory && string.Equals(_name, entry.Name, StringComparison.OrdinalIgnoreCase);

    /// <summary>Takes the new listing's facts (a change of letter case, attributes, a moved parent).</summary>
    internal void Update(WorkspaceTreeEntry entry)
    {
        Name = entry.Name;
        FullPath = entry.FullPath;
        IsHidden = entry.IsHidden;
        IsIgnored = entry.IsIgnored;
    }

    internal void MarkLoaded() => IsLoaded = true;

    internal static WorkspaceItemViewModel Placeholder(WorkspaceItemViewModel parent, WorkspaceItemKind kind, string text) =>
        new(parent, kind, text);

    /// <inheritdoc/>
    public override string ToString() => FullPath;
}
