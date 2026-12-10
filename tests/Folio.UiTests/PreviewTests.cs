using FlaUI.Core.AutomationElements;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The live Markdown preview in the real Folio.exe (folio-7aq.14): switching a tab to Rendered shows the rendered
/// document in the tab's page. No keystrokes are sent (ADR 0072); the app runs in no-activate mode (ADR 0114).
/// The page content is found with the bounded <see cref="FolioApp.WaitForPageElementText"/> (folio-72m.35).
/// </summary>
public class PreviewTests
{
    [Fact]
    public void Rendered_mode_shows_the_rendered_Markdown_in_the_preview_pane()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "kitchen-sink.md");
        byte[] before = File.ReadAllBytes(file);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "kitchen-sink.md");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Raw");

        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        AutomationElement heading = FolioApp.WaitForPageElementText(host, "folio-preview", "CommonMark basics");
        Assert.Equal("CommonMark basics", heading.Name);

        // Showing a preview never writes the file.
        Assert.Equal(before, File.ReadAllBytes(file));
    }

    [Fact]
    public void Rendered_mode_shows_a_CSV_file_as_a_table_with_a_header_cell()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("data", "sample.csv");
        byte[] before = File.ReadAllBytes(file);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "sample.csv");

        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        AutomationElement header = FolioApp.WaitForPageElementText(host, "folio-preview", "city");
        Assert.Equal("city", header.Name);
        // A quoted cell with a comma is one cell.
        FolioApp.WaitForPageElementText(host, "folio-preview", "Smith, John");

        // Sorting is a view operation: showing and using the table never writes the file.
        Assert.Equal(before, File.ReadAllBytes(file));
    }
}
