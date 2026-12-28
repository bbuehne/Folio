using Folio.Core.Export;
using Folio.Core.Preview;
using Folio.Core.Settings;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;
using BridgeThemeMode = Folio.Core.Bridge.Protocol.ThemeMode;

namespace Folio.ViewModels;

/// <summary>The shell's print service and the page settings it uses now (folio-u6y.1, ADR 0611).</summary>
/// <param name="Printer">Makes the PDF or the print job.</param>
/// <param name="Settings">Paper, margins and the rest, as the settings are at this moment.</param>
internal sealed record PrintServices(IDocumentPrinter Printer, PrintSettings Settings, bool CompilesLatex = true);

/// <summary>What a print or PDF export has ready before the shell lays it out.</summary>
/// <param name="Services">The printer and the settings it was prepared with.</param>
/// <param name="Request">What the printer is given.</param>
/// <param name="Omissions">For a written PDF at the given path: the message about what is not in it, or null when nothing is missing.</param>
/// <param name="Release">Undoes what preparing set on a live view (ADR 0849); called once after the printer is done. Null: nothing.</param>
internal sealed record PreparedPrint(PrintServices Services, PrintDocumentRequest Request, Func<string, string?> Omissions, Func<Task>? Release = null);

/// <summary>
/// File &gt; Export &gt; PDF and File &gt; Print (folio-u6y.1, SPEC 5.8, ADR 0610 to 0612): Markdown documents print the editor
/// page's export document; HTML documents (folio-hgo, ADR 0613) print the host's export of the page with scripts off.
/// </summary>
public sealed partial class DocumentTabViewModel
{
    private static readonly FileTypeFilter[] PdfFilters = [new("PDF document", ["pdf"])];

    /// <summary>
    /// Set by the window that holds the tab: the print service and settings now, or null when the shell has none. A function, so
    /// a service attached after the tab was created, and settings changed in the file, are seen.
    /// </summary>
    internal Func<PrintServices?>? PrintServicesLocator { get; set; }

    /// <summary>
    /// True for a Markdown document (the editor page's export document, ADR 0611), an HTML document (the host's export of the
    /// page with scripts off, ADR 0613) and a LaTeX document (its compiled PDF, folio-06s.2, ADR 0830: when there is no current
    /// PDF the command says why instead of doing nothing). CSV and plain text have nothing to lay out.
    /// </summary>
    public bool CanExportPdf => _format.Kind is FormatKind.Markdown or FormatKind.Html or FormatKind.LaTeX;

    /// <summary>Same rule as <see cref="CanExportPdf"/>.</summary>
    public bool CanPrint => _format.Kind is FormatKind.Markdown or FormatKind.Html or FormatKind.LaTeX;

    /// <summary>
    /// Test seam for the write (default: <see cref="PdfExportFile.Write"/> on the thread pool): path, file bytes, source
    /// document path.
    /// </summary>
    internal Func<string, byte[], string?, Task> PdfExportWriter { get; set; } =
        static (path, pdf, source) => Task.Run(() => PdfExportFile.Write(path, pdf, source));

    /// <summary>
    /// Asks where to save, makes the self-contained document (Markdown: the editor page renders it; HTML: the host assembles it
    /// with scripts off), lays it out on pages and writes the PDF atomically. The document itself is never written. Returns true
    /// when the file was written; false when cancelled or failed (the error was shown). What could not be included (images,
    /// diagrams, files of the page, the page's scripts) is reported afterwards.
    /// </summary>
    public async Task<bool> ExportPdfAsync(CancellationToken cancellationToken = default)
    {
        if (!CanExportPdf)
        {
            return false;
        }

        if (_format.Kind == FormatKind.LaTeX)
        {
            return await ExportCompiledPdfAsync().ConfigureAwait(true);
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

        PdfRenderResult rendered;
        try
        {
            rendered = await prepared.Services.Printer.RenderPdfAsync(prepared.Request, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            await ReleaseAsync(prepared).ConfigureAwait(true);
        }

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

        if (prepared.Omissions(target) is { } omissions)
        {
            await _dialogs.ShowErrorAsync($"Exported \"{_title}\" to PDF with omissions", omissions).ConfigureAwait(true);
        }

        return true;
    }

    /// <summary>
    /// Makes the self-contained document and prints it through the system print dialog. Returns true when the document was
    /// handed to a printer; false when the user cancelled the dialog or it failed (the error was shown). The document itself is
    /// never written.
    /// </summary>
    public async Task<bool> PrintAsync(CancellationToken cancellationToken = default)
    {
        if (!CanPrint)
        {
            return false;
        }

        if (_format.Kind == FormatKind.LaTeX)
        {
            return await PrintCompiledPdfAsync(cancellationToken).ConfigureAwait(true);
        }

        string failedTitle = $"Could not print \"{_title}\"";
        if (await PrepareAsync(failedTitle, "Nothing was printed.", cancellationToken).ConfigureAwait(true) is not { } prepared)
        {
            return false;
        }

        PrintResult result;
        try
        {
            result = await prepared.Services.Printer.PrintAsync(prepared.Request, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            await ReleaseAsync(prepared).ConfigureAwait(true);
        }

        if (result.Status == PrintStatus.Failed)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"{result.Error} Nothing was printed.").ConfigureAwait(true);
        }

        return result.Status == PrintStatus.Printed;
    }

    /// <summary>The services, the document and the print request; null (after showing why) when any is missing.</summary>
    private async Task<PreparedPrint?> PrepareAsync(string failedTitle, string outcome, CancellationToken cancellationToken)
    {
        if (PrintServicesLocator?.Invoke() is not { } services)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"Printing is not available in this window. {outcome}").ConfigureAwait(true);
            return null;
        }

