using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// FlaUI smoke test of File &gt; Export &gt; PDF... and File &gt; Print... (folio-u6y.1, ADR 0610 to 0612) in the real
/// Folio.exe: both commands are in the File menu and enabled for a Markdown tab; Export to PDF asks for a path (in no-activate
/// mode the shell's own path prompt, ADR 0603), lays the exported document out in the hidden print view and writes one PDF
/// atomically, tells the user what could not be included, and leaves the source document untouched. File &gt; Print... is only
/// checked to be present and enabled: it opens the system print dialog, which this test does not drive and which would need a
/// printer. No keystrokes are sent (ADR 0072); the app runs in no-activate mode (ADR 0114).
/// </summary>
public class ExportPdfTests
{
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    [Fact]
    public void File_Export_PDF_writes_a_pdf_and_File_Print_is_offered_for_the_markdown_tab()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("markdown", "relative-links-images.md");
        Directory.CreateDirectory(Path.Combine(workspace.Root, "images"));
        workspace.CopyFixture(Path.Combine("markdown", "images"), "sample.png", Path.Combine("images", "sample.png"));
        byte[] before = File.ReadAllBytes(file);
        string target = Path.Combine(workspace.Root, "exported.pdf");

        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "relative-links-images.md");

        // The editor page must be up before the export can ask it for the document: show the preview and wait for its content.
        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");
        AutomationElement host = FolioApp.TryEditorHost(window) ?? throw new InvalidOperationException("The selected tab shows no EditorHost.");
        FolioApp.WaitForPageElementText(host, "folio-preview", "Load for this document");

        // File > Print... is there and enabled (not invoked: it opens the system print dialog).
        MenuItem fileMenu = FolioApp.TopMenu(window, "Menu_File");
        fileMenu.Expand();
        AutomationElement print = Retry.WhileNull(() => fileMenu.FindFirstDescendant(cf => cf.ByAutomationId("file.print")), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("File > Print... did not appear.");
        Assert.True(print.IsEnabled, "Print must be enabled for a Markdown tab");

        // File > Export > PDF...
        MenuItem export = (Retry.WhileNull(() => fileMenu.FindFirstDescendant(cf => cf.ByAutomationId("Menu_File_Export")), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("File > Export did not appear.")).AsMenuItem();
        export.Expand();
        AutomationElement pdf = Retry.WhileNull(() => export.FindFirstDescendant(cf => cf.ByAutomationId("file.exportPdf")), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("File > Export > PDF... did not appear.");
        Assert.True(pdf.IsEnabled, "Export to PDF must be enabled for a Markdown tab");
        pdf.AsMenuItem().Invoke();

        // The path prompt, pre-filled with the document's name in its folder.
        Window dialog = Retry.WhileNull(() => window.ModalWindows.FirstOrDefault(w => w.AutomationId == "ShellDialog"), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("The export path prompt did not appear as a modal window of the main window.");
        Assert.Equal("Export to PDF", dialog.Title);
        TextBox input = FolioApp.Find(dialog, "DialogInput").AsTextBox();
        Assert.Equal(Path.Combine(workspace.Root, "relative-links-images.pdf"), input.Text);
        input.Text = target;
        FolioApp.Find(dialog, "OkButton").AsButton().Invoke();

        // The hidden print view loads the document and the engine writes the PDF; it appears whole (atomic replace).
        Assert.True(Retry.WhileFalse(() => File.Exists(target), FolioApp.Timeout, Poll).Result, "the export must write the chosen file");
        byte[] written = ReadWhenComplete(target);
        Assert.True(written.Length > 1000, $"the PDF is suspiciously small ({written.Length} bytes)");
        Assert.Equal("%PDF-", Encoding.Latin1.GetString(written, 0, 5));
        Assert.Contains("%%EOF", Encoding.Latin1.GetString(written, Math.Max(0, written.Length - 32), Math.Min(32, written.Length)), StringComparison.Ordinal);

        // The fixture's "does not exist" image is missing on purpose: the file is written and the user is told, once.
        Window report = Retry.WhileNull(() => window.ModalWindows.FirstOrDefault(w => w.AutomationId == "ShellDialog"), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("The omissions message did not appear.");
        Assert.Equal("Exported \"relative-links-images.md\" to PDF with omissions", report.Title);
        string text = string.Join("\n", report.FindAllDescendants().Select(e => e.Name));
        Assert.Contains("1 image is not included", text, StringComparison.Ordinal);
        FolioApp.Find(report, "OkButton").AsButton().Invoke();
        Assert.True(Retry.WhileTrue(() => window.ModalWindows.Any(w => w.AutomationId == "ShellDialog"), FolioApp.Timeout, Poll).Result, "the message must close");

        Assert.Equal(before, File.ReadAllBytes(file));
        Assert.Equal(["exported.pdf"], Directory.GetFiles(workspace.Root, "*.pdf").Select(Path.GetFileName));
    }

    private static readonly string[] SiteFiles =
        ["index.html", "css/site.css", "css/base.css", "fonts/fixture.woff2", "images/sample.png", "images/mark.svg", "js/app.js"];

    /// <summary>
    /// folio-hgo (ADR 0613): an HTML tab prints and exports to PDF too, with no editor page: the host's copy of the page with
    /// scripts off goes to the hidden print view. Scripts run in the view by default, so the user is told they did not run in
    /// the PDF, along with the files the page refers to that could not be included.
    /// </summary>
    [Fact]
    public void File_Export_PDF_writes_a_pdf_of_an_html_document_and_reports_that_its_scripts_did_not_run()
    {
        using var workspace = new TestWorkspace();
        foreach (string relative in SiteFiles)
        {
            string folder = Path.GetDirectoryName(relative) ?? string.Empty;
            Directory.CreateDirectory(Path.Combine(workspace.Root, folder));
            workspace.CopyFixture(Path.Combine("html", "export-site", folder), Path.GetFileName(relative), relative);
        }

        string file = Path.Combine(workspace.Root, "index.html");
        byte[] before = File.ReadAllBytes(file);
        string target = Path.Combine(workspace.Root, "page.pdf");

        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "index.html");

        MenuItem fileMenu = FolioApp.TopMenu(window, "Menu_File");
        fileMenu.Expand();
        AutomationElement print = Retry.WhileNull(() => fileMenu.FindFirstDescendant(cf => cf.ByAutomationId("file.print")), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("File > Print... did not appear.");
        Assert.True(Retry.WhileFalse(() => print.IsEnabled, FolioApp.Timeout, Poll).Result, "Print must be enabled for an HTML tab");
        MenuItem export = (Retry.WhileNull(() => fileMenu.FindFirstDescendant(cf => cf.ByAutomationId("Menu_File_Export")), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("File > Export did not appear.")).AsMenuItem();
        export.Expand();
        AutomationElement pdf = Retry.WhileNull(() => export.FindFirstDescendant(cf => cf.ByAutomationId("file.exportPdf")), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("File > Export > PDF... did not appear.");
        Assert.True(Retry.WhileFalse(() => pdf.IsEnabled, FolioApp.Timeout, Poll).Result, "Export to PDF must be enabled for an HTML tab");
        pdf.AsMenuItem().Invoke();

        Window dialog = Retry.WhileNull(() => window.ModalWindows.FirstOrDefault(w => w.AutomationId == "ShellDialog"), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("The export path prompt did not appear as a modal window of the main window.");
        Assert.Equal("Export to PDF", dialog.Title);
        TextBox input = FolioApp.Find(dialog, "DialogInput").AsTextBox();
        Assert.Equal(Path.Combine(workspace.Root, "index.pdf"), input.Text);
        input.Text = target;
        FolioApp.Find(dialog, "OkButton").AsButton().Invoke();

        Assert.True(Retry.WhileFalse(() => File.Exists(target), FolioApp.Timeout, Poll).Result, "the export must write the chosen file");
        byte[] written = ReadWhenComplete(target);
        Assert.True(written.Length > 1000, $"the PDF is suspiciously small ({written.Length} bytes)");
        Assert.Equal("%PDF-", Encoding.Latin1.GetString(written, 0, 5));

        Window report = Retry.WhileNull(() => window.ModalWindows.FirstOrDefault(w => w.AutomationId == "ShellDialog"), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("The omissions message did not appear.");
        Assert.Equal("Exported \"index.html\" to PDF with omissions", report.Title);
        string text = string.Join("\n", report.FindAllDescendants().Select(e => e.Name));
        Assert.Contains("files, frames or objects the page refers to are not included", text, StringComparison.Ordinal);
        Assert.Contains("The page's 2 scripts did not run", text, StringComparison.Ordinal);
        FolioApp.Find(report, "OkButton").AsButton().Invoke();
        Assert.True(Retry.WhileTrue(() => window.ModalWindows.Any(w => w.AutomationId == "ShellDialog"), FolioApp.Timeout, Poll).Result, "the message must close");

        Assert.Equal(before, File.ReadAllBytes(file));
        Assert.Equal(["page.pdf"], Directory.GetFiles(workspace.Root, "*.pdf").Select(Path.GetFileName));
    }

    /// <summary>The file appears through an atomic replace, so it is whole once it exists; read it with sharing in case.</summary>
    private static byte[] ReadWhenComplete(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
