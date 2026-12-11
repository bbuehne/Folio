using FlaUI.Core.AutomationElements;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// Files open in the view <c>view.defaultMode</c> names, rendered by default (folio-4x5.15, ADR 0733), against the real Folio.exe in
/// no-activate mode (ADR 0072, 0114).
/// </summary>
public class DefaultViewModeTests
{
    [Fact]
    public void A_markdown_file_opens_rendered_by_default_and_a_text_file_raw()
    {
        using var workspace = new TestWorkspace(); // no settings file: the default applies
        string markdown = workspace.CopyFixture("markdown", "alerts.md");
        string text = Path.Combine(workspace.Root, "notes.txt");
        File.WriteAllText(text, "plain text\n");
        using FolioApp app = FolioApp.Launch(workspace.Args(markdown, text));
        Window window = app.WaitForWindow();
        AutomationElement[] tabs = FolioApp.WaitForTabs(window, "alerts.md", "notes.txt");

        tabs[0].AsTabItem().Select();
        FolioApp.WaitForStatus(window, "StatusLanguage", e => e.Name == "Language: Markdown");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");
        AutomationElement toolbar = FolioApp.WaitForRegion(window, "ViewToolbar");
        Assert.True(FolioApp.FindChild(toolbar, "Toolbar_view.rendered").AsToggleButton().IsToggled == true);

        tabs[1].AsTabItem().Select();
        FolioApp.WaitForStatus(window, "StatusLanguage", e => e.Name == "Language: Plain Text");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Raw");
    }

    [Fact]
    public void With_the_setting_at_raw_a_markdown_file_opens_raw()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "view": { "defaultMode": "raw" } }""");
        string markdown = workspace.CopyFixture("markdown", "alerts.md");
        using FolioApp app = FolioApp.Launch(workspace.Args(markdown));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "alerts.md");

        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Raw");
    }

    [Fact]
    public void Opening_with_a_line_shows_the_editor_beside_the_rendered_view()
    {
        using var workspace = new TestWorkspace();
        string markdown = workspace.CopyFixture("markdown", "alerts.md");
        using FolioApp app = FolioApp.Launch(workspace.Args("--line", "3", markdown));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "alerts.md");

        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Split");
    }
}
