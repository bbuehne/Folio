using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.Links;
using Folio.Core.Paths;
using Folio.Core.Watching;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Links;

/// <summary>The two sections of the Problems panel.</summary>
public enum LinksSection
{
    /// <summary>Broken links, missing images and anchors, letter-case notes across the workspace folder.</summary>
    Problems = 0,

    /// <summary>Which workspace documents link to the current one.</summary>
    Backlinks,
}

/// <summary>What the Problems panel needs from its window (tests pass a fake).</summary>
internal interface IProblemsHost
{
    /// <summary>The window's workspace folder, or null when none is open.</summary>
    string? Root { get; }

    /// <summary>The file of the window's active tab, or null (no tab, or an untitled one).</summary>
    string? ActiveFilePath { get; }

    /// <summary>Opens a file in the window (or activates the tab that shows it); null when it could not be opened.</summary>
    Task<DocumentTabViewModel?> OpenFileAsync(string path);
}

/// <summary>
/// The Problems panel of a window (folio-d64.10, ADR 0845): the link checker's problems across the workspace folder and the backlinks
/// of the current document, from a <see cref="LinkIndex"/> kept current by the workspace watch. The index is created when the panel
/// is first opened (nothing is read before that) and lives while the folder stays open; it is replaced when another folder opens.
/// Selecting a row opens the document at the link's line.
/// </summary>
/// <remarks>UI thread only, like the other view models; the index's changes are marshalled through <see cref="IUiDispatcher"/>.</remarks>
public sealed class ProblemsPanelViewModel : ObservableObject, IDisposable
{
    private readonly IProblemsHost _host;
    private readonly IUiDispatcher _dispatcher;
    private readonly ObservableCollection<ProblemRowViewModel> _problems = [];
    private readonly ObservableCollection<BacklinkRowViewModel> _backlinks = [];
    private LinkIndex? _index;
    private LinksSection _section;
    private bool _activated;
    private bool _disposed;
    private int _errorCount;
    private int _noteCount;
    private string _problemsSummary = string.Empty;
    private string _backlinksSummary = string.Empty;
    private string? _statusText;
    private string? _lastBacklinksFor;
    private string? _backlinksShownFor;
    private LinkIndexSnapshot? _shownSnapshot;
    private ProblemRowViewModel? _selectedProblem;
    private BacklinkRowViewModel? _selectedBacklink;

