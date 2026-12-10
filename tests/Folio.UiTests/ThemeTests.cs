using FlaUI.Core.AutomationElements;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// Rendered themes and the user's preview stylesheet in the real Folio.exe (folio-7aq.11, ADR 0270, 0271). No keystrokes are
/// sent (ADR 0072); the app runs in no-activate mode (ADR 0114) with a temporary data directory.
/// </summary>
public class ThemeTests
{
    [Fact]
    public void Rendered_alerts_show_their_titles_and_text()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "alerts.md");
        byte[] before = File.ReadAllBytes(file);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "alerts.md");

        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        FolioApp.WaitForPageElementText(host, "folio-preview", "Caution");
        FolioApp.WaitForPageElementText(host, "folio-preview", "Advises about risks or negative outcomes of certain actions.");
        Assert.Equal(before, File.ReadAllBytes(file));
    }

    /// <summary>
    /// A <c>preview.css</c> in the data directory's styles folder changes what the preview shows: a pseudo-element's generated text
    /// is part of the heading's accessible name, so the style being applied is visible to UI Automation. Rewriting the file
    /// applies live, without reopening the document.
    /// </summary>
    [Fact]
    public void A_preview_css_file_in_the_settings_folder_styles_the_preview_and_follows_edits()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "kitchen-sink.md");
        workspace.WritePreviewCss(".folio-markdown h2::before { content: 'Styled-one '; }\n");
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "kitchen-sink.md");

        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        AutomationElement heading = FolioApp.WaitForPageElementText(host, "folio-preview", "Styled-one CommonMark basics");
        Assert.Equal("Styled-one CommonMark basics", heading.Name);

        // Edited while Folio runs: the file watcher picks it up and the open preview restyles.
        workspace.WritePreviewCss(".folio-markdown h2::before { content: 'Styled-two '; }\n");
        FolioApp.WaitForPageElementText(host, "folio-preview", "Styled-two CommonMark basics");
    }
}
