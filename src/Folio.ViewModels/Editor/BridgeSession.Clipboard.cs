using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Export;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels.Editor;

/// <summary>How a Copy as Rich Text ended (<see cref="BridgeSession.CopyRichSelectionAsync"/>).</summary>
public enum RichCopyOutcome
{
    /// <summary>The clipboard holds the selection.</summary>
    Copied = 0,

    /// <summary>Nothing is selected in the rendered view; the clipboard is unchanged.</summary>
    NothingSelected,

    /// <summary>The copy failed (<see cref="RichCopyAttempt.Error"/> says why); the clipboard is unchanged.</summary>
    Failed,
}

/// <summary>The answer of <see cref="BridgeSession.CopyRichSelectionAsync"/>.</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="Error">Why it failed, in words for the user; null unless <see cref="RichCopyOutcome.Failed"/>.</param>
/// <param name="Content">What was put on the clipboard; null unless <see cref="RichCopyOutcome.Copied"/>.</param>
public sealed record RichCopyAttempt(RichCopyOutcome Outcome, string? Error = null, RichClipboardContent? Content = null);

/// <summary>Copy as Rich Text of <see cref="BridgeSession"/> (folio-u6y.3, ADR 0620 to 0622).</summary>
public sealed partial class BridgeSession
{
    /// <summary>
    /// Asks the page for the selection of its rendered view (<c>clipboard.richSelection</c>), resolves the images under the
    /// policy the page was last given (<see cref="RichClipboard"/>: never on the page's word) and puts HTML (CF_HTML), RTF and
    /// text on the clipboard through <see cref="IClipboard.SetRichTextAsync"/>. Nothing is thrown for a page that is gone or a
    /// busy clipboard: the answer says why. Call on the UI thread.
    /// </summary>
    public async Task<RichCopyAttempt> CopyRichSelectionAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed || !_documentOpen || _endpoint is not { IsReady: true } endpoint)
        {
            return new RichCopyAttempt(RichCopyOutcome.Failed, "The editor is not ready yet. Try again when the document is shown.");
        }

        if (_context.Clipboard is not { } clipboard)
        {
            return new RichCopyAttempt(RichCopyOutcome.Failed, "Folio has no clipboard to write to.");
        }

        ClipboardRichSelectionResult selection;
        try
        {
            selection = await endpoint.RequestAsync(BridgeMessages.ClipboardRichSelection, new ClipboardRichSelectionPayload { DocId = DocId }, cancellationToken)
                .ConfigureAwait(true);
        }
        catch (BridgeException e)
        {
            _log.LogWarning("The editor of {Title} could not give its selection: {Code} {Message}", _tab.Title, e.Code, e.Message);
            return new RichCopyAttempt(RichCopyOutcome.Failed, e.Code == ErrorCode.Timeout ? "The page took too long to answer." : $"The page could not give its selection: {e.Message}");
        }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException)
        {
            _log.LogWarning("The editor of {Title} could not give its selection: {Message}", _tab.Title, e.Message);
            return new RichCopyAttempt(RichCopyOutcome.Failed, "The editor closed or reloaded during the copy.");
        }

        if (selection.Empty)
        {
            return new RichCopyAttempt(RichCopyOutcome.NothingSelected);
        }

        PreviewContentPolicy policy = _policy ?? _openPolicy ?? PreviewContentPolicy.None;
        var sources = new RichClipboardSources(policy.Folder, policy.HostName, policy.RemoteAllowed);
        Uri? sourceUrl = _tab.FilePath is { } path && Path.IsPathFullyQualified(path) ? new Uri(path) : null;
        RichClipboardContent content;
        try
        {
            content = await Task.Run(() => RichClipboard.BuildAsync(selection, sources, sourceUrl, cancellationToken), cancellationToken).ConfigureAwait(true);
        }
        catch (ArgumentException e)
        {
            _log.LogWarning("Copy as rich text of {Title}: the page's selection was refused: {Message}", _tab.Title, e.Message);
            return new RichCopyAttempt(RichCopyOutcome.Failed, "The selection could not be prepared for the clipboard.");
        }

        foreach (string problem in content.Problems)
        {
            _log.LogInformation("Copy as rich text of {Title}: {Problem}", _tab.Title, problem);
        }

        try
        {
            await clipboard.SetRichTextAsync(new ClipboardRichText(content.CfHtml, content.Rtf, content.Text)).ConfigureAwait(true);
        }
        catch (IOException e)
        {
            _log.LogWarning("Copy as rich text of {Title}: the clipboard could not be written: {Message}", _tab.Title, e.Message);
            return new RichCopyAttempt(RichCopyOutcome.Failed, $"The clipboard could not be written: {e.Message}");
        }

        _log.LogInformation(
            "Copied the selection of {Title} as rich text: {Bytes} bytes of HTML, {Linked} image(s) linked, {Embedded} picture(s) in the RTF, {Missing} missing",
            _tab.Title, content.CfHtml.Length, content.ImagesLinked, content.ImagesEmbedded, content.ImagesMissing);
        return new RichCopyAttempt(RichCopyOutcome.Copied, null, content);
    }

    /// <inheritdoc cref="CopyRichSelectionAsync"/>
    Task<RichCopyAttempt> IEditorPageLink.CopyRichSelectionAsync(CancellationToken cancellationToken) => CopyRichSelectionAsync(cancellationToken);
}
