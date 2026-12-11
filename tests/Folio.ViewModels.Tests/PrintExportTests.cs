using System.Text;
using Folio.Core.Documents;
using Folio.Core.Settings;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;
using Xunit;
using static Folio.ViewModels.Tests.TestToken;
using static Folio.ViewModels.Tests.WindowViewModelTests;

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

    // ---- which documents ----

    [Theory]
    [InlineData("page.html")]
    [InlineData("page.htm")]
    [InlineData("data.csv")]
    [InlineData("paper.tex")]
    [InlineData("notes.txt")]
    public async Task Only_markdown_documents_can_be_exported_or_printed(string name)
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
    public async Task Markdown_documents_can(string name)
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
        await OpenAsync(window, t.Temp.Write("doc.html", "<p>x</p>"));
        Assert.False(exportPdf.IsEnabled);
        Assert.False(print.IsEnabled);

        await OpenAsync(window, t.Temp.Write("doc.md", "# x\n"));
        Assert.True(exportPdf.IsEnabled);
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
    }

    private sealed class FakePage : IEditorPageLink
    {
        public HtmlExportDocument? Document { get; set; }

        public string? Error { get; set; }

        public int Exports { get; private set; }

        public Task<HtmlExportAttempt> ExportHtmlAsync(CancellationToken cancellationToken)
        {
            Exports++;
            return Task.FromResult(Document is { } document && Error is null ? new HtmlExportAttempt(document, null) : new HtmlExportAttempt(null, Error ?? "no document scripted"));
        }

        public Task<Folio.Core.Changes.ReloadOutcome> ApplyReloadAsync(TextDocument reloaded, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PageEditOutcome> ReplaceThroughPageAsync(PageReplacement replacement, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> OpenDiffAsync(string diskText, string? diskLabel, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RichCopyAttempt> CopyRichSelectionAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
