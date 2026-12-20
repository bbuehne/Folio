using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Folio.Core.Integration;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The first run after Setup against the real Folio.exe (ADR 0731 amendment, owner 2026-12-20; it replaced the Welcome
/// window and its tests): a notice under the menu that takes no focus, Getting Started in a tab, and the notice's button to
/// Settings > Windows integration; and the Help menu's documents any time later. Started by the test hooks
/// <see cref="FirstRunWelcome.TestInstallRootVariable"/> and <see cref="FirstRunWelcome.TestFirstRunVariable"/> with a
/// temporary data folder: a simulated install, so the registry is never touched. UI Automation patterns only, no-activate
/// mode (FolioApp.Launch).
/// </summary>
public class FirstRunNoticeTests
{
    private const string SimulatedRoot = @"C:\Users\Ada\AppData\Local\FolioApp";
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    private static Window? FindWindowNow(FolioApp app, Window main, string automationId) =>
        main.FindAllChildren(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Window))
            .FirstOrDefault(w => w.AutomationId == automationId)?.AsWindow()
        ?? app.Application.GetAllTopLevelWindows(app.Automation).FirstOrDefault(w => w.AutomationId == automationId);

    /// <summary>The notice, a direct child of the window; a collapsed one stays in the UIA tree, offscreen.</summary>
    private static AutomationElement? ShownBanner(Window main) =>
        FolioApp.TryRegion(main, "RecoveryBanner") is { IsOffscreen: false } shown ? shown : null;

    [Fact]
    public void A_first_run_shows_the_notice_without_focus_opens_Getting_Started_and_the_button_opens_Windows_integration()
    {
        using var workspace = new TestWorkspace();
        using FolioApp app = FolioApp.Launch(workspace.Args(), new Dictionary<string, string>
        {
            [FirstRunWelcome.TestInstallRootVariable] = SimulatedRoot,
            [FirstRunWelcome.TestFirstRunVariable] = "1",
        });
        Window main = app.WaitForWindow();

        AutomationElement banner = Retry.WhileNull(() => ShownBanner(main), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("The first-run notice did not appear.");
        Assert.Equal("Folio is installed for your Windows account only.", FolioApp.Find(banner, "Recovery_Message").Name);
        string detail = FolioApp.Find(banner, "Recovery_Detail").Name;
        Assert.Contains(SimulatedRoot, detail, StringComparison.Ordinal);
        Assert.Contains("did not change your file associations or your PATH", detail, StringComparison.Ordinal);
        Button integration = FolioApp.Find(banner, "Recovery_ShowDetails").AsButton();
        Assert.Equal("Windows integration...", integration.Name);
        Assert.False(integration.Properties.HasKeyboardFocus.ValueOrDefault); // the notice never takes the keyboard (ADR 0114)
        Assert.Null(FindWindowNow(app, main, "WelcomeWindow")); // the Welcome window is gone

        FolioApp.WaitForTabs(main, "GETTING_STARTED.md");
        Assert.False(File.Exists(workspace.SettingsFile), "The first run must not write settings.json.");

        integration.Invoke();

        Window settings = Retry.WhileNull(() => FindWindowNow(app, main, "SettingsWindow"), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("Windows integration... did not open Settings.");
        Assert.True(
            Retry.WhileFalse(() => FolioApp.Find(settings, "Settings_PageTitle").Name == "Windows integration", FolioApp.Timeout, Poll).Result,
            $"Settings opened on '{FolioApp.Find(settings, "Settings_PageTitle").Name}', not Windows integration.");
        Assert.False(FolioApp.Find(settings, "Setting_FolioOnPath").AsCheckBox().IsChecked); // nothing was turned on
        Assert.True(Retry.WhileFalse(() => ShownBanner(main) is null, FolioApp.Timeout, Poll).Result, "The notice stayed after its button was used.");
    }

    [Fact]
    public void A_first_run_started_with_a_file_puts_Getting_Started_behind_it_in_the_same_one_window()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "alerts.md");
        using FolioApp app = FolioApp.Launch(workspace.Args(file), new Dictionary<string, string>
        {
            [FirstRunWelcome.TestInstallRootVariable] = SimulatedRoot,
            [FirstRunWelcome.TestFirstRunVariable] = "1",
        });
        Window main = app.WaitForWindow();

        Assert.NotNull(Retry.WhileNull(() => ShownBanner(main), FolioApp.Timeout, Poll).Result);
        AutomationElement[] tabs = FolioApp.WaitForTabs(main, "alerts.md", "GETTING_STARTED.md");
        Assert.True(tabs[0].AsTabItem().IsSelected, "The file from the command line must stay in front.");
        Assert.False(tabs[1].AsTabItem().IsSelected);
        // Still one window a moment later: the first-run step must not open a window of its own (folio-tdo bug: 2 windows).
        Assert.False(
            Retry.WhileFalse(
                () => app.Application.GetAllTopLevelWindows(app.Automation).Count(w => w.AutomationId == "MainWindow") > 1,
                TimeSpan.FromSeconds(2),
                Poll).Success,
            "A second main window appeared.");
    }

    [Fact]
    public void Without_a_first_run_there_is_no_notice_and_the_Help_menu_opens_Getting_Started_and_the_User_Guide()
    {
        using var workspace = new TestWorkspace();
        using FolioApp app = FolioApp.Launch(workspace.Args(), new Dictionary<string, string> { [FirstRunWelcome.TestInstallRootVariable] = SimulatedRoot });
        Window main = app.WaitForWindow();
        Assert.False(Retry.WhileNull(() => ShownBanner(main), TimeSpan.FromSeconds(2), Poll).Success, "A notice appeared without a first run.");
        Assert.Empty(FolioApp.Tabs(main));

        FolioApp.InvokeMenu(main, "Menu_Help", "help.gettingStarted");
        FolioApp.WaitForTabs(main, "GETTING_STARTED.md");

        FolioApp.InvokeMenu(main, "Menu_Help", "help.userGuide");
        FolioApp.WaitForTabs(main, "GETTING_STARTED.md", "USER_GUIDE.md");
    }
}
