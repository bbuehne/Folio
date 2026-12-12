using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The Print and PDF section of the settings window against the real Folio.exe (folio-fn1). UI Automation patterns only,
/// no real input (ADR 0072, 0114).
/// </summary>
public class PrintSettingsWindowTests
{
    private static Window OpenSettings(FolioApp app, Window main)
    {
        FolioApp.InvokeMenu(main, "Menu_File", "app.settings");
        return Retry.WhileNull(
            () => main.ModalWindows.FirstOrDefault(w => w.AutomationId == "SettingsWindow")
                ?? main.FindAllChildren(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Window))
                    .FirstOrDefault(w => w.AutomationId == "SettingsWindow")?.AsWindow()
                ?? app.Application.GetAllTopLevelWindows(app.Automation).FirstOrDefault(w => w.AutomationId == "SettingsWindow"),
            FolioApp.Timeout,
            TimeSpan.FromMilliseconds(100)).Result ?? throw new TimeoutException("The settings window did not appear.");
    }

    [Fact]
    public void Choosing_a_print_page_size_and_margin_is_written_to_settings_json_and_invalid_margins_are_refused()
    {
        using var workspace = new TestWorkspace();
        using FolioApp app = FolioApp.Launch(workspace.Args());
        Window main = app.WaitForWindow();
        Window settings = OpenSettings(app, main);
        SettingsWindowTests.ShowPage(settings, "print", "Print and PDF"); // one page at a time since folio-5l5

        foreach (string id in new[] { "Setting_PrintPageSize", "Setting_PrintOrientation", "Setting_PrintMargin", "Setting_PrintBackgrounds", "Setting_PrintHeaderFooter" })
        {
            Assert.False(string.IsNullOrWhiteSpace(FolioApp.Find(settings, id).Name), $"{id} has no accessible name");
        }

        FolioApp.Find(settings, "Setting_PrintPageSize").AsComboBox().Select("A4");
        Assert.True(
            Retry.WhileFalse(() => ReadPrint(workspace, "pageSize") == "a4", FolioApp.Timeout).Result,
            "settings.json never got print.pageSize a4");

        AutomationElement margin = FolioApp.Find(settings, "Setting_PrintMargin");
        margin.Patterns.Value.Pattern.SetValue("99");
        AutomationElement error = FolioApp.WaitForElement(settings, "Setting_PrintMargin_Error");
        Assert.Contains("Print margin", error.Name, StringComparison.Ordinal);
        Assert.NotEqual("99", ReadPrint(workspace, "marginMm"));

        margin.Patterns.Value.Pattern.SetValue("12");
        Assert.True(
            Retry.WhileFalse(() => ReadPrint(workspace, "marginMm") == "12", FolioApp.Timeout).Result,
            "settings.json never got print.marginMm 12");
    }

    private static string? ReadPrint(TestWorkspace workspace, string key) =>
        File.Exists(workspace.SettingsFile)
            ? JsonNode.Parse(File.ReadAllText(workspace.SettingsFile))?["print"]?[key]?.ToString()
            : null;
}
