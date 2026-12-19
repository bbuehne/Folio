using Folio.Core.Export;
using Folio.Core.Net;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels;

/// <summary>What exporting an HTML document needs from the app (folio-u6y.5, ADR 0630): the <c>html.*</c> settings now and the fetcher.</summary>
/// <param name="ScriptsEnabledByDefault">The <c>html.scriptsEnabledByDefault</c> setting.</param>
/// <param name="AllowRemoteContent">The <c>html.allowRemoteContent</c> setting.</param>
/// <param name="FetchRemote">The host's public-address-only fetcher (ADR 0407), or null: nothing remote is embedded.</param>
internal sealed record HtmlDocumentExportServices(
    bool ScriptsEnabledByDefault,
    bool AllowRemoteContent,
    Func<RemoteFetchRequest, CancellationToken, Task<RemoteFetchResponse>>? FetchRemote);

/// <summary>An assembled HTML document and whether the view runs its scripts (the export may have them off regardless).</summary>
internal sealed record AssembledHtmlDocument(HtmlDocumentExportResult Export, bool ScriptsInView);

/// <summary>File &gt; Export &gt; HTML (folio-u6y.2 for Markdown, ADR 0600 to 0603; folio-u6y.5 for HTML documents, ADR 0630).</summary>
public sealed partial class DocumentTabViewModel
{
    private static readonly FileTypeFilter[] HtmlFilters = [new("HTML file", ["html", "htm"])];

    /// <summary>
    /// True for a Markdown document (the editor page renders the file, ADR 0600) and an HTML document (the host assembles it
    /// from the page and its folder, ADR 0630). CSV, LaTeX and plain text have nothing to export.
    /// </summary>
    public bool CanExportHtml => _format.Kind is FormatKind.Markdown or FormatKind.Html;

    /// <summary>
    /// Test seam for the write (default: <see cref="HtmlExportFile.Write"/> on the thread pool): path, file text, source
    /// document path.
    /// </summary>
    internal Func<string, string, string?, Task> HtmlExportWriter { get; set; } =
        static (path, html, source) => Task.Run(() => HtmlExportFile.Write(path, html, source));

    /// <summary>
    /// Set by the window that holds the tab: the settings and fetcher an HTML document export uses now. A function, so a
    /// settings change is seen. Null (a tab outside a window, tests): settings defaults and no remote fetcher.
    /// </summary>
    internal Func<HtmlDocumentExportServices?>? HtmlDocumentExportLocator { get; set; }

    /// <summary>
    /// Whether the HTML view runs this document's scripts (ADR 0405): the per-document choice, else the setting. The view
    /// (<see cref="HtmlPreviewSession"/>) and the export use this one rule, so they cannot disagree.
    /// </summary>
    internal bool HtmlScriptsEnabled(bool scriptsEnabledByDefault) => _htmlScriptsOverride ?? scriptsEnabledByDefault;

    /// <summary>Whether the HTML view loads remote content for this document (ADR 0404): the per-document bar, or the setting.</summary>
    internal bool HtmlRemoteAllowed(bool allowRemoteContentSetting) => _remoteContentAllowed || allowRemoteContentSetting;

