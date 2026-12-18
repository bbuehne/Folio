using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// Moving tabs between windows on the real Folio.exe (folio-72m.10, ADR 0140): "Move Tab to New Window" and "Merge All
/// Windows" through the menu (UI Automation Invoke; no real input, ADR 0072). Dragging itself needs real mouse input
/// and is tested in-process (Folio.App.Wpf.Tests TabDragTests); a drag ends in the same view-model calls as these
/// commands.
/// </summary>
public class TabMoveTests
{
    [Fact]
    public void Move_tab_to_new_window_opens_a_second_window_and_merge_all_brings_every_tab_back_with_files_untouched()
    {
        using var workspace = new TestWorkspace();
        string a = workspace.CopyFixture("markdown", "alerts.md");
        string b = workspace.CopyFixture("data", "sample.json");
        byte[] aBytes = File.ReadAllBytes(a), bBytes = File.ReadAllBytes(b);
        using FolioApp app = FolioApp.Launch(workspace.Args(a, b));
        Window first = app.WaitForWindow();
        FolioApp.WaitForTabs(first, "alerts.md", "sample.json"); // sample.json is active

        FolioApp.InvokeMenu(first, "Menu_Window", "tab.moveToNewWindow");

        Window[] windows = WaitForMainWindows(app, 2);
        Window second = windows.Single(w => !w.Properties.NativeWindowHandle.Value.Equals(first.Properties.NativeWindowHandle.Value));
        FolioApp.WaitForTabs(first, "alerts.md");
        AutomationElement moved = Assert.Single(FolioApp.WaitForTabs(second, "sample.json"));
        Assert.StartsWith(b + ". ", moved.HelpText, StringComparison.Ordinal); // path, then the watch mode (ADR 0838)
        Assert.True(Retry.WhileFalse(() => second.Title == "sample.json - Folio", FolioApp.Timeout).Result, second.Title);
        FolioApp.WaitForStatus(second, "StatusLanguage", e => e.Name == "Language: JSON");
        Assert.NotNull(FolioApp.TryEditorHost(second));

        // With one tab left, moving it to a new window would only swap windows: the command is disabled.
        MenuItem windowMenu = FolioApp.TopMenu(first, "Menu_Window");
        windowMenu.Expand();
        Assert.False(FolioApp.WaitForElement(windowMenu, "tab.moveToNewWindow").IsEnabled);
        windowMenu.Collapse();

        // Merge into the most recent window (the new one): its own tab first, then the others.
        FolioApp.InvokeMenu(second, "Menu_Window", "window.mergeAll");
        Window merged = Assert.Single(WaitForMainWindows(app, 1));
        FolioApp.WaitForTabs(merged, "sample.json", "alerts.md");
        Assert.True(Retry.WhileFalse(() => merged.Title == "sample.json - Folio", FolioApp.Timeout).Result, merged.Title);

        Assert.Equal(aBytes, File.ReadAllBytes(a));
        Assert.Equal(bBytes, File.ReadAllBytes(b));
        Assert.False(app.Application.HasExited);
    }

    [Fact]
    public void A_waiting_launch_keeps_waiting_while_its_tab_moves_to_a_new_window_and_exits_0_when_it_closes_there()
    {
        using var workspace = new TestWorkspace();
        string first = workspace.CopyFixture("markdown", "alerts.md");
        string waited = workspace.CopyFixture("data", "sample.json");
        using FolioApp app = FolioApp.Launch(workspace.Args(first));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "alerts.md");

        using Process client = FolioApp.StartProcess(workspace.Args("--wait", waited));
        try
        {
            FolioApp.WaitForTabs(window, "alerts.md", "sample.json"); // the waited tab is active
            FolioApp.InvokeMenu(window, "Menu_Window", "tab.moveToNewWindow");
            Window second = WaitForMainWindows(app, 2).Single(w => w.Properties.NativeWindowHandle.Value != window.Properties.NativeWindowHandle.Value);
            AutomationElement tab = Assert.Single(FolioApp.WaitForTabs(second, "sample.json"));
            FolioApp.WaitForTabs(window, "alerts.md");
            Assert.False(client.WaitForExit(500), "--wait must keep waiting: the tab moved, it did not close");

            FolioApp.FindChild(tab, "CloseTabButton").AsButton().Invoke();

            Assert.True(client.WaitForExit(FolioApp.Timeout), "--wait client did not exit after its moved tab closed");
            Assert.Equal(0, client.ExitCode);
        }
        finally
        {
            if (!client.HasExited)
            {
                client.Kill();
            }
        }
    }

    private static Window[] WaitForMainWindows(FolioApp app, int count)
    {
        Window[] windows = [];
        bool ok = Retry.WhileFalse(
            () =>
            {
                windows = [.. app.Application.GetAllTopLevelWindows(app.Automation).Where(w => w.AutomationId == "MainWindow")];
                return windows.Length == count;
            },
            FolioApp.Timeout,
            TimeSpan.FromMilliseconds(100)).Result;
        return ok ? windows : throw new TimeoutException($"Expected {count} Folio windows, saw {windows.Length}.");
    }
}
