using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// FlaUI smoke test of the workspace sidebar tree (SPEC 5.7, folio-y2u.1): a folder on the command line opens as the window's
/// workspace, the tree lists it (folders first), a file another program creates appears without a refresh, invoking a row
/// opens the file, and New File in the sidebar asks for a name and creates and opens the file. Driven only through UI
/// Automation patterns in no-activate mode (ADR 0072, 0114). Delete is not exercised here: it would put items in the real
/// Recycle Bin (the Core test recycles and removes its own items).
/// </summary>
public class WorkspaceTreeTests
{
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_folder_opens_in_the_sidebar_tree_which_updates_live_opens_files_and_creates_new_ones()
    {
        using var workspace = new TestWorkspace();
        string folder = Path.Combine(workspace.Root, "project");
        Directory.CreateDirectory(Path.Combine(folder, "docs"));
        await File.WriteAllTextAsync(Path.Combine(folder, "a.md"), "# A\n", Ct);
        await File.WriteAllTextAsync(Path.Combine(folder, "docs", "b.md"), "# B\n", Ct);

        using FolioApp app = FolioApp.Launch(workspace.Args(folder));
        Window window = app.WaitForWindow();
        AutomationElement sidebar = FolioApp.WaitForRegion(window, "WorkspaceSidebar"); // the sidebar holds no WebView2 (folio-72m.35)
        AutomationElement tree = FolioApp.WaitForElement(sidebar, "WorkspaceTree");
        Assert.Equal("project", FolioApp.WaitForElement(sidebar, "WorkspaceName").Name);

        WaitUntil(() => RootRowNames(tree).SequenceEqual(["docs", "a.md"]), () => $"the tree must list docs then a.md, not [{string.Join(", ", RootRowNames(tree))}]");

        // An agent writes a file into the folder: it appears without a refresh (the Core folder watcher, ADR 0523).
        await File.WriteAllTextAsync(Path.Combine(folder, "agent-report.md"), "# Report\n", Ct);
        WaitUntil(() => RootRowNames(tree).Contains("agent-report.md"), () => "a file created by another program must appear in the tree");

        // Invoking a file row opens it.
        Row(tree, "a.md").Patterns.Invoke.Pattern.Invoke();
        FolioApp.WaitForTabs(window, "a.md");

        // New File in the sidebar header: the name prompt, then the file exists, is empty, is open and is in the tree.
        FolioApp.Find(sidebar, "Toolbar_workspace.newFile").AsButton().Invoke();
        Window dialog = Retry.WhileNull(() => window.ModalWindows.FirstOrDefault(w => w.AutomationId == "ShellDialog"), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("The New File prompt did not appear as a modal window of the main window.");
        FolioApp.Find(dialog, "DialogInput").AsTextBox().Text = "created.md";
        FolioApp.Find(dialog, "OkButton").AsButton().Invoke();

        string created = Path.Combine(folder, "created.md");
        WaitUntil(() => File.Exists(created), () => "New File must create the file");
        Assert.Empty(await File.ReadAllBytesAsync(created, Ct));
        FolioApp.WaitForTabs(window, "a.md", "created.md");
        WaitUntil(() => RootRowNames(tree).Contains("created.md"), () => "the new file must be in the tree");
    }

    private static string[] RootRowNames(AutomationElement tree) =>
        [.. tree.FindAllChildren(cf => cf.ByControlType(ControlType.TreeItem)).Select(e => e.Name)];

    private static AutomationElement Row(AutomationElement tree, string name) =>
        Retry.WhileNull(
            () => tree.FindAllChildren(cf => cf.ByControlType(ControlType.TreeItem)).FirstOrDefault(e => e.Name == name),
            FolioApp.Timeout,
            Poll).Result ?? throw new TimeoutException($"The tree row '{name}' did not appear.");

    private static void WaitUntil(Func<bool> condition, Func<string> failure)
    {
        if (!Retry.WhileFalse(condition, FolioApp.Timeout, Poll).Result)
        {
            Assert.Fail(failure());
        }
    }
}