    /// <summary>
    /// Asks where to save and writes a self-contained HTML file atomically: for Markdown the editor page renders it
    /// (<see cref="IEditorPageLink.ExportHtmlAsync"/>), for an HTML document the host assembles it from the text the view shows
    /// and the files of its folder (<see cref="HtmlDocumentExport"/>). The document itself is never written. Returns true when
    /// the file was written; false when cancelled or failed (the error was shown). When files, images or diagrams could not be
    /// included the file is still written and the user is told which.
    /// </summary>
    public async Task<bool> ExportHtmlAsync(CancellationToken cancellationToken = default)
    {
        if (!CanExportHtml)
        {
            return false;
        }

        string baseName = _filePath is null ? _title : Path.GetFileNameWithoutExtension(_filePath);
        // An HTML document's own name would be the document itself (refused below), so its export is offered as "<name>-export.html".
        string suggested = baseName + (_format.Kind == FormatKind.Html ? "-export.html" : ".html");
        string? initialDirectory = _filePath is null ? null : Path.GetDirectoryName(_filePath);
        string? target = await _dialogs.PickSaveFileAsync(new SaveFileRequest(suggested, initialDirectory, HtmlFilters) { Title = "Export to HTML" })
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

        if (_format.Kind == FormatKind.Html)
        {
            return await ExportHtmlDocumentAsync(target, failedTitle, cancellationToken).ConfigureAwait(true);
        }

        if (PageLink is not { } page)
        {
            await _dialogs.ShowErrorAsync(failedTitle, "The editor is not ready yet. Try again when the document is shown. Nothing was written.").ConfigureAwait(true);
            return false;
        }

        HtmlExportAttempt attempt = await page.ExportHtmlAsync(null, cancellationToken).ConfigureAwait(true); // an HTML file keeps the app's theme (ADR 0602)
        if (attempt.Document is not { } export)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"{attempt.Error} Nothing was written.").ConfigureAwait(true);
            return false;
        }

        if (!await WriteExportAsync(target, export.Html, failedTitle).ConfigureAwait(true))
        {
            return false;
        }

        if (export.ImagesMissing > 0 || export.BlockErrors > 0)
        {
            await _dialogs.ShowErrorAsync($"Exported \"{_title}\" with omissions", ExportOmissions(target, export)).ConfigureAwait(true);
        }

        return true;
    }

    /// <summary>
    /// The HTML document half (ADR 0630): the editor's text is confirmed first (as Save does), then the file is assembled on the
    /// thread pool from Core's buffer under the scripts and remote-content state the view has now.
    /// </summary>
    private async Task<bool> ExportHtmlDocumentAsync(string target, string failedTitle, CancellationToken cancellationToken)
    {
        if (await AssembleHtmlDocumentAsync(forceScriptsOff: false, failedTitle, "Nothing was written.", cancellationToken).ConfigureAwait(true) is not { } assembled)
        {
            return false;
        }

        HtmlDocumentExportResult export = assembled.Export;
        if (!await WriteExportAsync(target, export.Html, failedTitle).ConfigureAwait(true))
        {
            return false;
        }

        if (export.Missing > 0)
        {
            await _dialogs.ShowErrorAsync($"Exported \"{_title}\" with omissions", DocumentExportOmissions(target, export)).ConfigureAwait(true);
        }

        return true;
    }

    /// <summary>
    /// Assembles the HTML document (ADR 0630): the editor's text is confirmed first (as Save does), then the file is made on the
    /// thread pool from Core's buffer under the remote-content state the view has now, and under its scripts state unless
    /// <paramref name="forceScriptsOff"/> (Print and PDF, ADR 0613). Null, after showing why (ending with
    /// <paramref name="outcome"/>), when it failed.
    /// </summary>
    private async Task<AssembledHtmlDocument?> AssembleHtmlDocumentAsync(bool forceScriptsOff, string failedTitle, string outcome, CancellationToken cancellationToken)
    {
        if (!await VerifyEditorAsync(cancellationToken).ConfigureAwait(true))
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"The editor's text could not be confirmed. Try again. {outcome}").ConfigureAwait(true);
            return null;
        }

        HtmlDocumentExportServices services = HtmlDocumentExportLocator?.Invoke() ?? new HtmlDocumentExportServices(true, false, null);
        bool scriptsInView = HtmlScriptsEnabled(services.ScriptsEnabledByDefault);
        var options = new HtmlDocumentExportOptions
        {
            ScriptsEnabled = scriptsInView && !forceScriptsOff,
            RemoteAllowed = HtmlRemoteAllowed(services.AllowRemoteContent),
            FetchRemote = services.FetchRemote,
        };
        string text = _document.Text;
        string? source = _filePath;

        try
        {
            HtmlDocumentExportResult export = await Task.Run(() => HtmlDocumentExport.AssembleAsync(text, source, options, cancellationToken), cancellationToken).ConfigureAwait(true);
            return new AssembledHtmlDocument(export, scriptsInView);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"The document could not be assembled: {e.Message} {outcome}").ConfigureAwait(true);
            return null;
        }
    }

    private async Task<bool> WriteExportAsync(string target, string html, string failedTitle)
    {
        try
        {
            await HtmlExportWriter(target, html, _filePath).ConfigureAwait(true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            await _dialogs.ShowErrorAsync(failedTitle, $"{target} could not be written: {e.Message} An existing file there is unchanged.").ConfigureAwait(true);
            return false;
        }
    }

    private static string ExportOmissions(string target, HtmlExportDocument export)
    {
        var lines = new List<string> { $"The file was written to {target}, but:" };
        if (export.ImagesMissing > 0)
        {
            lines.Add(export.ImagesMissing == 1
                ? "1 image is not included (its alt text shows instead):"
                : $"{export.ImagesMissing} images are not included (their alt text shows instead):");
            AddProblems(lines, export.ImageProblems);
        }

        if (export.BlockErrors > 0)
        {
            lines.Add(export.BlockErrors == 1
                ? "1 diagram, chart, map or formula could not be drawn and is in the file as an error box."
                : $"{export.BlockErrors} diagrams, charts, maps or formulas could not be drawn and are in the file as error boxes.");
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// The message after an HTML document was exported with omissions. <paramref name="scriptsNotRun"/>: the view runs the page's
    /// scripts but the output (a PDF, ADR 0613) has none of them, so what they draw or change is missing.
    /// <paramref name="viewNotUsed"/>: why the view was not printed as shown instead (ADR 0849), completing "the rendered view was
    /// not used because it ...".
    /// </summary>
    private static string DocumentExportOmissions(string target, HtmlDocumentExportResult export, bool scriptsNotRun = false, string? viewNotUsed = null)
    {
        var lines = new List<string> { $"The file was written to {target}, but:" };
        if (export.Missing > 0)
        {
            lines.Add(export.Missing == 1
                ? "1 file, frame or object the page refers to is not included:"
                : $"{export.Missing} files, frames or objects the page refers to are not included:");
            AddProblems(lines, export.Problems);
        }

        if (scriptsNotRun)
        {
            if (viewNotUsed is not null)
            {
                lines.Add($"The page could not be printed as the rendered view shows it, because the view {viewNotUsed}.");
            }

            lines.Add(export.ScriptsRemoved == 1
                ? "The page's script did not run: a PDF shows the page as it is with scripts off, so anything the script draws or changes is not in it."
                : $"The page's {export.ScriptsRemoved} scripts did not run: a PDF shows the page as it is with scripts off, so anything they draw or change is not in it.");
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static void AddProblems(List<string> lines, IReadOnlyList<string> problems)
    {
        lines.AddRange(problems.Take(10).Select(p => "  " + p));
        if (problems.Count > 10)
        {
            lines.Add($"  and {problems.Count - 10} more.");
        }
    }
}
