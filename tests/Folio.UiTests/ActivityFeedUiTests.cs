using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The Activity panel and follow mode in the real Folio.exe (folio-d64.3.3, ADR 0835): a folder is open; another process (this test)
/// writes three files into it; View, Activity lists them newest first; Open puts one in a tab; with Follow on, a write to a file that
/// is not open opens it in a new tab and selects it, and a write to an open file selects its tab, all while the foreground window is
/// not Folio (the assembly's ForegroundGuard also fails any test during which a Folio window takes the foreground). Driven through UI
/// Automation patterns only (ADR 0072) in no-activate mode (ADR 0114); waits poll a condition, no fixed sleeps.
/// </summary>
public class ActivityFeedUiTests
{
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Three_outside_writes_are_listed_newest_first_Open_works_and_Follow_shows_the_written_file_without_taking_the_foreground()
    {
        using var workspace = new TestWorkspace();
        string folder = Path.Combine(workspace.Root, "project");
        Directory.CreateDirectory(folder);
        string existing = Path.Combine(folder, "existing.md");
        await File.WriteAllTextAsync(existing, "# Existing\n", Ct);

        using FolioApp app = FolioApp.Launch(workspace.Args(folder));
        Window window = app.WaitForWindow();
        FolioApp.WaitForRegion(window, "WorkspaceSidebar");

        FolioApp.InvokeMenu(window, "Menu_View", "view.activity");
        AutomationElement panel = FolioApp.WaitForRegion(window, "ActivityPanel");
        Assert.Equal("Activity", panel.Name);
        Assert.Equal("No file in this folder has changed since it was opened.", FolioApp.WaitForElement(panel, "ActivityEmpty").Name);

        // Another process writes three files, one after the other; each is listed on top when its row appears.
        string[] written = ["one.md", "two.md", "three.md"];
        for (int i = 0; i < written.Length; i++)
        {
            await File.WriteAllTextAsync(Path.Combine(folder, written[i]), $"# {written[i]}\n", Ct);
            string[] expected = [.. written.Take(i + 1).Reverse()];
            WaitUntil(() => RowNames(panel).SequenceEqual(expected), () => $"the feed must list [{string.Join(", ", expected)}], not [{string.Join(", ", RowNames(panel))}]");
        }

        AutomationElement[] rows = Rows(panel);
        Assert.StartsWith("three.md, folder root, Created", rows[0].Name, StringComparison.Ordinal);
        Assert.StartsWith("Not open", FolioApp.Find(rows[0], "ActivityNote").Name, StringComparison.Ordinal); // the unopened-file note

        // Open (the row's button, as a screen reader invokes it): the file opens in a tab and the row says it is open.
        FolioApp.Find(rows[1], "ActivityOpen").AsButton().Invoke();
        FolioApp.WaitForTabs(window, "two.md");
        // The name says the file is open, then the tab's watch mode (ADR 0838: the row shows it; new tabs start Live).
        WaitUntil(() => Rows(panel).FirstOrDefault(r => r.Name.StartsWith("two.md", StringComparison.Ordinal)) is { } r
                && r.Name.EndsWith(", open in a tab, Live: changes on disk show automatically", StringComparison.Ordinal),
            () => "the row of an open file must say so, with the tab's watch mode");
        Assert.Equal("Go to tab two.md", FolioApp.Find(Rows(panel)[1], "ActivityOpen").Name);

        // Follow on: a write to a file that is not open opens it in a new tab and selects it.
        FolioApp.Find(panel, "ActivityFollow").AsCheckBox().IsChecked = true;
        string four = Path.Combine(folder, "four.md");
        await File.WriteAllTextAsync(four, "# Four\n", Ct);
        FolioApp.WaitForTabs(window, "two.md", "four.md");
        WaitUntil(() => SelectedTab(window) == "four.md", () => $"follow must select the new tab four.md, not '{SelectedTab(window)}'");
        FolioApp.WaitForElement(panel, "ActivityFollowStatus", e => e.Name == "Following: opened four.md");

        // A write to a file that is open selects its tab (after the rate limit and the hold after the last switch).
        await File.WriteAllTextAsync(Path.Combine(folder, "two.md"), "# two.md rewritten by the agent\n", Ct);
        WaitUntil(() => SelectedTab(window) == "two.md", () => $"follow must select two.md, not '{SelectedTab(window)}'");

        // Follow off: the next write is listed and nothing switches.
        FolioApp.Find(panel, "ActivityFollow").AsCheckBox().IsChecked = false;
        await File.WriteAllTextAsync(Path.Combine(folder, "five.md"), "# Five\n", Ct);
        WaitUntil(() => RowNames(panel).FirstOrDefault() == "five.md", () => "the write must be listed");
        Assert.Equal(["two.md", "four.md"], FolioApp.Tabs(window).Select(t => t.Name).ToArray());
        Assert.Equal("two.md", SelectedTab(window));

        // No Folio window is the foreground window (the guard also checks the whole run), and Folio never rewrote a file.
        Assert.False(ForegroundWatcher.FolioIsForeground(), "a Folio window is the foreground window");
        Assert.Equal("# Existing\n", await File.ReadAllTextAsync(existing, Ct));
        Assert.Equal("# Four\n", await File.ReadAllTextAsync(four, Ct));
    }

    private static AutomationElement[] Rows(AutomationElement panel) =>
        panel.FindFirstDescendant(cf => cf.ByAutomationId("ActivityList"))?.FindAllChildren(cf => cf.ByAutomationId("ActivityItem")) ?? [];

    private static string[] RowNames(AutomationElement panel) =>
        [.. Rows(panel).Select(r => r.Name.Split(',')[0])];

    private static string SelectedTab(Window window) =>
        FolioApp.Tabs(window).FirstOrDefault(t => t.Patterns.SelectionItem.PatternOrDefault?.IsSelected.ValueOrDefault == true)?.Name ?? string.Empty;

    private static void WaitUntil(Func<bool> condition, Func<string> failure)
    {
        if (!Retry.WhileFalse(condition, FolioApp.Timeout, Poll).Success)
        {
            throw new TimeoutException(failure());
        }
    }
}
