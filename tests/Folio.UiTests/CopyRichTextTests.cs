using System.Text;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Patterns;
using FlaUI.Core.Tools;
using Folio.Core.Export;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// FlaUI smoke test of File &gt; Copy as Rich Text (folio-u6y.3, ADR 0620) in the real Folio.exe: the command is in the File
/// menu and enabled for a Markdown tab, and invoking it reaches the editor page over the bridge (<c>clipboard.richSelection</c>)
/// and back: with nothing selected in the rendered view the user is told so, and the document is untouched.
/// The second test selects rendered text through UI Automation's text pattern (no mouse or keyboard, ADR 0072, no-activate mode
/// ADR 0114) and reads the clipboard's HTML Format (folio-u6y.7). Folio.App.Wpf.Tests.RichClipboardPasteTests covers the RTF.
/// </summary>
public class CopyRichTextTests
{
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    [Fact]
    public void File_Copy_as_Rich_Text_asks_the_page_and_says_when_nothing_is_selected()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "relative-links-images.md");
        byte[] before = File.ReadAllBytes(file);

        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "relative-links-images.md");

        // The page answers the request: show the preview and wait for its content.
        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");
        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        FolioApp.WaitForPageElementText(host, "folio-preview", "Load for this document");

        MenuItem editMenu = FolioApp.TopMenu(window, "Menu_Edit"); // in the Edit menu since folio-tdo
        editMenu.Expand();
        AutomationElement copy = Retry.WhileNull(() => editMenu.FindFirstDescendant(cf => cf.ByAutomationId("markdown.copyRichText")), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("Edit > Copy as Rich Text did not appear.");
        Assert.Equal("Copy as Rich Text", copy.Name.Replace("_", "", StringComparison.Ordinal));
        Assert.True(copy.IsEnabled, "Copy as Rich Text must be enabled for a Markdown tab");
        copy.AsMenuItem().Invoke();

        Window message = Retry.WhileNull(() => FolioApp.TryDialog(window, "ShellDialog"), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("The 'Nothing to copy' message did not appear as a modal window of the main window.");
        Assert.Equal("Nothing to copy", message.Title);
        string text = string.Join("\n", message.FindAllDescendants().Select(e => e.Name));
        Assert.Contains("rendered view", text, StringComparison.Ordinal);
        Assert.Contains("clipboard was not changed", text, StringComparison.Ordinal);
        FolioApp.Find(message, "OkButton").AsButton().Invoke();
        Assert.True(Retry.WhileTrue(() => FolioApp.TryDialog(window, "ShellDialog") is not null, FolioApp.Timeout, Poll).Result, "the message must close");

        Assert.Equal(before, File.ReadAllBytes(file));
    }

    /// <summary>
    /// A selection from the heading to the table's last cell arrives as HTML with its structure; the text outside it does not.
    /// The clipboard's text is put back afterwards (other formats the person had copied are not).
    /// </summary>
    [Fact]
    public void A_selection_in_the_rendered_view_is_copied_with_its_structure()
    {
        using var workspace = new TestWorkspace();
        string file = Path.Combine(workspace.Root, "copy.md");
        File.WriteAllText(
            file,
            "Before the selection\n\n## Copied heading\n\nSome **strong words** and a [named link](https://example.com/a).\n\n" +
            "- outer item\n  - inner item\n\n| Fruit | Count |\n| --- | --- |\n| pear | lastcell |\n\nAfter the selection\n");
        byte[] before = File.ReadAllBytes(file);

        string? saved = ClipboardText.Get();
        try
        {
            using FolioApp app = FolioApp.Launch(workspace.Args(file));
            Window window = app.WaitForWindow();
            FolioApp.WaitForTabs(window, "copy.md");
            FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
            FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");
            AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
            AutomationElement heading = FolioApp.WaitForPageElementText(host, "folio-preview", "Copied heading");
            AutomationElement last = FolioApp.WaitForPageElementText(host, "folio-preview", "lastcell");

            ClipboardText.Set("not copied yet");
            Select(heading, last);

            MenuItem editMenu = FolioApp.TopMenu(window, "Menu_Edit");
            editMenu.Expand();
            AutomationElement copy = Retry.WhileNull(() => editMenu.FindFirstDescendant(cf => cf.ByAutomationId("markdown.copyRichText")), FolioApp.Timeout, Poll).Result
                ?? throw new TimeoutException("Edit > Copy as Rich Text did not appear.");
            copy.AsMenuItem().Invoke();

            byte[] raw = Retry.WhileNull(ClipboardText.GetHtml, FolioApp.Timeout, Poll).Result
                ?? throw new TimeoutException("No HTML Format arrived on the clipboard.");
            string html = CfHtml.Parse(raw).Fragment;
            Assert.Matches("<h2[^>]*>.*Copied heading", html);
            Assert.Matches("<strong[^>]*>strong words</strong>", html);
            Assert.Matches("<a [^>]*href=\"https://example.com/a\"[^>]*>named link</a>", html);
            Assert.Matches("(?s)<ul[^>]*>.*outer item.*<ul[^>]*>.*inner item", html);
            Assert.Matches("(?s)<table.*pear.*lastcell", html);
            Assert.DoesNotContain("Before the selection", html, StringComparison.Ordinal);
            Assert.DoesNotContain("After the selection", html, StringComparison.Ordinal);
            Assert.Contains("strong words", ClipboardText.Get() ?? string.Empty, StringComparison.Ordinal); // and as plain text

            Assert.Equal(before, File.ReadAllBytes(file));
        }
        finally
        {
            if (saved is not null) ClipboardText.Set(saved);
        }
    }

    /// <summary>Selects from the start of <paramref name="first"/> to the end of <paramref name="last"/> with the page's own text pattern.</summary>
    private static void Select(AutomationElement first, AutomationElement last)
    {
        AutomationElement? page = first;
        while (page is not null && page.Properties.AutomationId.ValueOrDefault != "RootWebArea")
        {
            page = page.Parent;
        }

        ITextPattern text = page?.Patterns.Text.PatternOrDefault ?? throw new InvalidOperationException("The page offers no text pattern.");
        ITextRange range = text.RangeFromChild(first);
        range.MoveEndpointByRange(TextPatternRangeEndpoint.End, text.RangeFromChild(last), TextPatternRangeEndpoint.End);
        range.Select();
    }
}
