using Folio.Core.Export;
using Folio.Core.Settings;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels;

/// <summary>The shell's print service and the page settings it uses now (folio-u6y.1, ADR 0611).</summary>
/// <param name="Printer">Makes the PDF or the print job.</param>
/// <param name="Settings">Paper, margins and the rest, as the settings are at this moment.</param>
internal sealed record PrintServices(IDocumentPrinter Printer, PrintSettings Settings);

/// <summary>What a print or PDF export has ready before the shell lays it out.</summary>
internal sealed record PreparedPrint(PrintServices Services, HtmlExportDocument Export, PrintDocumentRequest Request);

/// <summary>File &gt; Export &gt; PDF and File &gt; Print (folio-u6y.1, SPEC 5.8, ADR 0610 to 0612).</summary>
public sealed partial class DocumentTabViewModel
{
    private static readonly FileTypeFilter[] PdfFilters = [new("PDF document", ["pdf"])];

    /// <summary>
    /// Set by the window that holds the tab: the print service and settings now, or null when the shell has none. A function, so
    /// a service attached after the tab was created, and settings changed in the file, are seen.
    /// </summary>
    internal Func<PrintServices?>? PrintServicesLocator { get; set; }

    /// <summary>
    /// True for a Markdown document: the only kind that is printed in this version. HTML documents are a follow-up and LaTeX
    /// is post-1.0 (ADR 0612).
    /// </summary>
    public bool CanExportPdf => _format.Kind == FormatKind.Markdown;

    /// <summary>Same rule as <see cref="CanExportPdf"/>.</summary>
    public bool CanPrint => _format.Kind == FormatKind.Markdown;

    /// <summary>
    /// Test seam for the write (default: <see cref="PdfExportFile.Write"/> on the thread pool): path, file bytes, source
    /// document path.
    /// </summary>
    internal Func<string, byte[], string?, Task> PdfExportWriter { get; set; } =
        static (path, pdf, source) => Task.Run(() => PdfExportFile.Write(path, pdf, source));

    /// <summary>
    /// Asks where to save, has the editor page make the self-contained document, lays it out on pages and writes the PDF
    /// atomically. The document itself is never written. Returns true when the file was written; false when cancelled or failed
    /// (the error was shown). Images or diagrams that could not be included are reported as the HTML export does.
    /// </summary>
    public async Task<bool> ExportPdfAsync(CancellationToken cancellationToken = default)
    {
        if (!CanExportPdf)
        {
            return false;
        }

        string baseName = _filePath is null ? _title : Path.GetFileNameWithoutExtension(_filePath);
        string? initialDirectory = _filePath is null ? null : Path.GetDirectoryName(_filePath);
        string? target = await _dialogs.PickSaveFileAsync(new SaveFileRequest(baseName + ".pdf", initialDirectory, PdfFilters) { Title = "Export to PDF" })
            .ConfigureAwait(true);
        if (target is null)
        {
            return false;
        }

        string failedTitle = $"Could not export \"{_title}\" to PDF";
        if (_filePath is not null && WindowViewModel.PathsEqual(_filePath, target))
        {
            await _dialogs.ShowErrorAsync(failedTitle, "The export would replace the document itself. Choose another file name. Nothing was written.").ConfigureAwait(true);
            return false;
        }

        if (await PrepareAsync(failedTitle, "Nothing was written.", cancellationToken).ConfigureAwait(true) is not { } prepared)
        {
            return false;
        }

        PdfRenderResult rendered = await prepared.Services.Printer.RenderPdfAsync(prepared.Request, cancellationToken).ConfigureAwait(true);
        if (rendered.Pdf is not { } pdf)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"{rendered.Error} Nothing was written.").ConfigureAwait(true);
            return false;
        }

        try
        {
            await PdfExportWriter(target, pdf, _filePath).ConfigureAwait(true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"{target} could not be written: {e.Message} An existing file there is unchanged.").ConfigureAwait(true);
            return false;
        }

        if (prepared.Export.ImagesMissing > 0 || prepared.Export.BlockErrors > 0)
        {
            await _dialogs.ShowErrorAsync($"Exported \"{_title}\" to PDF with omissions", ExportOmissions(target, prepared.Export)).ConfigureAwait(true);
        }

        return true;
    }

    /// <summary>
    /// Has the editor page make the self-contained document and prints it through the system print dialog. Returns true when the
    /// document was handed to a printer; false when the user cancelled the dialog or it failed (the error was shown). The
    /// document itself is never written.
    /// </summary>
    public async Task<bool> PrintAsync(CancellationToken cancellationToken = default)
    {
        if (!CanPrint)
        {
            return false;
        }

        string failedTitle = $"Could not print \"{_title}\"";
        if (await PrepareAsync(failedTitle, "Nothing was printed.", cancellationToken).ConfigureAwait(true) is not { } prepared)
        {
            return false;
        }

        PrintResult result = await prepared.Services.Printer.PrintAsync(prepared.Request, cancellationToken).ConfigureAwait(true);
        if (result.Status == PrintStatus.Failed)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"{result.Error} Nothing was printed.").ConfigureAwait(true);
        }

        return result.Status == PrintStatus.Printed;
    }

    /// <summary>The services, the exported document and the print request; null (after showing why) when any is missing.</summary>
    private async Task<PreparedPrint?> PrepareAsync(
        string failedTitle, string outcome, CancellationToken cancellationToken)
    {
        if (PrintServicesLocator?.Invoke() is not { } services)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"Printing is not available in this window. {outcome}").ConfigureAwait(true);
            return null;
        }

        if (PageLink is not { } page)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"The editor is not ready yet. Try again when the document is shown. {outcome}").ConfigureAwait(true);
            return null;
        }

        HtmlExportAttempt attempt = await page.ExportHtmlAsync(cancellationToken).ConfigureAwait(true);
        if (attempt.Document is not { } export)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"{attempt.Error} {outcome}").ConfigureAwait(true);
            return null;
        }

        PdfPageLayout layout = PdfPageLayout.From(services.Settings, forceBackgrounds: !ExportedTheme.IsLight(export.Html));
        return new PreparedPrint(services, export, new PrintDocumentRequest(export.Html, _title, layout));
    }
}
