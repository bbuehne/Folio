using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The Keyboard page of the settings window against the real Folio.exe (folio-cb6, ADR 0866). UI Automation patterns only, no real
/// keys: recording a key is tested in Folio.App.Wpf.Tests (ShortcutWindowTests).
/// </summary>
public class ShortcutSettingsTests
{
    [Fact]
    public void A_shortcut_removed_or_changed_in_the_file_reaches_the_open_window_and_the_file()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "alerts.md");
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window main = app.WaitForWindow();
        string Shown() => FolioApp.FindChild(FolioApp.WaitForRegion(main, "ViewToolbar"), "Toolbar_view.raw").Properties.AcceleratorKey.ValueOrDefault ?? string.Empty;
        JsonNode? Saved() => PolledFile.ReadJson(workspace.SettingsFile)?["keyboard"]?["shortcuts"];
        static void Until(Func<bool> condition, string message) => Assert.True(Retry.WhileFalse(condition, FolioApp.Timeout).Result, message);
        Assert.Equal("Ctrl+1", Shown());

        Window settings = SettingsWindowTests.OpenSettings(app, main);
        SettingsWindowTests.ShowPage(settings, "keyboard", "Keyboard");
        FolioApp.Find(settings, "Shortcuts_Search").Patterns.Value.Pattern.SetValue("Ctrl+1");
        AutomationElement row = FolioApp.WaitForElement(settings, "Shortcut_view.raw");
        Assert.Contains("Ctrl+1", row.Name, StringComparison.Ordinal);
        row.Patterns.SelectionItem.Pattern.Select();
        FolioApp.Find(settings, "Shortcuts_Remove").Patterns.Invoke.Pattern.Invoke();

        Until(() => (string?)Saved()?["view.raw"] == "none", "The removed shortcut was not saved.");
        Until(() => Shown().Length == 0, "The button still names the removed shortcut.");

        workspace.WriteSettings("""{ "keyboard": { "shortcuts": { "view.raw": "Ctrl+Alt+9", "future.command": "Ctrl+J" } } }""");
        Until(() => Shown() == "Ctrl+Alt+9", "The window did not follow the edited file.");

        FolioApp.Find(settings, "Shortcuts_Search").Patterns.Value.Pattern.SetValue("raw view");
        FolioApp.WaitForElement(settings, "Shortcut_view.raw", e => e.Name.Contains("Ctrl+Alt+9", StringComparison.Ordinal)).Patterns.SelectionItem.Pattern.Select();
        FolioApp.Find(settings, "Shortcuts_Change").Patterns.Invoke.Pattern.Invoke();
        FolioApp.WaitForElement(settings, "Shortcuts_Cancel").Patterns.Invoke.Pattern.Invoke();
        FolioApp.WaitForElement(settings, "Shortcuts_Reset").Patterns.Invoke.Pattern.Invoke();
        Until(() => Shown() == "Ctrl+1", "The default did not come back.");
        Until(() => Saved() is JsonObject { Count: 1 } left && (string?)left["future.command"] == "Ctrl+J", "Reset did not leave the unknown command's entry alone in the file.");
    }
}
