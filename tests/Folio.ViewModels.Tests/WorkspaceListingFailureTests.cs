using Folio.Core.Workspace;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Shell;
using Folio.ViewModels.Workspace;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>The real file system, except that chosen folders fail to list (folio-fk3).</summary>
internal sealed class FlakyWorkspaceFileSystem : IWorkspaceFileSystem
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Exception> _failing = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _lists = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Listing <paramref name="folder"/> throws <paramref name="ex"/> until <see cref="Heal"/>.</summary>
    public void Fail(string folder, Exception ex)
    {
        lock (_gate)
        {
            _failing[folder] = ex;
        }
    }

    public void Heal(string folder)
    {
        lock (_gate)
        {
            _failing.Remove(folder);
        }
    }

    public int ListCount(string folder)
    {
        lock (_gate)
        {
            return _lists.GetValueOrDefault(folder);
        }
    }

    public IEnumerable<WorkspaceEntry> EnumerateDirectory(string directoryPath)
    {
        lock (_gate)
        {
            _lists[directoryPath] = _lists.GetValueOrDefault(directoryPath) + 1;
            if (_failing.TryGetValue(directoryPath, out Exception? ex))
            {
                throw ex;
            }
        }

        return PhysicalWorkspaceFileSystem.Instance.EnumerateDirectory(directoryPath);
    }

    public byte[] ReadFile(string filePath, long maxBytes) => PhysicalWorkspaceFileSystem.Instance.ReadFile(filePath, maxBytes);

    public bool DirectoryExists(string path) => PhysicalWorkspaceFileSystem.Instance.DirectoryExists(path);

    public bool FileExists(string path) => PhysicalWorkspaceFileSystem.Instance.FileExists(path);
}

/// <summary>Host stub: the listing tests never reach a dialog, the shell or a tab.</summary>
internal sealed class ListingOnlyHost : IWorkspaceHost
{
    public IDialogService Dialogs => throw new NotSupportedException();

    public IWorkspaceShell? Shell => null;

    public IRecycleBin? RecycleBin => null;

    public IClipboard Clipboard => throw new NotSupportedException();

    public Task OpenFileAsync(string path) => Task.CompletedTask;

    public IReadOnlyList<DocumentTabViewModel> TabsUnder(string path) => [];

    public void FollowMove(string oldPath, string newPath)
    {
    }

    public IDisposable? WatchFolder(string root, Func<string, bool> exclude) => null;

    public IDisposable? WatchFolderChildren(string folder) => null;

    public IDisposable? PauseAutosave() => null;
}

