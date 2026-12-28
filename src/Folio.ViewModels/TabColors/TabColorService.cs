using Folio.Core.Paths;
using Folio.Core.TabColors;

namespace Folio.ViewModels.TabColors;

/// <summary>
/// The app's tab colors (folio-7s4, ADR 0823): one per process, shared by every window, so a rule set in one window recolors
/// matching tabs in all of them. Wraps the Core <see cref="TabColorStore"/> (the saved rules), finds the repository root the Tab Color
/// dialog starts on, and, while <see cref="AutomaticEnabled"/> is on, gives each git repository a color for this run only
/// (<see cref="RepositoryColors"/>, never saved).
/// </summary>
public sealed class TabColorService
{
    /// <summary>How long the dialog's repository search may take before it gives up and starts on the file's folder.</summary>
    internal static readonly TimeSpan ProjectSearchTimeout = TimeSpan.FromMilliseconds(500);

    private readonly object _gate = new();
    private readonly Dictionary<string, string?> _repositoryOfFolder = new(PathIdentity.Comparer);
    private readonly Dictionary<string, Task> _pendingLookups = new(PathIdentity.Comparer);
    private readonly RepositoryColors _automatic;
    private bool _automaticEnabled;

    internal TabColorService(TabColorStore store, RepositoryColors? automatic = null)
    {
        Store = store ?? throw new ArgumentNullException(nameof(store));
        _automatic = automatic ?? new RepositoryColors();
    }

    /// <summary>The saved rules.</summary>
    public TabColorStore Store { get; }

    /// <summary>The automatic colors given so far in this run (kept while the setting is off, so turning it on again keeps them).</summary>
    public RepositoryColors Automatic => _automatic;

    /// <summary>Test seam for <see cref="ProjectRoot.Find"/>'s marker check (default: the real file system).</summary>
    internal Func<string, bool>? MarkerExists { get; set; }

    /// <summary>The colors open tabs show from saved rules or their own color; the automatic colors avoid them where they can.</summary>
    internal Func<IEnumerable<TabColor>>? ExplicitColorsInUse { get; set; }

    /// <summary>
    /// Raised (on a thread pool thread) when a background repository search found a repository, so tabs re-resolve and may take an
    /// automatic color.
    /// </summary>
    internal event EventHandler? RepositoriesFound;

    /// <summary>The setting <c>display.colorTabsByRepository</c>; the app sets it and then refreshes the tabs.</summary>
    internal bool AutomaticEnabled
    {
        get => Volatile.Read(ref _automaticEnabled);
        set => Volatile.Write(ref _automaticEnabled, value);
    }

    /// <summary>
    /// The color of a tab with this own (untitled) color and file: a saved rule, else (setting on, file in a known git repository)
    /// the repository's automatic color, else none. When the file's repository is not known yet, a background search starts and
    /// <see cref="RepositoriesFound"/> follows; until then the tab has no automatic color.
    /// </summary>
    public TabColorResolution Resolve(TabColor? own, string? filePath)
    {
        TabColorResolution explicitColor = Store.Resolve(own, filePath);
        if (explicitColor.Color is not null || filePath is null || !AutomaticEnabled)
        {
            return explicitColor;
        }

        if (KnownRepositoryOf(filePath, startSearch: true, out _) is not { } repository)
        {
            return explicitColor;
        }

        // Only a repository seen for the first time needs the colors in use (that walks every open tab).
        TabColor color = _automatic.Peek(repository) ?? _automatic.ColorFor(repository, ExplicitColorsInUse?.Invoke() ?? []);
        return new TabColorResolution(color, TabColorSource.Automatic, repository);
    }

    /// <summary>The automatic color of <paramref name="repositoryRoot"/> while the setting is on and one was given, else null.</summary>
    public TabColor? AutomaticColorOf(string? repositoryRoot) =>
        AutomaticEnabled && repositoryRoot is not null ? _automatic.Peek(repositoryRoot) : null;

    /// <summary>Completes when no background repository search is running (tests).</summary>
    internal Task RepositorySearchesIdle()
    {
        lock (_gate)
        {
            return Task.WhenAll([.. _pendingLookups.Values]);
        }
    }

    /// <summary>
    /// The root of the git working tree that holds <paramref name="filePath"/> (<see cref="ProjectRoot.Find"/> without a workspace
    /// fallback), or null. Used by the dialog: the search touches the disk once per parent folder, so it runs off the calling thread
    /// and is given <see cref="ProjectSearchTimeout"/>; on a slow or dead network share the dialog opens anyway, on the file's folder.
    /// </summary>
    public string? FindRepositoryRoot(string? filePath)
    {
        if (filePath is null)
        {
            return null;
        }

        string? cached = KnownRepositoryOf(filePath, startSearch: false, out bool known);
        if (known)
        {
            return cached;
        }

        Func<string, bool>? marker = MarkerExists;
        Task<ProjectRootResult?> search = Task.Run(() => ProjectRoot.Find(filePath, workspaceRoot: null, marker));
        try
        {
            if (search.Wait(ProjectSearchTimeout))
            {
                string? root = search.Result?.Path;
                Remember(filePath, root);
                return root;
            }
        }
        catch (AggregateException)
        {
            // Find does not throw for file system trouble; anything else means "no repository".
            return null;
        }

        _ = search.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        return null;
    }

    // The repository of the file's folder if a search already answered it (known = true); else null and, with startSearch, a
    // background search (one per folder at a time).
    private string? KnownRepositoryOf(string filePath, bool startSearch, out bool known)
    {
        known = false;
        if (TabColorRules.FolderOf(filePath) is not { } folder)
        {
            known = true;
            return null;
        }

        lock (_gate)
        {
            if (_repositoryOfFolder.TryGetValue(folder, out string? root))
            {
                known = true;
                return root;
            }

            if (!startSearch || _pendingLookups.ContainsKey(folder))
            {
                return null;
            }

            Func<string, bool>? marker = MarkerExists;
            _pendingLookups[folder] = Task.Run(() => SearchInBackground(filePath, folder, marker));
            return null;
        }
    }

    private void SearchInBackground(string filePath, string folder, Func<string, bool>? marker)
    {
        string? found = null;
        try
        {
            found = ProjectRoot.Find(filePath, workspaceRoot: null, marker)?.Path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Find reports file system trouble as "no marker"; anything that still escapes means "no repository".
        }

        lock (_gate)
        {
            _repositoryOfFolder[folder] = found;
        }

        try
        {
            if (found is not null)
            {
                RepositoriesFound?.Invoke(this, EventArgs.Empty);
            }
        }
        finally
        {
            // Last: a search is over only when what it found was announced (RepositorySearchesIdle).
            lock (_gate)
            {
                _pendingLookups.Remove(folder);
            }
        }
    }

    private void Remember(string filePath, string? root)
    {
        if (TabColorRules.FolderOf(filePath) is { } folder)
        {
            lock (_gate)
            {
                _repositoryOfFolder[folder] = root;
            }
        }
    }
}
