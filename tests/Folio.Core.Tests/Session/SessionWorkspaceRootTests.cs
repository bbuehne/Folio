using System.Text.Json.Nodes;
using Folio.Core.Documents;
using Folio.Core.Session;
using Xunit;
using static Folio.Core.Tests.Session.SessionAssert;

namespace Folio.Core.Tests.Session;

/// <summary>
/// Each window's workspace folder travels with the session (ADR 0525 addendum, folio-y2u.8): an optional "workspaceRoot" on each
/// window, schema unchanged. A session without it (written by an older Folio) restores no folder; a value that is not an absolute
/// path is ignored; a folder that is gone is flagged so the shell can say so.
/// </summary>
public sealed class SessionWorkspaceRootTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_workspace_root_round_trips_per_window_and_none_writes_null()
    {
        using var dir = new TempSessionDir();
        string folderA = Directory.CreateDirectory(Path.Combine(dir.Root, "project-a")).FullName;
        string folderB = Directory.CreateDirectory(Path.Combine(dir.Root, "project b")).FullName;
        TextDocument a = await dir.CreateDocumentAsync("a.md", "# A\n");
        TextDocument b = await dir.CreateDocumentAsync("b.md", "# B\n");
        TextDocument c = await dir.CreateDocumentAsync("c.md", "# C\n");

        using (SessionStore store = dir.CreateStore())
        {
            store.Update(new SessionSnapshot(
            [
                new WindowSnapshot(Placement, [Tab("t1", a, false)], 0) { WorkspaceRoot = folderA },
                new WindowSnapshot(Placement, [Tab("t2", b, false)], 0),
                new WindowSnapshot(Placement, [], 0) { WorkspaceRoot = folderB }, // a window with a folder and no tab
                new WindowSnapshot(Placement, [Tab("t3", c, false)], 0) { WorkspaceRoot = "relative\\folder" },
            ]));
            Assert.True((await store.FlushAsync(Ct)).Succeeded);
        }

        JsonNode root = JsonNode.Parse(File.ReadAllText(dir.SessionFile))!;
        JsonArray windows = root["windows"]!.AsArray();
        Assert.Equal([folderA, null, folderB, null], windows.Select(w => (string?)w!["workspaceRoot"]));
        Assert.Equal(SessionModel.CurrentSchemaVersion, (int)root["schemaVersion"]!);

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        Assert.Equal([folderA, null, folderB, null], result.Windows.Select(w => w.WorkspaceRoot));
        Assert.All(result.Windows, w => Assert.False(w.WorkspaceMissing));
        Assert.Equal([folderA, null, folderB, null], result.Session!.Windows.Select(w => w.WorkspaceRoot));
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public async Task An_older_session_without_the_field_restores_its_windows_unchanged_and_no_folder()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "# A\n");

        // Exactly the shape an older Folio wrote: no "workspaceRoot" key at all.
        var old = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["savedAtUtc"] = "2026-12-01T10:00:00.0000000+00:00",
            ["hotExit"] = true,
            ["activeWindow"] = 0,
            ["windows"] = new JsonArray
            {
                new JsonObject
                {
                    ["placement"] = null,
                    ["activeTab"] = 0,
                    ["tabs"] = new JsonArray { new JsonObject { ["id"] = "t1", ["path"] = a.Disk!.Path, ["viewMode"] = "raw" } },
                },
            },
        };
        Directory.CreateDirectory(Path.GetDirectoryName(dir.SessionFile)!);
        File.WriteAllText(dir.SessionFile, old.ToJsonString());

        using SessionStore store = dir.CreateStore();
        SessionRestoreResult result = await store.RestoreAsync(Ct);
        WindowRestore window = Assert.Single(result.Windows);
        Assert.Null(window.WorkspaceRoot);
        Assert.False(window.WorkspaceMissing);
        Assert.IsType<TabRestoreOutcome.Clean>(Assert.Single(window.Tabs).Outcome);
        Assert.Empty(result.Diagnostics);
    }

    [Theory]
    [InlineData("\"relative\\\\folder\"")]
    [InlineData("\"\"")]
    [InlineData("42")]
    [InlineData("true")]
    [InlineData("{\"path\": \"C:\\\\x\"}")]
    [InlineData("[\"C:\\\\x\"]")]
    public async Task An_unusable_value_is_ignored_with_a_diagnostic_and_the_window_is_kept(string json)
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "# A\n");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(Tab("t1", a, false)));
            await store.FlushAsync(Ct);
        }

        JsonNode root = JsonNode.Parse(File.ReadAllText(dir.SessionFile))!;
        root["windows"]![0]!["workspaceRoot"] = JsonNode.Parse(json);
        File.WriteAllText(dir.SessionFile, root.ToJsonString());

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        WindowRestore window = Assert.Single(result.Windows);
        Assert.Null(window.WorkspaceRoot);
        Assert.False(window.WorkspaceMissing);
        Assert.Single(window.Tabs);
        Assert.Contains(result.Diagnostics, d => d.Code == SessionDiagnosticCode.InvalidEntry && d.Message.Contains("workspace", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_null_value_means_no_folder_without_a_diagnostic()
    {
        using var dir = new TempSessionDir();
        TextDocument a = await dir.CreateDocumentAsync("a.md", "# A\n");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(OneWindow(Tab("t1", a, false)));
            await store.FlushAsync(Ct);
        }

        Assert.Contains("\"workspaceRoot\": null", File.ReadAllText(dir.SessionFile), StringComparison.Ordinal);
        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        Assert.Null(Assert.Single(result.Windows).WorkspaceRoot);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public async Task A_folder_that_is_gone_is_flagged_missing_and_the_other_windows_are_not()
    {
        using var dir = new TempSessionDir();
        string kept = Directory.CreateDirectory(Path.Combine(dir.Root, "kept")).FullName;
        string gone = Directory.CreateDirectory(Path.Combine(dir.Root, "gone")).FullName;
        TextDocument a = await dir.CreateDocumentAsync("a.md", "# A\n");
        TextDocument b = await dir.CreateDocumentAsync("b.md", "# B\n");
        using (SessionStore store = dir.CreateStore())
        {
            store.Update(new SessionSnapshot(
            [
                new WindowSnapshot(Placement, [Tab("t1", a, false)], 0) { WorkspaceRoot = gone },
                new WindowSnapshot(Placement, [Tab("t2", b, false)], 0) { WorkspaceRoot = kept },
            ]));
            await store.FlushAsync(Ct);
        }

        Directory.Delete(gone);

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        Assert.Equal(2, result.Windows.Count);
        Assert.Equal(gone, result.Windows[0].WorkspaceRoot);
        Assert.True(result.Windows[0].WorkspaceMissing);
        Assert.IsType<TabRestoreOutcome.Clean>(Assert.Single(result.Windows[0].Tabs).Outcome); // its tab is still restored
        Assert.Equal(kept, result.Windows[1].WorkspaceRoot);
        Assert.False(result.Windows[1].WorkspaceMissing);
    }

    [Fact]
    public async Task The_workspace_root_survives_a_hot_exit_with_unsaved_text()
    {
        using var dir = new TempSessionDir();
        string folder = Directory.CreateDirectory(Path.Combine(dir.Root, "project")).FullName;
        TextDocument original = await dir.CreateDocumentAsync("a.md", "# A\n");
        TextDocument dirty = Edit(original, "unsaved\n");
        using (SessionStore store = dir.CreateStore())
        {
            SessionFlushResult exit = await store.ExitAsync(
                new SessionSnapshot([new WindowSnapshot(Placement, [Tab("t1", dirty, true)], 0) { WorkspaceRoot = folder }]),
                Ct);
            Assert.True(exit.Succeeded);
            Assert.Empty(exit.UnprotectedTabIds);
        }

        using SessionStore next = dir.CreateStore();
        SessionRestoreResult result = await next.RestoreAsync(Ct);
        WindowRestore window = Assert.Single(result.Windows);
        Assert.Equal(folder, window.WorkspaceRoot);
        Assert.False(window.WorkspaceMissing);
        Assert.IsType<TabRestoreOutcome.DirtyRestored>(Assert.Single(window.Tabs).Outcome);
    }
}
