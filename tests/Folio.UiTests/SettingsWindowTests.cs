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
        FolioApp.InvokeMenu(main, "Menu_Tools", "app.settings");
        return FindSettingsWindow(app, main, FolioApp.Timeout) ?? throw new TimeoutException("The settings window did not appear.");
    }

    /// <summary>
    /// The settings window is owned by the main window, and UI Automation lists an owned window under its owner (like the
    /// shell dialogs), not always among the desktop's windows: look in both. Waits up to <paramref name="timeout"/>.
    /// </summary>
    private static Window? FindSettingsWindow(FolioApp app, Window main, TimeSpan timeout) =>
        Retry.WhileNull(
            () => FolioApp.TryDialog(main, "SettingsWindow")
                ?? main.FindAllChildren(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Window))
                    .FirstOrDefault(w => w.AutomationId == "SettingsWindow")?.AsWindow()
                ?? app.Application.GetAllTopLevelWindows(app.Automation).FirstOrDefault(w => w.AutomationId == "SettingsWindow"),
            timeout,
            TimeSpan.FromMilliseconds(100)).Result;

    /// <summary>
    /// Shows a page of the settings window (folio-5l5, ADR 0808): selects its entry in the page list (UIA SelectionItem) and
    /// waits for the page title. Only the current page is in the UI Automation tree.
    /// </summary>
    internal static void ShowPage(Window settings, string pageId, string title)
    {
        FolioApp.Find(settings, "SettingsPage_" + pageId).Patterns.SelectionItem.Pattern.Select();
        Assert.True(
            Retry.WhileFalse(() => FolioApp.Find(settings, "Settings_PageTitle").Name == title, FolioApp.Timeout).Result,
            $"The settings window did not show the page '{title}'.");
    }

    // Folio replaces settings.json atomically while these poll it: PolledFile.ReadJson retries a read that lands in the
    // replace and returns null only for a file that is really absent (folio-tb3, CI run 50224985713).
    private static JsonNode? ReadSettings(TestWorkspace workspace) => PolledFile.ReadJson(workspace.SettingsFile);

    private static string? ReadTheme(TestWorkspace workspace) => (string?)ReadSettings(workspace)?["theme"];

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
        // The colour theme is a group of radio buttons since the redesign (folio-5l5): select one with SelectionItem.
        Assert.True(FolioApp.Find(settings, "Setting_Theme_Light").Patterns.SelectionItem.Pattern.IsSelected.Value);

        FolioApp.Find(settings, "Setting_Theme_Dark").Patterns.SelectionItem.Pattern.Select();

        ShellTests.WaitForTheme(main, "Dark", light: false);
        WaitForPaintedWindow(settings, light: false);
        Assert.True(Retry.WhileFalse(() => ReadTheme(workspace) == "dark", FolioApp.Timeout).Result, "settings.json never got theme dark");
        Assert.Equal(7, (int?)ReadSettings(workspace)!["futureKey"]); // other keys survive

        FolioApp.Find(settings, "Setting_Theme_Light").Patterns.SelectionItem.Pattern.Select();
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

        // One page at a time is in the UI Automation tree (folio-5l5): visit each page and find its controls there.
        (string Page, string Title, string[] Ids)[] pages =
        [
            ("appearance", "Appearance", ["Setting_Theme", "Setting_Theme_System", "Setting_Theme_Light", "Setting_Theme_Dark", "Setting_Zoom", "Setting_ZoomHint", "Setting_InterfaceScale", "Setting_FollowWindowsTextSize"]),
            ("files", "Files", ["Setting_WatchMode", "Setting_AutosaveMode", "Setting_AutosaveDelay", "Setting_HotExit", "Setting_DefaultViewMode", "Setting_DefaultViewMode_Split", "Settings_Advanced_files"]),
            ("editor", "Editor", ["Setting_WordWrap", "Setting_LineNumbers", "Setting_FontSize", "Setting_Minimap"]),
            ("preview", "Preview", ["Setting_CustomCss", "Settings_GoToPrivacy"]),
            ("privacy", "Privacy and security", ["Setting_RemoteContent", "Setting_HtmlScripts", "Setting_HtmlRemoteContent"]),
            ("print", "Print and PDF", ["Setting_PrintPageSize", "Setting_PrintOrientation", "Setting_PrintMargin", "Setting_PrintTheme", "Setting_PrintBackgrounds", "Setting_PrintHeaderFooter"]),
            ("integration", "Windows integration", ["Setting_AssociateMarkdown", "Setting_AssociateHtml", "Setting_AssociateLatex", "Setting_AssociateText", "Setting_AssociationsHint", "Setting_AskToMakeDefault", "Setting_AssociateFolders", "Setting_AssociateFoldersHint", "Setting_FolioOnPath", "Setting_FolioOnPathHint", "Setting_ExplorerPreview", "Setting_ExplorerPreviewHint"]),
            ("connections", "Connections", ["Setting_ClaudeSessions", "Setting_ClaudeSessionsHint", "Setting_ClaudeSessionsCapabilities", "Setting_ClaudeSessionsState", "Setting_InboxToasts", "Setting_InboxToastsHint", "Setting_OpenRequests", "Setting_OpenRequestsHint"]),
            ("keyboard", "Keyboard", ["Shortcuts_Search", "Shortcuts_List", "Shortcuts_Change", "Shortcuts_Remove", "Shortcuts_Reset", "Shortcuts_ResetAll"]),
            ("about", "Updates and about", ["Setting_CheckForUpdatesOnStartup", "Settings_CheckForUpdates", "Settings_FilePath", "Settings_OpenFileAbout", "Settings_ShowShortcuts"]),
        ];
        foreach ((string page, string title, string[] ids) in pages)
        {
            ShowPage(settings, page, title);
            foreach (string id in ids.Append("Settings_OpenFile").Append("Settings_Search"))
            {
                AutomationElement element = FolioApp.Find(settings, id);
                Assert.False(string.IsNullOrWhiteSpace(element.Name), $"{id} has no accessible name");
            }

            if (page == "files")
            {
                // The large file limit is in the collapsed Advanced section.
                FolioApp.Find(settings, "Settings_Advanced_files").Patterns.ExpandCollapse.Pattern.Expand();
                Assert.False(string.IsNullOrWhiteSpace(FolioApp.WaitForElement(settings, "Setting_LargeFileThreshold").Name));
            }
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
        ShowPage(settings, "editor", "Editor");
        Assert.False(FolioApp.Find(settings, "Setting_FontSize").IsEnabled);
        AutomationElement reset = FolioApp.Find(settings, "Settings_ResetFile");
        Assert.False(reset.IsOffscreen);
        Assert.True(reset.IsEnabled);
        Assert.True(FolioApp.Find(settings, "Settings_OpenFile").IsEnabled);

        // No Close button since the redesign (folio-5l5): close through the title bar (UIA Window pattern).
        settings.Patterns.Window.Pattern.Close();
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
        ShowPage(settings, "editor", "Editor");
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
        ShowPage(settings, "editor", "Editor");
        AutomationElement fontSize = FolioApp.Find(settings, "Setting_FontSize");

        fontSize.Patterns.Value.Pattern.SetValue("99"); // out of range
        AutomationElement error = FolioApp.WaitForElement(settings, "Setting_FontSize_Error");
        Assert.Contains("Font size", error.Name, StringComparison.Ordinal);
        Assert.False(File.Exists(workspace.SettingsFile));

        fontSize.Patterns.Value.Pattern.SetValue("20");
        Assert.True(Retry.WhileFalse(
            () => (int?)ReadSettings(workspace)?["editor"]?["fontSize"] == 20,
            FolioApp.Timeout).Result, "settings.json never got fontSize 20");
    }

    [Fact]
    public void The_page_list_shows_one_page_at_a_time()
    {
        using var workspace = new TestWorkspace();
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window main = app.WaitForWindow();
        Window settings = OpenSettings(app, main);

        Assert.Equal("Appearance", FolioApp.Find(settings, "Settings_PageTitle").Name);
        Assert.NotNull(settings.FindFirstDescendant(cf => cf.ByAutomationId("Setting_Theme")));
        Assert.Null(settings.FindFirstDescendant(cf => cf.ByAutomationId("Setting_PrintMargin")));

        ShowPage(settings, "print", "Print and PDF");
        Assert.NotNull(FolioApp.WaitForElement(settings, "Setting_PrintMargin"));
        Assert.True(Retry.WhileFalse(() => settings.FindFirstDescendant(cf => cf.ByAutomationId("Setting_Theme")) is null, FolioApp.Timeout).Result);
        Assert.True(FolioApp.Find(settings, "SettingsPage_print").Patterns.SelectionItem.Pattern.IsSelected.Value);
    }

    [Fact]
    public void Search_finds_a_setting_on_another_page_and_it_works_from_the_results()
    {
        using var workspace = new TestWorkspace();
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window main = app.WaitForWindow();
        Window settings = OpenSettings(app, main);

        FolioApp.Find(settings, "Settings_Search").Patterns.Value.Pattern.SetValue("minimap");

        Assert.True(Retry.WhileFalse(() => FolioApp.Find(settings, "Settings_PageTitle").Name == "Search results", FolioApp.Timeout).Result);
        Assert.EndsWith("match \"minimap\"", FolioApp.WaitForElement(settings, "Settings_ResultSummary").Name.Replace("matches", "match", StringComparison.Ordinal), StringComparison.Ordinal);
        AutomationElement minimap = FolioApp.WaitForElement(settings, "Setting_Minimap");
        Assert.Null(settings.FindFirstDescendant(cf => cf.ByAutomationId("Setting_WordWrap")));

        minimap.Patterns.Toggle.Pattern.Toggle();
        Assert.True(Retry.WhileFalse(() => (bool?)ReadSettings(workspace)?["editor"]?["minimap"] == true, FolioApp.Timeout).Result,
            "settings.json never got editor.minimap true");

        FolioApp.Find(settings, "Settings_Search").Patterns.Value.Pattern.SetValue(string.Empty);
        Assert.True(Retry.WhileFalse(() => FolioApp.Find(settings, "Settings_PageTitle").Name == "Appearance", FolioApp.Timeout).Result);
    }

    [Fact]
    public void A_switch_writes_the_file_and_its_reset_button_removes_the_key_again()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "futureKey": 7 }""");
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window main = app.WaitForWindow();
        Window settings = OpenSettings(app, main);
        ShowPage(settings, "editor", "Editor");

        AutomationElement wordWrap = FolioApp.Find(settings, "Setting_WordWrap");
        Assert.Equal(FlaUI.Core.Definitions.ToggleState.On, wordWrap.Patterns.Toggle.Pattern.ToggleState.Value);
        Assert.Null(settings.FindFirstDescendant(cf => cf.ByAutomationId("SettingReset_editor.wordWrap"))); // default: no reset

        wordWrap.Patterns.Toggle.Pattern.Toggle();
        Assert.True(Retry.WhileFalse(() => (bool?)ReadSettings(workspace)?["editor"]?["wordWrap"] == false, FolioApp.Timeout).Result,
            "settings.json never got editor.wordWrap false");

        AutomationElement reset = FolioApp.WaitForElement(settings, "SettingReset_editor.wordWrap");
        Assert.Contains("Word wrap", reset.Name, StringComparison.Ordinal);
        reset.Patterns.Invoke.Pattern.Invoke();

        Assert.True(Retry.WhileFalse(() => ReadSettings(workspace)?["editor"]?["wordWrap"] is null, FolioApp.Timeout).Result,
            "The reset did not remove editor.wordWrap from settings.json");
        Assert.Equal(7, (int?)ReadSettings(workspace)!["futureKey"]); // the rest of the file is kept
        Assert.True(Retry.WhileFalse(
            () => FolioApp.Find(settings, "Setting_WordWrap").Patterns.Toggle.Pattern.ToggleState.Value == FlaUI.Core.Definitions.ToggleState.On,
            FolioApp.Timeout).Result);
    }
}
