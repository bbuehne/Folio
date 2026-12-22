using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Export;
using Folio.Core.Logging;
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
    /// <para>With a picture source (folio-u6y.6) the page is asked for <c>pictures</c>: it lists the drawn, wholly visible
    /// formulas, diagrams, charts and maps of the selection with their boxes when it shows the light theme, the source captures
    /// the page and cuts them out, and they go on the clipboard as pictures. The page is told <c>clipboard.captureDone</c>
    /// afterwards so it shows their selection highlight again.</para>
    /// <para>With the capture surface (folio-5ct, ADR 0621 second amendment) the page is also asked for <c>offscreen</c>: it lists
    /// every block of the selection, and every block the page capture did not picture is drawn again on the hidden surface in
    /// the light theme and pictured there, within 10 s per copy. A block that gets no picture keeps its source, with a line in
    /// the log.</para>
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
            ClipboardRichSelectionPayload payload = new()
            {
                DocId = DocId,
                Pictures = _pictures is null && _surface is null ? null : true,
                Offscreen = _surface is null ? null : true,
            };
            selection = await endpoint.RequestAsync(BridgeMessages.ClipboardRichSelection, payload, cancellationToken).ConfigureAwait(true);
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

        IReadOnlyList<BlockPicture?>? pictures = null;
        if (selection.Blocks is { Count: > 0 } blocks)
        {
            var found = new BlockPicture?[Math.Min(blocks.Count, BlockPictureLimits.MaxBlocks)];
            try
            {
                await CapturePicturesAsync(selection, blocks, found, cancellationToken).ConfigureAwait(true);
            }
            finally
            {
                Send(BridgeMessages.ClipboardCaptureDone, new ClipboardCaptureDonePayload { DocId = DocId });
            }

            await RenderPicturesAsync(selection, blocks, found, cancellationToken).ConfigureAwait(true);
            pictures = found;
        }

        PreviewContentPolicy policy = _policy ?? _openPolicy ?? PreviewContentPolicy.None;
        var sources = new RichClipboardSources(policy.Folder, policy.HostName, policy.RemoteAllowed);
        Uri? sourceUrl = _tab.FilePath is { } path && Path.IsPathFullyQualified(path) ? new Uri(path) : null;
        RichClipboardContent content;
        try
        {
            content = await Task.Run(() => RichClipboard.BuildAsync(selection, sources, sourceUrl, pictures, cancellationToken), cancellationToken).ConfigureAwait(true);
        }
        catch (ArgumentException e)
        {
            _log.LogWarning("Copy as rich text of {Title}: the page's selection was refused: {Message}", _tab.Title, e.Message);
            return new RichCopyAttempt(RichCopyOutcome.Failed, "The selection could not be prepared for the clipboard.");
        }

        foreach (string problem in content.Problems)
        {
            _log.LogInformation("Copy as rich text of {Title}: {Problem}", _tab.Title, LogPrivacy.ReasonOf(problem));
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
            "Copied the selection of {Title} as rich text: {Bytes} bytes of HTML, {Linked} image(s) linked, {Embedded} picture(s) in the RTF, {Missing} missing, {Pictured} formula/diagram picture(s), {AsSource} as source",
            _tab.Title, content.CfHtml.Length, content.ImagesLinked, content.ImagesEmbedded, content.ImagesMissing, content.BlocksPictured, content.BlocksAsSource);
        return new RichCopyAttempt(RichCopyOutcome.Copied, null, content);
    }

    /// <summary>
    /// The fast path (folio-u6y.6): the blocks the page gave a rectangle (drawn, wholly visible, light theme) are cut from one
    /// capture of the page into <paramref name="found"/>. Nothing when there is no picture source or no such block; a failed
    /// capture leaves them to the capture surface. Throws only for cancellation.
    /// </summary>
    private async Task CapturePicturesAsync(
        ClipboardRichSelectionResult selection, IReadOnlyList<RichClipboardBlock> blocks, BlockPicture?[] found, CancellationToken cancellationToken)
    {
        List<int> boxed = [.. Enumerable.Range(0, found.Length).Where(i => blocks[i] is { X: not null, Y: not null, Width: not null, Height: not null })];
        if (_pictures is not { } source || boxed.Count == 0)
        {
            return;
        }

        if (selection.ViewportWidth is not { } width || selection.ViewportHeight is not { } height)
        {
            _log.LogInformation("Copy as rich text of {Title}: the page gave no viewport size; visible formulas and diagrams are not cut from it", _tab.Title);
            return;
        }

        var request = new BlockPictureRequest(
            width, height, [.. boxed.Select(i => new BlockPictureBox(blocks[i].X!.Value, blocks[i].Y!.Value, blocks[i].Width!.Value, blocks[i].Height!.Value))]);
        try
        {
            IReadOnlyList<byte[]?> cut = await source.CapturePicturesAsync(request, cancellationToken).ConfigureAwait(true);
            for (int k = 0; k < boxed.Count && k < cut.Count; k++)
            {
                if (cut[k] is { } png) found[boxed[k]] = new BlockPicture(png);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _log.LogWarning("Copy as rich text of {Title}: the page could not be captured ({Type}: {Message})", _tab.Title, e.GetType().Name, e.Message);
        }
    }

    /// <summary>
    /// The capture surface (folio-5ct): every block still without a picture that says what it is drawn from is drawn again in the
    /// light theme off screen and pictured into <paramref name="found"/>. Nothing when there is no surface. Throws only for
    /// cancellation.
    /// </summary>
    private async Task RenderPicturesAsync(
        ClipboardRichSelectionResult selection, IReadOnlyList<RichClipboardBlock> blocks, BlockPicture?[] found, CancellationToken cancellationToken)
    {
        List<int> wanted = [.. Enumerable.Range(0, found.Length).Where(i => found[i] is null && blocks[i].RenderSource is not null)];
        if (_surface is not { } surface || wanted.Count == 0)
        {
            return;
        }

        CaptureBlockInput[] inputs = [.. wanted.Select(i => new CaptureBlockInput(blocks[i].Kind ?? string.Empty, blocks[i].RenderSource!, blocks[i].Display, blocks[i].Language))];
        try
        {
            IReadOnlyList<BlockPicture?> drawn = await surface.RenderPicturesAsync(inputs, selection.ContentWidth, cancellationToken).ConfigureAwait(true);
            for (int k = 0; k < wanted.Count && k < drawn.Count; k++)
            {
                found[wanted[k]] = drawn[k];
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _log.LogWarning("Copy as rich text of {Title}: the capture surface failed ({Type}: {Message}); those formulas and diagrams are copied as their source", _tab.Title, e.GetType().Name, e.Message);
        }
    }

    /// <inheritdoc cref="CopyRichSelectionAsync"/>
    Task<RichCopyAttempt> IEditorPageLink.CopyRichSelectionAsync(CancellationToken cancellationToken) => CopyRichSelectionAsync(cancellationToken);
}