        return _format.Kind == FormatKind.Html
            ? await PrepareHtmlDocumentAsync(services, failedTitle, outcome, cancellationToken).ConfigureAwait(true)
            : await PrepareMarkdownAsync(services, failedTitle, outcome, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>A Markdown document: the editor page renders the export document (ADR 0600, 0611).</summary>
    private async Task<PreparedPrint?> PrepareMarkdownAsync(PrintServices services, string failedTitle, string outcome, CancellationToken cancellationToken)
    {
        if (PageLink is not { } page)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"The editor is not ready yet. Try again when the document is shown. {outcome}").ConfigureAwait(true);
            return null;
        }

        // print.theme light (the default, ADR 0614): the page draws the document light, diagrams and charts included, whatever
        // the app shows. Document: the app's theme now, so a dark document prints dark (with its backgrounds, ADR 0610).
        bool light = services.Settings.Theme == PrintTheme.Light;
        HtmlExportAttempt attempt = await page.ExportHtmlAsync(light ? BridgeThemeMode.Light : null, cancellationToken).ConfigureAwait(true);
        if (attempt.Document is not { } export)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"{attempt.Error} {outcome}").ConfigureAwait(true);
            return null;
        }

        PdfPageLayout layout = PdfPageLayout.From(services.Settings, forceBackgrounds: !ExportedTheme.IsLight(export.Html));
        return new PreparedPrint(
            services,
            new PrintDocumentRequest(export.Html, _title, layout, PreferLightColorScheme: light),
            target => export.ImagesMissing > 0 || export.BlockErrors > 0 ? ExportOmissions(target, export) : null);
    }

    /// <summary>
    /// An HTML document. A page whose scripts run in the view, with script elements, prints as the isolated view shows it, once it
    /// has settled (folio-o6j, ADR 0849). Otherwise, and whenever the view cannot be used, the host's export of the page (ADR 0630)
    /// with scripts off (folio-hgo, ADR 0613), because the hidden print view runs no script and a page inside the scripts frame
    /// would print as one clipped page. Backgrounds follow the setting: Folio does not restyle the page, so there is no Folio theme
    /// to keep readable.
    /// </summary>
    private async Task<PreparedPrint?> PrepareHtmlDocumentAsync(PrintServices services, string failedTitle, string outcome, CancellationToken cancellationToken)
    {
        if (await AssembleHtmlDocumentAsync(forceScriptsOff: true, failedTitle, outcome, cancellationToken).ConfigureAwait(true) is not { } assembled)
        {
            return null;
        }

        HtmlDocumentExportResult export = assembled.Export;
        bool scripted = assembled.ScriptsInView && export.ScriptsRemoved > 0;
        // print.theme light (ADR 0614): Folio does not restyle the page; it only asks for the page's own light variant
        // (prefers-color-scheme: light). A page with fixed dark colours prints them.
        bool light = services.Settings.Theme == PrintTheme.Light;
        PdfPageLayout layout = PdfPageLayout.From(services.Settings);
        string? notUsed = null;
        if (scripted)
        {
            LivePrint live = HtmlView is { } view
                ? await view.PrepareLivePrintAsync(light, cancellationToken).ConfigureAwait(true)
                : new LivePrint(null, false, "is not open", static () => Task.CompletedTask);
            if (live.Page is { } page)
            {
                return new PreparedPrint(
                    services,
                    new PrintDocumentRequest(string.Empty, _title, layout, PreferLightColorScheme: light) { LivePage = page },
                    target => live.StillChanging ? LivePrintOmissions(target) : null,
                    live.Release);
            }

            notUsed = live.Reason;
        }

        return new PreparedPrint(
            services,
            new PrintDocumentRequest(export.Html, _title, layout, PreferLightColorScheme: light),
            target => export.Missing > 0 || scripted ? DocumentExportOmissions(target, export, scripted, notUsed) : null);
    }

    /// <summary>The message after a PDF of a live view that had not settled (ADR 0849).</summary>
    private static string LivePrintOmissions(string target) =>
        $"The file was written to {target}, but:{Environment.NewLine}"
        + $"The page was still changing after {PrintSettle.Limit.TotalSeconds:0} seconds: the PDF shows it as it was then.";

    /// <summary>Undoes what preparing set on a live view; a failure there never turns a finished print into an error.</summary>
    private async Task ReleaseAsync(PreparedPrint prepared)
    {
        if (prepared.Release is not { } release)
        {
            return;
        }

        try
        {
            await release().ConfigureAwait(true);
        }
        catch (Exception e) when (e is InvalidOperationException or OperationCanceledException or TimeoutException)
        {
            // The view may keep the emulated light scheme (not verified whether a reload clears it); the print itself is done.
        }
    }
}
