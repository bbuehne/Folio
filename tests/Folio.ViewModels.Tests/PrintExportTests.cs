using System.Text;
using Folio.Core.Documents;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;
using static Folio.ViewModels.Tests.WindowViewModelTests;
using TextEdit = Folio.Core.Documents.TextEdit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// File &gt; Export &gt; PDF and File &gt; Print (folio-u6y.1, ADR 0610 to 0612) from the tab down to the shell seam: the save
/// dialog (title, name, folder, filter), the export document asked of the page, the request the printer gets (title, layout
/// from the settings, backgrounds forced for a dark document), the atomic write, cancel, every failure shown with nothing
/// written or printed, the commands and when they are enabled. The engine behind the seam (a hidden WebView2) is covered by
/// Folio.App.Wpf.Tests; the file write by Folio.Core.Tests; the page's document by Vitest and Playwright.
/// </summary>
public sealed class PrintExportTests : IDisposable
{
    private const string LightHtml = "<!DOCTYPE html>\n<html data-folio-theme=\"light\">\n<head></head><body><article>Notes</article></body></html>\n";
    private const string DarkHtml = "<!DOCTYPE html>\n<html data-folio-theme=\"dark\">\n<head></head><body><article>Notes</article></body></html>\n";
    private static readonly byte[] Pdf = [.. "%PDF-1.7\n%%EOF\n"u8, 0x00, 0xFF, 0x80];

    private readonly TempDir _dir = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakePrinter _printer = new();
    private readonly FakePage _page = new();

    public void Dispose() => _dir.Dispose();

    private async Task<DocumentTabViewModel> OpenTabAsync(string name = "notes.md", string text = "# Notes\n", PrintSettings? settings = null, bool printing = true, bool page = true)
    {
        string path = _dir.Write(name, text);
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: Ct);
        var tab = new DocumentTabViewModel(load.Document!, _dialogs);
        if (printing)
        {
            tab.PrintServicesLocator = () => new PrintServices(_printer, settings ?? new PrintSettings());
        }

        if (page)
        {
            tab.PageLink = _page;
        }

