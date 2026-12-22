using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Export;
using Folio.Core.Logging;
using Folio.Core.Net;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels.Editor;

/// <summary>A self-contained HTML file made from a tab (folio-u6y.2, ADR 0600, 0601), ready to write.</summary>
/// <param name="Html">The whole file, images embedded.</param>
/// <param name="Version">The page model version that was exported.</param>
/// <param name="ImagesEmbedded">Images now in the file as <c>data:</c> URLs.</param>
/// <param name="ImagesMissing">Images the preview would show that are not in the file (their alt text shows instead).</param>
/// <param name="ImageProblems">One line per missing image: URL and reason.</param>
/// <param name="BlockErrors">Diagrams, charts, maps or formulas that are in the file as an error box.</param>
public sealed record HtmlExportDocument(string Html, long Version, int ImagesEmbedded, int ImagesMissing, IReadOnlyList<string> ImageProblems, long BlockErrors);

/// <summary>The answer of <see cref="BridgeSession.ExportHtmlAsync"/>: a document, or why there is none.</summary>
/// <param name="Document">The export; null when it failed.</param>
/// <param name="Error">What went wrong, in words for the user; null on success.</param>
public sealed record HtmlExportAttempt(HtmlExportDocument? Document, string? Error);

/// <summary>The HTML export of <see cref="BridgeSession"/> (folio-u6y.2, ADR 0600, 0601).</summary>
public sealed partial class BridgeSession
{
    /// <summary>
    /// Asks the page for the self-contained HTML of the open Markdown document (<c>export.html</c>) and puts its images in:
    /// each token is read again here under the policy the page was last given (<see cref="HtmlExportImages"/>), so the file
    /// holds exactly the images the preview may show. Nothing is thrown for a page that is gone or refused: the answer says
    /// why. Call on the UI thread.
    /// </summary>
    public Task<HtmlExportAttempt> ExportHtmlAsync(CancellationToken cancellationToken = default) => ExportHtmlAsync(null, cancellationToken);

    /// <summary>
    /// <see cref="ExportHtmlAsync(CancellationToken)"/> in <paramref name="theme"/> (folio-pq3, ADR 0614): the page draws the
    /// document, its diagrams and charts in that theme off screen while the preview keeps the app's. Null: the page's theme now
    /// (the field is left out of the request, as before it existed).
    /// </summary>
    public async Task<HtmlExportAttempt> ExportHtmlAsync(ThemeMode? theme, CancellationToken cancellationToken = default)
    {
        if (_disposed || !_documentOpen || _endpoint is not { IsReady: true } endpoint)
        {
            return new HtmlExportAttempt(null, "The editor is not ready yet. Try again when the document is shown.");
        }

        ExportHtmlResult page;
        try
        {
            page = await endpoint.RequestAsync(BridgeMessages.ExportHtml, new ExportHtmlPayload { DocId = DocId, Theme = theme }, cancellationToken).ConfigureAwait(true);
        }
        catch (BridgeException e)
        {
            _log.LogWarning("The editor of {Title} could not export HTML: {Code} {Message}", _tab.Title, e.Code, e.Message);
            return new HtmlExportAttempt(null, e.Code switch
            {
                ErrorCode.Forbidden => $"The page refused the export: {e.Message}",
                ErrorCode.Timeout => "The export took too long and was stopped.",
                _ => $"The page could not render the document for export: {e.Message}",
            });
        }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException)
        {
            _log.LogWarning("The editor of {Title} could not export HTML: {Message}", _tab.Title, e.Message);
            return new HtmlExportAttempt(null, "The editor closed or reloaded during the export.");
        }

        // The policy the page renders with (the last one sent, else the one doc.open carried), read after the page answered: a
        // policy that blocked remote content during the export is honoured; one that allowed it found no remote token to fill.
        PreviewContentPolicy policy = _policy ?? _openPolicy ?? PreviewContentPolicy.None;
        RemoteResourceProxy? remote = _context.RemoteImages;
        var sources = new HtmlExportImageSources(
            policy.Folder, policy.HostName, policy.RemoteAllowed, remote is null ? null : (request, ct) => remote.FetchAsync(request, ct));
        HtmlExportImagesResult images = await Task.Run(() => HtmlExportImages.EmbedAsync(page.Html, page.Images, sources, cancellationToken), cancellationToken)
            .ConfigureAwait(true);
        foreach (string problem in images.Problems)
        {
            _log.LogInformation("HTML export of {Title}: image not embedded: {Problem}", _tab.Title, LogPrivacy.ReasonOf(problem));
        }

        return new HtmlExportAttempt(
            new HtmlExportDocument(images.Html, page.Version, images.Embedded, images.Missing, images.Problems, page.BlockErrors), null);
    }

    /// <inheritdoc cref="ExportHtmlAsync(ThemeMode?, CancellationToken)"/>
    Task<HtmlExportAttempt> IEditorPageLink.ExportHtmlAsync(ThemeMode? theme, CancellationToken cancellationToken) => ExportHtmlAsync(theme, cancellationToken);
}
