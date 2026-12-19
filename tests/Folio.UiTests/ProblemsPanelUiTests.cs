using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The Problems panel in the real Folio.exe (folio-d64.10, ADR 0845): a folder with a broken link is open; View, Problems and Backlinks
/// opens the panel, which lists the broken link by file and line; another process creates the missing file and the row goes away (the
/// workspace watch drives the index); the Backlinks tab is a UI Automation tab item. Driven through UI Automation patterns only
/// (ADR 0072) in no-activate mode (ADR 0114); waits poll a condition, no fixed sleeps. Written with the feature; run by CI.
/// </summary>
public class ProblemsPanelUiTests
{
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_broken_link_is_listed_by_file_and_line_and_goes_away_when_another_process_creates_the_file()
    {
        using var workspace = new TestWorkspace();
        string folder = Path.Combine(workspace.Root, "project");
        Directory.CreateDirectory(Path.Combine(folder, "docs"));
        string index = Path.Combine(folder, "docs", "index.md");
        await File.WriteAllTextAsync(index, "# Index\n\nSee [the guide](guide.md) and [setup](guide.md#setup).\n", Ct);

        using FolioApp app = FolioApp.Launch(workspace.Args(folder));
        Window window = app.WaitForWindow();
        FolioApp.WaitForRegion(window, "WorkspaceSidebar");

        FolioApp.InvokeMenu(window, "Menu_View", "view.problems");
        AutomationElement panel = FolioApp.WaitForRegion(window, "ProblemsPanel");
        Assert.Equal("Problems", panel.Name);
        WaitUntil(() => RowNames(panel).Length == 2, () => $"two broken links must be listed, not [{string.Join("; ", RowNames(panel))}]");
        Assert.Equal("index.md, docs, line 3: Broken link: File not found: guide.md", RowNames(panel)[0]);
        FolioApp.WaitForElement(panel, "ProblemsSummary", e => e.Name.StartsWith("2 broken links in 1 file", StringComparison.Ordinal));

        // Another process creates the target without the heading: the file link is fixed, the anchor is now the problem.
        await File.WriteAllTextAsync(Path.Combine(folder, "docs", "guide.md"), "# Guide\n", Ct);
        WaitUntil(
            () => RowNames(panel) is [var only] && only == "index.md, docs, line 3: Missing anchor: No heading or id \"setup\" in docs/guide.md.",
            () => $"only the anchor must be listed, not [{string.Join("; ", RowNames(panel))}]");

        // The Backlinks tab is a tab item; with no file open it says how to use it.
        FolioApp.Find(panel, "BacklinksTab").AsTabItem().Select();
        FolioApp.WaitForElement(panel, "BacklinksSummary", e => e.Name == "Open a saved file to see which files in the folder link to it.");

        Assert.False(ForegroundWatcher.FolioIsForeground(), "a Folio window is the foreground window");
        Assert.Equal("# Index\n\nSee [the guide](guide.md) and [setup](guide.md#setup).\n", await File.ReadAllTextAsync(index, Ct));
    }

    private static string[] RowNames(AutomationElement panel) =>
        panel.FindFirstDescendant(cf => cf.ByAutomationId("ProblemsList"))?.FindAllChildren(cf => cf.ByAutomationId("LinkRow")).Select(r => r.Name).ToArray() ?? [];

    private static void WaitUntil(Func<bool> condition, Func<string> failure)
    {
        if (!Retry.WhileFalse(condition, FolioApp.Timeout, Poll).Success)
        {
            throw new TimeoutException(failure());
        }
    }
}
