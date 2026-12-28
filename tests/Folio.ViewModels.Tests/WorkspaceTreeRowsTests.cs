using Folio.ViewModels.Workspace;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>The folder tree as a list of visible rows, and the arrow keys in it (ADR 0886).</summary>
public sealed class WorkspaceTreeRowsTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly FakeDispatcher _ui = new();
    private readonly string _root;

    public WorkspaceTreeRowsTests()
    {
        _root = _t.Temp.File("ws");
        foreach (string file in new[] { "docs/deep/end.md", "docs/guide.md", "a.md", "b.md" })
        {
            string path = Path.Combine(_root, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "x\n");
        }
    }

    public void Dispose() => _t.Dispose();

    private async Task<WorkspaceViewModel> OpenAsync()
    {
        WindowViewModel window = _t.App.NewWindow();
        await window.OpenFolderAsync(_root);
        await window.Workspace!.WhenIdleAsync(TestToken.Ct);
        return window.Workspace;
    }

    private static string[] Lines(WorkspaceTreeRows rows) => [.. rows.Rows.Select(r => new string(' ', r.Depth) + r.Item.Name)];

    private static async Task ExpandAsync(WorkspaceViewModel workspace, WorkspaceItemViewModel folder)
    {
        folder.IsExpanded = true;
        await workspace.WhenIdleAsync(TestToken.Ct);
    }

    [Fact]
    public async Task Rows_AreTheVisibleOnes_IndentedByDepth()
    {
        WorkspaceViewModel workspace = await OpenAsync();
        using var rows = new WorkspaceTreeRows(workspace, _ui);
        Assert.Equal(["docs", "a.md", "b.md"], Lines(rows));

        await ExpandAsync(workspace, workspace.Items[0]);
        await ExpandAsync(workspace, workspace.Items[0].Children[0]);
        Assert.Equal(["docs", " deep", "  end.md", " guide.md", "a.md", "b.md"], Lines(rows));

        workspace.Items[0].IsExpanded = false;
        Assert.Equal(["docs", "a.md", "b.md"], Lines(rows));
    }

    [Fact]
    public async Task Changed_ComesOnceForAllChangesOfATurn()
    {
        WorkspaceViewModel workspace = await OpenAsync();
        await ExpandAsync(workspace, workspace.Items[0]);
        workspace.Items[0].IsExpanded = false;
        _ui.Deferred = true;
        using var rows = new WorkspaceTreeRows(workspace, _ui);
        int changes = 0;
        rows.Changed += (_, _) => changes++;

        workspace.Items[0].IsExpanded = true;
        workspace.Items[0].IsExpanded = false;
        workspace.Items[0].IsExpanded = true;
        Assert.Equal(0, changes);
        _ui.Pump();

        Assert.Equal(1, changes);
        Assert.Equal(5, rows.Rows.Count);
    }

    [Fact]
    public async Task Changed_ComesForAFileThatAppearsInAnOpenFolder()
    {
        WorkspaceViewModel workspace = await OpenAsync();
        await ExpandAsync(workspace, workspace.Items[0]);
        using var rows = new WorkspaceTreeRows(workspace, _ui);
        int changes = 0;
        rows.Changed += (_, _) => changes++;

        await File.WriteAllTextAsync(Path.Combine(_root, "docs", "new.md"), "x\n", TestToken.Ct);
        await workspace.RefreshAsync();

        Assert.True(changes > 0);
        Assert.Contains(" new.md", Lines(rows));
    }

    [Fact]
    public async Task ArrowKeys_MoveThroughTheRows_AndStopAtTheEnds()
    {
        WorkspaceViewModel workspace = await OpenAsync();
        using var rows = new WorkspaceTreeRows(workspace, _ui);
        Assert.Equal(-1, rows.SelectedIndex);

        rows.MoveSelection(1);
        Assert.Equal(0, rows.SelectedIndex);
        rows.MoveSelection(-1);
        Assert.Equal(0, rows.SelectedIndex);
        rows.MoveSelection(10);
        Assert.Equal("b.md", workspace.SelectedItem!.Name);
        rows.SelectEdge(last: false);
        Assert.Equal("docs", workspace.SelectedItem!.Name);
        rows.SelectEdge(last: true);
        Assert.Equal("b.md", workspace.SelectedItem!.Name);
    }

    [Fact]
    public async Task RightAndLeft_OpenAndCloseFolders_AndStepInAndOut()
    {
        WorkspaceViewModel workspace = await OpenAsync();
        using var rows = new WorkspaceTreeRows(workspace, _ui);
        WorkspaceItemViewModel docs = workspace.Items[0];
        docs.IsSelected = true;

        rows.StepIn();
        await workspace.WhenIdleAsync(TestToken.Ct);
        Assert.True(docs.IsExpanded);
        Assert.Same(docs, workspace.SelectedItem);
        rows.StepIn();
        Assert.Equal("deep", workspace.SelectedItem!.Name);
        rows.StepOut();
        Assert.Same(docs, workspace.SelectedItem);
        rows.StepOut();
        Assert.False(docs.IsExpanded);
        rows.StepOut();
        Assert.Same(docs, workspace.SelectedItem); // top level: nowhere to go
    }

    [Fact]
    public async Task Down_PassesOverTheLoadingRow()
    {
        using var ui = new Editor.TestUiThread(); // the listing cannot come between two lines, as in the app
        await ui.RunAsync(async () =>
        {
            WorkspaceViewModel workspace = await OpenAsync();
            using var rows = new WorkspaceTreeRows(workspace, ui);
            workspace.Items[0].IsSelected = true;
            workspace.Items[0].IsExpanded = true;
            Assert.Equal(WorkspaceItemKind.Loading, rows.Rows[1].Item.Kind);

            rows.MoveSelection(1);

            Assert.Equal("a.md", workspace.SelectedItem!.Name);
            await workspace.WhenIdleAsync(TestToken.Ct);
        });
    }

    [Fact]
    public async Task Dispose_EndsTheMessages()
    {
        WorkspaceViewModel workspace = await OpenAsync();
        var rows = new WorkspaceTreeRows(workspace, _ui);
        int changes = 0;
        rows.Changed += (_, _) => changes++;

        rows.Dispose();
        workspace.Items[0].IsExpanded = true;

        Assert.Equal(0, changes);
    }
}
