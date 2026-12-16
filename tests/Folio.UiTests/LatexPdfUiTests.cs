using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// The LaTeX PDF view in the real Folio.exe (SPEC 5.5; folio-7kw.4, ADR 0203). A <c>.tex</c> file switched to Rendered asks before
/// anything is downloaded; "Not now" leaves it in Raw with a status-bar note. With a real Tectonic (opt-in, as Core's real-compile
/// tests: <c>FOLIO_LATEX_REAL_TESTS=1</c>, the pinned Tectonic and its TeX cache copied from <c>FOLIO_LATEX_TEST_DATA_DIR</c> into the
/// test's own data folder), a document that compiles shows its PDF, and one with an error lists it in the error panel, whose row
/// opens the line in Split. No keystrokes are sent (ADR 0072): menus, buttons and rows are invoked through their UIA patterns; the
/// app runs in no-activate mode (ADR 0114). Fixture originals are copied, never written.
/// </summary>
public class LatexPdfUiTests
{
    private const string NeedsRealTectonic = "Needs the pinned Tectonic and its TeX cache: runs only with FOLIO_LATEX_REAL_TESTS=1 and FOLIO_LATEX_TEST_DATA_DIR (set by CI).";

    /// <summary>xUnit SkipUnless condition.</summary>
    public static bool RealTectonic =>
        Environment.GetEnvironmentVariable("FOLIO_LATEX_REAL_TESTS") == "1"
        && Environment.GetEnvironmentVariable("FOLIO_LATEX_TEST_DATA_DIR") is { Length: > 0 } dir
        && Directory.Exists(Path.Combine(dir, "local", "Cache", "Tectonic", "bin"));

    [Fact]
    public void A_tex_file_asks_before_downloading_and_not_now_leaves_it_in_raw_with_a_note()
    {
        using var workspace = new TestWorkspace();
        string file = workspace.CopyFixture("latex", "simple.tex");
        byte[] before = File.ReadAllBytes(file);
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "simple.tex");

        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Rendered");

        AutomationElement consent = WaitForPart(window, "LatexConsentBar");
        Assert.Equal("LaTeX needs the Tectonic engine (21 MB, downloaded once from GitHub).", FolioApp.Find(consent, "LatexConsentText").Name);
        Assert.Equal("Download the Tectonic engine", FolioApp.Find(consent, "LatexDownload").Name);
        Button notNow = FolioApp.Find(consent, "LatexNotNow").AsButton();
        Assert.Equal("Not now", notNow.Name);
        FolioApp.WaitForStatus(window, "StatusLatex", e => e.Name == "LaTeX: not compiled (Tectonic not downloaded)");

