using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The settings window against the real Folio.exe (folio-72m.14, ADR 0161). Everything goes through UI Automation
/// patterns (Invoke, SelectionItem, Value), never real keyboard or mouse input, and the app runs in no-activate mode
/// (FolioApp.Launch), so a run does not take the keyboard from the person at the machine (ADR 0072, 0114).
/// </summary>
public class SettingsWindowTests
{
    internal static Window OpenSettings(FolioApp app, Window main)
    {
        FolioApp.InvokeMenu(main, "Menu_File", "app.settings");
        return FindSettingsWindow(app, main, FolioApp.Timeout) ?? throw new TimeoutException("The settings window did not appear.");
    }

    /// <summary>
    /// The settings window is owned by the main window, and UI Automation lists an owned window under its owner (like the
    /// shell dialogs), not always among the desktop's windows: look in both. Waits up to <paramref name="timeout"/>.
    /// </summary>
    private static Window? FindSettingsWindow(FolioApp app, Window main, TimeSpan timeout) =>
        Retry.WhileNull(
            () => main.ModalWindows.FirstOrDefault(w => w.AutomationId == "SettingsWindow")
                ?? main.FindAllChildren(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Window))
                    .FirstOrDefault(w => w.AutomationId == "SettingsWindow")?.AsWindow()
                ?? app.Application.GetAllTopLevelWindows(app.Automation).FirstOrDefault(w => w.AutomationId == "SettingsWindow"),
            timeout,
            TimeSpan.FromMilliseconds(100)).Result;

    private static string? ReadTheme(TestWorkspace workspace) =>
        File.Exists(workspace.SettingsFile) ? (string?)JsonNode.Parse(File.ReadAllText(workspace.SettingsFile))?["theme"] : null;

    private static void WaitForPaintedWindow(Window window, bool light)
    {
        double luminance = 0;
        bool painted = Retry.WhileFalse(
            () =>
            {
                luminance = ShellTests.MeanLuminance(WindowCapture.Capture(window, window));
                return light ? luminance > 0.7 : luminance < 0.3;
            },
            FolioApp.Timeout,
            TimeSpan.FromMilliseconds(200)).Result;
        Assert.True(painted, $"Settings window luminance {luminance:0.00} does not look {(light ? "light" : "dark")}.");
        SaveShotIfRequested(window, light ? "settings-light" : "settings-dark");
    }

    /// <summary>
    /// Folio.Snap cannot open the settings window (its automation channel only opens document windows), so when the
    /// environment variable FOLIO_SETTINGS_SHOTS names a folder, the theme test saves PrintWindow captures there for
    /// the milestone screenshots. Off unless asked for; nothing is written during a normal run.
    /// </summary>
    private static void SaveShotIfRequested(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("FOLIO_SETTINGS_SHOTS") is not { Length: > 0 } folder)
        {
            return;
        }

        Directory.CreateDirectory(folder);
        using System.Drawing.Bitmap shot = WindowCapture.Capture(window, window);
        shot.Save(Path.Combine(folder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
    }

    [Fact]
    public void Choosing_a_theme_in_the_settings_window_changes_the_app_live_and_is_saved_to_the_file()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "theme": "light", "futureKey": 7 }""");
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window main = app.WaitForWindow();
        ShellTests.WaitForTheme(main, "Light", light: true);

        Window settings = OpenSettings(app, main);
        WaitForPaintedWindow(settings, light: true);
        ComboBox theme = FolioApp.Find(settings, "Setting_Theme").AsComboBox();
        Assert.Equal("Light", theme.SelectedItem?.Text);

        theme.Select("Dark");

        ShellTests.WaitForTheme(main, "Dark", light: false);
        WaitForPaintedWindow(settings, light: false);
        Assert.True(Retry.WhileFalse(() => ReadTheme(workspace) == "dark", FolioApp.Timeout).Result, "settings.json never got theme dark");
        Assert.Equal(7, (int?)JsonNode.Parse(File.ReadAllText(workspace.SettingsFile))!["futureKey"]); // other keys survive

        theme.Select("Light");
        ShellTests.WaitForTheme(main, "Light", light: true);
        WaitForPaintedWindow(settings, light: true);
    }

    [Fact]
    public void The_settings_window_has_a_named_control_for_every_setting()
    {
        using var workspace = new TestWorkspace();
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window main = app.WaitForWindow();
        Window settings = OpenSettings(app, main);

        string[] ids =
        [
            "Setting_Theme", "Setting_AutoReload", "Setting_HotExit", "Setting_AutosaveMode", "Setting_AutosaveDelay",
            "Setting_WordWrap", "Setting_Minimap", "Setting_LineNumbers", "Setting_FontSize", "Setting_Zoom", "Setting_InterfaceScale", "Setting_FollowWindowsTextSize",
            "Setting_RemoteContent", "Setting_HtmlScripts", "Setting_LargeFileThreshold",
            "Setting_AssociateMarkdown", "Setting_AssociateHtml", "Setting_AssociationsHint",
            "Setting_FolioOnPath", "Setting_FolioOnPathHint",
            "Setting_ExplorerPreview", "Setting_ExplorerPreviewHint",
            "Settings_OpenFile", "Settings_Close", "Settings_FilePath",
        ];
        foreach (string id in ids)
        {
            AutomationElement element = FolioApp.Find(settings, id);
            Assert.False(string.IsNullOrWhiteSpace(element.Name), $"{id} has no accessible name");
        }

        // The reset button only exists while the file is unusable (collapsed elements are not in the UIA tree).
        Assert.Null(settings.FindFirstDescendant(cf => cf.ByAutomationId("Settings_ResetFile")));
        Assert.False(File.Exists(workspace.SettingsFile), "Opening the window must not create settings.json.");
    }

    [Fact]
    public void An_invalid_settings_file_shows_the_diagnostic_disables_the_controls_and_is_not_rewritten()
    {
        const string broken = "{ \"theme\": ";
        using var workspace = new TestWorkspace();
        workspace.WriteSettings(broken);
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window main = app.WaitForWindow();

        Window settings = OpenSettings(app, main);

        AutomationElement line = FolioApp.WaitForElement(settings, "Settings_DiagnosticLine");
        Assert.StartsWith("Error", line.Name, StringComparison.Ordinal);
        Assert.False(FolioApp.Find(settings, "Setting_Theme").IsEnabled);
        Assert.False(FolioApp.Find(settings, "Setting_FontSize").IsEnabled);
        AutomationElement reset = FolioApp.Find(settings, "Settings_ResetFile");
        Assert.False(reset.IsOffscreen);
        Assert.True(reset.IsEnabled);
        Assert.True(FolioApp.Find(settings, "Settings_OpenFile").IsEnabled);

        FolioApp.Find(settings, "Settings_Close").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(
            () => FindSettingsWindow(app, main, TimeSpan.Zero) is null,
            FolioApp.Timeout).Result);
        Assert.Equal(broken, File.ReadAllText(workspace.SettingsFile));
    }

    [Fact]
    public void Editing_settings_json_while_the_window_is_open_refreshes_the_controls()
    {
        using var workspace = new TestWorkspace();
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window main = app.WaitForWindow();
        Window settings = OpenSettings(app, main);
        AutomationElement fontSize = FolioApp.Find(settings, "Setting_FontSize");
        Assert.Equal("14", fontSize.Patterns.Value.Pattern.Value.Value);

        workspace.WriteSettings("""{ "editor": { "fontSize": 22 } }""");

        Assert.True(
            Retry.WhileFalse(() => FolioApp.Find(settings, "Setting_FontSize").Patterns.Value.Pattern.Value.Value == "22", FolioApp.Timeout).Result,
            "The font size box did not follow the edited file.");
    }

    [Fact]
    public void A_value_typed_into_a_field_is_validated_then_written()
    {
        using var workspace = new TestWorkspace();
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window main = app.WaitForWindow();
        Window settings = OpenSettings(app, main);
        AutomationElement fontSize = FolioApp.Find(settings, "Setting_FontSize");

        fontSize.Patterns.Value.Pattern.SetValue("99"); // out of range
        AutomationElement error = FolioApp.WaitForElement(settings, "Setting_FontSize_Error");
        Assert.Contains("Font size", error.Name, StringComparison.Ordinal);
        Assert.False(File.Exists(workspace.SettingsFile));

        fontSize.Patterns.Value.Pattern.SetValue("20");
        Assert.True(Retry.WhileFalse(
            () => File.Exists(workspace.SettingsFile) && (int?)JsonNode.Parse(File.ReadAllText(workspace.SettingsFile))?["editor"]?["fontSize"] == 20,
            FolioApp.Timeout).Result, "settings.json never got fontSize 20");
    }
}
