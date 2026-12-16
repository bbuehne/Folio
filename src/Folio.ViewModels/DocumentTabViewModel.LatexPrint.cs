using Folio.ViewModels.Latex;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels;

/// <summary>
/// File &gt; Export to PDF and File &gt; Print for a LaTeX document (SPEC 5.8; folio-06s.2, ADR 0830): the export is the compiled
/// PDF, byte for byte, and Print prints that PDF. Only the newest compile's PDF, and only when that compile succeeded: with no PDF,
/// a stale one (the newest compile failed), a compile running, or no engine, the command says why and does nothing. With unsaved
/// edits the user is asked first, because the PDF is compiled from the saved file and does not have them.
/// </summary>
public sealed partial class DocumentTabViewModel
{
    /// <summary>Asks where to save and writes the compiled PDF there atomically (the same writer and rules as every PDF export).</summary>
    private async Task<bool> ExportCompiledPdfAsync()
    {
        string failedTitle = $"Could not export \"{_title}\" to PDF";
        if (!await CompiledPdfReadyAsync(failedTitle, "Nothing was written.", "Export the compiled PDF?", "export", "Export PDF").ConfigureAwait(true))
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

        if (_filePath is not null && WindowViewModel.PathsEqual(_filePath, target))
        {
            await _dialogs.ShowErrorAsync(failedTitle, "The export would replace the document itself. Choose another file name. Nothing was written.").ConfigureAwait(true);
            return false;
        }

        // Taken again after the dialogs: a compile may have finished, or failed, while the user was choosing.
        LatexCompiledPdf compiled = GetCompiledPdf();
        if (compiled.Pdf is not { } pdf)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"{compiled.Unavailable} Nothing was written.").ConfigureAwait(true);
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

        return true;
    }

    /// <summary>Prints the compiled PDF through the system print dialog (the user confirms there).</summary>
    private async Task<bool> PrintCompiledPdfAsync(CancellationToken cancellationToken)
    {
        string failedTitle = $"Could not print \"{_title}\"";
        if (!await CompiledPdfReadyAsync(failedTitle, "Nothing was printed.", "Print the compiled PDF?", "print", "Print").ConfigureAwait(true))
        {
            return false;
        }

        if (PrintServicesLocator?.Invoke() is not { } services)
        {
            await _dialogs.ShowErrorAsync(failedTitle, "Printing is not available in this window. Nothing was printed.").ConfigureAwait(true);
            return false;
        }

        LatexCompiledPdf compiled = GetCompiledPdf();
        if (compiled.Pdf is not { } pdf)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"{compiled.Unavailable} Nothing was printed.").ConfigureAwait(true);
            return false;
        }

        PrintResult result = await services.Printer.PrintPdfAsync(new PdfPrintRequest(pdf, _title, compiled.PageCount), cancellationToken).ConfigureAwait(true);
        if (result.Status == PrintStatus.Failed)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"{result.Error} Nothing was printed.").ConfigureAwait(true);
        }

        return result.Status == PrintStatus.Printed;
    }

    /// <summary>
    /// True when there is a current compiled PDF and, if the document has unsaved edits, the user agreed to go on without them.
    /// Otherwise shows why (or the user said no) and returns false.
    /// </summary>
    private async Task<bool> CompiledPdfReadyAsync(string failedTitle, string outcome, string question, string verb, string confirmText)
    {
        LatexCompiledPdf compiled = GetCompiledPdf();
        if (compiled.Pdf is null)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"{compiled.Unavailable} {outcome}").ConfigureAwait(true);
            return false;
        }

        if (!IsDirty)
        {
            return true;
        }

        return await _dialogs.ConfirmAsync(new ConfirmRequest(
            question,
            $"\"{_title}\" has changes that are not saved. The PDF is compiled from the saved file, so it does not have them. "
            + $"Save the document and let it compile to include them, or {verb} the compiled PDF as it is.",
            confirmText)).ConfigureAwait(true);
    }
}
