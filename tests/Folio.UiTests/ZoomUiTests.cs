using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// Content zoom and interface size against the real Folio.exe (folio-4x5.16, ADR 0734), in no-activate mode with UI Automation
/// patterns only (ADR 0072, 0114): no real keyboard or mouse input. Zoom In is invoked from the View menu, which runs the same
/// command Ctrl+= runs (the editor page forwards the chord to it).
/// </summary>
public class ZoomUiTests
{
    private static double HeightOf(AutomationElement element) => element.BoundingRectangle.Height;

    private static bool Near(double actual, double expected, double tolerance = 0.12) => Math.Abs(actual / expected - 1) <= tolerance;

    [Fact]
    public void Zoom_in_on_the_rendered_view_enlarges_the_document_and_the_status_bar_resets_it()
    {
        using var workspace = new TestWorkspace();
        string markdown = workspace.CopyFixture("markdown", "alerts.md");
        using FolioApp app = FolioApp.Launch(workspace.Args(markdown));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "alerts.md");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");
        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        AutomationElement heading = FolioApp.WaitForPageElementText(host, "folio-preview", "GitHub alerts");
        double normal = HeightOf(heading);
        Assert.True(normal > 0, "The heading has no size.");
        Assert.Null(FolioApp.TryRegion(window, "StatusBar")?.FindFirstChild(cf => cf.ByAutomationId("StatusZoom"))); // 100%: hidden

        FolioApp.InvokeMenu(window, "Menu_View", "view.zoomIn");
        FolioApp.InvokeMenu(window, "Menu_View", "view.zoomIn");
        FolioApp.WaitForStatus(window, "StatusZoom", e => e.Name == "Zoom: 125%");
        double zoomed = 0;
        Assert.True(
            Retry.WhileFalse(() => Near(zoomed = HeightOf(FolioApp.WaitForPageElementText(host, "folio-preview", "GitHub alerts")), normal * 1.25), FolioApp.Timeout, TimeSpan.FromMilliseconds(200)).Result,
            $"The heading is {zoomed:0.#} px high at 125%, {normal:0.#} px at 100%.");

        // The status bar's zoom button runs Reset Zoom (Ctrl+0): back to the setting, 100%.
        FolioApp.WaitForStatus(window, "StatusZoom").AsButton().Invoke();
        Assert.True(
            Retry.WhileFalse(() => FolioApp.TryRegion(window, "StatusBar")?.FindFirstChild(cf => cf.ByAutomationId("StatusZoom")) is null, FolioApp.Timeout).Result,
            "The zoom button did not go away at 100%.");
        Assert.True(
            Retry.WhileFalse(() => Near(zoomed = HeightOf(FolioApp.WaitForPageElementText(host, "folio-preview", "GitHub alerts")), normal), FolioApp.Timeout, TimeSpan.FromMilliseconds(200)).Result,
            $"The heading is {zoomed:0.#} px high after the reset, {normal:0.#} px before zooming.");
    }

    [Fact]
    public void Interface_size_150_percent_scales_the_window_live_and_ui_automation_still_finds_the_controls()
    {
        using var workspace = new TestWorkspace();
        // The machine's Windows text size is not followed here, so the expected scale does not depend on the machine.
        workspace.WriteSettings("""{ "display": { "followWindowsTextSize": false } }""");
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window main = app.WaitForWindow();
        double menu = HeightOf(FolioApp.TopMenu(main, "Menu_File"));
        double status = HeightOf(FolioApp.WaitForRegion(main, "StatusBar"));

        Window settings = SettingsWindowTests.OpenSettings(app, main);
        double settingsCombo = HeightOf(FolioApp.Find(settings, "Setting_InterfaceScale"));
        ComboBox size = FolioApp.Find(settings, "Setting_InterfaceScale").AsComboBox();
        Assert.Equal("100%", size.SelectedItem?.Text);
        Assert.Equal("Folio's interface is drawn at 100%.", FolioApp.Find(settings, "Setting_InterfaceScaleSummary").Name.Split(": ").Last());
        size.Select("150%");

        Assert.True(
            Retry.WhileFalse(() => PolledFile.TryReadText(workspace.SettingsFile) is { } json && (double?)JsonNode.Parse(json)?["display"]?["interfaceScale"] == 1.5, FolioApp.Timeout).Result,
            "settings.json never got display.interfaceScale 1.5");
        double scaledMenu = 0;
        Assert.True(
            Retry.WhileFalse(() => Near(scaledMenu = HeightOf(FolioApp.TopMenu(main, "Menu_File")), menu * 1.5), FolioApp.Timeout, TimeSpan.FromMilliseconds(200)).Result,
            $"The File menu is {scaledMenu:0.#} px high at 150%, {menu:0.#} px at 100%.");
        Assert.True(Near(HeightOf(FolioApp.WaitForRegion(main, "StatusBar")), status * 1.5), "The status bar did not grow with the interface.");
        Assert.True(Near(HeightOf(FolioApp.Find(settings, "Setting_InterfaceScale")), settingsCombo * 1.5), "The settings window did not grow with the interface.");

        // UI Automation still finds and drives the scaled controls. (The search box replaced the Close button in folio-5l5.)
        foreach (string id in new[] { "Setting_Theme", "Setting_Zoom", "Setting_FollowWindowsTextSize", "Settings_Search" })
        {
            Assert.False(string.IsNullOrWhiteSpace(FolioApp.Find(settings, id).Name), $"{id} has no accessible name at 150%");
        }

        FolioApp.InvokeMenu(main, "Menu_File", "file.new");
        FolioApp.WaitForTabs(main, "Untitled-1");

        size.Select("100%");
        Assert.True(
            Retry.WhileFalse(() => Near(HeightOf(FolioApp.TopMenu(main, "Menu_File")), menu), FolioApp.Timeout, TimeSpan.FromMilliseconds(200)).Result,
            "The File menu did not return to its size at 100%.");
    }
}
