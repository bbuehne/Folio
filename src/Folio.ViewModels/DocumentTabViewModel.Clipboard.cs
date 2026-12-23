using Folio.ViewModels.Commands;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Editor;

namespace Folio.ViewModels;

/// <summary>Copy as Rich Text (folio-u6y.3, folio-u6y.8; SPEC 5.8, ADR 0620 to 0623).</summary>
public sealed partial class DocumentTabViewModel
{
    /// <summary>
    /// True for a Markdown document (the editor page's rendered view, ADR 0620) and an HTML document (the isolated rendered view,
    /// whose selection the host reads and cleans itself, ADR 0623).
    /// </summary>
    public bool CanCopyRichText => _format.Kind is FormatKind.Markdown or FormatKind.Html;

    /// <summary>The isolated HTML view's session while one is shown for this tab (set by <see cref="HtmlPreviewSession"/>).</summary>
    internal HtmlPreviewSession? HtmlView { get; set; }

    /// <summary>
    /// Copies what is selected in the rendered view as rich text (HTML, RTF and plain text). Runs for the command
    /// <c>markdown.copyRichText</c>, which the Markdown page also invokes for Ctrl+C and its context menu. Returns true when the
    /// clipboard was written. With nothing selected, or on failure, the user is told why and the clipboard is unchanged.
    /// </summary>
    public Task<bool> CopyRichTextAsync(CancellationToken cancellationToken = default) => CopyRichTextAsync(quietWhenNothingSelected: false, cancellationToken);

    /// <summary>
    /// <see cref="CopyRichTextAsync(CancellationToken)"/>; with <paramref name="quietWhenNothingSelected"/> (Ctrl+C and Copy in the
    /// HTML view, ADR 0623) nothing selected leaves the clipboard alone without a dialog, as a browser's copy does.
    /// </summary>
    public async Task<bool> CopyRichTextAsync(bool quietWhenNothingSelected, CancellationToken cancellationToken = default)
    {
        if (!CanCopyRichText)
        {
            return false;
        }

        RichCopyAttempt attempt;
        if (_format.Kind == FormatKind.Html)
        {
            attempt = HtmlView is { } view
                ? await view.CopyRichSelectionAsync(cancellationToken).ConfigureAwait(true)
                : new RichCopyAttempt(RichCopyOutcome.NothingSelected);
        }
        else if (PageLink is { } page)
        {
            attempt = await page.CopyRichSelectionAsync(cancellationToken).ConfigureAwait(true);
        }
        else
        {
            await _dialogs.ShowErrorAsync("Nothing to copy", "The editor is not ready yet. Try again when the document is shown.").ConfigureAwait(true);
            return false;
        }

        switch (attempt.Outcome)
        {
            case RichCopyOutcome.Copied:
                return true;
            case RichCopyOutcome.NothingSelected:
                if (!quietWhenNothingSelected)
                {
                    await _dialogs.ShowErrorAsync(
                        "Nothing to copy",
                        $"Select text in the rendered view (Rendered or Split) first, then use Copy as Rich Text or {Gesture.ToDisplayText("Ctrl+C", ShortcutPlatform)} there. The clipboard was not changed.")
                        .ConfigureAwait(true);
                }

                return false;
            default:
                await _dialogs.ShowErrorAsync($"Could not copy from \"{_title}\"", $"{attempt.Error} The clipboard was not changed.").ConfigureAwait(true);
                return false;
        }
    }
}