        return tab;
    }

    private string Target(string name = "notes.pdf") => _dir.File(name);

    // ---- Export to PDF ----

    [Fact]
    public async Task Exporting_asks_for_a_path_asks_the_page_for_the_document_lays_it_out_and_writes_the_pdf_atomically()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        _page.Document = new HtmlExportDocument(LightHtml, 7, 1, 0, [], 0);
        _printer.PdfAnswer = Pdf;
        _dialogs.SaveAsAnswers.Enqueue(Target("out.pdf"));
        byte[] source = await File.ReadAllBytesAsync(tab.FilePath!, Ct);

        Assert.True(await tab.ExportPdfAsync(Ct));

        SaveFileRequest request = Assert.Single(_dialogs.SaveRequests);
        Assert.Equal("Export to PDF", request.Title);
        Assert.Equal("notes.pdf", request.SuggestedFileName);
        Assert.Equal(_dir.Path, request.InitialDirectory);
        Assert.Equal(["pdf"], Assert.Single(request.Filters).Extensions);
        Assert.Equal(1, _page.Exports);
        PrintDocumentRequest rendered = Assert.Single(_printer.Rendered);
        Assert.Equal(LightHtml, rendered.Html);
        Assert.Equal("notes.md", rendered.Title);
        Assert.Equal(Pdf, await File.ReadAllBytesAsync(Target("out.pdf"), Ct));
        Assert.Empty(_dialogs.Errors);
        Assert.Equal(source, await File.ReadAllBytesAsync(tab.FilePath!, Ct)); // the document is never written
        Assert.False(tab.IsDirty);
        Assert.Equal(["notes.md", "out.pdf"], Directory.GetFiles(_dir.Path).Select(Path.GetFileName).Order()); // no temp file left
    }

    [Fact]
    public async Task The_layout_comes_from_the_print_settings()
    {
        var settings = new PrintSettings { PageSize = PrintPageSize.A4, Orientation = PrintOrientation.Landscape, MarginMm = 10, Backgrounds = false, HeaderAndFooter = true };
        DocumentTabViewModel tab = await OpenTabAsync(settings: settings);
        _page.Document = new HtmlExportDocument(LightHtml, 1, 0, 0, [], 0);
        _printer.PdfAnswer = Pdf;
        _dialogs.SaveAsAnswers.Enqueue(Target());

        Assert.True(await tab.ExportPdfAsync(Ct));

        Core.Export.PdfPageLayout layout = Assert.Single(_printer.Rendered).Layout;
        Assert.Equal(11.6929, layout.WidthInches, 3); // landscape A4: the long side is the width
        Assert.Equal(8.2677, layout.HeightInches, 3);
        Assert.Equal(10 / 25.4, layout.MarginInches, 6);
        Assert.False(layout.Backgrounds);
        Assert.True(layout.HeaderAndFooter);
    }

    [Theory]
    [InlineData(LightHtml, false, false)]
    [InlineData(LightHtml, true, true)]
    [InlineData(DarkHtml, false, true)] // light text on white paper would vanish: backgrounds are printed whatever the setting says
    [InlineData(DarkHtml, true, true)]
    public async Task Backgrounds_follow_the_setting_except_that_a_dark_document_always_keeps_its_page(string html, bool setting, bool expected)
    {
        DocumentTabViewModel tab = await OpenTabAsync(settings: new PrintSettings { Backgrounds = setting });
        _page.Document = new HtmlExportDocument(html, 1, 0, 0, [], 0);
        _printer.PdfAnswer = Pdf;
        _dialogs.SaveAsAnswers.Enqueue(Target());

        Assert.True(await tab.ExportPdfAsync(Ct));

        Assert.Equal(expected, Assert.Single(_printer.Rendered).Layout.Backgrounds);
    }

    // ---- print.theme (folio-pq3, ADR 0614) ----

    [Fact]
    public void Print_theme_defaults_to_light()
    {
        Assert.Equal(PrintTheme.Light, new PrintSettings().Theme);
        Assert.Equal(PrintTheme.Light, FolioSettings.Defaults.Print.Theme);
    }

    [Fact]
    public async Task By_default_the_page_is_asked_for_a_light_document_and_the_view_prefers_light_for_pdf_and_print()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        _page.Document = new HtmlExportDocument(LightHtml, 1, 0, 0, [], 0);
        _printer.PdfAnswer = Pdf;
        _dialogs.SaveAsAnswers.Enqueue(Target());

        Assert.True(await tab.ExportPdfAsync(Ct));
        Assert.True(await tab.PrintAsync(Ct));

        Assert.Equal<Core.Bridge.Protocol.ThemeMode?>([Core.Bridge.Protocol.ThemeMode.Light, Core.Bridge.Protocol.ThemeMode.Light], _page.Themes);
        Assert.True(Assert.Single(_printer.Rendered).PreferLightColorScheme);
        Assert.True(Assert.Single(_printer.Printed).PreferLightColorScheme);
        Assert.True(Assert.Single(_printer.Rendered).Layout.Backgrounds); // the setting's default; the light file forces nothing
    }

    [Fact]
    public async Task With_print_theme_document_the_page_keeps_its_theme_and_a_dark_document_prints_dark_with_its_backgrounds()
    {
        DocumentTabViewModel tab = await OpenTabAsync(settings: new PrintSettings { Theme = PrintTheme.Document, Backgrounds = false });
        _page.Document = new HtmlExportDocument(DarkHtml, 1, 0, 0, [], 0);
        _printer.PdfAnswer = Pdf;
        _dialogs.SaveAsAnswers.Enqueue(Target());

        Assert.True(await tab.ExportPdfAsync(Ct));

        Assert.Equal([null], _page.Themes); // the field is left out: the page's theme now
        PrintDocumentRequest request = Assert.Single(_printer.Rendered);
        Assert.False(request.PreferLightColorScheme);
        Assert.True(request.Layout.Backgrounds); // ADR 0610: light text must not land on white paper
    }

    [Fact]
    public async Task Exporting_to_html_never_asks_for_a_theme_whatever_print_theme_says()
    {
        DocumentTabViewModel tab = await OpenTabAsync(settings: new PrintSettings { Theme = PrintTheme.Light });
        _page.Document = new HtmlExportDocument(DarkHtml, 1, 0, 0, [], 0);
        _dialogs.SaveAsAnswers.Enqueue(_dir.File("notes-export.html"));

        Assert.True(await tab.ExportHtmlAsync(Ct));

        Assert.Equal([null], _page.Themes); // an HTML file is written in the app's theme (ADR 0602)
    }

    [Theory]
    [InlineData(PrintTheme.Light, true)]
    [InlineData(PrintTheme.Document, false)]
    public async Task An_html_document_prefers_the_light_color_scheme_only_for_print_theme_light(PrintTheme theme, bool expected)
    {
        DocumentTabViewModel tab = await OpenHtmlAsync(settings: new PrintSettings { Theme = theme });

        Assert.True(await tab.PrintAsync(Ct));

        PrintDocumentRequest request = Assert.Single(_printer.Printed);
        Assert.Equal(expected, request.PreferLightColorScheme);
        Assert.Equal(0, _page.Exports); // the page is not restyled: no Folio theme is applied to it
    }

    [Fact]
    public async Task Cancelling_the_dialog_does_nothing()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        _dialogs.SaveAsAnswers.Enqueue(null);

        Assert.False(await tab.ExportPdfAsync(Ct));

        Assert.Equal(0, _page.Exports);
        Assert.Empty(_printer.Rendered);
        Assert.Empty(_dialogs.Errors);
        Assert.Equal(["notes.md"], Directory.GetFiles(_dir.Path).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Choosing_the_document_itself_is_refused_and_nothing_is_written()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        _dialogs.SaveAsAnswers.Enqueue(tab.FilePath!.ToUpperInvariant());

        Assert.False(await tab.ExportPdfAsync(Ct));

        (string title, string message) = Assert.Single(_dialogs.Errors);
        Assert.Contains("notes.md", title, StringComparison.Ordinal);
        Assert.Contains("replace the document itself", message, StringComparison.Ordinal);
        Assert.Equal(0, _page.Exports);
        Assert.Equal("# Notes\n", await File.ReadAllTextAsync(tab.FilePath!, Ct));
    }

    [Fact]
    public async Task A_printer_failure_is_reported_and_an_existing_file_is_left_alone()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        _page.Document = new HtmlExportDocument(LightHtml, 1, 0, 0, [], 0);
        _printer.PdfError = "The print engine failed: it stopped.";
        File.WriteAllBytes(Target("out.pdf"), Pdf);
        byte[] before = await File.ReadAllBytesAsync(Target("out.pdf"), Ct);
        _dialogs.SaveAsAnswers.Enqueue(Target("out.pdf"));

        Assert.False(await tab.ExportPdfAsync(Ct));

        (string title, string message) = Assert.Single(_dialogs.Errors);
        Assert.Equal("Could not export \"notes.md\" to PDF", title);
        Assert.Equal("The print engine failed: it stopped. Nothing was written.", message);
        Assert.Equal(before, await File.ReadAllBytesAsync(Target("out.pdf"), Ct));
    }

    [Fact]
    public async Task A_page_that_cannot_make_the_document_is_reported_with_its_reason()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        _page.Error = "The page refused the export: too large.";
        _dialogs.SaveAsAnswers.Enqueue(Target());

        Assert.False(await tab.ExportPdfAsync(Ct));

        Assert.Equal("The page refused the export: too large. Nothing was written.", Assert.Single(_dialogs.Errors).Message);
        Assert.Empty(_printer.Rendered);
        Assert.False(File.Exists(Target()));
    }

    [Fact]
    public async Task Without_a_ready_editor_page_the_export_says_so()
    {
        DocumentTabViewModel tab = await OpenTabAsync(page: false);
        _dialogs.SaveAsAnswers.Enqueue(Target());

        Assert.False(await tab.ExportPdfAsync(Ct));

        Assert.Contains("editor is not ready", Assert.Single(_dialogs.Errors).Message, StringComparison.Ordinal);
        Assert.Empty(_printer.Rendered);
    }

    [Fact]
    public async Task Without_a_print_service_the_export_says_printing_is_not_available()
    {
        DocumentTabViewModel tab = await OpenTabAsync(printing: false);
        _dialogs.SaveAsAnswers.Enqueue(Target());

        Assert.False(await tab.ExportPdfAsync(Ct));

        Assert.Contains("Printing is not available", Assert.Single(_dialogs.Errors).Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Target()));
    }

    [Fact]
    public async Task A_write_failure_is_reported_and_nothing_is_left_behind()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        _page.Document = new HtmlExportDocument(LightHtml, 1, 0, 0, [], 0);
        _printer.PdfAnswer = Pdf;
        string missingFolder = Path.Combine(_dir.Path, "missing", "out.pdf");
        _dialogs.SaveAsAnswers.Enqueue(missingFolder);

        Assert.False(await tab.ExportPdfAsync(Ct));

        (_, string message) = Assert.Single(_dialogs.Errors);
        Assert.Contains(missingFolder, message, StringComparison.Ordinal);
        Assert.Contains("An existing file there is unchanged", message, StringComparison.Ordinal);
        Assert.Equal(["notes.md"], Directory.GetFiles(_dir.Path).Select(Path.GetFileName));
    }

    [Fact]
    public async Task An_engine_that_returns_something_other_than_a_pdf_never_replaces_the_target()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        _page.Document = new HtmlExportDocument(LightHtml, 1, 0, 0, [], 0);
        _printer.PdfAnswer = Encoding.UTF8.GetBytes("<html>not a pdf</html>");
        File.WriteAllBytes(Target("out.pdf"), Pdf);
        _dialogs.SaveAsAnswers.Enqueue(Target("out.pdf"));

        Assert.False(await tab.ExportPdfAsync(Ct));

        Assert.Single(_dialogs.Errors);
        Assert.Equal(Pdf, await File.ReadAllBytesAsync(Target("out.pdf"), Ct));
    }

    [Fact]
    public async Task Missing_images_and_diagram_errors_are_reported_after_the_file_is_written()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        _page.Document = new HtmlExportDocument(LightHtml, 1, 1, 2, ["images/a.png: not found", "images/b.png: not found"], 3);
        _printer.PdfAnswer = Pdf;
        _dialogs.SaveAsAnswers.Enqueue(Target());

        Assert.True(await tab.ExportPdfAsync(Ct));

        Assert.True(File.Exists(Target()));
        (string title, string message) = Assert.Single(_dialogs.Errors);
        Assert.Equal("Exported \"notes.md\" to PDF with omissions", title);
        Assert.Contains("2 images are not included", message, StringComparison.Ordinal);
        Assert.Contains("images/a.png: not found", message, StringComparison.Ordinal);
        Assert.Contains("3 diagrams, charts, maps or formulas", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_untitled_markdown_tab_exports_under_its_title_with_no_folder()
    {
        var tab = DocumentTabViewModel.CreateUntitled(3, _dialogs);
        tab.PrintServicesLocator = () => new PrintServices(_printer, new PrintSettings());
        tab.PageLink = _page;
        _page.Document = new HtmlExportDocument(LightHtml, 1, 0, 0, [], 0);
        _printer.PdfAnswer = Pdf;
        _dialogs.SaveAsAnswers.Enqueue(Target("untitled.pdf"));

        Assert.True(tab.CanExportPdf);
        Assert.True(await tab.ExportPdfAsync(Ct));

        SaveFileRequest request = Assert.Single(_dialogs.SaveRequests);
        Assert.Equal(tab.Title + ".pdf", request.SuggestedFileName);
        Assert.Null(request.InitialDirectory);
        Assert.Equal(Pdf, await File.ReadAllBytesAsync(Target("untitled.pdf"), Ct));
    }

    // ---- Print ----

    [Fact]
    public async Task Printing_asks_the_page_for_the_document_and_hands_it_to_the_printer_without_a_path_dialog()
    {
        var settings = new PrintSettings { MarginMm = 15 };
        DocumentTabViewModel tab = await OpenTabAsync(settings: settings);
        _page.Document = new HtmlExportDocument(LightHtml, 1, 0, 0, [], 0);

        Assert.True(await tab.PrintAsync(Ct));

        Assert.Empty(_dialogs.SaveRequests);
        PrintDocumentRequest request = Assert.Single(_printer.Printed);
        Assert.Equal(LightHtml, request.Html);
        Assert.Equal("notes.md", request.Title);
        Assert.Equal(15 / 25.4, request.Layout.MarginInches, 6);
        Assert.Empty(_dialogs.Errors);
        Assert.Equal("# Notes\n", await File.ReadAllTextAsync(tab.FilePath!, Ct));
        Assert.False(tab.IsDirty);
    }

    [Fact]
    public async Task Closing_the_print_dialog_is_not_an_error()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        _page.Document = new HtmlExportDocument(LightHtml, 1, 0, 0, [], 0);
        _printer.PrintAnswer = new PrintResult(PrintStatus.Cancelled);

        Assert.False(await tab.PrintAsync(Ct));

        Assert.Single(_printer.Printed);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task A_print_failure_is_reported_with_its_reason()
    {
        DocumentTabViewModel tab = await OpenTabAsync();
        _page.Document = new HtmlExportDocument(LightHtml, 1, 0, 0, [], 0);
        _printer.PrintAnswer = new PrintResult(PrintStatus.Failed, "The printer \"Office\" is not available (it may be offline or in an error state).");

        Assert.False(await tab.PrintAsync(Ct));

        (string title, string message) = Assert.Single(_dialogs.Errors);
        Assert.Equal("Could not print \"notes.md\"", title);
        Assert.Equal("The printer \"Office\" is not available (it may be offline or in an error state). Nothing was printed.", message);
    }

    [Fact]
    public async Task Print_reports_a_page_that_cannot_make_the_document_a_missing_page_and_a_missing_service()
    {
        DocumentTabViewModel failing = await OpenTabAsync();
        _page.Error = "The editor closed or reloaded during the export.";
        Assert.False(await failing.PrintAsync(Ct));
        Assert.Equal("The editor closed or reloaded during the export. Nothing was printed.", Assert.Single(_dialogs.Errors).Message);

        _dialogs.Errors.Clear();
        DocumentTabViewModel noPage = await OpenTabAsync("b.md", page: false);
        Assert.False(await noPage.PrintAsync(Ct));
        Assert.Contains("editor is not ready", Assert.Single(_dialogs.Errors).Message, StringComparison.Ordinal);

        _dialogs.Errors.Clear();
        DocumentTabViewModel noService = await OpenTabAsync("c.md", printing: false);
        Assert.False(await noService.PrintAsync(Ct));
        Assert.Contains("Printing is not available", Assert.Single(_dialogs.Errors).Message, StringComparison.Ordinal);

        Assert.Empty(_printer.Printed);
    }

    // ---- HTML documents (folio-hgo, ADR 0613) ----

    private const string ScriptedPage = "<!DOCTYPE html><html><head><title>P</title><link rel=\"stylesheet\" href=\"s.css\"></head><body>"
        + "<h1>Page</h1><noscript><p>shown without scripts</p></noscript><script>document.body.append('drawn');</script>"
        + "<script src=\"app.js\"></script></body></html>\n";

    private async Task<DocumentTabViewModel> OpenHtmlAsync(string text = ScriptedPage, PrintSettings? settings = null)
    {
        _dir.Write("s.css", "h1 { color: rgb(1, 2, 3); }");
        _dir.Write("app.js", "document.title = 'ran';");
        DocumentTabViewModel tab = await OpenTabAsync("page.html", text, settings, page: false); // no editor page is needed
        return tab;
    }

    [Fact]
    public async Task An_html_document_exports_to_pdf_from_the_hosts_copy_of_the_page_with_scripts_off_and_no_editor_page()
    {
        DocumentTabViewModel tab = await OpenHtmlAsync();
        _printer.PdfAnswer = Pdf;
        _dialogs.SaveAsAnswers.Enqueue(Target("page.pdf"));
        byte[] source = await File.ReadAllBytesAsync(tab.FilePath!, Ct);

        Assert.True(await tab.ExportPdfAsync(Ct));

        Assert.Equal("page.pdf", Assert.Single(_dialogs.SaveRequests).SuggestedFileName);
        Assert.Equal(0, _page.Exports);
        PrintDocumentRequest rendered = Assert.Single(_printer.Rendered);
        Assert.Equal("page.html", rendered.Title);
        Assert.StartsWith("<!DOCTYPE html>", rendered.Html, StringComparison.Ordinal);
        Assert.Contains("h1 { color: rgb(1, 2, 3); }", rendered.Html, StringComparison.Ordinal); // the folder's stylesheet is inline
        Assert.DoesNotContain("<script", rendered.Html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<iframe", rendered.Html, StringComparison.Ordinal); // never the scripts frame: it would print as one clipped page
        Assert.Contains("script-src 'none'", rendered.Html, StringComparison.Ordinal);
        Assert.Contains("shown without scripts", rendered.Html, StringComparison.Ordinal);
        Assert.Equal(Pdf, await File.ReadAllBytesAsync(Target("page.pdf"), Ct));
        Assert.Equal(source, await File.ReadAllBytesAsync(tab.FilePath!, Ct));

        // Scripts run in the view by default: the user is told that what they draw is not in the PDF.
        (string title, string message) = Assert.Single(_dialogs.Errors);
        Assert.Equal("Exported \"page.html\" to PDF with omissions", title);
        Assert.Contains("The page's 2 scripts did not run", message, StringComparison.Ordinal);
        Assert.DoesNotContain("files, frames or objects", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_scripts_off_in_the_view_the_pdf_shows_what_the_view_shows_and_nothing_is_reported()
    {
        DocumentTabViewModel tab = await OpenHtmlAsync();
        tab.HtmlScriptsOverride = false;
        _printer.PdfAnswer = Pdf;
        _dialogs.SaveAsAnswers.Enqueue(Target("page.pdf"));

        Assert.True(await tab.ExportPdfAsync(Ct));

        Assert.DoesNotContain("<script", Assert.Single(_printer.Rendered).Html, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task A_page_without_scripts_reports_only_the_files_it_could_not_include()
    {
        DocumentTabViewModel tab = await OpenHtmlAsync("<!DOCTYPE html><html><body><img src=\"missing.png\"><iframe src=\"x.html\"></iframe></body></html>\n");
        _printer.PdfAnswer = Pdf;
        _dialogs.SaveAsAnswers.Enqueue(Target("page.pdf"));

        Assert.True(await tab.ExportPdfAsync(Ct));

        string message = Assert.Single(_dialogs.Errors).Message;
        Assert.Contains("2 files, frames or objects the page refers to are not included", message, StringComparison.Ordinal);
        Assert.Contains("missing.png", message, StringComparison.Ordinal);
        Assert.DoesNotContain("did not run", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_html_documents_backgrounds_follow_the_setting_and_are_never_forced(bool setting)
    {
        DocumentTabViewModel tab = await OpenHtmlAsync("<!DOCTYPE html><html><body style=\"background:#000;color:#fff\">dark page</body></html>\n",
            new PrintSettings { Backgrounds = setting, PageSize = PrintPageSize.A5 });
        _printer.PdfAnswer = Pdf;
        _dialogs.SaveAsAnswers.Enqueue(Target("page.pdf"));

        Assert.True(await tab.ExportPdfAsync(Ct));

        Core.Export.PdfPageLayout layout = Assert.Single(_printer.Rendered).Layout;
        Assert.Equal(setting, layout.Backgrounds); // the page is not a Folio theme: no "dark document" rule applies
        Assert.Equal(148 / 25.4, layout.WidthInches, 3);
    }

    [Fact]
    public async Task Printing_an_html_document_prints_the_buffer_with_unsaved_edits_and_never_writes_the_document()
    {
        DocumentTabViewModel tab = await OpenHtmlAsync();
        byte[] before = await File.ReadAllBytesAsync(tab.FilePath!, Ct);
        tab.ApplyEdits([new TextEdit(1, 1, 1, 1, "<!-- unsaved édition -->")]);

        Assert.True(await tab.PrintAsync(Ct));

        PrintDocumentRequest printed = Assert.Single(_printer.Printed);
        Assert.Contains("<!-- unsaved édition -->", printed.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", printed.Html, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_dialogs.Errors); // omissions are reported after a PDF only (ADR 0611)
        Assert.Empty(_dialogs.SaveRequests);
        Assert.Equal(before, await File.ReadAllBytesAsync(tab.FilePath!, Ct));
        Assert.True(tab.IsDirty);
    }

    [Fact]
    public async Task An_html_document_whose_editor_text_cannot_be_confirmed_is_not_printed()
    {
        DocumentTabViewModel tab = await OpenHtmlAsync();
        tab.SaveVerifier = _ => Task.FromResult(false);

        Assert.False(await tab.PrintAsync(Ct));

        (string title, string message) = Assert.Single(_dialogs.Errors);
        Assert.Equal("Could not print \"page.html\"", title);
        Assert.Equal("The editor's text could not be confirmed. Try again. Nothing was printed.", message);
        Assert.Empty(_printer.Printed);
    }

    [Fact]
    public async Task An_html_document_without_a_print_service_says_printing_is_not_available()
    {
        string path = _dir.Write("page.html", "<p>x</p>");
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: Ct);
        var tab = new DocumentTabViewModel(load.Document!, _dialogs);
        _dialogs.SaveAsAnswers.Enqueue(Target("page.pdf"));

        Assert.False(await tab.ExportPdfAsync(Ct));

        Assert.Contains("Printing is not available", Assert.Single(_dialogs.Errors).Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Target("page.pdf")));
    }

    // ---- which documents ----

    // HTML documents can since folio-hgo (ADR 0613), LaTeX documents (their compiled PDF) since folio-06s.2 (ADR 0830); their
    // cases are below and in Latex/LatexPrintExportTests.
    [Theory]
    [InlineData("data.csv")]
    [InlineData("notes.txt")]
    public async Task Only_markdown_html_and_latex_documents_can_be_exported_or_printed(string name)
    {
        DocumentTabViewModel tab = await OpenTabAsync(name, "x\n");

        Assert.False(tab.CanExportPdf);
        Assert.False(tab.CanPrint);
        Assert.False(await tab.ExportPdfAsync(Ct));
        Assert.False(await tab.PrintAsync(Ct));

        Assert.Empty(_dialogs.SaveRequests);
        Assert.Empty(_dialogs.Errors);
        Assert.Equal(0, _page.Exports);
        Assert.Empty(_printer.Rendered);
        Assert.Empty(_printer.Printed);
    }

    [Theory]
    [InlineData("a.md")]
    [InlineData("a.markdown")]
    [InlineData("page.html")]
    [InlineData("page.htm")]
    [InlineData("paper.tex")]
    public async Task Markdown_html_and_latex_documents_can(string name)
    {
        DocumentTabViewModel tab = await OpenTabAsync(name);

        Assert.True(tab.CanExportPdf);
        Assert.True(tab.CanPrint);
    }

    // ---- commands and wiring ----

    [Fact]
    public async Task The_commands_are_registered_in_the_File_category_and_follow_the_active_document()
    {
        using var t = new TestApp();
        Assert.True(t.App.Commands.TryGet(CommandIds.FileExportPdf, out FolioCommand? exportPdf));
        Assert.True(t.App.Commands.TryGet(CommandIds.FilePrint, out FolioCommand? print));
        Assert.Equal("Export to PDF...", exportPdf!.DisplayName);
        Assert.Equal("Print...", print!.DisplayName);
        Assert.Equal("File", exportPdf.Category);
        Assert.Equal("File", print.Category);
        Assert.Null(exportPdf.DefaultGesture);
        Assert.Equal("Ctrl+Alt+P", print.DefaultGesture);
        Assert.False(exportPdf.IsEnabled); // no window, no tab
        Assert.False(print.IsEnabled);

        WindowViewModel window = t.App.NewWindow();
        await OpenAsync(window, t.Temp.Write("doc.csv", "a,b\n"));
        Assert.False(exportPdf.IsEnabled);
        Assert.False(print.IsEnabled);

        await OpenAsync(window, t.Temp.Write("doc.html", "<p>x</p>"));
        Assert.True(exportPdf.IsEnabled); // folio-hgo, ADR 0613
        Assert.True(print.IsEnabled);

        await OpenAsync(window, t.Temp.Write("doc.md", "# x\n"));
        Assert.True(exportPdf.IsEnabled);
        Assert.True(print.IsEnabled);

        await OpenAsync(window, t.Temp.Write("doc.tex", "\\documentclass{article}\n"));
        Assert.True(exportPdf.IsEnabled); // the compiled PDF, folio-06s.2, ADR 0830
        Assert.True(print.IsEnabled);
    }

    [Fact]
    public async Task The_commands_run_the_tab_actions_through_the_services_the_app_attached()
    {
        using var t = new TestApp();
        Assert.Null(t.App.PrintServices);
        t.App.AttachPrinting(_printer);
        Assert.Same(_printer, t.App.PrintServices!.Printer);
        Assert.Equal(new PrintSettings(), t.App.PrintServices.Settings); // no settings store attached: the defaults
        Assert.Throws<InvalidOperationException>(() => t.App.AttachPrinting(_printer));

        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tab = await OpenAsync(window, t.Temp.Write("doc.md", "# x\n"));
        tab.PageLink = _page;
        _page.Document = new HtmlExportDocument(LightHtml, 1, 0, 0, [], 0);
        _printer.PdfAnswer = Pdf;
        t.Dialogs.SaveAsAnswers.Enqueue(t.Temp.File("doc-export.pdf"));

        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.FileExportPdf, null, Ct));
        Assert.Equal(Pdf, await File.ReadAllBytesAsync(t.Temp.File("doc-export.pdf"), Ct));

        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.FilePrint, null, Ct));
        Assert.Single(_printer.Printed);
        Assert.Empty(t.Dialogs.Errors);
    }

    [Fact]
    public async Task Without_an_attached_service_the_command_shows_the_reason_instead_of_failing_silently()
    {
        using var t = new TestApp();
        WindowViewModel window = t.App.NewWindow();
        DocumentTabViewModel tab = await OpenAsync(window, t.Temp.Write("doc.md", "# x\n"));
        tab.PageLink = _page;

        Assert.Equal(CommandExecutionResult.Executed, await t.App.Commands.ExecuteAsync(CommandIds.FilePrint, null, Ct));

        Assert.Contains("Printing is not available", Assert.Single(t.Dialogs.Errors).Message, StringComparison.Ordinal);
    }

    // ---- fakes ----

    private sealed class FakePrinter : IDocumentPrinter
    {
        public List<PrintDocumentRequest> Rendered { get; } = [];

        public List<PrintDocumentRequest> Printed { get; } = [];

        public byte[]? PdfAnswer { get; set; }

        public string? PdfError { get; set; }

        public PrintResult PrintAnswer { get; set; } = new(PrintStatus.Printed);

        public Task<PdfRenderResult> RenderPdfAsync(PrintDocumentRequest request, CancellationToken cancellationToken)
        {
            Rendered.Add(request);
            return Task.FromResult(PdfAnswer is { } pdf ? new PdfRenderResult(pdf, null) : new PdfRenderResult(null, PdfError ?? "no answer scripted"));
        }

        public Task<PrintResult> PrintAsync(PrintDocumentRequest request, CancellationToken cancellationToken)
        {
            Printed.Add(request);
            return Task.FromResult(PrintAnswer);
        }

        public List<PdfPrintRequest> PrintedPdfs { get; } = [];

        public Task<PrintResult> PrintPdfAsync(PdfPrintRequest request, CancellationToken cancellationToken)
        {
            PrintedPdfs.Add(request);
            return Task.FromResult(PrintAnswer);
        }
    }

    private sealed class FakePage : IEditorPageLink
    {
        public HtmlExportDocument? Document { get; set; }

        public string? Error { get; set; }

        public int Exports { get; private set; }

        /// <summary>The theme each export was asked for (null: the page's own).</summary>
        public List<Core.Bridge.Protocol.ThemeMode?> Themes { get; } = [];

        public Task<HtmlExportAttempt> ExportHtmlAsync(Core.Bridge.Protocol.ThemeMode? theme, CancellationToken cancellationToken)
        {
            Exports++;
            Themes.Add(theme);
            return Task.FromResult(Document is { } document && Error is null ? new HtmlExportAttempt(document, null) : new HtmlExportAttempt(null, Error ?? "no document scripted"));
        }

        public Task<Folio.Core.Changes.ReloadOutcome> ApplyReloadAsync(TextDocument reloaded, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PageEditOutcome> ReplaceThroughPageAsync(PageReplacement replacement, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> OpenDiffAsync(string diskText, string? diskLabel, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RichCopyAttempt> CopyRichSelectionAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Folio.Core.Ipc.RenderReport> RenderReportAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