        notNow.Invoke();

        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Raw");
        FolioApp.WaitForStatus(window, "StatusLatex", e => e.Name == "LaTeX: not compiled (Tectonic not downloaded)");
        Assert.False(Directory.Exists(Path.Combine(workspace.DataDir, "local", "Cache", "Tectonic", "bin", "0.17.0")), "nothing may be downloaded");
        Assert.Equal(before, File.ReadAllBytes(file));
    }

    [Fact(SkipUnless = nameof(RealTectonic), Skip = NeedsRealTectonic)]
    public void A_compiled_tex_file_shows_its_pdf()
    {
        using var workspace = new TestWorkspace();
        CopyTectonic(workspace);
        string file = workspace.CopyFixture("latex", "simple.tex");
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "simple.tex");

        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        AutomationElement page = WaitForPart(window, "PdfRenderedView");
        Assert.Equal("Compiled PDF", page.Name);
        FolioApp.WaitForStatus(window, "StatusLatex", e => e.Name == "LaTeX: compiled");
    }

    [Fact(SkipUnless = nameof(RealTectonic), Skip = NeedsRealTectonic)]
    public void The_error_panel_lists_the_error_and_its_row_opens_the_line_beside_the_pdf()
    {
        using var workspace = new TestWorkspace();
        CopyTectonic(workspace);
        string file = workspace.CopyFixture("latex", "error.tex");
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "error.tex");

        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        AutomationElement list = WaitForPart(window, "LatexProblems");
        Assert.Equal("LaTeX errors and warnings", list.Name);
        AutomationElement row = Retry.WhileNull(
            () => list.FindAllChildren().FirstOrDefault(c => c.Name.StartsWith("Error: error.tex:", StringComparison.Ordinal)),
            FolioApp.Timeout,
            TimeSpan.FromMilliseconds(250)).Result ?? throw new TimeoutException("No error row for error.tex appeared.");
        Assert.True(row.Patterns.Invoke.IsSupported);

        row.Patterns.Invoke.Pattern.Invoke();

        FolioApp.WaitForStatus(window, "StatusViewMode", e => e.Name == "View mode: Split");
        FolioApp.WaitForStatus(window, "StatusLatex", e => e.Name.StartsWith("LaTeX: ", StringComparison.Ordinal) && e.Name.Contains("error", StringComparison.Ordinal));
    }

    /// <summary>
    /// folio-06s.2 (SPEC 5.8, ADR 0830): File &gt; Export &gt; PDF... of a compiled <c>.tex</c> writes the compiled PDF byte for byte
    /// (the same file the build left in its <c>out</c> folder), through the shell's path prompt, and leaves the source untouched.
    /// File &gt; Print... is only checked to be present and enabled: it opens the system print dialog, which needs a printer.
    /// </summary>
    [Fact(SkipUnless = nameof(RealTectonic), Skip = NeedsRealTectonic)]
    public void File_Export_PDF_of_a_compiled_tex_file_writes_the_compiled_pdf_and_File_Print_is_offered()
    {
        var poll = TimeSpan.FromMilliseconds(100);
        using var workspace = new TestWorkspace();
        CopyTectonic(workspace);
        string file = workspace.CopyFixture("latex", "simple.tex");
        byte[] before = File.ReadAllBytes(file);
        string target = Path.Combine(workspace.Root, "exported.pdf");
        using FolioApp app = FolioApp.Launch(workspace.Args(file));
        Window window = app.WaitForWindow();
        FolioApp.WaitForTabs(window, "simple.tex");

        FolioApp.InvokeMenu(window, "Menu_View", "view.rendered");
        WaitForPart(window, "PdfRenderedView");
        FolioApp.WaitForStatus(window, "StatusLatex", e => e.Name == "LaTeX: compiled");

        MenuItem fileMenu = FolioApp.TopMenu(window, "Menu_File");
        fileMenu.Expand();
        AutomationElement print = Retry.WhileNull(() => fileMenu.FindFirstDescendant(cf => cf.ByAutomationId("file.print")), FolioApp.Timeout, poll).Result
            ?? throw new TimeoutException("File > Print... did not appear.");
        Assert.True(Retry.WhileFalse(() => print.IsEnabled, FolioApp.Timeout, poll).Result, "Print must be enabled for a LaTeX tab");
        MenuItem export = (Retry.WhileNull(() => fileMenu.FindFirstDescendant(cf => cf.ByAutomationId("Menu_File_Export")), FolioApp.Timeout, poll).Result
            ?? throw new TimeoutException("File > Export did not appear.")).AsMenuItem();
        export.Expand();
        AutomationElement pdf = Retry.WhileNull(() => export.FindFirstDescendant(cf => cf.ByAutomationId("file.exportPdf")), FolioApp.Timeout, poll).Result
            ?? throw new TimeoutException("File > Export > PDF... did not appear.");
        Assert.True(pdf.IsEnabled, "Export to PDF must be enabled for a LaTeX tab");
        pdf.AsMenuItem().Invoke();

        Window dialog = Retry.WhileNull(() => window.ModalWindows.FirstOrDefault(w => w.AutomationId == "ShellDialog"), FolioApp.Timeout, poll).Result
            ?? throw new TimeoutException("The export path prompt did not appear as a modal window of the main window.");
        Assert.Equal("Export to PDF", dialog.Title);
        TextBox input = FolioApp.Find(dialog, "DialogInput").AsTextBox();
        Assert.Equal(Path.Combine(workspace.Root, "simple.pdf"), input.Text);
        input.Text = target;
        FolioApp.Find(dialog, "OkButton").AsButton().Invoke();

        Assert.True(Retry.WhileFalse(() => File.Exists(target), FolioApp.Timeout, poll).Result, "the export must write the chosen file");
        byte[] written;
        using (var stream = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var memory = new MemoryStream())
        {
            stream.CopyTo(memory);
            written = memory.ToArray();
        }

        // Byte for byte the PDF Tectonic wrote: the build's out folder under the test's data folder (ADR 0202).
        string compiled = Directory.EnumerateFiles(Path.Combine(workspace.DataDir, "local", "Cache", "Tectonic", "builds"), "simple.pdf", SearchOption.AllDirectories)
            .Single(p => string.Equals(Path.GetFileName(Path.GetDirectoryName(p)), "out", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(File.ReadAllBytes(compiled), written);
        Assert.Equal(before, File.ReadAllBytes(file));
        Assert.DoesNotContain(window.ModalWindows, w => w.AutomationId == "ShellDialog"); // no error and no question: the document is saved
        Assert.Equal(["exported.pdf"], Directory.GetFiles(workspace.Root, "*.pdf").Select(Path.GetFileName));
    }

    /// <summary>The pinned Tectonic and its TeX cache, from the real-test data dir into this test's data dir (no download).</summary>
    private static void CopyTectonic(TestWorkspace workspace)
    {
        string from = Path.Combine(Environment.GetEnvironmentVariable("FOLIO_LATEX_TEST_DATA_DIR")!, "local", "Cache", "Tectonic");
        string to = Path.Combine(workspace.DataDir, "local", "Cache", "Tectonic");
        foreach (string folder in new[] { "bin", "cache" })
        {
            string source = Path.Combine(from, folder);
            if (!Directory.Exists(source)) continue;
            foreach (string path in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                if (path.EndsWith(".lock", StringComparison.OrdinalIgnoreCase)) continue;
                string target = Path.Combine(to, folder, Path.GetRelativePath(source, path));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(path, target);
            }
        }
    }

    /// <summary>A part of the selected tab's PDF view, found children-only below the EditorHost without entering any Chromium window.</summary>
    private static AutomationElement WaitForPart(Window window, string automationId)
    {
        AutomationElement? found = Retry.WhileNull(
            () => FolioApp.TryEditorHost(window) is { } host ? FindChildDeep(host, automationId, depth: 8) : null,
            FolioApp.Timeout,
            TimeSpan.FromMilliseconds(250)).Result;
        return found ?? throw new TimeoutException($"No '{automationId}' appeared in the PDF view.");
    }

    private static AutomationElement? FindChildDeep(AutomationElement root, string automationId, int depth)
    {
        if (depth == 0)
        {
            return null;
        }

        foreach (AutomationElement child in root.FindAllChildren())
        {
            if (child.Properties.AutomationId.ValueOrDefault == automationId)
            {
                return child;
            }

            string? className = child.Properties.ClassName.ValueOrDefault;
            if (className is not null && className.StartsWith("Chrome", StringComparison.Ordinal))
            {
                continue;
            }

            if (FindChildDeep(child, automationId, depth - 1) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
