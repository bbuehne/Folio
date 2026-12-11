using FlaUI.Core.AutomationElements;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// A preview link to another Markdown file with a fragment (<c>headings-outline.md#deep-heading-level-4</c>, from the fixture
/// <c>relative-links-images.md</c>) opens that file at the named heading, not at the top (folio-dz3, ADR 0284). The link is
/// invoked through UI Automation's Invoke pattern (no real mouse, ADR 0072). The test sets <c>view.defaultMode</c> to raw (the
/// default is rendered since ADR 0733, and in Rendered the page moves only the preview, not the hidden editor), so the new tab starts in Raw
/// and the editor shows the reveal: its caret moves to line 9, the "Deep heading level 4" heading of the fixture, which the status bar reports.
/// Neither file is written. (Already-open tabs and duplicate-heading slugs are covered by the ViewModels and Playwright tests.)
/// </summary>
public class LinkFragmentTests
{
    private const string LinkName = "Heading in another file";

    [Fact]
    public void A_preview_link_with_a_fragment_opens_the_other_file_at_that_heading()
    {
        using var workspace = new TestWorkspace();
        workspace.WriteSettings("""{ "view": { "defaultMode": "raw" } }"""); // the reveal is checked through the editor caret
        string source = workspace.CopyFixture("markdown", "relative-links-images.md");
        string target = workspace.CopyFixture("markdown", "headings-outline.md");
        byte[] sourceBefore = File.ReadAllBytes(source);
        byte[] targetBefore = File.ReadAllBytes(target);
        using FolioApp app = FolioApp.Launch(workspace.Args(source));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "relative-links-images.md");
        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        // By type and name: the list item holding the link is named after the same text and comes first in the tree. The preview
        // can still replace its content after the link first appears (the switch to Rendered renders it), and invoking the
        // replaced node does nothing, so the link is found again and invoked again (at most 3 times) until the tab opens; a
        // second invoke only activates the tab the first one opened. Seen once in a full UI run, 2026-12-11.
        bool opened = false;
        for (int attempt = 0; attempt < 3 && !opened; attempt++)
        {
            AutomationElement link = FolioApp.WaitForPageControl(host, "folio-preview", FlaUI.Core.Definitions.ControlType.Hyperlink, LinkName);
            Assert.NotNull(link.Patterns.Invoke.PatternOrDefault);
            link.Patterns.Invoke.Pattern.Invoke();
            opened = FlaUI.Core.Tools.Retry.WhileFalse(
                () => FolioApp.Tabs(window).Any(t => t.Name == "headings-outline.md"),
                TimeSpan.FromSeconds(5),
                TimeSpan.FromMilliseconds(100)).Result;
        }

        FolioApp.WaitForTabs(window, "relative-links-images.md", "headings-outline.md");
        // Line 9 of headings-outline.md is "#### Deep heading level 4"; without the fix the caret stays at Ln 1, Col 1.
        AutomationElement position = FolioApp.WaitForStatus(window, "StatusPosition", e => e.Name == "Ln 9, Col 1");
        Assert.Equal("Ln 9, Col 1", position.Name);

        Assert.Equal(sourceBefore, File.ReadAllBytes(source));
        Assert.Equal(targetBefore, File.ReadAllBytes(target));
    }
}
