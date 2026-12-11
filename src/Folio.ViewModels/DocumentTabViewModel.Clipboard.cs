using Folio.ViewModels.Documents;
using Folio.ViewModels.Editor;

namespace Folio.ViewModels;

/// <summary>Copy as Rich Text (folio-u6y.3, SPEC 5.8, ADR 0620 to 0622).</summary>
public sealed partial class DocumentTabViewModel
{
    /// <summary>True for a Markdown document: the only kind with a rendered view the page can copy from in this version.</summary>
    public bool CanCopyRichText => _format.Kind == FormatKind.Markdown;

    /// <summary>
    /// Copies what is selected in the rendered view as rich text (HTML, RTF and plain text). Runs for the command
    /// <c>markdown.copyRichText</c>, which the page also invokes for Ctrl+C and its context menu. Returns true when the
    /// clipboard was written. With nothing selected, or on failure, the user is told why and the clipboard is unchanged.
    /// </summary>
    public async Task<bool> CopyRichTextAsync(CancellationToken cancellationToken = default)
    {
        if (!CanCopyRichText)
        {
            return false;
        }

        if (PageLink is not { } page)
        {
            await _dialogs.ShowErrorAsync("Nothing to copy", "The editor is not ready yet. Try again when the document is shown.").ConfigureAwait(true);
            return false;
        }

        RichCopyAttempt attempt = await page.CopyRichSelectionAsync(cancellationToken).ConfigureAwait(true);
        switch (attempt.Outcome)
        {
            case RichCopyOutcome.Copied:
                return true;
            case RichCopyOutcome.NothingSelected:
                await _dialogs.ShowErrorAsync(
                    "Nothing to copy",
                    "Select text in the rendered view (Rendered or Split) first, then use Copy as Rich Text or Ctrl+C there. The clipboard was not changed.")
                    .ConfigureAwait(true);
                return false;
            default:
                await _dialogs.ShowErrorAsync($"Could not copy from \"{_title}\"", $"{attempt.Error} The clipboard was not changed.").ConfigureAwait(true);
                return false;
        }
    }
}
