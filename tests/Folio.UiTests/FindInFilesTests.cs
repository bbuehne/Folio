using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// FlaUI smoke test of Find in Files (SPEC 5.7, folio-y2u.6): the command (whose window key binding is Ctrl+Shift+F) opens the
/// panel in place of the folder tree, typing a query searches the workspace, results are grouped by file with counts, and
/// invoking a match opens the file with the whole match selected in the editor (folio-y2u.11). Driven only through UI Automation patterns in
/// no-activate mode (ADR 0072, 0114): the real Ctrl+Shift+F key is not sent (it would need the foreground); the menu item's
/// accelerator is the same registry gesture the window binds.
/// </summary>
public class FindInFilesTests
{
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Find_in_Files_searches_the_folder_lists_results_by_file_and_opens_a_match_at_its_line()
    {
        using var workspace = new TestWorkspace();
        string folder = Path.Combine(workspace.Root, "project");
        Directory.CreateDirectory(Path.Combine(folder, "docs"));
        await File.WriteAllTextAsync(Path.Combine(folder, "a.md"), "# A\n\nfirst line\n  the needle is here\n", Ct);
        await File.WriteAllTextAsync(Path.Combine(folder, "docs", "b.md"), "needle\nneedle again\n", Ct);
        await File.WriteAllTextAsync(Path.Combine(folder, "c.md"), "nothing to see\n", Ct);

        using FolioApp app = FolioApp.Launch(workspace.Args(folder));
        Window window = app.WaitForWindow();
        FolioApp.WaitForRegion(window, "WorkspaceSidebar");

        // The menu item shows the window's shortcut; invoking it opens the panel, which takes the tree's place.
        MenuItem file = FolioApp.TopMenu(window, "Menu_Edit"); // the Edit menu since folio-6ov (ADR 0824)
        file.Expand();
        AutomationElement item = Retry.WhileNull(() => file.FindFirstDescendant(cf => cf.ByAutomationId("search.findInFiles")), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("No Find in Files menu item.");
        Assert.Equal("Ctrl+Shift+F", item.Properties.AcceleratorKey.ValueOrDefault);
        item.AsMenuItem().Invoke();
        AutomationElement panel = FolioApp.WaitForRegion(window, "FindInFilesPanel"); // holds no WebView2
        WaitUntil(() => FolioApp.TryRegion(window, "WorkspaceSidebar") is null or { IsOffscreen: true },
            () => $"the folder tree should give the left pane to the panel (offscreen: {FolioApp.TryRegion(window, "WorkspaceSidebar")?.IsOffscreen})");

        FolioApp.Find(panel, "FindQuery").Patterns.Value.Pattern.SetValue("needle");
        FolioApp.WaitForElement(panel, "FindStatus", e => e.Name == "3 matches in 2 files.");

        AutomationElement results = FolioApp.Find(panel, "FindResults");
        WaitUntil(
            () => FileRows(results).Select(r => r.Name).SequenceEqual(["a.md, 1 match", "docs/b.md, 2 matches"]),
            () => $"the results should list a.md then docs/b.md, not [{string.Join(", ", FileRows(results).Select(r => r.Name))}]");

        // The match row under a.md: invoking it opens a.md with the caret on the match (line 4, column 7).
        AutomationElement aRow = FileRows(results)[0];
        AutomationElement match = Retry.WhileNull(
            () => aRow.FindAllChildren(cf => cf.ByControlType(ControlType.TreeItem)).FirstOrDefault(),
            FolioApp.Timeout,
            Poll).Result ?? throw new TimeoutException("The a.md result row has no match row.");
        Assert.Equal("Line 4: the needle is here", match.Name);
        match.Patterns.Invoke.Pattern.Invoke();

        FolioApp.WaitForTabs(window, "a.md");
        // The whole match is selected (folio-y2u.11, ADR 0532): the selection runs from column 7 to 13 with the caret at its end.
        FolioApp.WaitForStatus(window, "StatusPosition", e => e.Name == "Ln 4, Col 13");

        // The selection is exactly the match: Find in Files seeds its query with the editor's one-line selection (ADR 0504), so
        // with another query typed, opening the panel again from the menu puts "needle" back.
        AutomationElement query = FolioApp.Find(panel, "FindQuery");
        query.Patterns.Value.Pattern.SetValue("something else");
        WaitUntil(() => query.Patterns.Value.Pattern.Value.Value == "something else", () => "the query should change");
        file = FolioApp.TopMenu(window, "Menu_Edit");
        file.Expand();
        Retry.WhileNull(() => file.FindFirstDescendant(cf => cf.ByAutomationId("search.findInFiles")), FolioApp.Timeout, Poll).Result!
            .AsMenuItem().Invoke();
        WaitUntil(
            () => query.Patterns.Value.Pattern.Value.Value == "needle",
            () => $"the query should be seeded with the selected match, not '{query.Patterns.Value.Pattern.Value.Value}'");

        // The panel's close button gives the left pane back to the tree.
        FolioApp.Find(panel, "FindClose").AsButton().Invoke();
        FolioApp.WaitForRegion(window, "WorkspaceSidebar");
    }

    /// <summary>
    /// Replace in Files (folio-5al, ADR 0825): Edit > Replace in Files (Ctrl+Shift+H) opens the panel with the Replace box;
    /// Replace... shows the preview with nothing written; an unticked replacement stays as it was; Replace writes the ticked ones
    /// and the summary is announced; Undo Replace in Files restores the file byte for byte.
    /// </summary>
    [Fact]
    public async Task Replace_in_Files_previews_writes_only_the_ticked_replacements_and_undoes_them()
    {
        using var workspace = new TestWorkspace();
        string folder = Path.Combine(workspace.Root, "project");
        Directory.CreateDirectory(folder);
        string a = Path.Combine(folder, "a.md");
        byte[] original = "fox one\r\nfox two\n"u8.ToArray();
        await File.WriteAllBytesAsync(a, original, Ct);

        using FolioApp app = FolioApp.Launch(workspace.Args(folder));
        Window window = app.WaitForWindow();
        FolioApp.WaitForRegion(window, "WorkspaceSidebar");

        MenuItem edit = FolioApp.TopMenu(window, "Menu_Edit");
        edit.Expand();
        AutomationElement item = Retry.WhileNull(() => edit.FindFirstDescendant(cf => cf.ByAutomationId("search.replaceInFiles")), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("No Replace in Files menu item.");
        Assert.Equal("Ctrl+Shift+H", item.Properties.AcceleratorKey.ValueOrDefault);
        item.AsMenuItem().Invoke();
        AutomationElement panel = FolioApp.WaitForRegion(window, "FindInFilesPanel");

        FolioApp.Find(panel, "FindQuery").Patterns.Value.Pattern.SetValue("fox");
        FolioApp.WaitForElement(panel, "FindStatus", e => e.Name == "2 matches in 1 file.");
        FolioApp.Find(panel, "FindReplace").Patterns.Value.Pattern.SetValue("cat");
        FolioApp.Find(panel, "FindPreviewReplace").AsButton().Invoke();
        FolioApp.WaitForElement(panel, "ReplaceTotals", e => e.Name == "2 replacements in 1 file");
        Assert.Equal(original, await File.ReadAllBytesAsync(a, Ct)); // the preview writes nothing

        AutomationElement second = Retry.WhileNull(
            () => panel.FindAllDescendants(cf => cf.ByAutomationId("ReplaceMatchCheck")).FirstOrDefault(e => e.Name.StartsWith("a.md, line 2:", StringComparison.Ordinal)),
            FolioApp.Timeout,
            Poll).Result ?? throw new TimeoutException("No check box for the replacement on line 2.");
        Assert.Equal("a.md, line 2: fox two becomes cat two", second.Name);
        second.Patterns.Toggle.Pattern.Toggle();
        FolioApp.WaitForElement(panel, "ReplaceTotals", e => e.Name == "1 replacement in 1 file");

        FolioApp.Find(panel, "ReplaceApply").AsButton().Invoke();
        AutomationElement summary = FolioApp.WaitForElement(panel, "ReplaceSummaryText", e => e.Name.StartsWith("Replaced 1 match in 1 file", StringComparison.Ordinal));
        Assert.Equal(LiveSetting.Assertive, summary.Properties.LiveSetting.ValueOrDefault);
        Assert.Equal("cat one\r\nfox two\n"u8.ToArray(), await File.ReadAllBytesAsync(a, Ct));

        FolioApp.Find(panel, "ReplaceUndo").AsButton().Invoke();
        FolioApp.WaitForElement(panel, "ReplaceSummaryText", e => e.Name.StartsWith("Undo Replace in Files restored 1 file", StringComparison.Ordinal));
        Assert.Equal(original, await File.ReadAllBytesAsync(a, Ct));

        FolioApp.Find(panel, "ReplaceDone").AsButton().Invoke();
        FolioApp.WaitForElement(panel, "FindResults", e => !e.IsOffscreen);
    }

    private static AutomationElement[] FileRows(AutomationElement tree) =>
        tree.FindAllChildren(cf => cf.ByControlType(ControlType.TreeItem));

    private static void WaitUntil(Func<bool> condition, Func<string> failure)
    {
        if (!Retry.WhileFalse(condition, FolioApp.Timeout, Poll).Result)
        {
            Assert.Fail(failure());
        }
    }
}
