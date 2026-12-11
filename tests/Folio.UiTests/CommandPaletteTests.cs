using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The command palette against the real Folio.exe (folio-72m.15, ADR 0165). Everything goes through UI Automation
/// patterns (Invoke, Value, SelectionItem), never real keyboard or mouse input, and the app runs in no-activate mode
/// (FolioApp.Launch), so a run does not take the keyboard from the person at the machine (ADR 0072, 0114).
/// Escape, arrows and the Enter key path are covered by the view model tests and are not sent as real keys here.
/// </summary>
public class CommandPaletteTests
{
    private static AutomationElement? FindPalette(Window main, TimeSpan timeout) =>
        Retry.WhileNull(
            () => main.ModalWindows.FirstOrDefault(w => w.AutomationId == "CommandPalette")
                ?? main.FindAllChildren(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Window))
                    .FirstOrDefault(w => w.AutomationId == "CommandPalette"),
            timeout,
            TimeSpan.FromMilliseconds(100)).Result;

    private static AutomationElement OpenPalette(Window main)
    {
        FolioApp.InvokeMenu(main, "Menu_View", "app.commandPalette");
        return FindPalette(main, FolioApp.Timeout) ?? throw new TimeoutException("The command palette did not appear.");
    }

    private static void SetQuery(AutomationElement palette, string text) =>
        FolioApp.Find(palette, "PaletteQuery").Patterns.Value.Pattern.SetValue(text);

    [Fact]
    public void The_palette_lists_commands_with_shortcuts_filters_runs_the_selected_command_and_closes()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "alerts.md");
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window main = app.WaitForWindow();
        FolioApp.WaitForTabs(main, "alerts.md");
        // Any mode but Split, so running "split view" below shows; the default view.defaultMode is rendered (ADR 0733).
        FolioApp.WaitForStatus(main, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement palette = OpenPalette(main);

        // Every command is listed, with its shortcut in the accessible name; the palette's own command shows Ctrl+Shift+P.
        AutomationElement paletteRow = FolioApp.WaitForElement(palette, "Palette_app.commandPalette");
        Assert.Contains("Ctrl+Shift+P", paletteRow.Name, StringComparison.Ordinal);
        Assert.Contains("Ctrl+Shift+S", FolioApp.Find(palette, "Palette_file.saveAs").Name, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(FolioApp.Find(palette, "PaletteQuery").Name));
        Assert.False(string.IsNullOrWhiteSpace(FolioApp.Find(palette, "PaletteRun").Name));

        // Filtering narrows the list.
        SetQuery(palette, "split view");
        FolioApp.WaitForElement(palette, "Palette_view.split");
        Assert.True(
            Retry.WhileFalse(() => palette.FindFirstDescendant(cf => cf.ByAutomationId("Palette_file.saveAs")) is null, FolioApp.Timeout).Result,
            "Save As should be filtered out of 'split view'.");

        // Run the selected command: the effect shows in the status bar, and the palette closes.
        FolioApp.Find(palette, "PaletteRun").AsButton().Invoke();
        FolioApp.WaitForStatus(main, "StatusViewMode", e => e.Name == "View mode: Split");
        Assert.True(
            Retry.WhileFalse(() => FindPalette(main, TimeSpan.Zero) is null, FolioApp.Timeout).Result,
            "The palette should close after running a command.");
    }

    [Fact]
    public void A_disabled_command_is_shown_as_disabled_and_does_not_run_or_close_the_palette()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "alerts.md");
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window main = app.WaitForWindow();
        FolioApp.WaitForTabs(main, "alerts.md");
        AutomationElement palette = OpenPalette(main);

        // With one tab there is no next tab: Next Tab is listed, marked unavailable, and the Run button refuses it.
        SetQuery(palette, "tab.next");
        AutomationElement save = FolioApp.WaitForElement(palette, "Palette_tab.next");
        Assert.False(save.IsEnabled);
        Assert.EndsWith("unavailable", save.Name, StringComparison.Ordinal);

        FolioApp.Find(palette, "PaletteRun").AsButton().Invoke();

        // Still open, and says why.
        FolioApp.WaitForElement(palette, "PaletteStatus", e => e.Name.Contains("unavailable", StringComparison.Ordinal));
        Assert.NotNull(FindPalette(main, TimeSpan.Zero));
    }

    [Fact]
    public void A_query_that_matches_nothing_says_so_and_runs_nothing()
    {
        using var workspace = new TestWorkspace();
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window main = app.WaitForWindow();
        AutomationElement palette = OpenPalette(main);

        SetQuery(palette, "zzzzqqqq");

        FolioApp.WaitForElement(palette, "PaletteStatus", e => e.Name == "No matching commands");
        FolioApp.Find(palette, "PaletteRun").AsButton().Invoke();
        Assert.NotNull(FindPalette(main, TimeSpan.Zero));
        Assert.Empty(FolioApp.Tabs(main));
    }
}
