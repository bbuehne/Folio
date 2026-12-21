using Folio.Core.Workspace;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Shell;
using Folio.ViewModels.Workspace;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>Quick Open's file list follows <c>search.excludedFolders</c> (folio-y2u.12, ADR 0508 addendum): the names at creation, and a rebuild when they change.</summary>
public sealed class QuickOpenExcludedFoldersTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-y2u12-" + Guid.NewGuid().ToString("N"));

    public QuickOpenExcludedFoldersTests()
    {
        Directory.CreateDirectory(_root);
        Write("a.md");
        Write("node_modules/dep.md");
        Write("dist/out.md");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private void Write(string relative)
    {
        string path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x\n");
    }

    private static List<string> Paths(WorkspaceFileIndex index) => [.. index.Files.Select(f => f.RelativePath)];

    [Fact]
    public async Task The_file_list_uses_the_setting_at_creation_and_rebuilds_when_it_changes()
    {
        var host = new ExcludingHost { ExcludedFolders = ["dist"] };
        using var workspace = new WorkspaceViewModel(_root, host) { IndexRefreshDelay = TimeSpan.FromMilliseconds(20) };
        WorkspaceFileIndex index = workspace.FileIndex;
        index.Start();
        await index.WhenIdleAsync(Ct);
        Assert.Equal(["a.md", "node_modules/dep.md"], Paths(index));

        host.Change(["node_modules", "dist"]);
        await index.WhenIdleAsync(Ct);
        Assert.Equal(["a.md"], Paths(index));

        host.Change([]);
        await index.WhenIdleAsync(Ct);
        Assert.Equal(["a.md", "dist/out.md", "node_modules/dep.md"], Paths(index));
    }

    [Fact]
    public async Task A_host_without_settings_keeps_the_default_four_names()
    {
        using var workspace = new WorkspaceViewModel(_root, new ListingOnlyHost()) { IndexRefreshDelay = TimeSpan.FromMilliseconds(20) };
        WorkspaceFileIndex index = workspace.FileIndex;
        index.Start();
        await index.WhenIdleAsync(Ct);
        Assert.Equal(["a.md", "dist/out.md"], Paths(index));
    }

    [Fact]
    public void Disposing_the_workspace_stops_listening_to_the_setting()
    {
        var host = new ExcludingHost { ExcludedFolders = [] };
        var workspace = new WorkspaceViewModel(_root, host);
        _ = workspace.FileIndex;
        Assert.Equal(1, host.Subscribers);

        workspace.Dispose();
        Assert.Equal(0, host.Subscribers);
    }

    private sealed class ExcludingHost : IWorkspaceHost
    {
        private EventHandler? _changed;

        public IReadOnlyList<string> ExcludedFolders { get; set; } = [];

        public int Subscribers => _changed?.GetInvocationList().Length ?? 0;

        public event EventHandler? ExcludedFoldersChanged
        {
            add => _changed += value;
            remove => _changed -= value;
        }

        public void Change(IReadOnlyList<string> names)
        {
            ExcludedFolders = names;
            _changed?.Invoke(this, EventArgs.Empty);
        }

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
}
