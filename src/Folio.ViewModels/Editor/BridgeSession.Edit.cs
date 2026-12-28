using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.ViewModels.Editor;

/// <summary>
/// The Edit menu's commands in the editor page (folio-tdo, ADR 0851): <c>editor.edit</c>. The page never touches the system
/// clipboard (a host menu gives it no user activation, and WebView2 blocks script clipboard reads), so the host writes what the
/// page's Copy answers and reads what its Paste inserts, through <see cref="IClipboard"/>, as plain text.
/// </summary>
public sealed partial class BridgeSession
{
    /// <summary>
    /// Runs <paramref name="command"/> in the page, in the pane of the page's last <c>view.state.edit</c> (UI thread). Copy puts the
    /// page's text on the clipboard, or runs Copy as Rich Text for a selection in the rendered Markdown. Cut copies first and deletes
    /// only once the clipboard holds the text, and only while the selection still copies to it. Paste reads the clipboard's text
    /// and has the page insert it like its own paste. Does nothing without a page that holds the document; a clipboard that cannot
    /// be read or written is reported to the user and changes nothing.
    /// </summary>
    public async Task RunEditAsync(EditCommand command, CancellationToken cancellationToken)
    {
        if (_disposed || _endpoint is not { IsReady: true } endpoint || !_documentOpen)
        {
            return;
        }

        switch (command)
        {
            case EditCommand.Copy:
            {
                EditorEditResult? copied = await RequestEditAsync(endpoint, EditCommand.Copy, null, null, cancellationToken).ConfigureAwait(true);
                if (copied?.RichCopy == true)
                {
                    await _tab.CopyRichTextAsync(quietWhenNothingSelected: true, cancellationToken).ConfigureAwait(true);
                }
                else if (copied?.Text is { Length: > 0 } text)
                {
                    await PutTextOnClipboardAsync(text, "Could not copy").ConfigureAwait(true);
                }

                return;
            }

            case EditCommand.Cut:
            {
                EditorEditResult? copied = await RequestEditAsync(endpoint, EditCommand.Copy, null, null, cancellationToken).ConfigureAwait(true);
                if (copied is not { Target: EditTarget.Editor, Text: { Length: > 0 } text }
                    || !await PutTextOnClipboardAsync(text, "Could not cut").ConfigureAwait(true))
                {
                    return; // nothing to cut, or the clipboard refused it: the document keeps the text
                }

                EditorEditResult? cut = await RequestEditAsync(endpoint, EditCommand.Cut, null, text, cancellationToken).ConfigureAwait(true);
                if (cut?.Target != EditTarget.Editor)
                {
                    _log.LogInformation("Cut in {Title}: the selection changed before the cut; the clipboard holds the copy and the document is unchanged", _tab.Title);
                }

                return;
            }

            case EditCommand.Paste:
            {
                if (_context.Clipboard is not { } clipboard)
                {
                    return;
                }

                string? text;
                try
                {
                    text = await clipboard.GetTextAsync().ConfigureAwait(true);
                }
                catch (IOException e)
                {
                    _log.LogWarning("Paste in {Title}: the clipboard could not be read: {Message}", _tab.Title, e.Message);
                    await _dialogs.ShowErrorAsync("Could not paste", $"The clipboard could not be read: {e.Message} The document was not changed.").ConfigureAwait(true);
                    return;
                }

                if (!string.IsNullOrEmpty(text))
                {
                    await RequestEditAsync(endpoint, EditCommand.Paste, text, null, cancellationToken).ConfigureAwait(true);
                }

                return;
            }

            default:
                await RequestEditAsync(endpoint, command, null, null, cancellationToken).ConfigureAwait(true);
                return;
        }
    }

    /// <summary>
    /// Enters <paramref name="text"/> in the page's editor as typing: what the shell kept while the page was still opening the document
    /// (ADR 0850). Call on the UI thread once the document is open. False when the page did not take it (read-only, or gone).
    /// </summary>
    public async Task<bool> TypeAsync(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (_disposed || text.Length == 0 || _endpoint is not { IsReady: true } endpoint || !_documentOpen)
        {
            return false;
        }

        EditorEditResult? typed = await RequestEditAsync(endpoint, EditCommand.Type, text, null, cancellationToken).ConfigureAwait(true);
        return typed?.Target == EditTarget.Editor;
    }

    private async Task<EditorEditResult?> RequestEditAsync(BridgeEndpoint endpoint, EditCommand command, string? text, string? expectText, CancellationToken cancellationToken)
    {
        try
        {
            return await endpoint.RequestAsync(
                BridgeMessages.EditorEdit,
                new EditorEditPayload { DocId = DocId, Command = command, Text = text, ExpectText = expectText },
                cancellationToken).ConfigureAwait(true);
        }
        catch (BridgeException e) when (e.Code != ErrorCode.Cancelled)
        {
            // An older page (unknown_type) or a page busy loading: the command does nothing, as a key the page did not take.
            _log.LogWarning("editor.edit {Command} for {Title} failed ({Code}): {Message}", command, _tab.Title, e.Code, e.Message);
            return null;
        }
        catch (BridgeException)
        {
            return null; // the page restarted
        }
        catch (InvalidOperationException) when (!endpoint.IsReady)
        {
            return null;
        }
    }

    /// <summary>Puts <paramref name="text"/> on the clipboard; on failure tells the user and returns false.</summary>
    private async Task<bool> PutTextOnClipboardAsync(string text, string failureTitle)
    {
        if (_context.Clipboard is not { } clipboard)
        {
            return false;
        }

        try
        {
            await clipboard.SetTextAsync(text).ConfigureAwait(true);
            return true;
        }
        catch (IOException e)
        {
            _log.LogWarning("{Action} in {Title}: the clipboard could not be written: {Message}", failureTitle, _tab.Title, e.Message);
            await _dialogs.ShowErrorAsync(failureTitle, $"The clipboard could not be written: {e.Message} The document was not changed.").ConfigureAwait(true);
            return false;
        }
    }
}
