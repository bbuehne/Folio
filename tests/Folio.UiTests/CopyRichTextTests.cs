using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// FlaUI smoke test of File &gt; Copy as Rich Text (folio-u6y.3, ADR 0620) in the real Folio.exe: the command is in the File
/// menu and enabled for a Markdown tab, and invoking it reaches the editor page over the bridge (<c>clipboard.richSelection</c>)
/// and back: with nothing selected in the rendered view the user is told so, and the document is untouched.
/// Selecting rendered text needs mouse or keyboard input, which these tests never send (ADR 0072, no-activate mode ADR 0114),
/// so the copy of a real selection is covered by Playwright (the page), Folio.ViewModels.Tests.Editor.CopyRichTextTests (the
/// host) and Folio.App.Wpf.Tests.RichClipboardPasteTests (the clipboard and a RichTextBox paste).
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

        MenuItem fileMenu = FolioApp.TopMenu(window, "Menu_File");
        fileMenu.Expand();
        AutomationElement copy = Retry.WhileNull(() => fileMenu.FindFirstDescendant(cf => cf.ByAutomationId("markdown.copyRichText")), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("File > Copy as Rich Text did not appear.");
        Assert.Equal("Copy as Rich Text", copy.Name.Replace("_", "", StringComparison.Ordinal));
        Assert.True(copy.IsEnabled, "Copy as Rich Text must be enabled for a Markdown tab");
        copy.AsMenuItem().Invoke();

        Window message = Retry.WhileNull(() => window.ModalWindows.FirstOrDefault(w => w.AutomationId == "ShellDialog"), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("The 'Nothing to copy' message did not appear as a modal window of the main window.");
        Assert.Equal("Nothing to copy", message.Title);
        string text = string.Join("\n", message.FindAllDescendants().Select(e => e.Name));
        Assert.Contains("rendered view", text, StringComparison.Ordinal);
        Assert.Contains("clipboard was not changed", text, StringComparison.Ordinal);
        FolioApp.Find(message, "OkButton").AsButton().Invoke();
        Assert.True(Retry.WhileTrue(() => window.ModalWindows.Any(w => w.AutomationId == "ShellDialog"), FolioApp.Timeout, Poll).Result, "the message must close");

        Assert.Equal(before, File.ReadAllBytes(file));
    }
}
