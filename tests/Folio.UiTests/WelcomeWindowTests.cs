using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Folio.Core.Integration;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The first-run Welcome against the real Folio.exe (folio-4x5.12, ADR 0731), opened by the test hook
/// <see cref="FirstRunWelcome.TestInstallRootVariable"/> and <see cref="FirstRunWelcome.TestFirstRunVariable"/> with a temporary data folder: a simulated install, so the registry
/// is never touched (the follower does not run with an overridden data folder) and Done only writes the test's
/// settings.json. UI Automation patterns only (Toggle, Invoke), no-activate mode (FolioApp.Launch).
/// </summary>
public class WelcomeWindowTests
{
    private const string SimulatedRoot = @"C:\Users\Ada\AppData\Local\FolioApp";

    private static FolioApp LaunchFirstRun(TestWorkspace workspace) =>
        FolioApp.Launch(workspace.Args(), new Dictionary<string, string>
        {
            [FirstRunWelcome.TestInstallRootVariable] = SimulatedRoot,
            [FirstRunWelcome.TestFirstRunVariable] = "1",
        });

    /// <summary>The Welcome is owned by the main window; UI Automation may list it under its owner or among the top-level windows.</summary>
    private static Window? FindWindowNow(FolioApp app, Window main, string automationId) =>
        main.FindAllChildren(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Window))
            .FirstOrDefault(w => w.AutomationId == automationId)?.AsWindow()
        ?? app.Application.GetAllTopLevelWindows(app.Automation).FirstOrDefault(w => w.AutomationId == automationId);

    private static Window? FindWindow(FolioApp app, Window main, string automationId, TimeSpan timeout) =>
        Retry.WhileNull(() => FindWindowNow(app, main, automationId), timeout, TimeSpan.FromMilliseconds(100)).Result;

    private static JsonNode? ReadSettings(TestWorkspace workspace) =>
        File.Exists(workspace.SettingsFile) ? JsonNode.Parse(File.ReadAllText(workspace.SettingsFile)) : null;

    [Fact]
    public void A_first_run_shows_the_Welcome_with_every_change_off_and_Done_saves_the_choices()
    {
        using var workspace = new TestWorkspace();
        using FolioApp app = LaunchFirstRun(workspace);
        Window main = app.WaitForWindow();
        Window welcome = FindWindow(app, main, "WelcomeWindow", FolioApp.Timeout) ?? throw new TimeoutException("The Welcome did not appear.");

        CheckBox path = FolioApp.Find(welcome, "Welcome_AddToPath").AsCheckBox();
        CheckBox markdown = FolioApp.Find(welcome, "Welcome_AssociateMarkdown").AsCheckBox();
        CheckBox html = FolioApp.Find(welcome, "Welcome_AssociateHtml").AsCheckBox();
        Assert.False(path.IsChecked);
        Assert.False(markdown.IsChecked);
        Assert.False(html.IsChecked);
        Assert.False(FolioApp.Find(welcome, "Welcome_AssociateLatex").AsCheckBox().IsChecked);
        Assert.False(FolioApp.Find(welcome, "Welcome_AssociateText").AsCheckBox().IsChecked);
        Assert.True(FolioApp.Find(welcome, "Welcome_CheckForUpdates").AsCheckBox().IsChecked);
        Assert.Contains(SimulatedRoot, FolioApp.Find(welcome, "Welcome_InstallFolder").AsTextBox().Text, StringComparison.Ordinal);
        Assert.Contains("Settings", FolioApp.Find(welcome, "Welcome_ChangeLater").Name, StringComparison.Ordinal);

        path.Toggle();
        markdown.Toggle();
        Assert.True(path.IsChecked);
        Assert.False(File.Exists(workspace.SettingsFile), "Ticking a box must not write anything before Done.");

        FolioApp.Find(welcome, "Welcome_Done").AsButton().Invoke();

        Assert.True(
            Retry.WhileFalse(
                () => ReadSettings(workspace) is { } json
                    && (bool?)json["shell"]?["folioOnPath"] == true
                    && (bool?)json["fileAssociations"]?["markdown"] == true,
                FolioApp.Timeout).Result,
            "settings.json never got the Welcome's choices");
        Assert.Null(ReadSettings(workspace)!["fileAssociations"]!["html"]);
        Assert.True(Retry.WhileFalse(() => FindWindowNow(app, main, "WelcomeWindow") is null, FolioApp.Timeout).Result, "The Welcome did not close after Done.");

        // The same choice is the Settings window's toggle.
        FolioApp.InvokeMenu(main, "Menu_File", "app.settings");
        Window settings = FindWindow(app, main, "SettingsWindow", FolioApp.Timeout) ?? throw new TimeoutException("The settings window did not appear.");
        SettingsWindowTests.ShowPage(settings, "integration", "Windows integration"); // one page at a time since folio-5l5
        Assert.True(FolioApp.Find(settings, "Setting_FolioOnPath").AsCheckBox().IsChecked);
    }

    [Fact]
    public void Open_with_Folio_for_folders_is_off_in_the_Welcome_and_Done_saves_it_for_the_Settings_toggle()
    {
        // ADR 0737. A simulated install with a temporary data folder: the follower never runs, so only settings.json changes.
        using var workspace = new TestWorkspace();
        using FolioApp app = LaunchFirstRun(workspace);
        Window main = app.WaitForWindow();
        Window welcome = FindWindow(app, main, "WelcomeWindow", FolioApp.Timeout) ?? throw new TimeoutException("The Welcome did not appear.");

        CheckBox folders = FolioApp.Find(welcome, "Welcome_AssociateFolders").AsCheckBox();
        Assert.False(folders.IsChecked);
        Assert.False(string.IsNullOrWhiteSpace(folders.Name));
        folders.Toggle();
        Assert.True(folders.IsChecked);
        Assert.False(File.Exists(workspace.SettingsFile), "Ticking a box must not write anything before Done.");

        FolioApp.Find(welcome, "Welcome_Done").AsButton().Invoke();

        Assert.True(
            Retry.WhileFalse(() => ReadSettings(workspace) is { } json && (bool?)json["fileAssociations"]?["folders"] == true, FolioApp.Timeout).Result,
            "settings.json never got fileAssociations.folders");
        Assert.Null(ReadSettings(workspace)!["fileAssociations"]!["markdown"]);

        FolioApp.InvokeMenu(main, "Menu_File", "app.settings");
        Window settings = FindWindow(app, main, "SettingsWindow", FolioApp.Timeout) ?? throw new TimeoutException("The settings window did not appear.");
        SettingsWindowTests.ShowPage(settings, "integration", "Windows integration");
        CheckBox toggle = FolioApp.Find(settings, "Setting_AssociateFolders").AsCheckBox();
        Assert.True(toggle.IsChecked);
        Assert.Equal("Folders", toggle.Name);
    }

    [Fact]
    public void Not_now_closes_the_Welcome_without_writing_anything()
    {
        using var workspace = new TestWorkspace();
        using FolioApp app = LaunchFirstRun(workspace);
        Window main = app.WaitForWindow();
        Window welcome = FindWindow(app, main, "WelcomeWindow", FolioApp.Timeout) ?? throw new TimeoutException("The Welcome did not appear.");

        FolioApp.Find(welcome, "Welcome_AddToPath").AsCheckBox().Toggle();
        FolioApp.Find(welcome, "Welcome_NotNow").AsButton().Invoke();

        Assert.True(Retry.WhileFalse(() => FindWindowNow(app, main, "WelcomeWindow") is null, FolioApp.Timeout).Result, "The Welcome did not close.");
        Assert.False(File.Exists(workspace.SettingsFile), "Not now must not write settings.json.");
    }

    [Fact]
    public void Without_the_first_run_the_Welcome_stays_closed_and_File_Welcome_opens_it()
    {
        using var workspace = new TestWorkspace();
        using FolioApp app = FolioApp.Launch(workspace.Args(), new Dictionary<string, string> { [FirstRunWelcome.TestInstallRootVariable] = SimulatedRoot });
        Window main = app.WaitForWindow();
        Assert.Null(FindWindow(app, main, "WelcomeWindow", TimeSpan.FromSeconds(2)));

        FolioApp.InvokeMenu(main, "Menu_File", "app.welcome");

        Window welcome = FindWindow(app, main, "WelcomeWindow", FolioApp.Timeout) ?? throw new TimeoutException("File > Welcome did not open it.");
        Assert.False(FolioApp.Find(welcome, "Welcome_AddToPath").AsCheckBox().IsChecked);
    }
}
