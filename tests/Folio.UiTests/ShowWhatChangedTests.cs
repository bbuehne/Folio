using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// Show What Changed and the History panel's Compare with current in the real Folio.exe (folio-d64.5, ADR 0868): before any outside
/// write the status bar says there is nothing to show; after one the command opens the comparison with the buffer, which the History
/// panel counts; closing the panel ends it; and the file is never written. Driven through UI Automation patterns only (ADR 0072) in
/// no-activate mode (ADR 0114). Putting a change back needs a key or a click inside the page, which the page's Playwright tests cover.
/// </summary>
public class ShowWhatChangedTests
{
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_command_says_when_there_is_nothing_to_show_and_compares_after_an_outside_write()
    {
        using var workspace = new TestWorkspace();
        string file = Path.Combine(workspace.Root, "notes.md");
        await File.WriteAllTextAsync(file, "one\n\ntwo\n\nthree\n", Ct);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "notes.md");
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 3 words");

        FolioApp.InvokeMenu(window, "Menu_Changes", "view.showWhatChanged");
        FolioApp.WaitForStatus(window, "StatusWhatChanged", e => e.Name == "No change from outside Folio is in this file's history yet.");

        const string rewritten = "one more\n\ntwo\n\nthree more\n";
        await File.WriteAllTextAsync(file, rewritten, Ct);
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 5 words");
        FolioApp.InvokeMenu(window, "Menu_View", "view.history");
        AutomationElement panel = WaitForPanel(window);
        Assert.True(Retry.WhileFalse(() => Rows(panel).Length == 2, FolioApp.Timeout, Poll).Success, "the outside write must be listed");

        FolioApp.InvokeMenu(window, "Menu_Changes", "view.showWhatChanged");
        FolioApp.WaitForElement(panel, "HistoryViewStatus", e => e.Name.StartsWith("Comparing with your text: 2 changes", StringComparison.Ordinal));

        // The same view from the panel: the version at open against the buffer.
        Rows(panel)[1].AsListBoxItem().Select();
        FolioApp.WaitForElement(panel, "HistoryViewStatus", e => e.Name.StartsWith("Showing a version", StringComparison.Ordinal));
        FolioApp.Find(panel, "HistoryCompareCurrent").AsButton().Invoke();
        FolioApp.WaitForElement(panel, "HistoryViewStatus", e => e.Name.StartsWith("Comparing with your text: 2 changes", StringComparison.Ordinal));

        Assert.Equal(rewritten, await File.ReadAllTextAsync(file, Ct));
    }

    private static AutomationElement[] Rows(AutomationElement panel) =>
        panel.FindFirstDescendant(cf => cf.ByAutomationId("HistoryList"))?.FindAllChildren(cf => cf.ByAutomationId("HistoryItem")) ?? [];

    /// <summary>The History panel: tab content is exposed as children of the tab item (children-only search, folio-72m.35).</summary>
    private static AutomationElement WaitForPanel(Window window) =>
        Retry.WhileNull(
            () => FolioApp.Tabs(window).Where(t => t.Name == "notes.md")
                .Select(t => t.FindAllChildren(cf => cf.ByAutomationId("HistoryPanel")).FirstOrDefault(p => !p.IsOffscreen))
                .FirstOrDefault(p => p is not null),
            FolioApp.Timeout,
            Poll).Result ?? throw new TimeoutException("The History panel did not appear.");
}