    internal ProblemsPanelViewModel(IProblemsHost host, IUiDispatcher dispatcher)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        Problems = new ReadOnlyObservableCollection<ProblemRowViewModel>(_problems);
        Backlinks = new ReadOnlyObservableCollection<BacklinkRowViewModel>(_backlinks);
        UpdateTexts();
    }

    /// <summary>Problems, sorted by document, line and column.</summary>
    public ReadOnlyObservableCollection<ProblemRowViewModel> Problems { get; }

    /// <summary>Links to the current document from other workspace documents, by document and line.</summary>
    public ReadOnlyObservableCollection<BacklinkRowViewModel> Backlinks { get; }

    /// <summary>
    /// The selected problem. It stays selected while the documents change; when the problem is gone, the row that took its place
    /// is selected (ADR 0861).
    /// </summary>
    public ProblemRowViewModel? SelectedProblem
    {
        get => _selectedProblem;
        set => SetProperty(ref _selectedProblem, value);
    }

    /// <summary>The selected backlink; it follows updates as <see cref="SelectedProblem"/> does.</summary>
    public BacklinkRowViewModel? SelectedBacklink
    {
        get => _selectedBacklink;
        set => SetProperty(ref _selectedBacklink, value);
    }

    /// <summary>The section shown.</summary>
    public LinksSection Section
    {
        get => _section;
        set
        {
            if (SetProperty(ref _section, value))
            {
                OnPropertyChanged(nameof(ShowsProblems));
                OnPropertyChanged(nameof(ShowsBacklinks));
            }
        }
    }

    /// <summary>The Problems section is shown.</summary>
    public bool ShowsProblems
    {
        get => _section == LinksSection.Problems;
        set
        {
            if (value)
            {
                Section = LinksSection.Problems;
            }
        }
    }

    /// <summary>The Backlinks section is shown.</summary>
    public bool ShowsBacklinks
    {
        get => _section == LinksSection.Backlinks;
        set
        {
            if (value)
            {
                Section = LinksSection.Backlinks;
            }
        }
    }

    /// <summary>A folder is open in the window.</summary>
    public bool HasWorkspace => _host.Root is not null;

    /// <summary>Broken links, missing images and missing anchors shown (notes not counted).</summary>
    public int ErrorCount
    {
        get => _errorCount;
        private set => SetProperty(ref _errorCount, value);
    }

    /// <summary>Letter-case notes shown.</summary>
    public int NoteCount
    {
        get => _noteCount;
        private set => SetProperty(ref _noteCount, value);
    }

    /// <summary>"Problems (3)": the Problems section's header.</summary>
    public string ProblemsHeader => _problems.Count == 0 ? "Problems" : string.Create(CultureInfo.InvariantCulture, $"Problems ({_problems.Count:N0})");

    /// <summary>"Backlinks (2)": the Backlinks section's header.</summary>
    public string BacklinksHeader => _backlinks.Count == 0 ? "Backlinks" : string.Create(CultureInfo.InvariantCulture, $"Backlinks ({_backlinks.Count:N0})");

    /// <summary>One line over the Problems list: what was checked and what was found.</summary>
    public string ProblemsSummary
    {
        get => _problemsSummary;
        private set => SetProperty(ref _problemsSummary, value);
    }

    /// <summary>One line over the Backlinks list: which document and how many links point to it.</summary>
    public string BacklinksSummary
    {
        get => _backlinksSummary;
        private set => SetProperty(ref _backlinksSummary, value);
    }

    /// <summary>Checking, an error, or what the limits left out (ADR 0845); null when there is nothing to say.</summary>
    public string? StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>The index of the current folder, once the panel was opened (tests).</summary>
    internal LinkIndex? Index => _index;

    /// <summary>Quiet period before the index updates after a change; null for the default. Tests shorten it before <see cref="Activate"/>.</summary>
    internal TimeSpan? RefreshDelay { get; set; }

    /// <summary>Limits for new indexes; null for the defaults. Tests lower them.</summary>
    internal LinkIndexLimits? Limits { get; set; }

    /// <summary>The panel was opened: start checking the folder if that has not started.</summary>
    public void Activate()
    {
        if (_disposed)
        {
            return;
        }

        _activated = true;
        EnsureIndex();
        Apply();
    }

    /// <summary>The window's folder changed (opened, replaced, closed): the old index goes, a new one starts if the panel was ever opened.</summary>
    internal void OnRootChanged()
    {
        if (_disposed)
        {
            return;
        }

        DropIndex();
        _shownSnapshot = null;
        ClearProblems();
        ClearBacklinks();
        _lastBacklinksFor = null;
        if (_activated)
        {
            EnsureIndex();
        }

        OnPropertyChanged(nameof(HasWorkspace));
        Apply();
    }

    /// <summary>A change under the window's folder (the workspace watch, ADR 0523).</summary>
    internal void OnFolderChange(FolderEntryChange change) => _index?.OnFolderChange(change);

    /// <summary>The active tab or its file changed: the Backlinks section follows it.</summary>
    internal void OnActiveDocumentChanged()
    {
        if (_disposed || string.Equals(_lastBacklinksFor, _host.ActiveFilePath, PathIdentity.Comparison) && _lastBacklinksFor is not null)
        {
            return;
        }

        ApplyBacklinks(_index?.Snapshot ?? LinkIndexSnapshot.Empty);
        UpdateTexts();
    }

    /// <summary>Opens a problem's document at the link (a tab that shows it is activated).</summary>
    public Task OpenAsync(ProblemRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return OpenAtAsync(row.Problem.SourcePath, row.Problem.Line, row.Problem.Column);
    }

    /// <summary>Opens a backlink's document at the link.</summary>
    public Task OpenAsync(BacklinkRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return OpenAtAsync(row.Backlink.SourcePath, row.Backlink.Line, row.Backlink.Column);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        DropIndex();
    }

    private async Task OpenAtAsync(string path, int line, int column)
    {
        DocumentTabViewModel? tab = await _host.OpenFileAsync(path).ConfigureAwait(true);
        if (tab is null)
        {
            return;
        }

        tab.ShowEditorForReveal(); // Rendered becomes Split so the line is seen (ADR 0506, 0733)
        tab.RequestReveal(Math.Max(1, line), Math.Max(1, column));
    }

    private void EnsureIndex()
    {
        if (_index is not null || _host.Root is not { } root || !Directory.Exists(root))
        {
            return;
        }

        var index = new LinkIndex(root, limits: Limits, refreshDelay: RefreshDelay);
        index.Changed += OnIndexChanged;
        _index = index;
        index.Start();
    }

    private void DropIndex()
    {
        if (_index is { } index)
        {
            index.Changed -= OnIndexChanged;
            index.Dispose();
            _index = null;
        }
    }

    private void OnIndexChanged(object? sender, EventArgs e)
    {
        _dispatcher.Post(() =>
        {
            if (!_disposed && ReferenceEquals(sender, _index))
            {
                Apply();
            }
        });
    }

    private void Apply()
    {
        LinkIndexSnapshot snapshot = _index?.Snapshot ?? LinkIndexSnapshot.Empty;
        if (!ReferenceEquals(snapshot, _shownSnapshot))
        {
            _shownSnapshot = snapshot;
            SelectedProblem = ListSync.Update(
                _problems,
                snapshot.Problems,
                ProblemRowViewModel.Keys,
                samePlace: (row, problem) => row.Problem.Line == problem.Line,
                create: problem => new ProblemRowViewModel(problem, OpenAsync),
                update: (row, problem) => row.Update(problem),
                selected: SelectedProblem);
            ErrorCount = snapshot.Problems.Count(p => !p.IsNote);
            NoteCount = snapshot.Problems.Count - ErrorCount;
            _lastBacklinksFor = null;
            ApplyBacklinks(snapshot);
        }

        UpdateTexts();
    }

    private void ApplyBacklinks(LinkIndexSnapshot snapshot)
    {
        string? active = _host.ActiveFilePath;
        _lastBacklinksFor = active;
        if (active is null || _index is null || !PathIdentity.Equals(active, _backlinksShownFor))
        {
            ClearBacklinks(); // another document's links: a new list, nothing selected
        }

        if (active is null || _index is null)
        {
            return;
        }

        _backlinksShownFor = active;
        SelectedBacklink = ListSync.Update(
            _backlinks,
            snapshot.BacklinksTo(active),
            BacklinkRowViewModel.Keys,
            samePlace: (row, backlink) => row.Backlink.Line == backlink.Line,
            create: backlink => new BacklinkRowViewModel(backlink, OpenAsync),
            update: (row, backlink) => row.Update(backlink),
            selected: SelectedBacklink);
    }

    private void ClearProblems()
    {
        _problems.Clear();
        SelectedProblem = null;
    }

    private void ClearBacklinks()
    {
        _backlinks.Clear();
        SelectedBacklink = null;
        _backlinksShownFor = null;
    }

    private void UpdateTexts()
    {
        OnPropertyChanged(nameof(ProblemsHeader));
        OnPropertyChanged(nameof(BacklinksHeader));
        LinkIndex? index = _index;
        LinkIndexSnapshot snapshot = index?.Snapshot ?? LinkIndexSnapshot.Empty;
        bool checking = index is not null && (!index.IsComplete || index.IsBuilding);

        if (_host.Root is null)
        {
            ProblemsSummary = "Open a folder to check the links in its Markdown and HTML files.";
            BacklinksSummary = "Open a folder to see which of its files link to the current one.";
            StatusText = null;
            return;
        }

        if (index is null)
        {
            ProblemsSummary = _activated ? "The folder cannot be read." : string.Empty;
            BacklinksSummary = string.Empty;
            StatusText = null;
            return;
        }

        if (!index.IsComplete)
        {
            ProblemsSummary = "Checking the links in the folder\u2026";
        }
        else
        {
            string files = Plural(snapshot.DocumentsRead, "Markdown or HTML file", "Markdown and HTML files");
            int sources = snapshot.Problems.Where(p => !p.IsNote).Select(p => p.SourcePath).Distinct(PathIdentity.Comparer).Count();
            ProblemsSummary = ErrorCount == 0
                ? $"No broken links in {files}."
                : $"{Plural(ErrorCount, "broken link", "broken links")} in {Plural(sources, "file", "files")} ({files} checked).";
            if (NoteCount > 0)
            {
                ProblemsSummary += " " + Plural(NoteCount, "note.", "notes.");
            }
        }

        BacklinksSummary = BacklinksText(snapshot, index);
        StatusText = Status(index, snapshot, checking);
    }

    private string BacklinksText(LinkIndexSnapshot snapshot, LinkIndex index)
    {
        if (_host.ActiveFilePath is not { } active)
        {
            return "Open a saved file to see which files in the folder link to it.";
        }

        string name = Path.GetFileName(active);
        string root = index.Root + Path.DirectorySeparatorChar;
        if (!active.StartsWith(root, PathIdentity.Comparison))
        {
            return $"{name} is not in the open folder; links to it are not tracked.";
        }

        if (!index.IsComplete)
        {
            return $"Finding the files that link to {name}\u2026";
        }

        if (_backlinks.Count == 0)
        {
            return $"No file in the folder links to {name}.";
        }

        int sources = _backlinks.Select(b => b.Backlink.SourcePath).Distinct(PathIdentity.Comparer).Count();
        return $"{Plural(_backlinks.Count, "link", "links")} from {Plural(sources, "file", "files")} to {name}.";
    }

    private static string? Status(LinkIndex index, LinkIndexSnapshot snapshot, bool checking)
    {
        var parts = new List<string>();
        if (index.Error is { } error)
        {
            parts.Add("The folder could not be read: " + error);
        }

        if (checking && index.IsComplete)
        {
            parts.Add("Updating\u2026");
        }

        LinkIndexLimits limits = index.Limits;
        if (snapshot.FilesCapped)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"The folder has more than {limits.MaxFiles:N0} files; only the first {limits.MaxFiles:N0} were listed."));
        }

        if (snapshot.DocumentsOverCap > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{Plural(snapshot.DocumentsOverCap, "document was", "documents were")} not checked (limit {limits.MaxDocuments:N0})."));
        }

        if (snapshot.DocumentsTooLarge > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{Plural(snapshot.DocumentsTooLarge, "file", "files")} over {limits.MaxDocumentBytes / (1024 * 1024):N0} MB not checked."));
        }

        if (snapshot.DocumentsUnreadable > 0)
        {
            parts.Add($"{Plural(snapshot.DocumentsUnreadable, "file", "files")} could not be read as text.");
        }

        if (snapshot.DocumentsWithTruncatedLinks > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"In {Plural(snapshot.DocumentsWithTruncatedLinks, "file", "files")} not every link was checked: {(snapshot.DocumentsWithTruncatedLinks == 1 ? "it has" : "they have")} more than {limits.MaxLinksPerDocument:N0} links, or links nested or repeated beyond what Folio follows."));
        }

        if (snapshot.ProblemsNotKept > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{Plural(snapshot.ProblemsNotKept, "more problem is", "more problems are")} not shown (limit {limits.MaxProblems:N0})."));
        }

        return parts.Count == 0 ? null : string.Join(" ", parts);
    }

    private static string Plural(int count, string one, string many) =>
        string.Create(CultureInfo.InvariantCulture, $"{count:N0} {(count == 1 ? one : many)}");
}
