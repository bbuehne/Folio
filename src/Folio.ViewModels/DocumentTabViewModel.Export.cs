using Folio.Core.Export;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels;

/// <summary>File &gt; Export &gt; HTML (folio-u6y.2, SPEC 5.8, ADR 0600 to 0603).</summary>
public sealed partial class DocumentTabViewModel
{
    private static readonly FileTypeFilter[] HtmlFilters = [new("HTML file", ["html", "htm"])];

    /// <summary>True for a Markdown document: the only kind the export makes a file from in this version (ADR 0600).</summary>
    public bool CanExportHtml => _format.Kind == FormatKind.Markdown;

    /// <summary>
    /// Test seam for the write (default: <see cref="HtmlExportFile.Write"/> on the thread pool): path, file text, source
    /// document path.
    /// </summary>
    internal Func<string, string, string?, Task> HtmlExportWriter { get; set; } =
        static (path, html, source) => Task.Run(() => HtmlExportFile.Write(path, html, source));

    /// <summary>
    /// Asks where to save, has the editor page make the self-contained file (<see cref="IEditorPageLink.ExportHtmlAsync"/>)
    /// and writes it atomically. The document itself is never written. Returns true when the file was written; false when
    /// cancelled or failed (the error was shown). When images or diagrams could not be included the file is still written
    /// and the user is told which.
    /// </summary>
    public async Task<bool> ExportHtmlAsync(CancellationToken cancellationToken = default)
    {
        if (!CanExportHtml)
        {
            return false;
        }

        string baseName = _filePath is null ? _title : Path.GetFileNameWithoutExtension(_filePath);
        string? initialDirectory = _filePath is null ? null : Path.GetDirectoryName(_filePath);
        string? target = await _dialogs.PickSaveFileAsync(new SaveFileRequest(baseName + ".html", initialDirectory, HtmlFilters) { Title = "Export to HTML" })
            .ConfigureAwait(true);
        if (target is null)
        {
            return false;
        }

        string failedTitle = $"Could not export \"{_title}\"";
        if (_filePath is not null && WindowViewModel.PathsEqual(_filePath, target))
        {
            await _dialogs.ShowErrorAsync(failedTitle, "The export would replace the document itself. Choose another file name. Nothing was written.").ConfigureAwait(true);
            return false;
        }

        if (PageLink is not { } page)
        {
            await _dialogs.ShowErrorAsync(failedTitle, "The editor is not ready yet. Try again when the document is shown. Nothing was written.").ConfigureAwait(true);
            return false;
        }

        HtmlExportAttempt attempt = await page.ExportHtmlAsync(cancellationToken).ConfigureAwait(true);
        if (attempt.Document is not { } export)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"{attempt.Error} Nothing was written.").ConfigureAwait(true);
            return false;
        }

        try
        {
            await HtmlExportWriter(target, export.Html, _filePath).ConfigureAwait(true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"{target} could not be written: {e.Message} An existing file there is unchanged.").ConfigureAwait(true);
            return false;
        }

        if (export.ImagesMissing > 0 || export.BlockErrors > 0)
        {
            await _dialogs.ShowErrorAsync($"Exported \"{_title}\" with omissions", ExportOmissions(target, export)).ConfigureAwait(true);
        }

        return true;
    }

    private static string ExportOmissions(string target, HtmlExportDocument export)
    {
        var lines = new List<string> { $"The file was written to {target}, but:" };
        if (export.ImagesMissing > 0)
        {
            lines.Add(export.ImagesMissing == 1
                ? "1 image is not included (its alt text shows instead):"
                : $"{export.ImagesMissing} images are not included (their alt text shows instead):");
            lines.AddRange(export.ImageProblems.Take(10).Select(p => "  " + p));
            if (export.ImageProblems.Count > 10)
            {
                lines.Add($"  and {export.ImageProblems.Count - 10} more.");
            }
        }

        if (export.BlockErrors > 0)
        {
            lines.Add(export.BlockErrors == 1
                ? "1 diagram, chart, map or formula could not be drawn and is in the file as an error box."
                : $"{export.BlockErrors} diagrams, charts, maps or formulas could not be drawn and are in the file as error boxes.");
        }

        return string.Join(Environment.NewLine, lines);
    }
}
