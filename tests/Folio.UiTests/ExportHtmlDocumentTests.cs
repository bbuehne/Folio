using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// FlaUI smoke test of File &gt; Export &gt; HTML... on an HTML document (folio-u6y.5, ADR 0630) in the real Folio.exe: the
/// command is enabled for an HTML tab, asks for a path (the shell's own prompt in no-activate mode, ADR 0603), and writes one
/// self-contained file made by the host from <c>fixtures/html/export-site</c>: the stylesheet, its import, the font, the images
/// and the script are <c>data:</c> URLs, the page's scripts sit in the sandboxed frame (scripts are on by default), nothing
/// refers to a file of the folder any more, the left-out frame and out-of-scope references are reported, and the source is
/// untouched. No keystrokes are sent (ADR 0072); the app runs in no-activate mode (ADR 0114).
/// </summary>
public class ExportHtmlDocumentTests
{
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    private static readonly string[] SiteFiles =
        ["index.html", "css/site.css", "css/base.css", "fonts/fixture.woff2", "images/sample.png", "images/mark.svg", "js/app.js"];

    [Fact]
    public void File_Export_HTML_writes_a_self_contained_copy_of_an_html_document()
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
        string target = Path.Combine(workspace.Root, "exported.html");

        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "index.html");

        // File > Export > HTML... (no editor page is needed: the host assembles the file).
        MenuItem fileMenu = FolioApp.TopMenu(window, "Menu_File");
        fileMenu.Expand();
        MenuItem export = (Retry.WhileNull(() => fileMenu.FindFirstDescendant(cf => cf.ByAutomationId("Menu_File_Export")), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("File > Export did not appear.")).AsMenuItem();
        export.Expand();
        AutomationElement html = Retry.WhileNull(() => export.FindFirstDescendant(cf => cf.ByAutomationId("file.exportHtml")), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("File > Export > HTML... did not appear.");
        Assert.True(Retry.WhileFalse(() => html.IsEnabled, FolioApp.Timeout, Poll).Result, "Export to HTML must be enabled for an HTML tab");
        html.AsMenuItem().Invoke();

        Window dialog = Retry.WhileNull(() => window.ModalWindows.FirstOrDefault(w => w.AutomationId == "ShellDialog"), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("The export path prompt did not appear as a modal window of the main window.");
        Assert.Equal("Export to HTML", dialog.Title);
        TextBox input = FolioApp.Find(dialog, "DialogInput").AsTextBox();
        Assert.Equal(Path.Combine(workspace.Root, "index-export.html"), input.Text); // never the document's own name
        input.Text = target;
        FolioApp.Find(dialog, "OkButton").AsButton().Invoke();

        Assert.True(Retry.WhileFalse(() => File.Exists(target), FolioApp.Timeout, Poll).Result, "the export must write the chosen file");
        string written = ReadWhenComplete(target);
        Assert.StartsWith("<!DOCTYPE html>", written, StringComparison.Ordinal);
        Assert.Contains("sandbox=\"allow-scripts allow-top-navigation-by-user-activation\"", written, StringComparison.Ordinal);
        Assert.Contains("data:font/woff2;base64,", written, StringComparison.Ordinal);
        Assert.Contains("data:image/png;base64,", written, StringComparison.Ordinal);
        Assert.Contains("data:image/svg+xml;base64,", written, StringComparison.Ordinal);
        Assert.Contains("data:text/css;charset=utf-8;base64,", written, StringComparison.Ordinal);
        Assert.Contains("data:text/javascript;charset=utf-8;base64,", written, StringComparison.Ordinal);
        foreach (string relative in SiteFiles.Skip(1))
        {
            Assert.DoesNotContain(Path.GetFileName(relative), written, StringComparison.Ordinal); // no reference to a folder file is left
        }

        Assert.DoesNotContain("images.example.test", written, StringComparison.Ordinal); // remote content is blocked by default
        Assert.Contains("Café 日本語", written, StringComparison.Ordinal);

        // The frame and the two out-of-scope references are left out: the file is written and the user is told, once.
        Window report = Retry.WhileNull(() => window.ModalWindows.FirstOrDefault(w => w.AutomationId == "ShellDialog"), FolioApp.Timeout, Poll).Result
            ?? throw new TimeoutException("The omissions message did not appear.");
        Assert.Equal("Exported \"index.html\" with omissions", report.Title);
        string text = string.Join("\n", report.FindAllDescendants().Select(e => e.Name));
        Assert.Contains("3 files, frames or objects the page refers to are not included", text, StringComparison.Ordinal);
        Assert.Contains("<iframe> index.html", text, StringComparison.Ordinal);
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