/// <summary>
/// A listing that fails keeps what the tree shows, says so without replacing rows, and is retried a bounded number of times
/// (folio-fk3; the change monitor's side is ADR 0340, folio-pfn).
/// </summary>
public sealed class WorkspaceListingFailureTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-fk3-" + Guid.NewGuid().ToString("N"));
    private readonly FlakyWorkspaceFileSystem _fs = new();
    private readonly List<TaskCompletionSource> _delays = [];
    private readonly List<TimeSpan> _requested = [];

    public WorkspaceListingFailureTests() => Directory.CreateDirectory(_root);

    private static CancellationToken Ct => TestToken.Ct;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string Folder(string relative)
    {
        string path = Path.Combine(_root, relative);
        Directory.CreateDirectory(path);
        return path;
    }

    private static void Touch(string folder, string name) => File.WriteAllText(Path.Combine(folder, name), "x\n");

    private WorkspaceViewModel Open()
    {
        var workspace = new WorkspaceViewModel(_root, new ListingOnlyHost(), _fs)
        {
            // The backoff is stepped by the test: each wait is a task it completes, so nothing here depends on the clock.
            RetryDelay = delay =>
            {
                var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                lock (_delays)
                {
                    _requested.Add(delay);
                    _delays.Add(gate);
                }

                return gate.Task;
            },
        };
        return workspace;
    }

    private async Task ReleaseDelayAsync(WorkspaceViewModel workspace, int index)
    {
        TaskCompletionSource gate;
        lock (_delays)
        {
            gate = _delays[index];
        }

        gate.SetResult();
        await Task.Delay(50, Ct); // let the continuation start; WhenIdle then waits for the re-list
        await IdleAsync(workspace);
    }

    // The workspace is UI-thread-only (its busy count is not thread safe) and these tests have no UI thread, so they never start two
    // listings at once, and every wait has a timeout so a regression fails fast instead of hanging the run.
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(30);

    private static async Task IdleAsync(WorkspaceViewModel workspace) => await workspace.WhenIdleAsync(Ct).WaitAsync(WaitLimit, Ct);

    private static async Task RefreshAsync(WorkspaceViewModel workspace) => await workspace.RefreshAsync().WaitAsync(WaitLimit, Ct);

    private static async Task StartAsync(WorkspaceViewModel workspace) => await workspace.StartAsync().WaitAsync(WaitLimit, Ct);

    private int DelayCount
    {
        get
        {
            lock (_delays)
            {
                return _delays.Count;
            }
        }
    }

    private static List<string> Names(IEnumerable<WorkspaceItemViewModel> items) => [.. items.Select(i => i.Name)];

    [Fact]
    public async Task A_transient_failure_refreshing_the_loaded_root_keeps_the_tree_expansion_and_selection_then_a_success_applies_the_changes()
    {
        string docs = Folder("docs");
        Touch(docs, "guide.md");
        Touch(_root, "a.md");
        using WorkspaceViewModel workspace = Open();
        await StartAsync(workspace);
        await IdleAsync(workspace);
        WorkspaceItemViewModel docsRow = workspace.Items.Single(i => i.Name == "docs");
        docsRow.IsExpanded = true;
        await IdleAsync(workspace);
        WorkspaceItemViewModel guide = docsRow.Children.Single();
        guide.IsSelected = true;

        _fs.Fail(_root, new IOException("sharing violation"));
        await RefreshAsync(workspace);

        Assert.Equal(["docs", "a.md"], Names(workspace.Items));
        Assert.Same(docsRow, workspace.Items[0]);
        Assert.True(docsRow.IsExpanded);
        Assert.Same(guide, workspace.SelectedItem);
        Assert.Contains("sharing violation", workspace.Error, StringComparison.Ordinal);
        Assert.Equal(1, DelayCount); // a retry is waiting

        Touch(_root, "b.md"); // a real change that only a successful listing can show
        _fs.Heal(_root);
        await ReleaseDelayAsync(workspace, 0);

        Assert.Null(workspace.Error);
        Assert.Equal(["docs", "a.md", "b.md"], Names(workspace.Items));
        Assert.Same(docsRow, workspace.Items[0]);
        Assert.True(docsRow.IsExpanded);
        Assert.Same(guide, workspace.SelectedItem);
    }

    [Fact]
    public async Task A_transient_failure_refreshing_a_loaded_subfolder_keeps_its_rows_and_selection_and_marks_the_folder()
    {
        string docs = Folder("docs");
        Touch(docs, "guide.md");
        using WorkspaceViewModel workspace = Open();
        await StartAsync(workspace);
        WorkspaceItemViewModel docsRow = workspace.Items.Single();
        docsRow.IsExpanded = true;
        await IdleAsync(workspace);
        WorkspaceItemViewModel guide = docsRow.Children.Single();
        guide.IsSelected = true;

        _fs.Fail(docs, new UnauthorizedAccessException("denied"));
        await RefreshAsync(workspace);

        Assert.Same(guide, Assert.Single(docsRow.Children));
        Assert.Equal(WorkspaceItemKind.File, guide.Kind);
        Assert.Same(guide, workspace.SelectedItem);
        Assert.NotNull(docsRow.Warning);
        Assert.Contains("denied", docsRow.Warning, StringComparison.Ordinal);
        Assert.Contains("docs", docsRow.AccessibleName, StringComparison.Ordinal);
        Assert.Contains("denied", docsRow.AccessibleName, StringComparison.Ordinal);
        Assert.Null(workspace.Error); // the root listed fine

        Touch(docs, "new.md");
        _fs.Heal(docs);
        await ReleaseDelayAsync(workspace, 0);

        Assert.Null(docsRow.Warning);
        Assert.Equal("docs", docsRow.AccessibleName);
        Assert.Equal(["guide.md", "new.md"], Names(docsRow.Children));
        Assert.Same(guide, workspace.SelectedItem);
    }

    [Fact]
    public async Task A_folder_that_keeps_failing_is_retried_a_bounded_number_of_times_with_a_growing_wait()
    {
        string docs = Folder("docs");
        Touch(docs, "guide.md");
        using WorkspaceViewModel workspace = Open();
        workspace.RetryInitialDelay = TimeSpan.FromSeconds(1);
        workspace.MaxRetryDelay = TimeSpan.FromSeconds(5);
        await StartAsync(workspace);
        workspace.Items.Single().IsExpanded = true;
        await IdleAsync(workspace);
        int before = _fs.ListCount(docs);

        _fs.Fail(docs, new IOException("busy"));
        await RefreshAsync(workspace);
        for (int i = 0; i < WorkspaceViewModel.MaxListingRetries; i++)
        {
            Assert.Equal(i + 1, DelayCount);
            await ReleaseDelayAsync(workspace, i);
        }

        Assert.Equal(WorkspaceViewModel.MaxListingRetries, DelayCount); // no further retry is scheduled
        Assert.Equal(before + 1 + WorkspaceViewModel.MaxListingRetries, _fs.ListCount(docs));
        Assert.Equal(
            [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(5)],
            _requested);
        Assert.Equal(["guide.md"], Names(workspace.Items.Single().Children));
        Assert.NotNull(workspace.Items.Single().Warning);

        // An explicit refresh tries again, and a success clears the warning.
        _fs.Heal(docs);
        await RefreshAsync(workspace);
        Assert.Null(workspace.Items.Single().Warning);
    }

    [Fact]
    public async Task A_folder_that_is_really_gone_loses_its_rows_but_a_not_found_the_folder_contradicts_does_not()
    {
        string docs = Folder("docs");
        Touch(docs, "guide.md");
        string notes = Folder("notes");
        Touch(notes, "n.md");
        using WorkspaceViewModel workspace = Open();
        await StartAsync(workspace);
        WorkspaceItemViewModel docsRow = workspace.Items.Single(i => i.Name == "docs");
        WorkspaceItemViewModel notesRow = workspace.Items.Single(i => i.Name == "notes");
        docsRow.IsExpanded = true;
        await IdleAsync(workspace);
        notesRow.IsExpanded = true;
        await IdleAsync(workspace);

        // A "not found" for a folder that still exists is a failed listing: rows stay.
        _fs.Fail(notes, new DirectoryNotFoundException("transient"));
        // A folder that is really gone. The root's own listing fails too, so its rows (docs among them) stay for this pass.
        Directory.Delete(docs, recursive: true);
        _fs.Fail(_root, new IOException("busy"));
        await RefreshAsync(workspace);

        Assert.Equal(["n.md"], Names(notesRow.Children));
        Assert.NotNull(notesRow.Warning);
        Assert.Equal(["docs", "notes"], Names(workspace.Items));
        WorkspaceItemViewModel only = Assert.Single(docsRow.Children);
        Assert.Equal(WorkspaceItemKind.Error, only.Kind);
        Assert.Equal("This folder no longer exists.", only.Name);
        Assert.Null(docsRow.Warning);
    }

    [Fact]
    public async Task A_root_that_is_really_gone_empties_the_tree()
    {
        Touch(_root, "a.md");
        using WorkspaceViewModel workspace = Open();
        await StartAsync(workspace);
        Assert.Single(workspace.Items);

        Directory.Delete(_root, recursive: true);
        await RefreshAsync(workspace);

        Assert.Empty(workspace.Items);
        Assert.Equal("This folder no longer exists.", workspace.Error);
        Assert.Equal(0, DelayCount);
    }

    [Fact]
    public async Task A_folder_that_fails_on_first_expand_shows_the_error_row_and_is_listed_when_expanded_again()
    {
        string docs = Folder("docs");
        Touch(docs, "guide.md");
        using WorkspaceViewModel workspace = Open();
        await StartAsync(workspace);
        WorkspaceItemViewModel docsRow = workspace.Items.Single();
        _fs.Fail(docs, new IOException("busy"));

        docsRow.IsExpanded = true;
        await IdleAsync(workspace);

        WorkspaceItemViewModel only = Assert.Single(docsRow.Children);
        Assert.Equal(WorkspaceItemKind.Error, only.Kind);
        Assert.Contains("busy", only.Name, StringComparison.Ordinal);
        Assert.False(docsRow.HasListing);

        _fs.Heal(docs);
        docsRow.IsExpanded = false;
        docsRow.IsExpanded = true; // expand again
        await IdleAsync(workspace);

        Assert.Equal(["guide.md"], Names(docsRow.Children));
        Assert.True(docsRow.HasListing);
    }

    [Fact]
    public async Task A_folder_that_failed_on_first_expand_is_also_retried_by_an_explicit_refresh()
    {
        string docs = Folder("docs");
        Touch(docs, "guide.md");
        using WorkspaceViewModel workspace = Open();
        await StartAsync(workspace);
        WorkspaceItemViewModel docsRow = workspace.Items.Single();
        _fs.Fail(docs, new IOException("busy"));
        docsRow.IsExpanded = true;
        await IdleAsync(workspace);
        _fs.Heal(docs);

        await RefreshAsync(workspace);

        Assert.Equal(["guide.md"], Names(docsRow.Children));
    }

    [Fact]
    public async Task A_listing_that_fails_on_every_call_never_blocks_refresh_or_idle_and_the_retries_stop()
    {
        string docs = Folder("docs");
        Touch(docs, "guide.md");
        using WorkspaceViewModel workspace = Open();
        await StartAsync(workspace);
        workspace.Items.Single().IsExpanded = true;
        await IdleAsync(workspace);

        _fs.Fail(_root, new IOException("always"));
        _fs.Fail(docs, new UnauthorizedAccessException("always"));
        await RefreshAsync(workspace); // returns while the backoffs are still waiting
        await IdleAsync(workspace); // a waiting retry is not "busy"

        // Release every wait as it appears: root and folder each retry MaxListingRetries times, then nothing more is scheduled.
        int released = 0;
        for (int round = 0; round < 50 && released < DelayCount; round++)
        {
            await ReleaseDelayAsync(workspace, released++);
        }

        Assert.Equal(2 * WorkspaceViewModel.MaxListingRetries, DelayCount);
        Assert.Equal(DelayCount, released);
        Assert.Equal(["guide.md"], Names(workspace.Items.Single().Children));
        Assert.NotNull(workspace.Error);
        Assert.NotNull(workspace.Items.Single().Warning);
        await RefreshAsync(workspace); // an explicit refresh still works, and schedules a fresh bounded round
        await IdleAsync(workspace);
    }
}
