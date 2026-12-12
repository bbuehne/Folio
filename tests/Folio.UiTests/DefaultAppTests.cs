using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Folio.Core.Integration;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// "Make Folio the default" against the real Folio.exe (folio-4x5.14, ADR 0735), through the test hook
/// <see cref="DefaultApps.TestVariable"/> with a temporary data folder: Folio uses an in-process fake instead of
/// AssocQueryString and records the Settings page it would open in the data folder instead of opening Windows Settings. No
/// registry write, no ms-settings launch. UI Automation patterns only (Invoke, Toggle), no-activate mode (FolioApp.Launch).
/// </summary>
public class DefaultAppTests
{
    private static FolioApp Launch(TestWorkspace workspace, string hook) =>
        FolioApp.Launch(workspace.Args(), new Dictionary<string, string> { [DefaultApps.TestVariable] = hook });

    private static string LaunchLog(TestWorkspace workspace) => Path.Combine(workspace.DataDir, "local", DefaultApps.TestLaunchLogFileName);

    private static Window? FindWindowNow(FolioApp app, Window main, string automationId) =>
        main.FindAllChildren(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Window))
            .FirstOrDefault(w => w.AutomationId == automationId)?.AsWindow()
        ?? app.Application.GetAllTopLevelWindows(app.Automation).FirstOrDefault(w => w.AutomationId == automationId);

    private static AutomationElement? FindNow(AutomationElement root, string automationId) =>
        root.FindFirstDescendant(cf => cf.ByAutomationId(automationId));

    private static bool IsShown(AutomationElement root, string automationId) =>
        FindNow(root, automationId) is { IsOffscreen: false };

    /// <summary>The bar is a direct child of the main window (whose descendants include WebView2's tree, folio-72m.35).</summary>
    private static AutomationElement? Banner(Window main) => FolioApp.TryRegion(main, "DefaultAppBanner");

    private static bool BannerShown(Window main) => Banner(main) is { IsOffscreen: false };

    private static AutomationElement WaitForBanner(Window main) =>
        Retry.WhileNull(() => Banner(main), FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result
        ?? throw new TimeoutException("The default-app notice did not appear.");

    [Fact]
    public void The_notice_offers_Default_apps_and_shows_the_result_when_the_user_checks_again()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "fileAssociations": { "markdown": true } }""");
        using FolioApp app = Launch(workspace, "other");
        Window main = app.WaitForWindow();

        AutomationElement banner = WaitForBanner(main);
        Assert.Equal("Make Folio the default for Markdown files?", FolioApp.Find(banner, "DefaultApp_Message").Name);

        FolioApp.Find(banner, "DefaultApp_MakeDefault").AsButton().Invoke();

        Assert.True(Retry.WhileFalse(() => File.Exists(LaunchLog(workspace)), FolioApp.Timeout).Result, "The Default apps page was not requested.");
        Assert.Equal(["ms-settings:defaultapps?registeredAppUser=Folio"], File.ReadAllLines(LaunchLog(workspace)));
        Assert.True(Retry.WhileFalse(() => Banner(main) is { } b && IsShown(b, "DefaultApp_CheckAgain"), FolioApp.Timeout).Result, "The notice did not wait for the user.");

        // No-activate mode: the window cannot be activated by the test, so the user's return is Check again.
        FolioApp.Find(WaitForBanner(main), "DefaultApp_CheckAgain").AsButton().Invoke();

        Assert.True(
            Retry.WhileFalse(() => (Banner(main) is { } m ? FindNow(m, "DefaultApp_Message")?.Name : null) == "Folio now opens Markdown files.", FolioApp.Timeout).Result,
            "The notice did not report the new default.");
        FolioApp.Find(WaitForBanner(main), "DefaultApp_Dismiss").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => !BannerShown(main), FolioApp.Timeout).Result, "Dismiss did not hide the notice.");
    }

    [Fact]
    public void Dont_ask_again_hides_the_notice_and_saves_the_setting()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "fileAssociations": { "markdown": true } }""");
        using FolioApp app = Launch(workspace, "other");
        Window main = app.WaitForWindow();
        AutomationElement banner = WaitForBanner(main);

        FolioApp.Find(banner, "DefaultApp_DontAskAgain").AsButton().Invoke();

        Assert.True(
            Retry.WhileFalse(
                () => File.Exists(workspace.SettingsFile)
                    && (bool?)JsonNode.Parse(File.ReadAllText(workspace.SettingsFile))?["fileAssociations"]?["askToMakeDefault"] == false,
                FolioApp.Timeout).Result,
            "Don't ask again was not saved.");
        Assert.True(Retry.WhileFalse(() => !BannerShown(main), FolioApp.Timeout).Result, "The notice stayed.");
        Assert.False(File.Exists(LaunchLog(workspace)), "Don't ask again must not open Windows Settings.");

        // The same setting is the Settings window's check box.
        FolioApp.InvokeMenu(main, "Menu_File", "app.settings");
        Window settings = Retry.WhileNull(() => FindWindowNow(app, main, "SettingsWindow"), FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result
            ?? throw new TimeoutException("The settings window did not appear.");
        SettingsWindowTests.ShowPage(settings, "integration", "Windows integration"); // one page at a time since folio-5l5
        Assert.False(FolioApp.Find(settings, "Setting_AskToMakeDefault").AsCheckBox().IsChecked);
    }

    [Fact]
    public void Without_Markdown_associated_there_is_no_notice_and_Settings_has_the_button()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "fileAssociations": { "html": true } }""");
        using FolioApp app = Launch(workspace, "other");
        Window main = app.WaitForWindow();
        FolioApp.InvokeMenu(main, "Menu_File", "app.settings");
        Window settings = Retry.WhileNull(() => FindWindowNow(app, main, "SettingsWindow"), FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result
            ?? throw new TimeoutException("The settings window did not appear.");
        SettingsWindowTests.ShowPage(settings, "integration", "Windows integration"); // one page at a time since folio-5l5
        Assert.False(BannerShown(main), "HTML only: the notice is about Markdown and must not show.");

        Assert.Contains("HTML files (.html and .htm) with another app", FolioApp.Find(settings, "Setting_DefaultHtmlStatus").Name, StringComparison.Ordinal);
        FolioApp.Find(settings, "Setting_MakeDefault").AsButton().Invoke();

        Assert.True(Retry.WhileFalse(() => File.Exists(LaunchLog(workspace)), FolioApp.Timeout).Result, "The Settings button did not request the Default apps page.");
        FolioApp.Find(settings, "Setting_DefaultCheckAgain").AsButton().Invoke();
        Assert.True(
            Retry.WhileFalse(() => FindNow(settings, "Setting_DefaultHtmlStatus")?.Name == "Windows opens .html and .htm files with Folio.", FolioApp.Timeout).Result,
            "The Settings status did not update.");
        Assert.False(BannerShown(main), "The Settings button must not raise the notice.");
    }

    [Fact]
    public void Without_the_hook_a_dev_build_has_neither_the_notice_nor_the_Settings_button()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "fileAssociations": { "markdown": true } }""");
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window main = app.WaitForWindow();
        FolioApp.InvokeMenu(main, "Menu_File", "app.settings");
        Window settings = Retry.WhileNull(() => FindWindowNow(app, main, "SettingsWindow"), FolioApp.Timeout, TimeSpan.FromMilliseconds(100)).Result
            ?? throw new TimeoutException("The settings window did not appear.");
        SettingsWindowTests.ShowPage(settings, "integration", "Windows integration"); // one page at a time since folio-5l5

        Assert.False(IsShown(settings, "Setting_MakeDefault"));
        Assert.False(BannerShown(main));
        Assert.True(FolioApp.Find(settings, "Setting_AskToMakeDefault").AsCheckBox().IsChecked);
    }
}
