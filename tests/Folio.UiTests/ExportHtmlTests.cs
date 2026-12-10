using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// FlaUI smoke test of File &gt; Export &gt; HTML... (folio-u6y.2, ADR 0600 to 0603) in the real Folio.exe: the command is in
/// the File menu's Export submenu, asks for a path (in no-activate mode the shell's own path prompt, ADR 0603, since the
/// common Save dialog cannot be driven without taking the foreground), and writes one self-contained HTML file with the
/// document's relative image embedded as a data: URL, no script, and the source document untouched. No keystrokes are sent
/// (ADR 0072); the app runs in no-activate mode (ADR 0114).
/// </summary>
public class ExportHtmlTests
{
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    [Fact]
    public void File_Export_HTML_writes_a_self_contained_file_with_the_image_embedded()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "relative-links-images.md");
        Directory.CreateDirectory(Path.Combine(workspace.Root, "images"));
        workspace.CopyFixture(Path.Combine("markdown", "images"), "sample.png", Path.Combine("images", "sample.png"));
        byte[] before = File.ReadAllBytes(file);
        string target = Path.Combine(workspace.Root, "exported.html");

        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "relative-links-images.md");

        // The editor page must be up before the export can ask it for the file: show the preview and wait for its content.
        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");
        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        FolioApp.WaitForPageElementText(host, "folio-preview", "Load for this document");

        // File > Export > HTML...
        MenuItem fileMenu = FolioApp.TopMenu(window, "Menu_File");
        fileMenu.Expand();
        MenuItem export = (Retry.WhileNull(() => fileMenu.FindFirstDescendant(cf => cf.ByAutomationId("Menu_File_Export")), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("File > Export did not appear.")).AsMenuItem();
        export.Expand();
        AutomationElement html = Retry.WhileNull(() => export.FindFirstDescendant(cf => cf.ByAutomationId("file.exportHtml")), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("File > Export > HTML... did not appear.");
        Assert.True(html.IsEnabled, "Export to HTML must be enabled for a Markdown tab");
        html.AsMenuItem().Invoke();

        // The path prompt, pre-filled with the document's name in its folder.
        Window dialog = Retry.WhileNull(() => window.ModalWindows.FirstOrDefault(w => w.AutomationId == "ShellDialog"), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("The export path prompt did not appear as a modal window of the main window.");
        Assert.Equal("Export to HTML", dialog.Title);
        TextBox input = FolioApp.Find(dialog, "DialogInput").AsTextBox();
        Assert.Equal(Path.Combine(workspace.Root, "relative-links-images.html"), input.Text);
        input.Text = target;
        FolioApp.Find(dialog, "OkButton").AsButton().Invoke();

        Assert.True(Retry.WhileFalse(() => File.Exists(target), FolioApp.Timeout, Poll).Result, "the export must write the chosen file");
        string written = ReadWhenComplete(target);
        Assert.StartsWith("<!DOCTYPE html>", written, StringComparison.Ordinal);
        Assert.Contains("data:image/png;base64,", written, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", written, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("folio-export-image-", written, StringComparison.Ordinal);
        Assert.Contains("folio-blocked-image", written, StringComparison.Ordinal); // the fixture's remote image stays blocked

        // The fixture's "does not exist" image is missing on purpose: the file is written and the user is told, once (the blocked
        // remote image follows the document's policy and is not reported as an omission).
        Window report = Retry.WhileNull(() => window.ModalWindows.FirstOrDefault(w => w.AutomationId == "ShellDialog"), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("The omissions message did not appear.");
        Assert.Equal("Exported \"relative-links-images.md\" with omissions", report.Title);
        string text = string.Join("\n", report.FindAllDescendants().Select(e => e.Name));
        Assert.Contains("1 image is not included", text, StringComparison.Ordinal);
        Assert.Contains("does%20not%20exist.png", text, StringComparison.Ordinal);
        FolioApp.Find(report, "OkButton").AsButton().Invoke();
        Assert.True(Retry.WhileTrue(() => window.ModalWindows.Any(w => w.AutomationId == "ShellDialog"), FolioApp.Timeout, Poll).Result, "the message must close");

        Assert.Equal(before, File.ReadAllBytes(file));
    }

    /// <summary>The file appears through an atomic replace, so it is whole once it exists; read it with sharing in case.</summary>
    private static string ReadWhenComplete(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, new UTF8Encoding(false));
        return reader.ReadToEnd();
    }
}
