using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// Local history in the real Folio.exe (folio-d64.1.4, ADR 0833 panel addendum): another process (this test, writing to a
/// file in its private folder) rewrites an open file twice; View, Local History lists both writes and the version at open;
/// selecting the two compares them in the page; Restore puts the opened version back as an unsaved change and the file on
/// disk is not touched. Driven through UI Automation patterns only (ADR 0072) in no-activate mode (ADR 0114); waits poll a
/// condition, no fixed sleeps.
/// </summary>
public class HistoryPanelUiTests
{
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_agent_writes_are_listed_compared_and_the_opened_version_restored_as_an_unsaved_change()
    {
        using var workspace = new TestWorkspace();
        string file = Path.Combine(workspace.Root, "notes.md");
        await File.WriteAllTextAsync(file, "first\n", Ct);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "notes.md");
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 1 word");

        // Two writes by another program; the clean tab reloads after each (auto reload is on by default).
        await File.WriteAllTextAsync(file, "second version\n", Ct);
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 2 words");
        await File.WriteAllTextAsync(file, "third version here\n", Ct);
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 3 words");

        FolioApp.InvokeMenu(window, "Menu_View", "view.history");
        AutomationElement panel = WaitForPanel(window);
        AutomationElement[] rows = WaitForRows(panel, 3);
        Assert.StartsWith("Changed outside Folio, ", rows[0].Name, StringComparison.Ordinal);
        Assert.StartsWith("Changed outside Folio, ", rows[1].Name, StringComparison.Ordinal);
        Assert.StartsWith("Opened, ", rows[2].Name, StringComparison.Ordinal);

        // The two agent writes: the page compares them, read-only.
        rows[0].AsListBoxItem().Select();
        rows[1].AsListBoxItem().AddToSelection();
        WaitForViewStatus(workspace, panel, "Comparing");

        // The version at open: shown, then restored into the tab as an unsaved change.
        WaitForRows(panel, 3)[2].AsListBoxItem().Select();
        WaitForViewStatus(workspace, panel, "Showing a version");
        AutomationElement restore = FolioApp.Find(panel, "HistoryRestore");
        Assert.True(Retry.WhileFalse(() => restore.IsEnabled, FolioApp.Timeout, Poll).Success, "Restore must be enabled for a selected version");
        restore.AsButton().Invoke();

        FolioApp.WaitForElement(panel, "HistoryStatus", e => e.Name.StartsWith("Restored the version from ", StringComparison.Ordinal));
        FolioApp.WaitForStatus(window, "StatusWordCount", e => e.Name == "Word count: 1 word");
        Assert.True(
            Retry.WhileFalse(() => FolioApp.HasVisibleChild(FolioApp.WaitForTabs(window, "notes.md")[0], "DirtyMarker"), FolioApp.Timeout, Poll).Success,
            "the restored tab must be unsaved");
        Assert.Equal("third version here\n", await File.ReadAllTextAsync(file, Ct)); // nothing was written
    }

    /// <summary>
    /// Waits for the panel's view status (what the page shows) to start with <paramref name="prefix"/>. On a timeout the failure says
    /// what the panel and the page reported, so a recurrence on CI is explainable: how many rows UI Automation sees selected, the
    /// panel's status line, and the app log's history lines (the page's history.state events and open answers).
    /// </summary>
    private static void WaitForViewStatus(TestWorkspace workspace, AutomationElement panel, string prefix)
    {
        try
        {
            FolioApp.WaitForElement(panel, "HistoryViewStatus", e => e.Name.StartsWith(prefix, StringComparison.Ordinal));
        }
        catch (TimeoutException ex)
        {
            throw new TimeoutException($"No view status starting with '{prefix}'. {Diagnostics(workspace, panel)}", ex);
        }
    }

    private static string Diagnostics(TestWorkspace workspace, AutomationElement panel)
    {
        var text = new System.Text.StringBuilder();
        try
        {
            AutomationElement[] rows = FolioApp.Find(panel, "HistoryList").FindAllChildren(cf => cf.ByAutomationId("HistoryItem"));
            text.Append($"Rows {rows.Length}, selected {rows.Count(r => r.Patterns.SelectionItem.PatternOrDefault?.IsSelected.ValueOrDefault == true)}. ");
            foreach (string id in new[] { "HistoryViewStatus", "HistoryStatus", "HistoryNote" })
            {
                AutomationElement? element = panel.FindFirstDescendant(cf => cf.ByAutomationId(id));
                text.Append($"{id}: '{element?.Name ?? "(not shown)"}'. ");
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            text.Append("Reading the panel failed: " + e.Message + ". ");
        }

        try
        {
            foreach (string log in Directory.EnumerateFiles(workspace.DataDir, "*.log", SearchOption.AllDirectories))
            {
                using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                string[] lines = [.. reader.ReadToEnd().Split('\n').Where(l => l.Contains("History", StringComparison.Ordinal) || l.Contains("history", StringComparison.Ordinal))];
                text.Append($"{Path.GetFileName(log)}: {string.Join(" | ", lines.TakeLast(20).Select(l => l.Trim()))}. ");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            text.Append("Reading the log failed: " + e.Message);
        }

        return text.ToString();
    }

    /// <summary>The History panel: tab content is exposed as children of the tab item (children-only search, folio-72m.35).</summary>
    private static AutomationElement WaitForPanel(Window window) =>
        Retry.WhileNull(
            () => FolioApp.Tabs(window).Where(t => t.Name == "notes.md")
                .Select(t => t.FindAllChildren(cf => cf.ByAutomationId("HistoryPanel")).FirstOrDefault(p => !p.IsOffscreen))
                .FirstOrDefault(p => p is not null),
            FolioApp.Timeout,
            Poll).Result ?? throw new TimeoutException("The History panel did not appear.");

    /// <summary>The panel's version rows once there are <paramref name="count"/> (the recorder writes off the UI thread).</summary>
    private static AutomationElement[] WaitForRows(AutomationElement panel, int count)
    {
        AutomationElement[]? rows = Retry.WhileNull(
            () =>
            {
                // The list can be absent for a moment while the panel builds it; Find would throw and end the retry at once.
                AutomationElement? list = panel.FindFirstDescendant(cf => cf.ByAutomationId("HistoryList"));
                AutomationElement[] found = list?.FindAllChildren(cf => cf.ByAutomationId("HistoryItem")) ?? [];
                return found.Length >= count ? found : null;
            },
            FolioApp.Timeout,
            Poll).Result;
        return rows ?? throw new TimeoutException($"The History panel did not list {count} versions.");
    }
}
