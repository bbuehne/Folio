using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Folio.Core.Tests.Git;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// Git status in the real Folio.exe (folio-d64.7, ADR 0873): the status bar and the tree say how a file stands while another program
/// writes it and commits it, the command opens the comparison with the last commit, and neither the file nor the repository is written.
/// Driven through UI Automation patterns only (ADR 0072) in no-activate mode (ADR 0114).
/// </summary>
public class GitStatusTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_window_follows_an_agent_that_writes_and_commits()
    {
        using var workspace = new TestWorkspace();
        using var git = new TempGit();
        git.Init();
        string file = git.Write("notes.md", "one\n\ntwo\n\nthree\n");
        git.Commit();
        using FolioApp app = FolioApp.Launch(workspace.Args(git.Repo, file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "notes.md");
        AutomationElement tree = FolioApp.WaitForElement(FolioApp.WaitForRegion(window, "WorkspaceSidebar"), "WorkspaceTree");
        FolioApp.WaitForStatus(window, "StatusGit", e => e.Name.StartsWith("Git: the file on disk has not changed", StringComparison.Ordinal));
        WaitForRow(tree, "notes.md");

        const string rewritten = "one more\n\ntwo\n\nthree\n";
        await File.WriteAllTextAsync(file, rewritten, Ct);
        FolioApp.WaitForStatus(window, "StatusGit", e => e.Name.StartsWith("Git: the file on disk has changed since the last commit", StringComparison.Ordinal));
        WaitForRow(tree, "notes.md, Git: modified");

        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 4 words"); // the page has the new text
        string before = TempGit.Fingerprint(git.P(".git"));
        FolioApp.InvokeMenu(window, "Menu_View", "view.history");
        FolioApp.InvokeMenu(window, "Menu_Changes", "view.showChangesSinceCommit");
        AutomationElement panel = Retry.WhileNull(
            () => FolioApp.Tabs(window).SelectMany(t => t.FindAllChildren(cf => cf.ByAutomationId("HistoryPanel"))).FirstOrDefault(p => !p.IsOffscreen),
            FolioApp.Timeout).Result ?? throw new TimeoutException("The History panel did not appear.");
        FolioApp.WaitForElement(panel, "HistoryViewStatus", e => e.Name.StartsWith("Comparing with your text: 1 change", StringComparison.Ordinal));
        Assert.Equal(before, TempGit.Fingerprint(git.P(".git")));
        Assert.Equal(rewritten, await File.ReadAllTextAsync(file, Ct));

        // A hook that takes longer than Folio waits: the branch moves long after the commit's last write in .git itself (ADR 0873).
        git.Write(".git/hooks/commit-msg", "#!/bin/sh\nsleep 2\n");
        git.Commit("by the agent");
        FolioApp.WaitForStatus(window, "StatusGit", e => e.Name.StartsWith("Git: the file on disk has not changed", StringComparison.Ordinal));
        WaitForRow(tree, "notes.md");
    }

    private static void WaitForRow(AutomationElement tree, string name) =>
        Assert.True(
            Retry.WhileFalse(() => tree.FindAllChildren(cf => cf.ByControlType(ControlType.TreeItem)).Any(e => e.Name == name), FolioApp.Timeout).Result,
            $"the tree must have a row named '{name}'");
}
